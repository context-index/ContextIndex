# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""The cell list of the benchmark matrix: scenario x backend x model x store, built from the discovered hardware.

A cell is one measurement: one placement (which device runs on which backend) of one catalog embedding model on one vector store.
Everything that cannot run here is still a cell, with status "skipped" and the reason, so the matrix shows what was not measured and why.
Scenario- and backend-level skips carry model "*" (all models): one line instead of one per model.
"""
import json
from dataclasses import asdict, dataclass, field
from itertools import product

WARMUP_RUNS = 1
MEASURED_RUNS = 3
STORES = ("sqlite", "pgvector")
DEFAULT_STORES = ("sqlite",)
# Mode -> corpus. quick: the default model on petclinic; standard (the default): every catalog model on petclinic; full: every catalog
# model on the dotnet/runtime subset.
MODES = {"quick": "petclinic", "standard": "petclinic", "full": "runtime"}
DEFAULT_MODE = "standard"
# Chunks per corpus: planning placeholders until the first measured cell calibrates the estimate (see calibration()).
CORPUS_CHUNKS = {"petclinic": 2000, "efcore": 40000, "runtime": 8000}
START_S = 45  # service start and project creation per cell
INSTALL_S = 120  # fresh installation (and pack download) per distinct backend set
NPU_COMPILE_S = 180  # first use of a model on an NPU: every input shape is compiled once (2-4 minutes measured)
REFERENCE_PROCESSORS = 24  # ModelCatalog.ReferenceProcessorCount
FALLBACK_CPU_CPS = 10.0

# Speed of a device class relative to the CPU reference speed of the model: (low, high). A PLACEHOLDER assumption until the first measured
# cells calibrate it. Anchors: the catalog's GPU reference runs (RTX 5080 Laptop, DirectML) are 2.9x (EmbeddingGemma fp32) to 7.8x
# (e5-small fp16 against the int8 CPU model) the CPU reference; an iGPU shares the memory bandwidth; no NPU measurement exists yet.
DEVICE_CLASS_FACTORS = {
    "cpu": (1.0, 1.0),
    "gpu-discrete": (3.0, 10.0),
    "gpu-integrated": (1.0, 4.0),
    "npu": (0.5, 2.0),
}

# Default backend per device kind, vendor and OS ("*" = any), most specific row first. Combination scenarios use the default only.
DEFAULT_BACKENDS = {
    ("gpu", "nvidia", "Linux"): "cuda",
    ("gpu", "nvidia", "Windows"): "directml",
    ("gpu", "amd", "Windows"): "directml",
    ("gpu", "amd", "Linux"): "vulkan",
    ("gpu", "intel", "*"): "openvino",
    ("gpu", "*", "Windows"): "directml",
    ("gpu", "*", "*"): "vulkan",
    ("npu", "amd", "*"): "vitisai",
    ("npu", "intel", "*"): "openvino",
}
# The owner's exception: a combination with an NVIDIA GPU runs once per backend listed here (its NVIDIA members together), the
# other members on their default.
NVIDIA_COMBINATION_BACKENDS = ("cuda", "vulkan")


@dataclass(frozen=True)
class Backend:
    name: str  # cpu, cuda, vulkan, directml, openvino, vitisai
    available: bool
    reason: str | None = None  # why not, when unavailable
    note: str | None = None  # a caveat on an available backend (not verified before the run, needs an install, ...)


@dataclass(frozen=True)
class Scenario:
    id: str
    label: str
    devices: tuple  # device ids: cpu, gpu1, gpu2, npu1
    unavailable: str | None = None


@dataclass
class Cell:
    id: str
    scenario: str
    order: int
    devices: list
    placement: dict  # device id -> backend name
    model: str  # catalog model id, or "*" for every model (scenario- and backend-level skips)
    store: str
    status: str  # planned | skipped
    reason: str | None = None
    notes: list = field(default_factory=list)
    install: str = "builtin"  # the backend set whose installation this cell needs
    est_seconds: float = 0.0  # high end of the estimate range
    est_seconds_low: float = 0.0

    @property
    def backend_label(self):
        return "+".join(f"{d}:{b}" if d != "cpu" else "cpu" for d, b in self.placement.items()) if self.placement else "*"


@dataclass
class Plan:
    hardware: object
    mode: str
    corpus: str
    models: list
    stores: tuple
    cells: list
    catalog_origin: str
    warmup_runs: int = WARMUP_RUNS
    measured_runs: int = MEASURED_RUNS
    all_combination_backends: bool = False
    max_cell_minutes: float | None = None

    @property
    def planned(self):
        return [c for c in self.cells if c.status == "planned"]

    @property
    def skipped(self):
        return [c for c in self.cells if c.status == "skipped"]

    def to_dict(self):
        return dict(hardware_id=self.hardware.fingerprint, mode=self.mode, corpus=self.corpus,
                    models=[m.id for m in self.models], stores=list(self.stores), catalog_origin=self.catalog_origin,
                    warmup_runs=self.warmup_runs, measured_runs=self.measured_runs,
                    all_combination_backends=self.all_combination_backends, max_cell_minutes=self.max_cell_minutes,
                    totals=dict(planned=len(self.planned), skipped=len(self.skipped), est_seconds_low=round(total_seconds(self)[0]),
                                est_seconds_high=round(total_seconds(self)[1])),
                    cells=[asdict(c) for c in self.cells])


# ---------- scenarios ----------

def scenarios(hardware):
    """The owner's order: GPU 1 alone, CPU alone, NPU alone, GPU 2 alone, CPU+NPU, CPU+each GPU, GPU+NPU, GPU1+GPU2, all devices."""
    gpus = [g.id for g in hardware.gpus]
    npus = [n.id for n in hardware.npus]
    found = []

    def add(id, label, devices, missing=None):
        found.append(Scenario(id, label, tuple(devices), missing))

    add("gpu1-alone", "GPU 1 alone", gpus[:1], None if gpus else "no GPU")
    add("cpu-alone", "CPU alone", ["cpu"])
    add("npu-alone", "NPU alone", npus[:1], None if npus else "no NPU")
    for index in range(1, max(len(gpus), 2)):
        add(f"gpu{index + 1}-alone", f"GPU {index + 1} alone", gpus[index:index + 1], None if len(gpus) > index else "no second GPU")
    add("cpu+npu", "CPU + NPU", ["cpu", *npus[:1]], None if npus else "no NPU")
    for gpu in gpus or [None]:
        add(f"cpu+{gpu or 'gpu1'}", f"CPU + {gpu.upper() if gpu else 'GPU 1'}", ["cpu", *([gpu] if gpu else [])], None if gpu else "no GPU")
    for gpu in gpus or [None]:
        missing = "no GPU" if gpu is None else None if npus else "no NPU"
        add(f"{gpu or 'gpu1'}+npu1", f"{gpu.upper() if gpu else 'GPU 1'} + NPU", [*([gpu] if gpu else []), *npus[:1]], missing)
    pairs = [(a, b) for i, a in enumerate(gpus) for b in gpus[i + 1:]]
    for a, b in pairs:
        add(f"{a}+{b}", f"{a.upper()} + {b.upper()}", [a, b])
    if not pairs:
        add("gpu1+gpu2", "GPU 1 + GPU 2", gpus[:2], "no second GPU")
    everything = ["cpu", *gpus, *npus]
    covered = {s.devices: s.id for s in found if not s.unavailable}
    twin = covered.get(tuple(everything))
    add("all-devices", "All devices", everything,
        f"same devices as {twin}" if twin else None)
    return found


# ---------- backends ----------

def backend_options(hardware, device, packs_allowed=True):
    """Every backend the product knows for the device, each available or with the reason it is not."""
    windows = hardware.windows
    if device == "cpu":
        return [Backend("cpu", True)]
    gpu = next((g for g in hardware.gpus if g.id == device), None)
    if gpu is not None:
        def pack(name, reason_missing=None):
            if not packs_allowed:
                return Backend(name, False, "acceleration pack not installed (--no-packs)")
            return Backend(name, True, note="installed fresh from the acceleration pack") if not reason_missing else Backend(name, False, reason_missing)

        def vulkan():
            if gpu.vulkan == "no":
                return Backend("vulkan", False, gpu.vulkan_reason or "Vulkan ICD missing")
            return Backend("vulkan", True, note=None if gpu.vulkan == "yes" else "Vulkan not verified before the run")

        directml = Backend("directml", True) if windows else Backend("directml", False, "DirectML exists on Windows only")
        if gpu.vendor == "nvidia":
            return [pack("cuda", None if gpu.driver else "no NVIDIA driver (nvidia-smi) found"), vulkan(), directml]
        if gpu.vendor == "intel":
            return [pack("openvino"), vulkan(), directml]
        return [vulkan(), directml]
    npu = next((n for n in hardware.npus if n.id == device), None)
    if npu is None:
        return [Backend("unknown", False, f"unknown device {device}")]
    if npu.vendor == "amd":
        if not windows:
            return [Backend("vitisai", False, "AMD NPU (VitisAI provider) needs Windows 11 24H2 or later")]
        if hardware.os.get("build") and hardware.os["build"] < 26100:
            return [Backend("vitisai", False, f"NPU providers need Windows 11 24H2 (build 26100), this is build {hardware.os['build']}")]
        return [Backend("vitisai", True, note="NPU provider installed from the Windows ML catalog")] if packs_allowed else \
            [Backend("vitisai", False, "NPU acceleration pack not installed (--no-packs)")]
    if npu.vendor == "intel":
        return [Backend("openvino", True, note="installed fresh from the acceleration pack")] if packs_allowed else \
            [Backend("openvino", False, "acceleration pack not installed (--no-packs)")]
    return [Backend("unknown", False, f"no NPU backend for vendor {npu.vendor}")]


def device_kind(hardware, device):
    return "cpu" if device == "cpu" else "gpu" if device.startswith("gpu") else "npu"


def default_backend(hardware, device):
    """The device's default backend from DEFAULT_BACKENDS (the CPU's is cpu)."""
    kind = device_kind(hardware, device)
    if kind == "cpu":
        return "cpu"
    member = next((d for d in [*hardware.gpus, *hardware.npus] if d.id == device), None)
    vendor, system = (member.vendor if member else "*"), hardware.os.get("system")
    for key in ((kind, vendor, system), (kind, vendor, "*"), (kind, "*", system), (kind, "*", "*")):
        if key in DEFAULT_BACKENDS:
            return DEFAULT_BACKENDS[key]
    return "unknown"


def placements(hardware, scenario, options, all_combination_backends=False):
    """The backend choices of a scenario, one Backend per member. A single device keeps the full comparison; a combination uses the
    default backend of every member, except that its NVIDIA GPUs run once per NVIDIA_COMBINATION_BACKENDS. --all-combination-backends
    brings back the full product."""
    if len(scenario.devices) == 1 or all_combination_backends:
        yield from product(*options)
        return
    nvidia = {d for d in scenario.devices if next((g.vendor for g in hardware.gpus if g.id == d), None) == "nvidia"}

    def pick(device, opts, name):
        return next((b for b in opts if b.name == name), Backend(name, False, f"no {name} backend for {device}"))
    for variant in NVIDIA_COMBINATION_BACKENDS if nvidia else [None]:
        yield tuple(pick(d, opts, variant if d in nvidia else default_backend(hardware, d)) for d, opts in zip(scenario.devices, options))


# ---------- product knowledge about models on devices ----------

def npu_model_support(npu_probe):
    """{model id: (supported, reason)} from GET /api/v1/admin/npu (models[].support), {} without an instance."""
    return {m["model"]: (bool(m["support"].get("supported")), m["support"].get("reason"))
            for m in (npu_probe or {}).get("models", []) if m.get("support")}


def gpu_model_options(probe, hardware):
    """{(model id, gpu id): (enabled, reason)} from the catalog block of GET /api/v1/admin/embedding-hardware."""
    from matrix_discovery import normalize_name
    found = {}
    for entry in (probe or {}).get("catalog", []):
        for option in entry.get("options", []):
            gpu = option.get("gpu")
            if not gpu:
                continue
            ours = next((g for g in hardware.gpus if normalize_name(g.name) == normalize_name(gpu.get("name", ""))), None)
            if ours is not None:
                found[(entry["modelId"], ours.id)] = (bool(option.get("enabled")), option.get("reason"))
    return found


# ---------- estimate ----------

def device_class(hardware, device):
    if device == "cpu":
        return "cpu"
    if device.startswith("gpu"):
        gpu = next((g for g in hardware.gpus if g.id == device), None)
        return "gpu-integrated" if gpu and gpu.integrated else "gpu-discrete"
    return "npu"


def throughput(model, devices, hardware):
    """(low, high) chunks per second of the placement: the devices work as a pool, so their speeds add up. The CPU reference speed of
    the model scaled by this machine's threads, times the device class factors (DEVICE_CLASS_FACTORS; placeholder)."""
    cpu_cps = (model.reference_chunks_per_second or FALLBACK_CPU_CPS) * (hardware.cpu.get("threads") or REFERENCE_PROCESSORS) / REFERENCE_PROCESSORS
    low = high = 0.0
    for device in devices:
        factor_low, factor_high = DEVICE_CLASS_FACTORS[device_class(hardware, device)]
        low += cpu_cps * factor_low
        high += cpu_cps * factor_high
    return max(low, 0.1), max(high, 0.1)


def estimate_seconds(cell, model, hardware, corpus, first_npu_use):
    """(low, high) seconds of the cell: the fast end uses the high speed factors."""
    chunks = CORPUS_CHUNKS[corpus]
    slow, fast = throughput(model, cell.devices, hardware)
    fixed = START_S + 10 + model.total_bytes / 100e6
    if any(d.startswith("npu") for d in cell.devices) and first_npu_use:
        fixed += NPU_COMPILE_S
    runs = WARMUP_RUNS + MEASURED_RUNS
    return fixed + chunks / fast * runs, fixed + chunks / slow * runs


def install_key(placement):
    backends = sorted({b for b in placement.values() if b != "cpu"})
    return "+".join(backends) or "cpu-only"


def total_seconds(plan, factor=1.0):
    """(low, high): the cells plus one fresh installation per distinct backend set, scaled by the calibration factor."""
    installs = INSTALL_S * len({c.install for c in plan.planned})
    return (sum(c.est_seconds_low for c in plan.planned) + installs) * factor, (sum(c.est_seconds for c in plan.planned) + installs) * factor


def calibration(plan, state):
    """Measured seconds / estimated seconds (middle of the range) of the cells the state file holds as done; 1.0 before the first."""
    measured, estimated = 0.0, 0.0
    for cell in plan.planned:
        done = state.cells.get(cell.id) if state else None
        if done and done.get("status") == "done" and done.get("duration_s"):
            measured += done["duration_s"]
            estimated += (cell.est_seconds + cell.est_seconds_low) / 2
    return measured / estimated if estimated else 1.0


# ---------- the plan ----------

def build_plan(hardware, models, mode="full", stores=DEFAULT_STORES, packs_allowed=True, npu_probe=None, probe=None,
               catalog_origin="unknown", postgres_available=False, all_combination_backends=False, max_cell_minutes=None):
    if mode not in MODES:
        raise ValueError("mode must be " + ", ".join(MODES))
    corpus = MODES[mode]
    chosen = models[:1] if mode == "quick" else list(models)  # the first catalog model is the default model
    for store in stores:
        if store not in STORES:
            raise ValueError(f"unknown store {store}; choose from {', '.join(STORES)}")
    npu_support = npu_model_support(npu_probe)
    gpu_options = gpu_model_options(probe, hardware)
    cells, seen_npu = [], set()
    for order, scenario in enumerate(scenarios(hardware), start=1):
        if scenario.unavailable:
            cells.append(Cell(f"{scenario.id}__skipped", scenario.id, order, list(scenario.devices), {}, "*", "*", "skipped", scenario.unavailable))
            continue
        options = [backend_options(hardware, d, packs_allowed) for d in scenario.devices]
        for combo in placements(hardware, scenario, options, all_combination_backends):
            placement = {d: b.name for d, b in zip(scenario.devices, combo)}
            slug = "_".join(f"{d}-{b}" for d, b in placement.items())
            blocked = [f"{d}: {b.reason}" for d, b in zip(scenario.devices, combo) if not b.available]
            if blocked:
                cells.append(Cell(f"{scenario.id}__{slug}__skipped", scenario.id, order, list(scenario.devices), placement, "*", "*",
                                  "skipped", "; ".join(blocked), install=install_key(placement)))
                continue
            for store in stores:
                if store == "pgvector" and not postgres_available:
                    cells.append(Cell(f"{scenario.id}__{slug}__pgvector__skipped", scenario.id, order, list(scenario.devices), placement,
                                      "*", store, "skipped", "no PostgreSQL test server configured (CONTEXTINDEX_BENCH_POSTGRES)",
                                      install=install_key(placement)))
                    continue
                for model in chosen:
                    cell = Cell(f"{scenario.id}__{slug}__{model.id}__{store}", scenario.id, order, list(scenario.devices), placement,
                                model.id, store, "planned", notes=[b.note for b in combo if b.note], install=install_key(placement))
                    reason = None
                    for device in scenario.devices:
                        if device.startswith("npu") and model.id in npu_support and not npu_support[model.id][0]:
                            supported, why = npu_support[model.id]
                            if why not in ("npu-model-not-prepared", "npu-model-preparing", "npu-provider-not-installed"):
                                reason = f"model not NPU-capable ({why})"
                        if device.startswith("npu") and model.id not in npu_support:
                            cell.notes.append("NPU capability of the model is decided by its preparation at run time")
                        if device.startswith("gpu") and (model.id, device) in gpu_options and not gpu_options[(model.id, device)][0]:
                            reason = f"the product does not offer {model.id} on {device} ({gpu_options[(model.id, device)][1]})"
                        if device.startswith(("gpu", "npu")) and model.precision in ("int8", "4-bit") and not model.prefer_gpu:
                            cell.notes.append(f"{model.precision} model: the product prefers the CPU for it, its GPU variant is "
                                              f"{model.gpu_variant_id or 'not in the catalog'}")
                    if reason:
                        cell.status, cell.reason = "skipped", reason
                        cells.append(cell)
                        continue
                    first_npu = any(d.startswith("npu") for d in cell.devices) and model.id not in seen_npu
                    low, high = estimate_seconds(cell, model, hardware, corpus, first_npu)
                    cell.est_seconds_low, cell.est_seconds = round(low, 1), round(high, 1)
                    if max_cell_minutes is not None and high > max_cell_minutes * 60:
                        cell.status, cell.reason = "skipped", f"estimated {max_cell_minutes:g}+ min, over --max-cell-minutes"
                        cells.append(cell)
                        continue
                    if first_npu:
                        seen_npu.add(model.id)
                    cell.notes = list(dict.fromkeys(cell.notes))
                    cells.append(cell)
    return Plan(hardware, mode, corpus, chosen, tuple(stores), cells, catalog_origin, all_combination_backends=all_combination_backends,
                max_cell_minutes=max_cell_minutes)


# ---------- text ----------

def human(seconds):
    minutes = round(seconds / 60)
    return f"{minutes // 60} h {minutes % 60:02d} min" if minutes >= 60 else f"{minutes} min"


def human_range(low, high):
    return f"{human(low)} to {human(high)}"


def describe_hardware(hardware):
    cpu = hardware.cpu
    lines = [f"CPU   {cpu['model']}  ({cpu['cores']} cores / {cpu['threads']} threads, AVX2 {'yes' if cpu['avx2'] else 'no'}, "
             f"AVX-512 {'yes' if cpu['avx512'] else 'no'})",
             f"RAM   {hardware.ram_gb} GB      OS {hardware.os['system']} {hardware.os['release']} ({hardware.os['version']}), kernel {hardware.os['kernel']}"
             + ("   [laptop]" if hardware.laptop else "") + ("   [container]" if hardware.container else "")]
    for gpu in hardware.gpus:
        memory = f"{gpu.vram_bytes / 1024**3:.1f} GB" if gpu.vram_bytes else "memory unknown"
        lines.append(f"{gpu.id.upper():5} {gpu.name}  [{gpu.vendor}, {'integrated' if gpu.integrated else 'discrete'}, {memory}, "
                     f"driver {gpu.driver or 'unknown'}, pci {gpu.pci_id or 'unknown'}, Vulkan {gpu.vulkan}]")
    for npu in hardware.npus:
        lines.append(f"{npu.id.upper():5} {npu.name}  [{npu.vendor}{', ' + npu.provider if npu.provider else ''}]")
    if not hardware.gpus:
        lines.append("GPU   none")
    if not hardware.npus:
        lines.append("NPU   none")
    lines += [f"note  {n}" for n in hardware.notes]
    return lines


def format_plan(plans, verbose=False):
    """plans: {mode: Plan}. The chosen mode is listed in detail; every mode gets an estimate."""
    primary = next(iter(plans.values()))
    lines = ["Hardware", *("  " + l for l in describe_hardware(primary.hardware)), ""]
    lines.append(f"Models ({primary.catalog_origin}): " + ", ".join(m.id for m in primary.models))
    lines.append(f"Mode {primary.mode}, corpus {primary.corpus}" + (f", cells over {primary.max_cell_minutes:g} min skipped" if primary.max_cell_minutes else "") + f", stores {', '.join(primary.stores)}, {primary.warmup_runs} warm-up + {primary.measured_runs} measured runs")
    lines += ["", f"Planned cells ({len(primary.planned)})"]
    groups = {}
    for cell in primary.planned:
        groups.setdefault((cell.order, cell.scenario, cell.backend_label), []).append(cell)
    for (order, scenario, label), cells in sorted(groups.items(), key=lambda kv: kv[0][0]):
        lines.append(f"  {order}. {scenario:<14} {label:<34} {len(cells):>3} cell(s)  ~{human_range(sum(c.est_seconds_low for c in cells), sum(c.est_seconds for c in cells))}")
        if verbose:
            lines += [f"       {c.id}  {'; '.join(c.notes)}" for c in cells]
    lines += ["", f"Skipped cells ({len(primary.skipped)})"]
    seen = set()
    for cell in primary.skipped:
        key = (cell.order, cell.scenario, cell.backend_label, cell.reason, cell.model if cell.model != "*" else "")
        if key in seen and not verbose:
            continue
        seen.add(key)
        lines.append(f"  {cell.order}. {cell.scenario:<14} {cell.backend_label:<34} {cell.model:<30} {cell.reason}")
    lines += ["", "Estimated duration, low to high (PLACEHOLDER speed factors per device class, calibrated by the first measured cells; fresh installation per backend set)"]
    for mode, plan in plans.items():
        installs = len({c.install for c in plan.planned})
        lines.append(f"  {mode:<6} {len(plan.planned):>4} cells, {len(plan.models)} model(s), corpus {plan.corpus}, {installs} installations: "
                     f"{human_range(*total_seconds(plan))}")
    return "\n".join(lines)


def to_json(plan):
    return json.dumps(plan.to_dict(), indent=2)
