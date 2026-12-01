# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Start and stop only the installation owned by this benchmark invocation."""
import json
import os
import shutil
import socket
import subprocess
import time
from contextlib import contextmanager
from pathlib import Path
from urllib.error import URLError
from urllib.request import ProxyHandler, build_opener


def free_port():
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


def wait_ready(port, process=None):
    http = build_opener(ProxyHandler({}))
    deadline = time.monotonic() + 180
    while time.monotonic() < deadline:
        if process and process.poll() is not None:
            raise RuntimeError(f"Web host exited with status {process.returncode}")
        try:
            with http.open(f"http://127.0.0.1:{port}/health", timeout=2) as response:
                if response.read().strip() == b"Healthy":
                    return
        except (URLError, OSError):
            pass
        time.sleep(0.5)
    raise TimeoutError("Web host did not become healthy")


class Archive:
    def __init__(self, release, data, port):
        suffix = ".exe" if os.name == "nt" else ""
        self.web = (release / "web" / ("ContextIndex.Web" + suffix)).resolve()
        self.command = (release / "cli" / ("contextindex" + suffix)).resolve()
        self.port = port
        self.env = dict(os.environ, ContextIndex__DataDirectory=str(data),
                        ASPNETCORE_URLS=f"http://127.0.0.1:{port}", ASPNETCORE_ENVIRONMENT="Production")

    def cli(self, *args, **extra):
        return subprocess.check_output([self.command, *args], cwd=self.command.parent,
                                       env=dict(self.env, **extra), text=True, stderr=subprocess.PIPE, timeout=600)

    @contextmanager
    def running(self):
        process = subprocess.Popen([self.web], cwd=self.web.parent, env=self.env,
                                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
        try:
            wait_ready(self.port, process)
            yield self
        finally:
            if process.poll() is None:
                process.terminate()
                try:
                    process.wait(timeout=30)
                except subprocess.TimeoutExpired:
                    process.kill()
                    process.wait()


class Compose:
    def __init__(self, image, root, source, port, project, compose):
        registry, version = image.rsplit(":", 1)
        self.env = dict(os.environ, CONTEXTINDEX_IMAGE=registry, CONTEXTINDEX_VERSION=version,
                        CONTEXTINDEX_PORT=str(port))
        overlay = root / "compose.bench.json"
        overlay.write_text(json.dumps({"services": {"contextindex": {"volumes": [
            {"type": "bind", "source": str(source), "target": "/sources/corpus", "read_only": True}]}}}))
        self.command = ["docker", "compose", "-p", project, "-f", str(compose.resolve()), "-f", str(overlay)]
        self.port = port

    def cli(self, *args, **extra):
        flags = [item for key in extra for item in ("-e", key)]
        return subprocess.check_output(self.command + ["exec", "-T", *flags, "contextindex", "contextindex", *args],
                                       env=dict(self.env, **extra), text=True, stderr=subprocess.PIPE, timeout=600)

    @contextmanager
    def running(self):
        try:
            subprocess.run(self.command + ["up", "-d", "--no-build"], env=self.env, check=True)
            wait_ready(self.port)
            yield self
        finally:
            subprocess.run(self.command + ["down", "-v"], env=self.env, check=True)


def restored_data(host, root):
    destination = root / "backup"
    host.cli("backup", "--output", str(destination))
    manifest, = destination.glob("*/manifest.json")
    backup = manifest.parent
    host.cli("backup", "verify", str(backup))
    restore = root / "restored"
    restore.mkdir()
    shutil.copy2(backup / "management/contextindex.db", restore / "contextindex.db")
    for name in ("projects", "keys"):
        if (backup / name).is_dir():
            shutil.copytree(backup / name, restore / name)
    if (backup / "database.json").exists():
        shutil.copy2(backup / "database.json", restore)
    return restore
