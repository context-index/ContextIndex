# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Hardware registry entry without hostnames, paths or serial numbers."""
import os
import platform
import re
import subprocess
from pathlib import Path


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


def inventory(probe, label, container, npu=None, env=None):
    """The machine record of this run (machine.machine_record of one detection). The instance's own probe is preferred; the OS tools fill
    the gaps. A shared runner (Kaggle, CI) is one hardware class, a dedicated machine is told apart by its installation."""
    from machine import machine_record, RUNNER_OF_LABEL
    from matrix_discovery import discover
    hardware = discover(env=env, probe=probe, npu=npu, runner=RUNNER_OF_LABEL.get(label, "local"))
    if container and hardware.runner == "local":
        hardware.container, hardware.identity = True, ""  # a container shares its host's installation id: not an identity
    return machine_record(hardware, label)


def loaded_gpu(machine, name):
    def normalize(value):
        return value.casefold().removeprefix("nvidia ").strip()
    if not name:
        return None
    return next((gpu for gpu in machine["devices"] if gpu["kind"] in ("gpu", "igpu")
                 and normalize(gpu["name"]) == normalize(name)), None)
