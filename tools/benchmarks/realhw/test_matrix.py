# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
"""Tests of the benchmark matrix on SIMULATED machines: recorded tool outputs replayed through a FakeEnvironment, no real hardware."""
import fnmatch
import json
import os
import re
from pathlib import Path

import pytest

import benchmark
import matrix
from matrix_calm import MachineBusy, check_calm
from matrix_catalog import CATALOG_SOURCE, load_models, models_from_api, models_from_source, parse_source
from matrix_discovery import Environment, Hardware, discover, merge_gpus, Gpu
from matrix_plan import (DEFAULT_BACKENDS, DEVICE_CLASS_FACTORS, INSTALL_S, build_plan, calibration, default_backend, format_plan,
                         scenarios, throughput, total_seconds)
from matrix_results import (cell_result, machine_id, ops_performance_dir, summarize_runs, validate_records, write_cells)
from matrix_state import MatrixState, StateMismatch, run_plan

MODELS = models_from_source()


# ---------- simulated machines ----------

class FakeEnvironment(Environment):
    """Replays recorded outputs. outputs: substring of the command line -> standard output; files and dirs: a fake file system."""

    def __init__(self, system, outputs=None, files=None, dirs=(), cpu=None, ram_gb=32, battery=(False, None), container=False, build=None):
        self._system, self.outputs, self.files, self.dirs = system, outputs or {}, files or {}, list(dirs)
        self._cpu, self._ram, self._battery, self._container, self._build = cpu, ram_gb, battery, container, build

    def system(self):
        return self._system

    def run(self, argv, timeout=20):
        line = " ".join(argv)
        return next((out for key, out in self.outputs.items() if key in line), None)

    def read(self, path):
        return self.files.get(path)

    def glob(self, pattern):
        return sorted(p for p in [*self.files, *self.dirs] if fnmatch.fnmatchcase(p, pattern))

    def cpu(self):
        return self._cpu or dict(model="Simulated CPU", cores=8, threads=16, architecture="x86_64", avx2=True, avx512=False)

    def ram_bytes(self):
        return int(self._ram * 1024**3)

    def os_info(self):
        if self._system == "Windows":
            return dict(system="Windows", release="11", version=f"10.0.{self._build or 26100}", kernel=f"NT 10.0.{self._build or 26100}",
                        build=self._build or 26100)
        return dict(system="Linux", release="6.8.0", version="#1 SMP", kernel="6.8.0-simulated", build=None)

    def battery(self):
        return self._battery

    def container(self):
        return self._container

    def runner(self):
        return "kaggle" if self._container else "local"

    def installation_id(self):
        return self.files.get("installation-id", "simulated-installation")


def cells(plan, scenario=None, backend=None, status=None, model=None):
    return [c for c in plan.cells if (scenario is None or c.scenario == scenario) and (backend is None or c.backend_label == backend)
            and (status is None or c.status == status) and (model is None or c.model == model)]


def reasons(plan, scenario):
    return {c.reason for c in cells(plan, scenario, status="skipped")}


def no_gpu():
    return discover(FakeEnvironment("Linux", dirs=["/usr/share/vulkan/icd.d"]))


def igpu_only():
    lspci = "00:02.0 VGA compatible controller [0300]: Intel Corporation Raptor Lake-P [Iris Xe Graphics] [8086:a7a0] (rev 04)\n"
    return discover(FakeEnvironment("Linux", {"lspci": lspci}, {"/usr/share/vulkan/icd.d/intel_icd.x86_64.json": "{}"}))


def kaggle_t4_x2():
    smi = "Tesla T4, 550.54.15, 15360, 0x1EB810DE\nTesla T4, 550.54.15, 15360, 0x1EB810DE\n"
    lspci = ("00:04.0 3D controller [0302]: NVIDIA Corporation TU104GL [Tesla T4] [10de:1eb8] (rev a1)\n"
             "00:05.0 3D controller [0302]: NVIDIA Corporation TU104GL [Tesla T4] [10de:1eb8] (rev a1)\n")
    return discover(FakeEnvironment("Linux", {"nvidia-smi": smi, "lspci": lspci}, dirs=["/usr/share/vulkan/icd.d"], container=True,
                                    cpu=dict(model="Intel(R) Xeon(R) CPU @ 2.00GHz", cores=2, threads=4, architecture="x86_64",
                                             avx2=True, avx512=False), ram_gb=29))


CIM = json.dumps([
    dict(Name="NVIDIA GeForce RTX 5080 Laptop GPU", AdapterCompatibility="NVIDIA", DriverVersion="32.0.15.9184",
         PNPDeviceID="PCI\\VEN_10DE&DEV_2C59&SUBSYS_0000&REV_A1\\4&0"),
    dict(Name="AMD Radeon(TM) 890M Graphics", AdapterCompatibility="Advanced Micro Devices, Inc.", DriverVersion="32.0.13062.3005",
         PNPDeviceID="PCI\\VEN_1002&DEV_150E&SUBSYS_0000&REV_C1\\4&1"),
    dict(Name="Microsoft Basic Render Driver", AdapterCompatibility="Microsoft", DriverVersion="10.0.26100.1", PNPDeviceID="ROOT\\BASICRENDER\\0000")])
ICD = ("HKEY_LOCAL_MACHINE\\SOFTWARE\\Khronos\\Vulkan\\Drivers\r\n    C:\\Windows\\System32\\DriverStore\\FileRepository\\nv_dispi.inf_amd64_1\\nv-vk64.json"
       "    REG_DWORD    0x0\r\n    C:\\Windows\\System32\\DriverStore\\FileRepository\\u0391.inf_amd64_2\\amd-vulkan64.json    REG_DWORD    0x0\r\n")
PNP = json.dumps([dict(FriendlyName="NPU Compute Accelerator Device", Manufacturer="Advanced Micro Devices, Inc."),
                  dict(FriendlyName="Microsoft Input Configuration Device", Manufacturer="Microsoft")])
# What GET /api/v1/admin/embedding-hardware and /api/v1/admin/npu of the owner's PC could answer (recorded shape, simulated values).
PROBE = dict(detectedGpus=[
    dict(name="NVIDIA GeForce RTX 5080 Laptop GPU", vendorId=0x10DE, deviceId=0x2C59, kind="Discrete", dedicatedMemoryBytes=17094934528,
         driverVersion="32.0.15.9184", vulkanIndex=0),
    dict(name="AMD Radeon(TM) 890M Graphics", vendorId=0x1002, deviceId=0x150E, kind="Integrated", dedicatedMemoryBytes=536870912,
         driverVersion="32.0.13062.3005", vulkanIndex=1)],
    catalog=[dict(modelId="qwen3-embedding-0.6b", options=[
        dict(choice="gpu:amd", gpu=dict(name="AMD Radeon(TM) 890M Graphics"), enabled=False, reason="gpu-memory")])])
NPU = dict(npuDetected=True, environment=dict(devices=[dict(name="AMD NPU", vendor="AMD", provider="VitisAIExecutionProvider",
                                                            providerVersion="1.6")]),
           models=[dict(model="bge-m3", support=dict(supported=False, reason="npu-model-unsupported")),
                   dict(model="snowflake-arctic-embed-l-v2.0", support=dict(supported=False, reason="npu-model-unsupported")),
                   dict(model="qwen3-embedding-0.6b", support=dict(supported=False, reason="npu-model-not-prepared")),
                   dict(model="multilingual-e5-small-fp16", support=dict(supported=True, reason="supported"))])


def owner_pc(probe=True):
    outputs = {"nvidia-smi": "NVIDIA GeForce RTX 5080 Laptop GPU, 591.84, 16303, 0x2C5910DE\n", "Win32_VideoController": CIM,
               "Get-PnpDevice": PNP, "Khronos": ICD}
    cpu = dict(model="AMD Ryzen AI 9 HX 370 w/ Radeon 890M", cores=12, threads=24, architecture="AMD64", avx2=True, avx512=True)
    env = FakeEnvironment("Windows", outputs, cpu=cpu, ram_gb=31.1, battery=(True, True), build=26300)
    return discover(env, PROBE if probe else None, NPU if probe else None)


def intel_igpu_npu():
    lspci = ("00:02.0 VGA compatible controller [0300]: Intel Corporation Meteor Lake-P [Intel Arc Graphics] [8086:7d55] (rev 08)\n"
             "00:0b.0 Processing accelerators [1200]: Intel Corporation Meteor Lake NPU [8086:7d1d] (rev 04)\n")
    return discover(FakeEnvironment("Linux", {"lspci": lspci}, {"/usr/share/vulkan/icd.d/intel_icd.x86_64.json": "{}"}, battery=(True, True)))


def amd_dgpu_linux():
    lspci = ("0b:00.0 VGA compatible controller [0300]: Advanced Micro Devices, Inc. [AMD/ATI] Navi 31 "
             "[Radeon RX 7900 XT/7900 XTX/7900M] [1002:744c] (rev c8)\n")
    files = {"/usr/share/vulkan/icd.d/radeon_icd.x86_64.json": "{}", "/sys/class/drm/card1/device/vendor": "0x1002\n",
             "/sys/class/drm/card1/device/device": "0x744c\n", "/sys/class/drm/card1/device/mem_info_vram_total": "25753026560\n"}
    return discover(FakeEnvironment("Linux", {"lspci": lspci}, files, dirs=["/sys/class/drm/card1/device"]))


def plan_of(hardware, mode="full", **options):
    return build_plan(hardware, MODELS, mode, catalog_origin="test", **options)


# ---------- discovery ----------

def test_owner_pc_discovery_merges_product_nvidia_smi_and_cim():
    hardware = owner_pc()
    assert [(g.id, g.vendor, g.integrated) for g in hardware.gpus] == [("gpu1", "nvidia", False), ("gpu2", "amd", True)]
    rtx = hardware.gpus[0]
    assert (rtx.vram_bytes, rtx.driver, rtx.pci_id, rtx.vulkan) == (17094934528, "32.0.15.9184", "10de:2c59", "yes")
    assert set(rtx.sources) == {"product", "nvidia-smi", "cim"}  # one GPU, three sources; the Basic Render Driver is no GPU
    assert [(n.id, n.vendor, n.provider) for n in hardware.npus] == [("npu1", "amd", "VitisAIExecutionProvider")]
    assert hardware.os["release"] == "11" and hardware.laptop and hardware.product_probe
    assert hardware.cpu["avx512"] and hardware.ram_gb == 31.1


def test_owner_pc_without_an_instance_still_finds_everything_from_the_os_tools():
    hardware = owner_pc(probe=False)
    assert [g.name for g in hardware.gpus] == ["NVIDIA GeForce RTX 5080 Laptop GPU", "AMD Radeon(TM) 890M Graphics"]
    assert hardware.gpus[1].integrated and [n.name for n in hardware.npus] == ["NPU Compute Accelerator Device"]
    assert hardware.gpus[0].vulkan == "yes" and hardware.gpus[1].vulkan == "yes"  # from the loader's registry list
    assert "no running instance" in hardware.notes[0]


def test_two_identical_gpus_stay_two():
    hardware = kaggle_t4_x2()
    assert [(g.id, g.name, g.pci_id) for g in hardware.gpus] == [("gpu1", "Tesla T4", "10de:1eb8"), ("gpu2", "Tesla T4", "10de:1eb8")]
    assert hardware.container and all(g.vram_bytes == 15360 * 1024**2 for g in hardware.gpus)


def test_merge_fills_gaps_by_name_when_ids_are_missing():
    merged = merge_gpus([Gpu(vendor="nvidia", name="NVIDIA GeForce RTX 4090", vram_bytes=24 * 1024**3)],
                        [Gpu(vendor="nvidia", name="GeForce RTX 4090", pci_id="10de:2684", driver="560.1")])
    assert len(merged) == 1 and (merged[0].pci_id, merged[0].driver) == ("10de:2684", "560.1")


def test_hardware_round_trips_through_json():
    hardware = owner_pc()
    assert Hardware.from_dict(json.loads(json.dumps(hardware.to_dict()))).fingerprint == hardware.fingerprint


# ---------- the six simulated profiles ----------

def test_no_gpu():
    plan = plan_of(no_gpu())
    assert [c.scenario for c in plan.planned] == ["cpu-alone"] * 7 and {c.backend_label for c in plan.planned} == {"cpu"}
    assert reasons(plan, "gpu1-alone") == {"no GPU"} and reasons(plan, "npu-alone") == {"no NPU"}
    assert reasons(plan, "gpu2-alone") == {"no second GPU"} and reasons(plan, "cpu+npu") == {"no NPU"}
    assert reasons(plan, "cpu+gpu1") == {"no GPU"} and reasons(plan, "gpu1+npu1") == {"no GPU"}
    assert reasons(plan, "gpu1+gpu2") == {"no second GPU"} and reasons(plan, "all-devices") == {"same devices as cpu-alone"}
    assert len(plan.skipped) == 8 and all(c.model == "*" for c in plan.skipped)
    assert len(plan_of(no_gpu(), "quick").planned) == 1


def test_igpu_only():
    plan = plan_of(igpu_only())
    assert [(g.vendor, g.integrated) for g in plan.hardware.gpus] == [("intel", True)]
    assert {c.backend_label for c in cells(plan, "gpu1-alone", status="planned")} == {"gpu1:openvino", "gpu1:vulkan"}
    assert len(cells(plan, "gpu1-alone", status="planned")) == 14 and len(cells(plan, "cpu-alone", status="planned")) == 7
    assert reasons(plan, "gpu1-alone") == {"gpu1: DirectML exists on Windows only"}
    # A combination uses the default backend of its members only (Intel: OpenVINO), so no Vulkan and no DirectML cell.
    assert {c.backend_label for c in cells(plan, "cpu+gpu1")} == {"cpu+gpu1:openvino"} and len(cells(plan, "cpu+gpu1", status="planned")) == 7
    assert reasons(plan, "gpu2-alone") == {"no second GPU"} and reasons(plan, "npu-alone") == {"no NPU"}
    assert reasons(plan, "gpu1+npu1") == {"no NPU"} and reasons(plan, "all-devices") == {"same devices as cpu+gpu1"}
    assert len(plan.planned) == 28


def test_nvidia_without_vulkan_cuda_only_like_kaggle_t4_x2():
    plan = plan_of(kaggle_t4_x2())
    assert [g.vulkan for g in plan.hardware.gpus] == ["no", "no"]
    assert {c.backend_label for c in cells(plan, "gpu1-alone", status="planned")} == {"gpu1:cuda"}
    assert reasons(plan, "gpu1-alone") == {"gpu1: no nvidia Vulkan ICD installed", "gpu1: DirectML exists on Windows only"}
    assert {c.backend_label for c in cells(plan, "gpu2-alone", status="planned")} == {"gpu2:cuda"}
    both = cells(plan, "gpu1+gpu2", status="planned")
    assert {c.backend_label for c in both} == {"gpu1:cuda+gpu2:cuda"} and len(both) == 7
    # The NVIDIA exception runs a combination once with CUDA and once with Vulkan (both T4 together); Vulkan has no ICD here.
    skipped = cells(plan, "gpu1+gpu2", status="skipped")
    assert [c.backend_label for c in skipped] == ["gpu1:vulkan+gpu2:vulkan"] and "no nvidia Vulkan ICD installed" in skipped[0].reason
    assert {c.backend_label for c in cells(plan, "all-devices", status="planned")} == {"cpu+gpu1:cuda+gpu2:cuda"}
    assert reasons(plan, "npu-alone") == {"no NPU"} and not any(c.model == "*" and c.status == "planned" for c in plan.cells)


def test_owner_pc_nvidia_amd_igpu_amd_npu_windows_11():
    plan = plan_of(owner_pc(), npu_probe=NPU, probe=PROBE)
    assert [s.id for s in scenarios(plan.hardware)] == ["gpu1-alone", "cpu-alone", "npu-alone", "gpu2-alone", "cpu+npu", "cpu+gpu1", "cpu+gpu2",
                                                        "gpu1+npu1", "gpu2+npu1", "gpu1+gpu2", "all-devices"]
    assert {c.backend_label for c in cells(plan, "gpu1-alone", status="planned")} == {"gpu1:cuda", "gpu1:vulkan", "gpu1:directml"}
    assert {c.backend_label for c in cells(plan, "gpu2-alone", status="planned")} == {"gpu2:vulkan", "gpu2:directml"}
    assert {c.backend_label for c in cells(plan, "npu-alone", status="planned")} == {"npu1:vitisai"}
    # The NPU answer says two models are not NPU-capable; a model that only needs its preparation is still planned.
    npu_skips = {c.model: c.reason for c in cells(plan, "npu-alone", status="skipped")}
    assert set(npu_skips) == {"bge-m3", "snowflake-arctic-embed-l-v2.0"} and all("not NPU-capable" in r for r in npu_skips.values())
    assert len(cells(plan, "npu-alone", status="planned")) == 5
    # The catalog block of the embedding-hardware answer rules qwen3 out on the iGPU, nowhere else.
    skipped = cells(plan, "gpu2-alone", status="skipped")
    assert {(c.model, c.backend_label) for c in skipped} == {("qwen3-embedding-0.6b", "gpu2:vulkan"), ("qwen3-embedding-0.6b", "gpu2:directml")}
    assert "gpu-memory" in skipped[0].reason
    assert not cells(plan, "gpu1-alone", status="skipped")
    # Combinations: one backend per member. NVIDIA GPU 1 runs with CUDA and with Vulkan, the others stay on their default.
    assert {c.backend_label for c in cells(plan, "cpu+gpu1", status="planned")} == {"cpu+gpu1:cuda", "cpu+gpu1:vulkan"}
    assert {c.backend_label for c in cells(plan, "cpu+gpu2", status="planned")} == {"cpu+gpu2:directml"}
    assert {c.backend_label for c in cells(plan, "cpu+npu", status="planned")} == {"cpu+npu1:vitisai"}
    assert {c.backend_label for c in cells(plan, "gpu1+npu1", status="planned")} == {"gpu1:cuda+npu1:vitisai", "gpu1:vulkan+npu1:vitisai"}
    assert {c.backend_label for c in cells(plan, "gpu2+npu1", status="planned")} == {"gpu2:directml+npu1:vitisai"}
    assert {c.backend_label for c in cells(plan, "gpu1+gpu2", status="planned")} == {"gpu1:cuda+gpu2:directml", "gpu1:vulkan+gpu2:directml"}
    assert {c.backend_label for c in cells(plan, "all-devices", status="planned")} == {
        "cpu+gpu1:cuda+gpu2:directml+npu1:vitisai", "cpu+gpu1:vulkan+gpu2:directml+npu1:vitisai"}
    assert not any(c.backend_label.count("directml") > 1 for c in plan.cells)  # no DirectML pairs
    # 2 backend sets x 7 models; qwen3 (not offered on the iGPU) and the 2 NPU-incapable models drop out of each.
    assert len(cells(plan, "all-devices", status="planned")) == 2 * (7 - 3)
    assert len(plan.planned) == sum(1 for c in plan.cells if c.status == "planned") and plan.skipped


def test_intel_igpu_with_intel_npu():
    plan = plan_of(intel_igpu_npu())
    assert [n.vendor for n in plan.hardware.npus] == ["intel"] and plan.hardware.gpus[0].integrated
    assert {c.backend_label for c in cells(plan, "npu-alone", status="planned")} == {"npu1:openvino"}
    assert {c.backend_label for c in cells(plan, "gpu1-alone", status="planned")} == {"gpu1:openvino", "gpu1:vulkan"}
    assert {c.backend_label for c in cells(plan, "gpu1+npu1", status="planned")} == {"gpu1:openvino+npu1:openvino"}
    assert {c.backend_label for c in cells(plan, "all-devices", status="planned")} == {"cpu+gpu1:openvino+npu1:openvino"}
    assert any("NPU capability" in note for c in cells(plan, "npu-alone", status="planned") for note in c.notes)  # no instance: decided at run time
    assert not any(c.reason and "VitisAI" in c.reason for c in plan.cells)
    assert plan.hardware.laptop


def test_amd_dgpu_on_linux():
    hardware = amd_dgpu_linux()
    gpu, = hardware.gpus
    assert (gpu.vendor, gpu.integrated, gpu.vram_bytes, gpu.name) == ("amd", False, 25753026560, "Radeon RX 7900 XT/7900 XTX/7900M")
    plan = plan_of(hardware)
    assert {c.backend_label for c in cells(plan, "gpu1-alone", status="planned")} == {"gpu1:vulkan"}
    assert reasons(plan, "gpu1-alone") == {"gpu1: DirectML exists on Windows only"}
    assert not any("cuda" in c.backend_label for c in plan.planned)
    assert reasons(plan, "npu-alone") == {"no NPU"} and reasons(plan, "all-devices") == {"same devices as cpu+gpu1"}


def test_amd_npu_needs_windows_and_no_packs_skips_pack_backends():
    on_linux = plan_of(discover(FakeEnvironment("Linux", {"lspci": "00:0b.0 Processing accelerators [1200]: Advanced Micro Devices, Inc. "
                                                                "[AMD] Strix NPU [1022:17f0]\n"})))
    assert {c.reason for c in cells(on_linux, "npu-alone")} == {"npu1: AMD NPU (VitisAI provider) needs Windows 11 24H2 or later"}
    no_packs = plan_of(kaggle_t4_x2(), packs_allowed=False)
    assert not no_packs.planned or all("cuda" not in c.backend_label for c in no_packs.planned)
    assert "gpu1: acceleration pack not installed (--no-packs)" in reasons(no_packs, "gpu1-alone")


def test_vulkan_unverified_on_windows_is_planned_with_a_note():
    plan = plan_of(discover(FakeEnvironment("Windows", {"Win32_VideoController": CIM, "nvidia-smi": "NVIDIA GeForce RTX 5080 Laptop GPU, 591.84, 16303, 0x2C5910DE\n"})))
    vulkan = cells(plan, "gpu1-alone", "gpu1:vulkan", "planned")
    assert len(vulkan) == 7 and "Vulkan not verified before the run" in vulkan[0].notes


def test_a_vulkan_reason_from_the_product_skips_nvidia_vulkan():
    probe = dict(PROBE, nvidiaVulkanReason="NVIDIA_DRIVER_CAPABILITIES does not include graphics.")
    hardware = discover(FakeEnvironment("Windows", {"Win32_VideoController": CIM, "Khronos": ICD}), probe, NPU)
    plan = plan_of(hardware)
    assert any("does not include graphics" in c.reason for c in cells(plan, "gpu1-alone", "gpu1:vulkan", "skipped"))


# ---------- modes, models, estimate ----------

def test_modes_quick_standard_and_full():
    hardware = owner_pc()
    quick, standard, full = (plan_of(hardware, mode) for mode in ("quick", "standard", "full"))
    assert (quick.corpus, [m.id for m in quick.models]) == ("petclinic", [MODELS[0].id])
    assert (standard.corpus, [m.id for m in standard.models]) == ("petclinic", [m.id for m in MODELS])
    assert (full.corpus, [m.id for m in full.models]) == ("runtime", [m.id for m in MODELS])
    assert {c.model for c in quick.planned} == {MODELS[0].id} and {c.model for c in full.planned} == {m.id for m in MODELS}
    assert len(standard.planned) == len(full.planned) > len(quick.planned)
    assert total_seconds(quick)[1] < total_seconds(standard)[1] < total_seconds(full)[1]
    assert (quick.mode, standard.mode, full.mode) == ("quick", "standard", "full")
    assert all(0 < c.est_seconds_low <= c.est_seconds for c in full.planned)
    assert {cell_result(c, standard, "2026-12-02")["settings"]["mode"] for c in standard.cells} == {"standard"}
    assert cell_result(full.cells[0], full, "2026-12-02")["group"] == "indexing/device-matrix-full"
    with pytest.raises(ValueError):
        plan_of(hardware, "huge")


def test_cells_over_max_cell_minutes_are_skipped_with_the_reason():
    hardware = owner_pc()
    unlimited, limited = plan_of(hardware, "full"), plan_of(hardware, "full", max_cell_minutes=30)
    slow = [c for c in unlimited.planned if c.est_seconds > 30 * 60]
    assert slow and len(limited.planned) == len(unlimited.planned) - len(slow) and limited.max_cell_minutes == 30
    dropped = {c.id: c for c in limited.skipped if c.reason == "estimated 30+ min, over --max-cell-minutes"}
    assert set(dropped) == {c.id for c in slow} and all(c.model != "*" for c in dropped.values())
    assert all(c.est_seconds <= 30 * 60 for c in limited.planned)
    # The CPU-only and NPU cells of the large models go; small models on the GPU stay.
    assert {"cpu", "npu1"} <= {c.devices[0] for c in dropped.values()}
    assert any(c.scenario == "gpu1-alone" for c in limited.planned) and not any(c.scenario == "cpu-alone" and c.model == "qwen3-embedding-0.6b" for c in limited.planned)
    assert total_seconds(limited)[1] < total_seconds(unlimited)[1] and limited.to_dict()["max_cell_minutes"] == 30
    assert plan_of(hardware, "full", max_cell_minutes=10_000).planned == unlimited.planned


def test_mode_option_default_and_quick_alias(tmp_path, capsys):
    recorded = tmp_path / "hw.json"
    recorded.write_text(json.dumps(owner_pc().to_dict()))
    def run(*extra):
        out = tmp_path / ("o" + str(len(list(tmp_path.iterdir()))))
        assert matrix.main(["--plan", "--hardware", str(recorded), "--output", str(out), *extra]) == 0
        capsys.readouterr()
        return json.loads((out / "matrix.json").read_text())
    assert (run()["mode"], run()["corpus"]) == ("standard", "petclinic") and len(run()["models"]) == 7
    assert (run("--quick")["mode"], len(run("--quick")["models"])) == ("quick", 1)
    assert run("--mode", "quick")["mode"] == "quick" and run("--mode", "full")["corpus"] == "runtime"
    limited = run("--mode", "full", "--max-cell-minutes", "30")
    assert limited["max_cell_minutes"] == 30 and any("--max-cell-minutes" in (c["reason"] or "") for c in limited["cells"])
    with pytest.raises(SystemExit):
        matrix.main(["--plan", "--mode", "huge"])


def test_estimate_counts_one_fresh_installation_per_backend_set_and_calibrates_from_measurements(tmp_path):
    plan = plan_of(owner_pc(), "quick")
    installs = INSTALL_S * len({c.install for c in plan.planned})
    low, high = total_seconds(plan)
    assert high == pytest.approx(sum(c.est_seconds for c in plan.planned) + installs) and low == pytest.approx(
        sum(c.est_seconds_low for c in plan.planned) + installs) and low < high
    assert {c.install for c in plan.planned} >= {"cpu-only", "cuda", "vulkan", "directml", "vitisai", "cuda+directml", "cuda+directml+vitisai"}
    assert total_seconds(plan, 2.0) == pytest.approx((2 * low, 2 * high))
    state = MatrixState(tmp_path / "s.json", plan.hardware.fingerprint, "quick")
    assert calibration(plan, state) == 1.0
    first = plan.planned[0]
    state.record(first.id, "done", duration_s=(first.est_seconds + first.est_seconds_low))  # twice the middle of its range
    assert calibration(plan, state) == pytest.approx(2.0)


def test_plan_text_lists_cells_skips_and_an_estimate_per_mode():
    hardware = kaggle_t4_x2()
    text = format_plan({"full": plan_of(hardware), "quick": plan_of(hardware, "quick")})
    assert "Planned cells (" in text and "Skipped cells (" in text and "no nvidia Vulkan ICD installed" in text
    assert "PLACEHOLDER" in text and re.search(r"min to \d+ h", text)
    assert re.search(r"full\s+\d+ cells, 7 model\(s\), corpus runtime", text) and re.search(r"quick\s+\d+ cells, 1 model\(s\), corpus petclinic", text)


def test_unknown_store_and_postgres_without_a_server():
    with pytest.raises(ValueError):
        plan_of(no_gpu(), stores=("nope",))
    plan = plan_of(no_gpu(), "quick", stores=("sqlite", "pgvector"))
    assert any(c.store == "pgvector" and "PostgreSQL" in c.reason for c in plan.skipped)
    assert len(plan_of(no_gpu(), "quick", stores=("sqlite", "pgvector"), postgres_available=True).planned) == 2


# ---------- combination backends ----------

@pytest.mark.parametrize("kind, vendor, system, expected", [
    ("gpu", "nvidia", "Linux", "cuda"), ("gpu", "nvidia", "Windows", "directml"), ("gpu", "amd", "Windows", "directml"),
    ("gpu", "amd", "Linux", "vulkan"), ("gpu", "intel", "Windows", "openvino"), ("gpu", "intel", "Linux", "openvino"),
    ("gpu", "other", "Windows", "directml"), ("gpu", "other", "Linux", "vulkan"), ("npu", "amd", "Windows", "vitisai"),
    ("npu", "intel", "Linux", "openvino"), ("npu", "intel", "Windows", "openvino")])
def test_default_backend_table(kind, vendor, system, expected):
    class Member:
        id = "gpu1" if kind == "gpu" else "npu1"
    Member.vendor = vendor
    hardware = Hardware(cpu={}, ram_gb=1, os=dict(system=system), gpus=[Member] if kind == "gpu" else [], npus=[Member] if kind == "npu" else [])
    assert default_backend(hardware, Member.id) == expected
    assert default_backend(hardware, "cpu") == "cpu"
    assert all(key[0] in ("gpu", "npu") and key[2] in ("Linux", "Windows", "*") for key in DEFAULT_BACKENDS)


def test_single_device_scenarios_keep_every_backend_and_combinations_use_one_per_member():
    plan = plan_of(owner_pc(), "quick", npu_probe=NPU, probe=PROBE)
    for scenario in ("gpu1-alone", "gpu2-alone"):
        assert len({c.backend_label for c in cells(plan, scenario, status="planned")}) >= 2
    for cell in plan.planned:
        if len(cell.devices) > 1:
            assert len(cell.placement) == len(cell.devices)  # one backend per member, never a list
    # Windows AMD default is DirectML, NVIDIA is CUDA or Vulkan in a combination, never DirectML.
    assert not any(c.placement.get("gpu1") == "directml" for c in plan.planned if len(c.devices) > 1)


def test_all_combination_backends_brings_back_the_full_product():
    default = plan_of(owner_pc(), "quick")
    full = plan_of(owner_pc(), "quick", all_combination_backends=True)
    assert full.all_combination_backends and not default.all_combination_backends
    assert {c.backend_label for c in cells(full, "gpu1+gpu2", status="planned")} == {
        f"gpu1:{a}+gpu2:{b}" for a in ("cuda", "vulkan", "directml") for b in ("vulkan", "directml")}
    assert len(full.planned) > len(default.planned)
    assert {c.backend_label for c in cells(full, "gpu1-alone", status="planned")} == {c.backend_label for c in cells(default, "gpu1-alone", status="planned")}


def test_a_combination_whose_default_backend_is_unavailable_is_skipped_with_the_reason():
    plan = plan_of(amd_dgpu_linux(), "quick")
    assert {c.backend_label for c in cells(plan, "cpu+gpu1")} == {"cpu+gpu1:vulkan"}
    no_vulkan = discover(FakeEnvironment("Linux", {"lspci": "0b:00.0 VGA compatible controller [0300]: Advanced Micro Devices, Inc. [AMD/ATI] "
                                                            "Navi 31 [Radeon RX 7900 XTX] [1002:744c]\n"}, dirs=["/usr/share/vulkan/icd.d"]))
    skipped = cells(plan_of(no_vulkan, "quick"), "cpu+gpu1", status="skipped")
    assert [c.backend_label for c in skipped] == ["cpu+gpu1:vulkan"] and "no amd Vulkan ICD installed" in skipped[0].reason


# ---------- estimate range ----------

def test_device_class_factors_table():
    assert set(DEVICE_CLASS_FACTORS) == {"cpu", "gpu-discrete", "gpu-integrated", "npu"}
    assert DEVICE_CLASS_FACTORS["cpu"] == (1.0, 1.0)
    assert all(low <= high for low, high in DEVICE_CLASS_FACTORS.values())
    assert DEVICE_CLASS_FACTORS["gpu-discrete"][1] > DEVICE_CLASS_FACTORS["gpu-integrated"][1] > DEVICE_CLASS_FACTORS["cpu"][1]
    hardware = owner_pc()
    model = MODELS[0]
    cpu_speed = throughput(model, ["cpu"], hardware)
    assert throughput(model, ["gpu1"], hardware) == (cpu_speed[0] * 3.0, cpu_speed[0] * 10.0)  # discrete: placeholder 3x to 10x
    assert throughput(model, ["gpu2"], hardware)[1] < throughput(model, ["gpu1"], hardware)[1]  # the iGPU is slower than the dGPU
    assert throughput(model, ["cpu", "gpu1"], hardware)[0] == pytest.approx(cpu_speed[0] * 4.0)  # devices of a pool add up


def test_gpu_cells_are_not_estimated_at_cpu_speed_and_the_range_is_ordered():
    plan = plan_of(owner_pc(), npu_probe=NPU, probe=PROBE)
    for model in MODELS:
        gpu = cells(plan, "gpu1-alone", "gpu1:cuda", "planned", model.id)
        cpu = cells(plan, "cpu-alone", None, "planned", model.id)
        assert gpu and cpu and gpu[0].est_seconds < cpu[0].est_seconds  # even the slow end of the GPU beats the CPU
        assert gpu[0].est_seconds_low < gpu[0].est_seconds and cpu[0].est_seconds_low == cpu[0].est_seconds
    low, high = total_seconds(plan)
    assert 0 < low < high


# ---------- result records ----------

def a_cell(plan, scenario="gpu1-alone", backend="gpu1:cuda"):
    return cells(plan, scenario, backend, "planned")[0]


def test_cell_record_shape_for_the_result_store():
    plan = plan_of(owner_pc(), "quick")
    cell = a_cell(plan, "cpu+gpu1", "cpu+gpu1:vulkan")
    record = cell_result(cell, plan, "2026-12-02T18:00:00+01:00")
    assert re.fullmatch(r"\d{4}-\d{2}-\d{2}-[a-z0-9]+(-[a-z0-9]+)*", record["id"]) and record["id"].startswith("2026-12-02-matrix-")
    assert re.fullmatch(r"[a-z0-9-]+/[A-Za-z0-9._-]+", record["group"]) and record["category"] == "indexing"
    assert record["hardware"] == machine_id(plan.hardware) and record["device"] is None  # a combination has no single device
    assert (record["dataset"], record["model"], record["precision"]) == ("oss-spring-petclinic", "multilingual-e5-small", "int8")
    settings = record["settings"]
    assert settings["storage_engine"] == "SQLite" and settings["vector_store"] == "sqlite"
    assert settings["backends"] == {"cpu": "cpu", "gpu1": "vulkan"} and settings["providers"]["gpu1"] == "WebGPU (Vulkan)"
    assert (record["status"], record["metrics"]) == ("projected", {}) and "never ingest" in record["outcome"]
    single = cell_result(a_cell(plan), plan, "2026-12-02")
    assert single["device"] == "gpu1" and single["settings"]["providers"] == {"gpu1": "CUDAExecutionProvider"}
    skipped = cell_result(cells(plan_of(no_gpu(), "quick"), "gpu1-alone")[0], plan_of(no_gpu(), "quick"), "2026-12-02")
    assert skipped["model"] is None and skipped["outcome"] == "skipped: no GPU"
    ids = [cell_result(c, plan, "2026-12-02")["id"] for c in plan.cells]
    assert len(set(ids)) == len(ids)


def test_first_class_storage_and_backend_fields():
    plan = plan_of(owner_pc(), "quick")
    combo = cell_result(a_cell(plan, "cpu+gpu1", "cpu+gpu1:vulkan"), plan, "2026-12-03T10:00:00+01:00")
    assert (combo["backend"], combo["devices"]) == ("mixed", ["cpu", "gpu1"])
    assert combo["provider"] == "CPUExecutionProvider + WebGPU (Vulkan)" and combo["placement_verified"] is False
    assert combo["storage"] == dict(knowledge="sqlite", knowledge_version=None, vector="sqlite", vector_version=None, management="sqlite",
                                    basis="configured", evidence=combo["storage"]["evidence"])
    single = cell_result(a_cell(plan), plan, "2026-12-03")
    assert (single["backend"], single["provider"]) == ("cuda", "CUDAExecutionProvider") and "devices" not in single
    assert single["settings"]["backends"] == {"gpu1": "cuda"}  # the per-device map stays in settings too


def test_a_pgvector_cell_runs_on_postgresql():
    plan = plan_of(no_gpu(), "quick", stores=("sqlite", "pgvector"), postgres_available=True)
    cell = next(c for c in plan.planned if c.store == "pgvector")
    storage = cell_result(cell, plan, "2026-12-03")["storage"]
    assert (storage["knowledge"], storage["vector"], storage["management"], storage["basis"]) == ("postgresql", "pgvector", "postgresql", "configured")


def test_reported_storage_of_the_runner_replaces_the_configured_one():
    plan = plan_of(owner_pc(), "quick")
    reported = dict(knowledge="postgresql", knowledge_version="18.6", vector="pgvector", vector_version="0.8.7", management="sqlite",
                    basis="reported", evidence="GET /api/v1/admin/database")
    record = cell_result(a_cell(plan), plan, "2026-12-03", dict(metrics=summarize_runs([1.0, 2.0, 3.0], 100), verified=True,
                                                                 placement="gpu1: CUDA", storage=reported))
    assert record["storage"] == reported and record["placement_verified"] is True and record["status"] == "measured"
    unverified = cell_result(a_cell(plan), plan, "2026-12-03", dict(metrics=summarize_runs([1.0, 2.0, 3.0], 100), verified=False))
    assert unverified["placement_verified"] is False


def test_a_skipped_cell_ran_nothing():
    plan = plan_of(no_gpu(), "quick")
    skipped = cell_result(cells(plan, "gpu1-alone")[0], plan, "2026-12-03")
    assert (skipped["backend"], skipped["provider"], skipped["placement_verified"]) == ("none", None, False)
    assert (skipped["storage"]["knowledge"], skipped["storage"]["vector"], skipped["storage"]["basis"]) == ("none", "none", "install-default")


def test_measured_record_and_the_run_summary():
    plan = plan_of(owner_pc(), "quick")
    cell = a_cell(plan)
    metrics = summarize_runs([10.0, 12.0, 11.0], 2000)
    assert metrics["wall_s_median"] == 11.0 and (metrics["wall_s_min"], metrics["wall_s_max"]) == (10.0, 12.0)
    assert metrics["chunks_per_s_min"] <= metrics["chunks_per_s_median"] <= metrics["chunks_per_s_max"]
    ok = cell_result(cell, plan, "2026-12-02", dict(metrics=metrics, verified=True, placement="gpu1: CUDA, 2000 chunks"))
    assert (ok["status"], ok["outcome"], ok["settings"]["placement_verified"], ok["placement_verified"]) == ("measured", "passed", True, True)
    fallback = cell_result(cell, plan, "2026-12-02", dict(metrics=metrics, verified=False, placement="gpu1 requested -> CPU"))
    assert "not comparable" in fallback["outcome"] and fallback["settings"]["placement_verified"] is False


def test_validation_is_skipped_with_a_note_without_an_ops_directory(monkeypatch):
    monkeypatch.delenv("CONTEXTINDEX_OPS_DIR", raising=False)
    errors, notes = validate_records([{"id": "x"}], None)
    assert errors == [] and "skipped" in notes[0] and "--ops-dir" in notes[0]


def fake_ops(tmp_path, with_perflib=True, new_record_rule=False):
    """A stand-in for the private ops repository: a tiny schema and a tiny perflib (the real ones are never copied here)."""
    (tmp_path / "performance" / "results").mkdir(parents=True)
    (tmp_path / "performance" / "tools").mkdir()
    (tmp_path / "performance" / "results" / "result.schema.json").write_text(json.dumps(
        {"type": "object", "required": ["id", "metrics"], "additionalProperties": False,
         "properties": {k: {} for k in ("id", "metrics", "date", "category", "title", "group", "variant", "build", "hardware", "device", "dataset",
                                        "model", "precision", "placement", "settings", "source", "status", "outcome", "notes", "visibility",
                                        "storage", "backend", "provider", "devices", "placement_verified", "machine")}}))
    (tmp_path / "performance" / "hardware.json").write_text(json.dumps({"machines": [{"id": "other"}]}))
    if with_perflib:
        (tmp_path / "performance" / "tools" / "perflib.py").write_text(
            "def schema_errors(value, schema):\n    return [f'unknown property {k}' for k in value if k not in schema['properties']]"
            " + [f'missing {k}' for k in schema['required'] if k not in value]\n"
            "def metric_unit(key):\n    return ('s', 's') if key.endswith('_s') else (None, None)\n"
            "def split_range(key):\n    return key, None\n"
            + ("def new_record_errors(record):\n    return [] if record['date'] < '2026-12-03' or 'storage' in record else ['missing storage']\n"
               if new_record_rule else ""))
    return tmp_path


def test_cells_are_validated_against_the_ops_schema_and_a_bad_record_is_reported(tmp_path):
    ops = fake_ops(tmp_path)
    plan = plan_of(owner_pc(), "quick")
    records = [cell_result(plan.cells[0], plan, "2026-12-02")]
    errors, notes = validate_records(records, ops)
    assert errors == [] and "1 records validated" in notes[0] and any("hardware 'bench-" in n for n in notes)
    errors, _ = validate_records([dict(records[0], surprise=1)], ops)
    assert any("unknown property surprise" in e for e in errors)
    errors, _ = validate_records([dict(records[0], metrics={"wall": 1})], ops)
    assert any("names no unit" in e for e in errors)
    errors, _ = validate_records(records, tmp_path / "missing")
    assert "no performance/results/result.schema.json" in errors[0]
    assert ops_performance_dir(ops) == ops / "performance" and ops_performance_dir(ops / "performance") == ops / "performance"


def test_the_ops_rule_for_new_records_is_applied_when_the_ops_tools_have_it(tmp_path):
    ops = fake_ops(tmp_path, new_record_rule=True)
    plan = plan_of(owner_pc(), "quick")
    record = cell_result(plan.cells[0], plan, "2026-12-03T10:00:00+01:00")
    assert validate_records([record], ops)[0] == []
    errors, _ = validate_records([{k: v for k, v in record.items() if k != "storage"}], ops)
    assert any("missing storage" in e for e in errors), errors


def test_write_cells_writes_one_file_per_cell(tmp_path, monkeypatch):
    monkeypatch.delenv("CONTEXTINDEX_OPS_DIR", raising=False)
    plan = plan_of(no_gpu(), "quick")
    paths, errors, notes = write_cells(plan, tmp_path / "cells", "2026-12-02T10:00:00+01:00")
    assert len(paths) == len(plan.cells) and not errors and "skipped" in notes[0]
    assert all(json.loads(p.read_text())["id"] == p.stem for p in paths)


def test_the_command_writes_cells_and_the_machine_entry(tmp_path, monkeypatch, capsys):
    monkeypatch.delenv("CONTEXTINDEX_OPS_DIR", raising=False)
    recorded = tmp_path / "hw.json"
    recorded.write_text(json.dumps(owner_pc().to_dict()))
    out = tmp_path / "out"
    ops = fake_ops(tmp_path / "ops")
    assert matrix.main(["--plan", "--quick", "--hardware", str(recorded), "--output", str(out), "--write-cells", "--ops-dir", str(ops)]) == 0
    text = capsys.readouterr().out
    assert "cell files" in text and "validated against" in text
    machine = json.loads((out / "ops-machine.json").read_text())
    assert machine["id"] == machine_id(owner_pc()) and [d["id"] for d in machine["devices"]] == ["cpu", "gpu1", "gpu2", "npu1"]
    assert machine["devices"][1]["pci_id"] == "10de:2c59" and len(list((out / "cells").glob("*.json"))) == len(
        json.loads((out / "matrix.json").read_text())["cells"])


@pytest.mark.skipif(not os.getenv("CONTEXTINDEX_OPS_DIR"), reason="the private ops repository is not at hand (CONTEXTINDEX_OPS_DIR)")
def test_cells_of_every_profile_match_the_real_ops_schema():
    for hardware in (no_gpu(), igpu_only(), kaggle_t4_x2(), owner_pc(), intel_igpu_npu(), amd_dgpu_linux()):
        for mode in ("quick", "full"):
            plan = plan_of(hardware, mode)
            for day in ("2026-12-02T10:00:00+01:00", "2026-12-03T10:00:00+01:00"):  # the second day needs the storage fields
                records = [cell_result(c, plan, day) for c in plan.cells]
                ok = [cell_result(c, plan, day, dict(metrics=summarize_runs([9.0, 10.0, 11.0], 2000), verified=True,
                                                     placement="verified")) for c in plan.planned[:3]]
                errors, notes = validate_records(records + ok, os.getenv("CONTEXTINDEX_OPS_DIR"))
                assert errors == [], errors[:3]


# ---------- encoding ----------

def test_machine_name_separator_is_a_middle_dot_not_mojibake():
    import hardware as hardware_module
    machine = hardware_module.inventory({}, "Local machine", False, env=FakeEnvironment("Linux", cpu=dict(
        model="Example CPU", cores=4, threads=8, architecture="x86_64", avx2=True, avx512=False)))
    assert machine["name"] == "Local machine \u00b7 Example CPU"


def test_tool_sources_are_utf8_without_bom_and_without_double_encoded_text():
    for path in Path(__file__).parent.glob("*.py"):
        raw = path.read_bytes()
        assert not raw.startswith(b"\xef\xbb\xbf"), f"{path.name} has a BOM"
        text = raw.decode("utf-8")  # raises on anything that is not UTF-8
        marker = re.search("[\u00c3\u00c2][\u0080-\u00bf\u0192\u201a\u2018-\u203a]", text)
        assert not marker or path.name == "test_matrix.py", f"{path.name}: double-encoded text {marker.group(0)!r}"


# ---------- catalog reader ----------

def test_reader_returns_every_model_of_the_shipped_catalog():
    text = CATALOG_SOURCE.read_text(encoding="utf-8")
    constants = dict(re.findall(r'public const string (\w+) = "([^"]*)";', text))
    # Counted independently of the reader: every catalog model has exactly one "Id:" argument.
    declared = [constants.get(m[1], m[0]).strip('"') for m in
                ((a or b, b) for a, b in re.findall(r'^\s+Id:\s*(?:"([^"]+)"|(\w+)),', text, re.M))]
    assert text.count("new CatalogModel(") == len(declared) == len(MODELS) >= 7
    assert [m.id for m in MODELS] == declared
    assert all(m.dimensions > 0 and m.total_bytes > 0 and m.precision in ("fp32", "fp16", "int8", "4-bit") for m in MODELS)
    assert MODELS[0].id == "multilingual-e5-small"  # the default model comes first (quick mode relies on it)
    assert {m.gpu_variant_id for m in MODELS if m.gpu_variant_id} <= {m.id for m in MODELS}


def test_reader_fails_loudly_on_a_model_it_cannot_read_and_reads_a_new_one():
    text = CATALOG_SOURCE.read_text(encoding="utf-8")
    block = ('        new CatalogModel(\n            Id: "future-model",\n            DisplayName: "Future (fp32)",\n            Dimensions: 512,\n'
             '            Files: [ new ModelFile("a", "model.onnx", "00", 1_000) ])\n        {\n            Variant = "fp32 (onnx/model.onnx)",\n        },\n')
    marker = "\n    ];"
    index = text.index(marker, text.rindex("new CatalogModel("))
    extended = parse_source(text[:index + 1] + block + text[index + 1:])
    assert [m.id for m in extended][-1] == "future-model" and len(extended) == len(MODELS) + 1
    broken = text[:index + 1] + block.replace("Dimensions: 512,", "") + text[index + 1:]
    with pytest.raises(ValueError, match="Dimensions"):
        parse_source(broken)
    with pytest.raises(ValueError):
        parse_source(text.replace('Id: DefaultModelId,', 'Id: UnknownConstant,', 1))


def test_the_instance_list_decides_and_the_source_adds_the_gpu_variants():
    payload = [dict(id=m.id, displayName=m.display_name, dimensions=m.dimensions, variant=f"{m.precision} (x)", totalBytes=m.total_bytes,
                    referenceChunksPerSecond=m.reference_chunks_per_second) for m in MODELS[:3]]
    models, origin = load_models(payload)
    assert origin == "api" and [m.id for m in models] == [m.id for m in MODELS[:3]]
    assert models[0].gpu_variant_id == MODELS[0].gpu_variant_id and models[1].prefer_gpu
    assert [m.precision for m in models_from_api(payload)] == [m.precision for m in MODELS[:3]]
    fallback, origin = load_models(None)
    assert origin.startswith("source:") and [m.id for m in fallback] == [m.id for m in MODELS]
    with pytest.raises(FileNotFoundError):
        load_models(None, source=Path("missing/ModelCatalog.cs"))


def test_the_models_endpoint_still_returns_the_fields_the_reader_uses():
    endpoints = CATALOG_SOURCE.parents[2] / "ContextIndex.Api" / "ApiEndpoints.cs"
    if not endpoints.exists():
        pytest.skip("product source not at hand")
    text = endpoints.read_text(encoding="utf-8")
    start = text.index('admin.MapGet("/models"')
    projection = text[start:start + 700]
    for field in ("m.Id", "m.DisplayName", "m.Dimensions", "m.Variant", "m.TotalBytes", "m.ReferenceChunksPerSecond"):
        assert field in projection


# ---------- resumable state ----------

class FakeRunner:
    def __init__(self, fail=(), interrupt=None):
        self.calls, self.fail, self.interrupt = [], set(fail), interrupt

    def __call__(self, cell):
        if cell.id == self.interrupt:
            raise KeyboardInterrupt
        self.calls.append(cell.id)
        if cell.id in self.fail:
            raise RuntimeError("placement fell back to the CPU")
        return dict(result=f"{cell.id}.json")


def test_finished_cells_are_skipped_on_the_next_run_and_failed_ones_run_again(tmp_path):
    plan = plan_of(kaggle_t4_x2(), "quick")
    path = tmp_path / "matrix-state.json"
    ids = [c.id for c in plan.planned]
    first = FakeRunner(fail={ids[1]})
    ran, resumed, failed = run_plan(plan, first, MatrixState(path, plan.hardware.fingerprint, "quick"))
    assert (len(ran), resumed, failed) == (len(ids) - 1, [], [ids[1]]) and first.calls == ids
    saved = json.loads(path.read_text())
    assert saved["cells"][ids[1]]["status"] == "failed" and "fell back" in saved["cells"][ids[1]]["error"]
    assert saved["cells"][ids[0]] == dict(status="done", finished=saved["cells"][ids[0]]["finished"], duration_s=saved["cells"][ids[0]]["duration_s"],
                                          result=f"{ids[0]}.json")
    assert {c.id for c in plan.skipped} <= {i for i, c in saved["cells"].items() if c["status"] == "skipped"}
    second = FakeRunner()
    ran, resumed, failed = run_plan(plan, second, MatrixState(path, plan.hardware.fingerprint, "quick"))
    assert second.calls == [ids[1]] and ran == [ids[1]] and len(resumed) == len(ids) - 1 and not failed
    third = FakeRunner()
    run_plan(plan, third, MatrixState(path, plan.hardware.fingerprint, "quick"))
    assert third.calls == []


def test_an_interrupted_run_keeps_what_finished(tmp_path):
    plan = plan_of(no_gpu(), "full")
    path = tmp_path / "s.json"
    ids = [c.id for c in plan.planned]
    with pytest.raises(KeyboardInterrupt):
        run_plan(plan, FakeRunner(interrupt=ids[3]), MatrixState(path, plan.hardware.fingerprint, "full"))
    state = MatrixState(path, plan.hardware.fingerprint, "full")
    assert [i for i in ids if state.is_done(i)] == ids[:3]
    resumed = FakeRunner()
    run_plan(plan, resumed, state)
    assert resumed.calls == ids[3:]
    assert not list(tmp_path.glob("*.tmp"))  # atomic writes leave no temporary files


def test_state_of_another_machine_or_mode_is_refused(tmp_path):
    path = tmp_path / "s.json"
    MatrixState(path, "hw-a", "full").save()
    with pytest.raises(StateMismatch):
        MatrixState(path, "hw-b", "full")
    with pytest.raises(StateMismatch):
        MatrixState(path, "hw-a", "quick")
    path.write_text(json.dumps(dict(version=99, hardware_id="hw-a", mode="full", cells={})))
    with pytest.raises(StateMismatch):
        MatrixState(path, "hw-a", "full")


def test_state_counts_and_meta_survive_a_reload(tmp_path):
    state = MatrixState(tmp_path / "s.json", "hw", "quick")
    state.record("a", "done", duration_s=1.0)
    state.record("b", "failed", error="x")
    state.set_meta(calm=dict(forced=True))
    again = MatrixState(tmp_path / "s.json", "hw", "quick")
    assert again.counts() == {"done": 1, "failed": 1} and again.meta == dict(calm=dict(forced=True))


# ---------- calm machine ----------

def sampler(values):
    iterator = iter(values)
    return lambda seconds: next(iterator)


def test_calm_machine_starts_and_an_exact_limit_is_still_calm():
    report = check_calm(sampler([2, 3, 4, 3]), lambda: (False, None), window=4, interval=1)
    assert report.calm and not report.forced and report.mean_percent == 3.0 and report.ac_power is None and not report.battery
    assert check_calm(sampler([10, 10]), lambda: (False, None), window=2, interval=1).calm


def test_busy_machine_refuses_to_start_with_the_measured_load():
    with pytest.raises(MachineBusy) as refused:
        check_calm(sampler([30, 12, 18]), lambda: (False, None), window=3, interval=1)
    assert refused.value.report.mean_percent == 20.0 and "--force" in str(refused.value)


def test_force_overrides_and_records_it():
    report = check_calm(sampler([40, 40]), lambda: (False, None), window=2, interval=1, force=True)
    assert report.forced and not report.calm and any("--force" in w for w in report.warnings)
    assert json.loads(json.dumps(report.to_dict()))["forced"] is True


def test_ac_power_is_recorded_on_a_laptop_and_never_blocks():
    plugged = check_calm(sampler([1, 1]), lambda: (True, True), window=2, interval=1)
    unplugged = check_calm(sampler([1, 1]), lambda: (True, False), window=2, interval=1)
    assert (plugged.battery, plugged.ac_power, plugged.warnings) == (True, True, [])
    assert unplugged.calm and unplugged.ac_power is False and any("battery" in w for w in unplugged.warnings)


# ---------- the command ----------

def test_matrix_plan_command_writes_hardware_and_matrix_json_from_a_recorded_machine(tmp_path, capsys):
    recorded = tmp_path / "recorded-hardware.json"
    recorded.write_text(json.dumps(owner_pc().to_dict()))
    out = tmp_path / "out"
    assert matrix.main(["--plan", "--quick", "--hardware", str(recorded), "--output", str(out)]) == 0
    text = capsys.readouterr().out
    assert "RTX 5080" in text and "quick" in text and "Skipped cells" in text
    hardware = json.loads((out / "hardware.json").read_text())
    plan = json.loads((out / "matrix.json").read_text())
    assert [g["id"] for g in hardware["gpus"]] == ["gpu1", "gpu2"] and plan["mode"] == "quick" and plan["corpus"] == "petclinic"
    assert plan["totals"]["planned"] == len([c for c in plan["cells"] if c["status"] == "planned"]) > 0
    assert plan["hardware_id"] == owner_pc().fingerprint
    assert (out / "matrix-state.json").exists() is False  # a dry run starts nothing and writes no state


def test_benchmark_dispatches_the_matrix_command_without_the_run_arguments(tmp_path, monkeypatch, capsys):
    recorded = tmp_path / "hw.json"
    recorded.write_text(json.dumps(no_gpu().to_dict()))
    monkeypatch.setattr("sys.argv", ["benchmark.py", "matrix", "--plan", "--hardware", str(recorded), "--output", str(tmp_path / "o")])
    with pytest.raises(SystemExit) as done:
        benchmark.main()
    assert done.value.code == 0 and "cpu-alone" in capsys.readouterr().out


def test_without_plan_the_command_does_not_pretend_to_run(tmp_path):
    assert matrix.main(["--output", str(tmp_path)]) == 2


def test_calm_check_command_exit_codes(monkeypatch, capsys):
    monkeypatch.setattr(matrix, "check_calm", lambda **_: (_ for _ in ()).throw(MachineBusy(check_calm(sampler([50]), lambda: (False, None), window=1, interval=1, force=True))))
    assert matrix.main(["--calm-check"]) == 1 and "not calm" in capsys.readouterr().out
