# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Run against an unpacked release or a local Linux Docker Engine."""
import argparse
import json
import os
import platform
import re
import secrets
import shutil
import tempfile
import uuid
from datetime import datetime, timezone
from pathlib import Path

from client import Client
from corpus import checkout, CORPORA
from hardware import inventory, loaded_gpu
from host import Archive, Compose, free_port, restored_data

MODEL = "qwen3-1.7b-q8"


def timestamp():
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def measure(args, root):
    dataset, repo, commit, subset, query = CORPORA[args.corpus]
    source = checkout(args.corpus, root, args.mirror)
    data = root / "data"
    if args.cached_model:
        shutil.copytree(args.cached_model, data / "chat-models" / MODEL)
    run_id = "bench-" + uuid.uuid4().hex
    password = secrets.token_urlsafe(32) + "aA1!"
    port = free_port()
    client = Client(port)
    if args.image:
        host = Compose(args.image, root, source, port, run_id, args.compose)
        source = "/sources/corpus"
    else:
        host = Archive(args.release, data, port)
    if args.previous:
        previous = Archive(args.previous, data, port)
        previous.cli("migrate")
        client.bootstrap(previous, password)
        with previous.running():
            previous_version = previous.cli("--version").strip()
            client.index("upgrade-check", source)
            client.search("upgrade-check", query)
    elif not args.image:
        host.cli("migrate")
        client.bootstrap(host, password)
    start = timestamp()
    with host.running():
        version = host.cli("--version").strip()
        if args.previous:
            if version == previous_version:
                raise ValueError("Upgrade needs two distinct versions")
            client.search("upgrade-check", query)
        elif args.image:
            client.bootstrap(host, password)
        probe = client.request("/api/v1/admin/embedding-hardware")
        container = bool(args.image or Path("/.dockerenv").exists() or os.getenv("KAGGLE_KERNEL_RUN_TYPE"))
        npu = client.request("/api/v1/admin/npu")
        machine = inventory(probe, args.label, container, npu)
        if args.device == "metal":
            client.coreml()
        print("Indexing", args.corpus, flush=True)
        metrics = {"index_s": client.index(run_id, source),
                   "search_ms": client.search(run_id, query), "mcp_ms": client.mcp(run_id, query)}
        print("Running local chat", flush=True)
        metrics["chat_ms"] = client.chat(MODEL, args.device)
        acceleration = client.request("/api/v1/admin/chat/models").get("acceleration") or {}
        backend = acceleration.get("backend")
        if not acceleration.get("effective") or not backend or (args.device == "cpu" and backend.lower() != "cpu"):
            raise ValueError("Unable to verify CPU/GPU placement from the loaded chat model")
        if args.device == "metal" and backend.lower() != "metal":
            raise ValueError("The loaded chat model did not use Metal")
        gpu = loaded_gpu(machine, acceleration.get("deviceName"))
        if args.device == "nvidia" and (backend.lower() == "cpu" or not gpu or gpu.get("vendor_id") != 0x10DE):
            raise ValueError("The loaded model did not use the requested NVIDIA GPU")
        if args.device != "cpu" and acceleration.get("layersOffloaded", 0) <= 0:
            raise ValueError("The accelerator did not receive any model layers")
        if args.restore:
            restored = restored_data(host, root)
    if args.restore:
        with Archive(args.release, restored, port).running():
            client.search(run_id, query)
    deployment = "compose" if args.image else "archive" if (args.release / "VERSION").exists() else "local-build"
    build = dict(version=version, configuration="Release")
    commit_suffix = re.search(r"\+([0-9a-f]{7,40})$", version)
    if commit_suffix:
        build["commit"] = commit_suffix[1]
    settings = dict(repository=repo, revision=commit, subtree=subset, query=query, chat_model=MODEL,
                    chat_threads=2, chat_max_output_tokens=64, deployment=deployment,
                    indexing_poll_ms=500, available_embedding_backend=probe.get("backend"),
                    coreml_tested=args.device == "metal", chat_device=acceleration.get("deviceName"),
                    chat_layers_offloaded=acceleration.get("layersOffloaded"), backup_restored=args.restore,
                    previous_version=previous_version if args.previous else None,
                    oauth_enabled_override=os.getenv("ContextIndex__OAuth__Enabled"))
    result = dict(id=start[:10] + "-" + run_id, date=start, date_end=timestamp(), group="indexing/real-hardware",
                  title="Release indexing, keyword search, MCP search and local chat", category="indexing",
                  hardware=machine["id"], device="cpu" if args.device == "cpu" else (gpu or {}).get("id"),
                  model=MODEL, precision="Q8_0", placement="chat: " + backend,
                  dataset=dataset, settings=settings, metrics=metrics, build=build,
                  status="measured", visibility=args.visibility, source=dict(doc="tools/benchmarks/realhw/benchmark.py"))
    # Publish only after every requested assertion passes; a new directory prevents stale mixed pairs.
    args.output.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(dir=args.output.parent) as staging:
        pair = Path(staging) / "measurement"
        pair.mkdir()
        for name, record in (("hardware", machine), ("result", result)):
            (pair / (name + ".json")).write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
        pair.rename(args.output)
    print(json.dumps(metrics), args.output)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=["run"])
    install = parser.add_mutually_exclusive_group(required=True)
    install.add_argument("--release", type=Path)
    install.add_argument("--image", help="Explicit image:tag on the local Linux Docker Engine")
    packaged_compose = Path(__file__).with_name("compose.release.yaml")
    parser.add_argument("--compose", type=Path, default=packaged_compose if packaged_compose.exists()
                        else Path(__file__).resolve().parents[3] / "compose.release.yaml")
    parser.add_argument("--corpus", choices=CORPORA, default="petclinic")
    parser.add_argument("--mirror", type=Path, help="Local public Git clone containing the pinned commit")
    parser.add_argument("--cached-model", type=Path, help="Installed catalog model directory, including manifest.json")
    parser.add_argument("--previous", type=Path, help="First index with this previous release, then upgrade and check")
    parser.add_argument("--restore", action="store_true", help="Verify a backup and search a fresh restored installation")
    parser.add_argument("--device", choices=["cpu", "metal", "nvidia"], default="cpu")
    parser.add_argument("--visibility", choices=["public", "private"], default="private")
    parser.add_argument("--label", choices=["Local machine", "CI runner (shared)", "Kaggle GPU"], default="Local machine")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    if args.image and (platform.system() != "Linux" or args.cached_model or args.restore or args.previous):
        parser.error("Compose requires a local Linux engine and fresh volumes")
    if args.output.exists():
        parser.error("Choose a new output directory")
    with tempfile.TemporaryDirectory(prefix="contextindex-bench-") as work:
        measure(args, Path(work).resolve())


if __name__ == "__main__":
    main()
