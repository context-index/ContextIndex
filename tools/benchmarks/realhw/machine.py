# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""The machine record of a measurement: what was detected, under a stable fingerprint, in the shape of the maintainers' machine registry.

One detection (matrix_discovery.discover: the product's own probe first, the OS tools for the gaps) feeds `run`, the matrix and the
`machine` command. The record has no host name, user name, serial number or MAC address. Its fingerprint (`mf1-` and 32 hex characters)
is a SHA-256 over the hashed installation id (local machines only; shared runners are one hardware class), the CPU model, cores and
threads, the memory class, the OS family and the sorted GPU models (PCI ids), see matrix_discovery.Hardware.fingerprint. Driver and OS
versions, VRAM readings and disks are recorded but never part of it, so a driver update keeps the machine.

The maintainers' ingest (ops performance/db/perf.py) adds a machine under its `id` the first time and finds it again by `fingerprint`;
the display name and the private flag are decided there, never by the runner.
"""
from matrix_discovery import VENDOR_IDS, discover

LABELS = {"local": "Local machine", "kaggle": "Kaggle GPU", "ci": "CI runner (shared)"}
RUNNER_OF_LABEL = {label: runner for runner, label in LABELS.items()}
VENDOR_NAMES = {"nvidia": "NVIDIA", "amd": "AMD", "intel": "Intel", "apple": "Apple"}


def machine_id(hardware):
    """The id of a machine the registry does not know yet: bench- and 20 hex characters of the fingerprint."""
    return "bench-" + hardware.fingerprint.removeprefix("mf1-")[:20]


def vendor_id_of(gpu):
    if gpu.pci_id:
        return int(gpu.pci_id.split(":")[0], 16)
    return next((number for number, vendor in VENDOR_IDS.items() if vendor == gpu.vendor), None)


def machine_kind(hardware):
    if hardware.runner != "local":
        return {"kaggle": "kaggle-runner", "ci": "ci-runner"}[hardware.runner]
    return "container" if hardware.container else "laptop" if hardware.laptop else "desktop"


def machine_name(hardware, label):
    cpu = hardware.cpu["model"]
    if hardware.runner == "local" or not hardware.gpus:
        return f"{label} · {cpu}"
    names = [g.name for g in hardware.gpus]
    gpus = f"{len(names)}x {names[0]}" if len(set(names)) == 1 and len(names) > 1 else " + ".join(names)
    return f"{label} · {gpus} · {cpu}"


def machine_record(hardware, label=None):
    """The registry entry (id, name, kind, os, ram, devices, storage, software, fingerprint) of one detection."""
    label = label or LABELS[hardware.runner]
    cpu = hardware.cpu
    devices = [dict(id="cpu", kind="cpu", name=cpu["model"], short="CPU", cores=cpu["cores"], threads=cpu["threads"],
                    features=[f for f, on in (("AVX2", cpu.get("avx2")), ("AVX-512", cpu.get("avx512"))) if on])]
    for gpu in hardware.gpus:
        device = dict(id=gpu.id, kind="igpu" if gpu.integrated else "gpu", name=gpu.name, vendor=VENDOR_NAMES.get(gpu.vendor, gpu.vendor),
                      vendor_id=vendor_id_of(gpu), vram_gb=round(gpu.vram_bytes / 1024**3, 1) if gpu.vram_bytes else None,
                      pci_id=gpu.pci_id, driver=gpu.driver, apis=dict(vulkan=gpu.vulkan))
        devices.append({k: v for k, v in device.items() if v is not None})
    for npu in hardware.npus:
        devices.append({k: v for k, v in dict(id=npu.id, kind="npu", name=npu.name, vendor=VENDOR_NAMES.get(npu.vendor, npu.vendor),
                                              provider=npu.provider, driver=npu.driver).items() if v})
    system = hardware.os
    return dict(id=machine_id(hardware), name=machine_name(hardware, label), kind=machine_kind(hardware),
                os=f"{system['system']} {system['release']} ({system['version']})", ram_gb=hardware.ram_gb, devices=devices,
                storage=list(hardware.storage),
                software=dict(architecture=cpu["architecture"], container=hardware.container, kernel=system["kernel"], runner=hardware.runner),
                fingerprint=hardware.fingerprint, fingerprint_basis=hardware.fingerprint_basis)


def detect(probe=None, npu=None, env=None, runner=None, label=None):
    return machine_record(discover(env=env, probe=probe, npu=npu, runner=runner), label)


def machine_summary(record):
    """The `machine` object of a result: the fingerprint and the components as detected for THIS run (the drivers of that day).
    None when the record carries no fingerprint (a machine entered by hand)."""
    if not record.get("fingerprint"):
        return None
    devices = record.get("devices", [])
    cpu = next((d for d in devices if d["kind"] == "cpu"), {})
    return dict(fingerprint=record["fingerprint"], basis=record.get("fingerprint_basis"),
                components=dict(cpu=dict(model=cpu.get("name"), cores=cpu.get("cores"), threads=cpu.get("threads")), ram_gb=record.get("ram_gb"),
                                os=record.get("os"),
                                gpus=[{k: d.get(k) for k in ("id", "kind", "vendor", "name", "vram_gb", "driver") if d.get(k) is not None}
                                      for d in devices if d["kind"] in ("gpu", "igpu")],
                                npus=[{k: d.get(k) for k in ("id", "vendor", "name", "driver") if d.get(k) is not None}
                                      for d in devices if d["kind"] == "npu"],
                                storage=list(record.get("storage", []))))
