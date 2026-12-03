# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Tests of the machine record and its fingerprint on SIMULATED machines (no real hardware, no network, no ops repository)."""
import json
import platform
from copy import deepcopy

from hardware import inventory, loaded_gpu
from machine import detect, machine_record, machine_summary
from matrix_discovery import Hardware, discover, ram_class_gb, storage_from_lsblk, storage_from_windows
from perf_record import ops_tool, record
from test_matrix import CIM, FakeEnvironment, ICD, NPU, PNP, PROBE, kaggle_t4_x2

SMI = "NVIDIA GeForce RTX 5080 Laptop GPU, 591.84, 16303, 0x2C5910DE\n"
OWNER_CPU = dict(model="AMD Ryzen AI 9 HX 370 w/ Radeon 890M", cores=12, threads=24, architecture="AMD64", avx2=True, avx512=True)
DISKS = json.dumps([dict(MediaType="SSD", BusType="NVMe", Size=1024209543168), dict(MediaType="Unspecified", BusType="USB", Size=2000398934016)])


def owner(installation="installation-A", ram=31.1, probe=PROBE, npu=NPU):
    env = FakeEnvironment("Windows", {"nvidia-smi": SMI, "Get-CimInstance": CIM, "Khronos": ICD, "Get-PnpDevice": PNP, "Get-PhysicalDisk": DISKS},
                          files={"installation-id": installation}, cpu=OWNER_CPU, ram_gb=ram, battery=(True, True), build=26300)
    return discover(env, probe, npu)


def test_the_fingerprint_is_stable_across_driver_updates_ram_readings_disks_and_npu_detection():
    base = owner()
    assert base.fingerprint.startswith("mf1-") and len(base.fingerprint) == 36 and base.fingerprint_basis == "installation"
    updated = deepcopy(base)
    updated.gpus[0].driver, updated.gpus[0].vram_bytes, updated.os["version"] = "999.0", 1, "10.0.99999"
    updated.storage, updated.npus, updated.ram_gb = [], [], 32.0
    assert updated.fingerprint == base.fingerprint
    assert owner(ram=31.0, npu=None).fingerprint == base.fingerprint


def test_the_fingerprint_changes_with_the_installation_the_cpu_a_gpu_and_the_memory_class():
    base = owner().fingerprint
    assert owner("installation-B").fingerprint != base
    other = owner()
    other.cpu = dict(other.cpu, model="Another CPU")
    assert other.fingerprint != base
    other = owner()
    other.gpus = other.gpus[:1]
    assert other.fingerprint != base
    assert owner(ram=60).fingerprint != base


def test_the_installation_id_never_leaves_the_machine_in_clear():
    hardware = owner("installation-A")
    text = json.dumps(machine_record(hardware)) + json.dumps(hardware.to_dict())
    assert "installation-A" not in text and len(hardware.identity) == 64


def test_a_shared_runner_is_one_hardware_class_a_second_one_gives_the_same_machine():
    first, second = kaggle_t4_x2(), kaggle_t4_x2()
    assert first.identity == "" and first.runner == "kaggle" and first.fingerprint_basis == "hardware-class"
    assert first.fingerprint == second.fingerprint
    single = deepcopy(first)
    single.gpus = single.gpus[:1]
    assert single.fingerprint != first.fingerprint  # one T4 and two T4 are different classes
    record_ = machine_record(first)
    assert record_["kind"] == "kaggle-runner" and record_["name"] == "Kaggle GPU \u00b7 2x Tesla T4 \u00b7 Intel(R) Xeon(R) CPU @ 2.00GHz"


def test_the_record_lists_every_component_and_nothing_personal():
    record_ = machine_record(owner())
    assert record_["kind"] == "laptop" and record_["ram_gb"] == 31.1 and record_["os"].startswith("Windows 11")
    kinds = [(d["id"], d["kind"]) for d in record_["devices"]]
    assert kinds == [("cpu", "cpu"), ("gpu1", "gpu"), ("gpu2", "igpu"), ("npu1", "npu")]
    cpu, gpu = record_["devices"][0], record_["devices"][1]
    assert (cpu["cores"], cpu["threads"]) == (12, 24) and gpu["vendor"] == "NVIDIA" and gpu["vram_gb"] == 15.9 and gpu["driver"] == "32.0.15.9184"
    assert record_["storage"] == [dict(kind="nvme", size_gb=1024, bus="nvme"), dict(kind="unknown", size_gb=2000, bus="usb")]
    text = json.dumps(record_).lower()
    assert platform.node().lower() not in text or len(platform.node()) < 4  # no host name
    assert "serial" not in text


def test_the_detection_of_the_run_is_the_record_and_the_harness_finds_the_loaded_gpu_in_it():
    machine = inventory(PROBE, "Local machine", False, NPU, env=FakeEnvironment("Linux"))
    assert machine["id"].startswith("bench-") and machine["devices"][1]["name"] == "NVIDIA GeForce RTX 5080 Laptop GPU"
    assert loaded_gpu(machine, "GeForce RTX 5080 Laptop GPU")["id"] == "gpu1" and loaded_gpu(machine, "AMD Radeon(TM) 890M Graphics")["kind"] == "igpu"
    assert loaded_gpu(machine, "AMD Radeon(TM) 890M Graphics")["vendor_id"] == 0x1002


def test_a_container_on_a_local_machine_is_not_identified_by_the_installation():
    assert inventory({}, "Local machine", True, env=FakeEnvironment("Linux"))["fingerprint_basis"] == "hardware-class"
    assert inventory({}, "Local machine", False, env=FakeEnvironment("Linux"))["fingerprint_basis"] == "installation"


def test_summary_of_a_result_carries_the_fingerprint_and_the_drivers_of_that_day():
    summary = machine_summary(machine_record(owner()))
    assert summary["fingerprint"] == owner().fingerprint and summary["basis"] == "installation"
    gpus = summary["components"]["gpus"]
    assert [g["id"] for g in gpus] == ["gpu1", "gpu2"] and gpus[0]["driver"] == "32.0.15.9184"
    assert summary["components"]["cpu"] == dict(model=OWNER_CPU["model"], cores=12, threads=24) and summary["components"]["ram_gb"] == 31.1
    assert machine_summary(dict(id="by-hand", devices=[])) is None  # a machine entered by hand has no fingerprint
    json.dumps(summary)


def test_the_hardware_of_an_older_recording_still_loads():
    old = {k: v for k, v in owner().to_dict().items() if k not in ("runner", "identity", "storage")}
    hardware = Hardware.from_dict(old)
    assert hardware.runner == "local" and hardware.identity == "" and hardware.storage == []


def test_disk_parsers_drop_names_serials_and_virtual_devices():
    lsblk = ("nvme0n1 1024209543168 0 nvme disk\nsda 2000398934016 1  disk\nzram0 8589934592 0  disk\nloop3 100000 0  loop\n"
             "sdb 500107862016 0 sata disk\nsr0 1073741312 1 sata rom\n")
    assert storage_from_lsblk(lsblk) == [dict(kind="hdd", size_gb=2000, bus=None), dict(kind="nvme", size_gb=1024, bus="nvme"),
                                         dict(kind="ssd", size_gb=500, bus="sata")]
    assert storage_from_windows(json.dumps(dict(MediaType="HDD", BusType="SATA", Size=4000787030016))) == [dict(kind="hdd", size_gb=4001, bus="sata")]
    assert storage_from_windows("not json") == [] and storage_from_lsblk(None) == []


def test_ram_class_absorbs_the_memory_the_os_does_not_see():
    assert [ram_class_gb(v) for v in (7.6, 15.2, 31.1, 32.0, 61.6)] == [8, 16, 32, 32, 64]


def test_detect_runs_the_same_discovery_as_the_matrix():
    assert detect(env=FakeEnvironment("Linux"))["fingerprint"].startswith("mf1-")


def test_record_hands_the_folder_to_the_ops_tool_and_without_it_says_what_to_do(tmp_path, capsys):
    assert record(tmp_path / "run", None) == 2 and "perf.py record" in capsys.readouterr().err
    tool = tmp_path / "ops" / "performance" / "db" / "perf.py"
    tool.parent.mkdir(parents=True)
    tool.write_text("import sys, pathlib\npathlib.Path(sys.argv[2] + '.args').write_text(' '.join(sys.argv[1:3]))\n"
                    "sys.exit(0 if '--apply' in sys.argv else 3)\n")
    assert ops_tool(tmp_path / "ops") == tool and ops_tool(tmp_path / "ops" / "performance") == tool and ops_tool(tmp_path) is None
    assert record(tmp_path / "run", tmp_path / "ops", apply=True) == 0
    assert record(tmp_path / "run", tmp_path / "ops", apply=False) == 3
    assert (tmp_path / "run.args").read_text() == "record " + str(tmp_path / "run")  # the verb and the folder; --apply only when asked


def test_the_machine_command_prints_the_record(tmp_path, monkeypatch, capsys):
    import perf_record
    monkeypatch.setattr("machine.detect", lambda *args, **kwargs: detect(env=FakeEnvironment("Linux", container=True), runner="kaggle"))
    assert perf_record.machine_main(["--runner", "kaggle", "--output", str(tmp_path / "machine.json")]) == 0
    printed = json.loads((tmp_path / "machine.json").read_text(encoding="utf-8"))
    assert printed == json.loads(capsys.readouterr().out) and printed["fingerprint_basis"] == "hardware-class" and printed["kind"] == "kaggle-runner"
