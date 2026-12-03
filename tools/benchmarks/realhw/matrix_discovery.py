# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Hardware discovery for the benchmark matrix: hardware.json without hostnames, paths or serial numbers.

The product's own detection (GET /api/v1/admin/embedding-hardware and /api/v1/admin/npu of a running instance) is preferred; the OS
tools (nvidia-smi, lspci, /sys, PowerShell CIM) fill the gaps. Every source goes through an Environment, so tests replay recorded
outputs of simulated machines.
"""
import csv
import hashlib
import io
import json
import os
import platform
import re
import shutil
import subprocess
from dataclasses import asdict, dataclass, field
from pathlib import Path

VENDOR_IDS = {0x10DE: "nvidia", 0x1002: "amd", 0x1022: "amd", 0x8086: "intel", 0x106B: "apple"}
# Software renderers and virtual displays are not accelerators.
NOT_A_GPU = re.compile(r"basic (render|display)|llvmpipe|swiftshader|remote display|virtual display|indirect display|"
                       r"parsec|vmware|virtualbox|hyper-v|displaylink|\bsoftware\b", re.I)


def vendor_of(name="", vendor_id=None, text=""):
    if vendor_id in VENDOR_IDS:
        return VENDOR_IDS[vendor_id]
    blob = f"{name} {text}".lower()
    for key, vendor in (("nvidia", "nvidia"), ("geforce", "nvidia"), ("tesla", "nvidia"), ("quadro", "nvidia"),
                        ("advanced micro devices", "amd"), ("amd", "amd"), ("radeon", "amd"),
                        ("intel", "intel"), ("apple", "apple")):
        if key in blob:
            return vendor
    return "other"


def normalize_name(name):
    name = re.sub(r"\(r\)|\(tm\)|\bnvidia\b|\bamd\b|\bintel\b|\bgraphics\b|\bcorporation\b|[^a-z0-9]+", " ", (name or "").lower())
    return " ".join(name.split())


@dataclass
class Gpu:
    vendor: str = "other"
    name: str = ""
    id: str = ""
    vram_bytes: int | None = None
    driver: str | None = None
    pci_id: str | None = None  # "10de:2c58" when the OS tells
    integrated: bool | None = None
    vulkan: str = "unknown"  # yes | no | unknown (an ICD or the product's probe says; on Windows unknown unless probed)
    vulkan_reason: str | None = None
    sources: list = field(default_factory=list)


@dataclass
class Npu:
    vendor: str = "other"
    name: str = ""
    id: str = ""
    provider: str | None = None
    driver: str | None = None
    sources: list = field(default_factory=list)


FINGERPRINT_PREFIX = "mf1-"  # machine fingerprint, version 1 (machine.py documents the inputs)
RUNNERS = ("local", "kaggle", "ci")


def canonical(text):
    """Spelling-independent form of a hardware name: lower case, no (R)/(TM), single spaces."""
    text = re.sub(r"\((r|tm)\)", " ", (text or "").lower())
    return " ".join(re.sub(r"[^a-z0-9.]+", " ", text).split())


def ram_class_gb(ram_gb):
    """Installed memory as seen by the OS is a little below the installed size (shared video memory, firmware): round up to 4 GB."""
    return int(-(-float(ram_gb) // 4) * 4)


@dataclass
class Hardware:
    cpu: dict
    ram_gb: float
    os: dict
    gpus: list
    npus: list
    laptop: bool = False
    container: bool = False
    product_probe: bool = False  # a running instance answered: its detection was used
    notes: list = field(default_factory=list)
    runner: str = "local"  # local | kaggle | ci: shared runners are grouped by hardware class, never by installation
    identity: str = ""  # SHA-256 of the installation id (empty for shared runners and containers); never the id itself
    storage: list = field(default_factory=list)  # [{kind: nvme|ssd|hdd|unknown, size_gb, bus}]: no serial numbers, no names

    def to_dict(self):
        return asdict(self)

    @property
    def windows(self):
        return self.os.get("system") == "Windows"

    @property
    def fingerprint_basis(self):
        return "installation" if self.identity else "hardware-class"

    @property
    def fingerprint(self):
        """Stable, privacy-safe machine fingerprint: SHA-256 over the hashed installation id (local machines only), the CPU model,
        cores and threads, the memory class, the OS family and the sorted GPU models (PCI ids). The NPU is not part of it (it is part of the
        processor, and the OS tools and the product's probe do not always see it). Driver and OS versions, VRAM readings,
        storage and host names are not part of it, so a driver update or a new disk keeps the machine; a new GPU makes it a new one."""
        stable = dict(v=1, identity=self.identity, cpu=canonical(self.cpu.get("model")), cores=self.cpu.get("cores"),
                      threads=self.cpu.get("threads"), ram=ram_class_gb(self.ram_gb), os=self.os.get("system"),
                      gpus=sorted((g.vendor, g.pci_id or canonical(g.name)) for g in self.gpus))
        return FINGERPRINT_PREFIX + hashlib.sha256(json.dumps(stable, sort_keys=True).encode()).hexdigest()[:32]

    @classmethod
    def from_dict(cls, data):
        data = dict(data)
        data["gpus"] = [Gpu(**g) for g in data.get("gpus", [])]
        data["npus"] = [Npu(**n) for n in data.get("npus", [])]
        return cls(**data)


class Environment:
    """What discovery may ask the machine. Tests replace it by a FakeEnvironment replaying recorded outputs."""

    def system(self):
        return platform.system()

    def run(self, argv, timeout=90):
        """Standard output of a command, or None when it is missing, fails or does not answer in time (PowerShell can take a minute on a busy machine)."""
        if shutil.which(argv[0]) is None:
            return None
        try:
            done = subprocess.run(argv, capture_output=True, text=True, timeout=timeout)
        except (OSError, subprocess.SubprocessError):
            return None
        return done.stdout if done.returncode == 0 else None

    def read(self, path):
        try:
            return Path(path).read_text(encoding="utf-8", errors="replace")
        except OSError:
            return None

    def glob(self, pattern):
        anchor = Path(pattern).anchor or "/"
        try:
            return sorted(str(p) for p in Path(anchor).glob(str(Path(pattern).relative_to(anchor))))
        except (OSError, ValueError):
            return []

    def cpu(self):
        import psutil
        from hardware import cpu_model
        features = set()
        if self.system() == "Windows":
            import ctypes
            for flag, name in ((40, "avx2"), (41, "avx512f")):  # PF_AVX2_INSTRUCTIONS_AVAILABLE, PF_AVX512F_INSTRUCTIONS_AVAILABLE
                if ctypes.windll.kernel32.IsProcessorFeaturePresent(flag):
                    features.add(name)
        else:
            for line in (self.read("/proc/cpuinfo") or "").splitlines():
                if line.startswith("flags"):
                    features = {f for f in line.partition(":")[2].split() if f in ("avx2", "avx512f")}
                    break
        return dict(model=cpu_model(), cores=psutil.cpu_count(logical=False), threads=psutil.cpu_count(),
                    architecture=platform.machine(), avx2="avx2" in features, avx512="avx512f" in features)

    def ram_bytes(self):
        import psutil
        return psutil.virtual_memory().total

    def os_info(self):
        system = platform.system()
        if system == "Windows":
            build = int(platform.version().split(".")[-1] or 0)
            return dict(system=system, release="11" if build >= 22000 else platform.release(), version=platform.version(),
                        kernel="NT " + platform.version(), build=build)
        return dict(system=system, release=platform.release(), version=platform.version(), kernel=platform.release(), build=None)

    def battery(self):
        """(has_battery, on_ac); (False, None) on a desktop."""
        import psutil
        try:
            battery = psutil.sensors_battery()
        except (AttributeError, OSError):
            battery = None
        return (battery is not None, None if battery is None else bool(battery.power_plugged))

    def container(self):
        return Path("/.dockerenv").exists() or bool(os.getenv("KAGGLE_KERNEL_RUN_TYPE"))

    def runner(self):
        """local, kaggle or ci: shared runners have no installation of their own to identify."""
        if os.getenv("KAGGLE_KERNEL_RUN_TYPE"):
            return "kaggle"
        return "ci" if os.getenv("GITHUB_ACTIONS") or os.getenv("CI") else "local"

    def installation_id(self):
        """The OS installation id (Windows MachineGuid, macOS platform UUID, Linux machine-id); '' when the OS does not tell."""
        try:
            from hardware import local_installation_id
            return local_installation_id() or ""
        except (OSError, ImportError, subprocess.SubprocessError):
            return ""

    def storage(self):
        """Physical disks without serial numbers or names: kind (nvme, ssd, hdd, unknown), size in GB, bus."""
        if self.system() == "Windows":
            return storage_from_windows(self.run(["powershell", "-NoProfile", "-Command",
                                                  "Get-PhysicalDisk | Select-Object MediaType, BusType, Size | ConvertTo-Json"]))
        return storage_from_lsblk(self.run(["lsblk", "-b", "-d", "-n", "-o", "NAME,SIZE,ROTA,TRAN,TYPE"]))


# ---------- product probe ----------

def gpus_from_probe(probe):
    """GPUs from GET /api/v1/admin/embedding-hardware (detectedGpus, else gpus)."""
    found = []
    for item in (probe or {}).get("detectedGpus") or (probe or {}).get("gpus") or []:
        kind = item.get("kind")
        vendor_id, device_id = item.get("vendorId"), item.get("deviceId")
        found.append(Gpu(vendor=vendor_of(item["name"], vendor_id), name=item["name"],
                         vram_bytes=item.get("dedicatedMemoryBytes") or None, driver=item.get("driverVersion"),
                         integrated=(kind in (1, "Integrated")) if kind is not None else None,
                         pci_id=f"{vendor_id:04x}:{device_id:04x}" if vendor_id and device_id else None,
                         vulkan="yes" if item.get("vulkanIndex") is not None else "unknown", sources=["product"]))
    return found


def npus_from_probe(npu):
    return [Npu(vendor=vendor_of(item.get("vendor", ""), None, item["name"]), name=item["name"], provider=item.get("provider"),
                driver=item.get("providerVersion"), sources=["product"])
            for item in (npu or {}).get("environment", {}).get("devices", [])]


# ---------- OS tools ----------

def gpus_from_nvidia_smi(output):
    """nvidia-smi --query-gpu=name,driver_version,memory.total,pci.device_id --format=csv,noheader,nounits"""
    found = []
    for row in csv.reader(io.StringIO(output or ""), skipinitialspace=True):
        if len(row) < 3:
            continue
        pci = None
        if len(row) >= 4 and re.fullmatch(r"0x[0-9A-Fa-f]{8}", row[3].strip()):
            pci = "10de:" + row[3].strip()[2:6].lower()  # pci.device_id is 0xDDDDVVVV
        found.append(Gpu(vendor="nvidia", name=row[0].strip(), driver=row[1].strip(), vram_bytes=int(float(row[2])) * 1024**2,
                         pci_id=pci, integrated=False, sources=["nvidia-smi"]))
    return found


def _disk(kind, size_bytes, bus):
    return dict(kind=kind, size_gb=round(int(size_bytes) / 1000**3), bus=bus or None)


def storage_from_windows(output):
    """Get-PhysicalDisk | Select MediaType, BusType, Size | ConvertTo-Json."""
    try:
        data = json.loads(output) if output and output.strip() else []
    except ValueError:
        return []
    found = []
    for item in [data] if isinstance(data, dict) else data:
        size, bus, media = item.get("Size"), str(item.get("BusType") or ""), str(item.get("MediaType") or "")
        if not size:
            continue
        kind = "nvme" if bus.lower() == "nvme" else {"ssd": "ssd", "hdd": "hdd"}.get(media.lower(), "unknown")
        found.append(_disk(kind, size, bus.lower()))
    return sorted(found, key=lambda d: (d["kind"], -d["size_gb"]))


def storage_from_lsblk(output):
    """lsblk -b -d -n -o NAME,SIZE,ROTA,TRAN,TYPE: whole disks only; RAM, loop and optical devices are not storage."""
    found = []
    for line in (output or "").splitlines():
        columns = line.split()
        if len(columns) < 3 or columns[-1] != "disk" or columns[0].startswith(("zram", "ram", "loop", "nbd", "sr")) or not columns[1].isdigit():
            continue
        transport = columns[3] if len(columns) == 5 else None
        kind = "nvme" if transport == "nvme" else "hdd" if columns[2] == "1" else "ssd" if columns[2] == "0" else "unknown"
        found.append(_disk(kind, columns[1], transport))
    return sorted(found, key=lambda d: (d["kind"], -d["size_gb"]))


def gpus_from_cim(output):
    """Get-CimInstance Win32_VideoController | Select Name, AdapterCompatibility, DriverVersion, PNPDeviceID | ConvertTo-Json."""
    try:
        data = json.loads(output) if output and output.strip() else []
    except ValueError:
        return []
    found = []
    for item in [data] if isinstance(data, dict) else data:
        name = item.get("Name") or ""
        if NOT_A_GPU.search(name):
            continue
        ids = re.search(r"VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})", item.get("PNPDeviceID") or "", re.I)
        vendor_id = int(ids[1], 16) if ids else None
        found.append(Gpu(vendor=vendor_of(name, vendor_id, item.get("AdapterCompatibility") or ""), name=name,
                         driver=item.get("DriverVersion"), pci_id=f"{ids[1].lower()}:{ids[2].lower()}" if ids else None,
                         sources=["cim"]))
    return found


_LSPCI = re.compile(r"^(?P<slot>\S+)\s+(?P<cls>[^\[:]+?)\s*\[(?P<code>[0-9a-f]{4})\]:\s*(?P<desc>.*?)\s*\[(?P<pci>[0-9a-f]{4}:[0-9a-f]{4})\]")


def lspci_records(output):
    for line in (output or "").splitlines():
        match = _LSPCI.match(line.strip())
        if match:
            yield match.groupdict()


def gpus_from_lspci(output):
    """lspci -nn: display controllers (0300 VGA, 0302 3D, 0380 other)."""
    found = []
    for record in lspci_records(output):
        if record["code"] not in ("0300", "0302", "0380") or NOT_A_GPU.search(record["desc"]):
            continue
        vendor = vendor_of(record["desc"], int(record["pci"][:4], 16))
        # "NVIDIA Corporation GB203M [GeForce RTX 5080 Max-Q]": the bracketed marketing name is the better one.
        marketing = re.search(r"\[([^\]]+)\]\s*$", record["desc"])
        found.append(Gpu(vendor=vendor, name=marketing[1] if marketing else record["desc"], pci_id=record["pci"], sources=["lspci"]))
    return found


def integrated_guess(gpu):
    """Heuristic when no source says: iGPU families by name, a small carve-out by size."""
    if gpu.integrated is not None:
        return gpu.integrated
    if gpu.vendor == "intel":
        # Discrete: Arc A/B-series cards, Flex and Data Center GPU Max. The iGPUs are named "Intel Arc Graphics", "Iris Xe", "UHD".
        return not re.search(r"\barc\s*(pro\s*)?[ab]\d{2,3}\b|\bflex\b|data center gpu", gpu.name, re.I)
    if gpu.vendor == "amd":
        if gpu.vram_bytes is not None and gpu.vram_bytes > 2 * 1024**3:
            return False
        # APU families: Radeon 680M / 780M / 890M (three digits and M), "Radeon(TM) Graphics", "Vega 8 Graphics". An RX 6800M is discrete.
        return bool(re.search(r"\b\d{3}m\b|radeon\W*(tm\W*)?graphics|vega\s*\d+\s*graphics", gpu.name, re.I)) or gpu.vram_bytes is not None
    return False if gpu.vendor == "nvidia" else None


def amdgpu_vram(env, pci_id):
    """Dedicated VRAM of an AMD GPU from /sys/class/drm/card*/device/mem_info_vram_total, matched by its PCI ids."""
    for device in env.glob("/sys/class/drm/card*/device"):
        vendor, dev = (env.read(f"{device}/vendor") or "").strip(), (env.read(f"{device}/device") or "").strip()
        if pci_id and f"{vendor[2:]}:{dev[2:]}".lower() == pci_id:
            total = (env.read(f"{device}/mem_info_vram_total") or "").strip()
            return int(total) if total.isdigit() else None
    return None


def merge_gpus(*sources):
    """One record per physical GPU: later sources fill the gaps of earlier ones (PCI ids first, else the normalised name)."""
    merged = []
    for source in sources:
        matched = set()
        for gpu in source:
            def same(known):
                if known.vendor != gpu.vendor or id(known) in matched:
                    return False
                if known.pci_id and gpu.pci_id:
                    return known.pci_id == gpu.pci_id
                a, b = normalize_name(known.name), normalize_name(gpu.name)
                return bool(a and b and (a in b or b in a))
            target = next((m for m in merged if same(m)), None)
            if target is None:
                merged.append(gpu)
                matched.add(id(gpu))
                continue
            matched.add(id(target))
            for key in ("vram_bytes", "driver", "pci_id", "integrated"):
                if getattr(target, key) is None:
                    setattr(target, key, getattr(gpu, key))
            if target.vulkan == "unknown":
                target.vulkan, target.vulkan_reason = gpu.vulkan, gpu.vulkan_reason
            target.sources += [s for s in gpu.sources if s not in target.sources]
    return merged


def merge_npus(*sources):
    merged = []
    for source in sources:
        for item in source:
            twin = next((m for m in merged if m.vendor == item.vendor and (
                normalize_name(m.name) in normalize_name(item.name) or normalize_name(item.name) in normalize_name(m.name)
                or "product" in m.sources + item.sources)), None)
            if twin is None:
                merged.append(item)
            else:
                twin.provider = twin.provider or item.provider
                twin.driver = twin.driver or item.driver
                twin.sources += [s for s in item.sources if s not in twin.sources]
    return merged


def npus_from_os(env):
    found = []
    if env.system() == "Windows":
        output = env.run(["powershell", "-NoProfile", "-Command",
                          r"Get-PnpDevice -PresentOnly | Where-Object { $_.FriendlyName -match '\bNPU\b|\bIPU\b|AI Boost|Neural' } | "
                          "Select-Object FriendlyName, Manufacturer | ConvertTo-Json"])
        try:
            data = json.loads(output) if output and output.strip() else []
        except ValueError:
            data = []
        for item in [data] if isinstance(data, dict) else data:
            name = item.get("FriendlyName") or ""
            if not re.search(r"\b(npu|ipu)\b|ai boost|neural", name, re.I):
                continue
            vendor = vendor_of(name, None, item.get("Manufacturer") or "")
            if vendor == "other" and re.search(r"\bipu\b", name, re.I):
                vendor = "amd"  # "AMD IPU Device" before the driver names it
            found.append(Npu(vendor=vendor, name=name, sources=["pnp"]))
    else:
        for record in lspci_records(env.run(["lspci", "-nn"])):
            desc = record["desc"]
            if record["code"] == "1200" or re.search(r"\bnpu\b|\bvpu\b|neural|processing accelerator|ai boost|xdna", desc, re.I):
                found.append(Npu(vendor=vendor_of(desc, int(record["pci"][:4], 16)), name=desc, sources=["lspci"]))
        if not found:  # no lspci: the kernel drivers still say
            for driver, vendor, name in (("intel_vpu", "intel", "Intel NPU"), ("amdxdna", "amd", "AMD XDNA NPU")):
                if env.glob(f"/sys/bus/pci/drivers/{driver}/0000:*"):
                    found.append(Npu(vendor=vendor, name=name, sources=["sysfs"]))
    return found


def _icd_vendor(file_name):
    name = file_name.lower()
    if "nvidia" in name or name.startswith("nv"):
        return "nvidia"
    if re.search(r"radeon|amd", name):
        return "amd"
    if "intel" in name or name.startswith("ig"):
        return "intel"
    return None


def vulkan_vendors(env):
    """(vendors with a Vulkan ICD, authoritative). Linux lists the ICD directories (an absent vendor means no Vulkan for it); Windows
    reads the loader's registry list (an absent vendor proves nothing: the product's probe decides)."""
    if env.system() == "Windows":
        output = (env.run(["reg", "query", r"HKLM\SOFTWARE\Khronos\Vulkan\Drivers"]) or "") + (env.run(
            ["reg", "query", r"HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}", "/s", "/v",
             "VulkanDriverName"]) or "")
        return {v for v in (_icd_vendor(n) for n in re.findall(r"([\w.\-]+\.json)", output)) if v}, False
    names = []
    for directory in ("/usr/share/vulkan/icd.d", "/etc/vulkan/icd.d", "/usr/local/share/vulkan/icd.d"):
        names += [Path(p).name for p in env.glob(f"{directory}/*.json")]
    return {v for v in map(_icd_vendor, names) if v}, True


def discover(env=None, probe=None, npu=None, runner=None):
    """probe / npu: live or recorded answers of /api/v1/admin/embedding-hardware and /api/v1/admin/npu (None: no instance).
    runner: local, kaggle or ci (default: the environment says); only a local, non-container machine is identified by its installation."""
    env = env or Environment()
    system = env.system()
    smi = env.run(["nvidia-smi", "--query-gpu=name,driver_version,memory.total,pci.device_id", "--format=csv,noheader,nounits"])
    if system == "Windows":
        listing = gpus_from_cim(env.run(["powershell", "-NoProfile", "-Command",
                                         "Get-CimInstance Win32_VideoController | Select-Object Name, AdapterCompatibility, "
                                         "DriverVersion, PNPDeviceID | ConvertTo-Json"]))
    else:
        listing = gpus_from_lspci(env.run(["lspci", "-nn"]))
    gpus = merge_gpus(gpus_from_probe(probe), gpus_from_nvidia_smi(smi), listing)
    icd, authoritative = vulkan_vendors(env)
    for gpu in gpus:
        if gpu.vendor == "amd" and gpu.vram_bytes is None and system != "Windows":
            gpu.vram_bytes = amdgpu_vram(env, gpu.pci_id)
        gpu.integrated = integrated_guess(gpu)
        if gpu.vulkan == "unknown" and gpu.vendor in icd:
            gpu.vulkan = "yes"
        elif gpu.vulkan == "unknown" and authoritative:
            gpu.vulkan, gpu.vulkan_reason = "no", f"no {gpu.vendor} Vulkan ICD installed"
        if gpu.vendor == "nvidia" and (probe or {}).get("nvidiaVulkanReason"):
            gpu.vulkan, gpu.vulkan_reason = "no", probe["nvidiaVulkanReason"]
    # GPU 1 is the strongest: discrete before integrated, then the larger memory.
    gpus.sort(key=lambda g: (bool(g.integrated), -(g.vram_bytes or 0)))
    for index, gpu in enumerate(gpus):
        gpu.id = f"gpu{index + 1}"
    npus = merge_npus(npus_from_probe(npu), npus_from_os(env))
    for index, item in enumerate(npus):
        item.id = f"npu{index + 1}"
    notes = [] if probe is not None else ["no running instance: GPU and NPU support is inferred from the OS tools"]
    runner = runner or env.runner()
    container = env.container()
    raw_identity = env.installation_id() if runner == "local" and not container else ""
    identity = hashlib.sha256(("contextindex-machine-v1:" + raw_identity).encode()).hexdigest() if raw_identity else ""
    return Hardware(cpu=env.cpu(), ram_gb=round(env.ram_bytes() / 1024**3, 1), os=env.os_info(), gpus=gpus, npus=npus,
                    laptop=env.battery()[0], container=container, product_probe=probe is not None, notes=notes,
                    runner=runner, identity=identity, storage=env.storage())
