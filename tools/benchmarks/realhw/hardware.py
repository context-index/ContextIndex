# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Hardware registry entry without hostnames, paths or serial numbers."""
import csv
import hashlib
import json
import os
import platform
import re
import shutil
import subprocess
from pathlib import Path

import psutil


def cpu_model():
    if os.name == "nt":
        import winreg
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"HARDWARE\DESCRIPTION\System\CentralProcessor\0") as key:
            return winreg.QueryValueEx(key, "ProcessorNameString")[0].strip()
    if platform.system() == "Darwin":
        return subprocess.check_output(["sysctl", "-n", "machdep.cpu.brand_string"], text=True).strip()
    for line in Path("/proc/cpuinfo").read_text().splitlines():
        if line.startswith(("model name", "Hardware")):
            return line.partition(":")[2].strip()
    return platform.machine()


def local_installation_id():
    if os.name == "nt":
        import winreg
        with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Microsoft\Cryptography") as key:
            return winreg.QueryValueEx(key, "MachineGuid")[0]
    if platform.system() == "Darwin":
        output = subprocess.check_output(["ioreg", "-rd1", "-c", "IOPlatformExpertDevice"], text=True)
        match = re.search(r'"IOPlatformUUID"\s*=\s*"([^"]+)"', output)
        return match[1] if match else ""
    path = Path("/etc/machine-id")
    return path.read_text().strip() if path.is_file() else ""


def inventory(probe, label, container, npu=None):
    cpu = dict(id="cpu", kind="cpu", name=cpu_model(), cores=psutil.cpu_count(logical=False),
               threads=psutil.cpu_count())
    devices = [cpu]
    for gpu in probe.get("detectedGpus") or probe.get("gpus", []):
        devices.append(dict(id=f"gpu-{len(devices)}", kind="gpu", name=gpu["name"],
                            vendor_id=gpu.get("vendorId"), vram_bytes=gpu.get("dedicatedMemoryBytes"),
                            driver=gpu.get("driverVersion")))
    if shutil.which("nvidia-smi"):
        query = ["nvidia-smi", "--query-gpu=name,driver_version,memory.total", "--format=csv,noheader,nounits"]
        result = subprocess.run(query, capture_output=True, text=True, timeout=20)
        matched = set()
        for name, driver, memory in csv.reader(result.stdout.splitlines(), skipinitialspace=True) if result.returncode == 0 else []:
            device = next((d for d in devices if d["name"] == name and d["id"] not in matched), None)
            if device is None:
                device = dict(id=f"gpu-{len(devices)}", kind="gpu", name=name)
                devices.append(device)
            device.update(driver=driver, vram_bytes=int(memory) * 1024**2, vendor_id=0x10DE)
            matched.add(device["id"])
    for item in (npu or {}).get("environment", {}).get("devices", []):
        devices.append(dict(id=f"npu-{len(devices)}", kind="npu", name=item["name"], vendor=item.get("vendor"),
                            provider=item.get("provider"), driver=item.get("providerVersion")))
    machine = dict(kind=label, os=platform.system() + " " + platform.release(),
                   ram_gb=round(psutil.virtual_memory().total / 1024**3, 1), devices=devices,
                   software=dict(architecture=platform.machine(), container=container,
                                 os_version=platform.version() if os.name == "nt" else platform.release(),
                                 npu_detected=(npu or {}).get("npuDetected"),
                                 filesystem_total_gb=round(shutil.disk_usage(Path.cwd()).total / 1024**3, 1)))
    # Shared runners are grouped by hardware class. Identical dedicated machines stay distinct.
    identity = local_installation_id() if label == "Local machine" else ""
    fingerprint = hashlib.sha256(json.dumps([identity, machine], sort_keys=True).encode()).hexdigest()[:20]
    return dict(machine, id="bench-" + fingerprint, name=label + " Ãƒâ€šÃ‚Â· " + cpu["name"])


def loaded_gpu(machine, name):
    def normalize(value):
        return value.casefold().removeprefix("nvidia ").strip()
    if not name:
        return None
    return next((gpu for gpu in machine["devices"] if gpu["kind"] == "gpu"
                 and normalize(gpu["name"]) == normalize(name)), None)
