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
import sys
import tempfile
import uuid
from datetime import datetime, timezone
from pathlib import Path

from client import Client
from corpus import checkout, CORPORA
from hardware import inventory, loaded_gpu
from machine import machine_summary
from host import Archive, Compose, free_port, restored_data
from storage import chat_backend, instance_storage

MODEL = "qwen3-1.7b-q8"


def timestamp():
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


# Fallback reasons of the chat model that mean "no usable Vulkan GPU" (GpuFallbackReasons); None: no reason reported.
VULKAN_PATH_REASONS = (None, "no-backend", "no-loader", "probe-failed", "no-device", "library-failed", "device-init-failed")


def chat_placement(requested, acceleration, machine, probe):
    backend = acceleration.get("backend")
    if not acceleration.get("effective") or not backend:
        raise ValueError("Unable to verify placement from the loaded chat model")
    layers = acceleration.get("layersOffloaded")
    if backend.lower() != "cpu" and layers is None:
        raise ValueError("Unable to verify the number of offloaded layers")
    cpu = backend.lower() == "cpu" or layers == 0
    gpu = None if cpu else loaded_gpu(machine, acceleration.get("deviceName"))
    device = "cpu" if cpu else (gpu or {}).get("id")
    step = dict(backend="cpu" if cpu else backend, device=device, name="CPU" if cpu else acceleration.get("deviceName"))
    if requested == "cpu":
        if backend.lower() != "cpu":
            raise ValueError("The loaded chat model did not use the CPU")
    elif (cpu or (requested == "metal" and backend.lower() != "metal")
          or (requested == "nvidia" and (not gpu or gpu.get("vendor_id") != 0x10DE))):
        own = acceleration.get("reasonDetail") or acceleration.get("reason")
        # The Vulkan diagnosis explains the fallback only while Vulkan is the way to the GPU: never when an acceleration pack's build
        # (CUDA) ran the model, nor when the model's own reason is something else (the GPU self-test, a failed load).
        pack = "acceleration pack" in (acceleration.get("nativeLibrary") or "")
        vulkan = (acceleration.get("nvidiaVulkanReason") or probe.get("nvidiaVulkanReason"))             if requested == "nvidia" and not pack and acceleration.get("reason") in VULKAN_PATH_REASONS else None
        reason = vulkan or own
        step["status"] = "GPU not available: " + (reason or f"requested {requested}, used {step['name'] or backend}")
    return step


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
        host = Compose(args.image, root, source, port, run_id, args.compose, nvidia=args.device == "nvidia")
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
        steps = {}
        if args.device == "metal":
            available = any(str(g.get("backend")).lower() == "coreml" for g in probe.get("gpus", []))
            steps["embedding"] = client.coreml(available)
            if args.require_gpu and "status" in steps["embedding"]:
                raise ValueError(steps["embedding"]["status"])
        print("Indexing", args.corpus, flush=True)
        metrics = {"index_s": client.index(run_id, source),
                   "search_ms": client.search(run_id, query), "mcp_ms": client.mcp(run_id, query)}
        print("Running local chat", flush=True)
        metrics["chat_ms"] = client.chat(MODEL, args.device)
        acceleration = client.request("/api/v1/admin/chat/models").get("acceleration") or {}
        placement = chat_placement(args.device, acceleration, machine, probe)
        if "status" in placement and getattr(host, "gpu_unavailable", None):
            placement["status"] = "GPU not available: " + host.gpu_unavailable
        steps["chat"] = placement
        if args.require_gpu and "status" in placement:
            raise ValueError(placement["status"])
        # While the instance runs: the databases it really uses (management database, knowledge database of the project).
        storage = instance_storage(client, run_id, getattr(args, "knowledge_version", None), getattr(args, "vector_version", None))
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
                    requested_device=args.device, steps=steps,
                    gpu_available=all("status" not in step for step in steps.values()) if args.device != "cpu" else None,
                    coreml_tested=steps.get("embedding", {}).get("backend") == "coreml", chat_device=acceleration.get("deviceName"),
                    chat_layers_offloaded=acceleration.get("layersOffloaded"), backup_restored=args.restore,
                    previous_version=previous_version if args.previous else None,
                    oauth_enabled_override=os.getenv("ContextIndex__OAuth__Enabled"))
    backend, provider = chat_backend(placement)
    result = dict(id=start[:10] + "-" + run_id, date=start, date_end=timestamp(), group="indexing/real-hardware",
                  title="Release indexing, keyword search, MCP search and local chat", category="indexing",
                  hardware=machine["id"], machine=machine_summary(machine), device=placement["device"],
                  model=MODEL, precision="Q8_0", placement="chat: " + placement["backend"],
                  storage=storage, backend=backend, provider=provider, placement_verified=True,
                  execution_basis="reported", execution_evidence="loaded chat model of GET /api/v1/admin/chat/models (backend, layers offloaded, device)",
                  dataset=dataset, settings=settings, metrics=metrics, build=build,
                  status="measured", visibility=args.visibility, source=dict(doc="tools/benchmarks/realhw/benchmark.py"))
    if not result["machine"]:
        del result["machine"]  # a machine entered by hand has no fingerprint
    if settings["gpu_available"] is False:
        result["notes"] = "\n".join(f"{name}: {step['status']} (device: {step.get('name') or step.get('device') or 'not run'})"
                                    for name, step in steps.items() if "status" in step)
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
    if len(sys.argv) > 1 and sys.argv[1] == "matrix":
        from matrix import main as matrix_main
        sys.exit(matrix_main(sys.argv[2:]))
    if len(sys.argv) > 1 and sys.argv[1] in ("machine", "record"):
        import perf_record
        sys.exit(getattr(perf_record, sys.argv[1] + "_main")(sys.argv[2:]))
    parser = argparse.ArgumentParser(description=__doc__ + " Also: 'matrix --plan' lists the device x backend x model matrix; "
                                                    "'machine' prints this machine's registry record; 'record' hands a run to the ops database.")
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
    parser.add_argument("--require-gpu", action="store_true", help="Fail when a requested accelerator is unavailable")
    parser.add_argument("--visibility", choices=["public", "private"], default="private")
    parser.add_argument("--knowledge-version", help="SQLite or PostgreSQL version of the instance (the instance does not report it)")
    parser.add_argument("--vector-version", help="pgvector version of the instance (the built-in SQLite index has none)")
    parser.add_argument("--label", choices=["Local machine", "CI runner (shared)", "Kaggle GPU"],
                        help="machine class; default: detected (Kaggle and CI runners set their environment, anything else is a local machine)")
    parser.add_argument("--record", action="store_true",
                        help="after the run write it into the ops database (the private ops repository: --ops-dir or CONTEXTINDEX_OPS_DIR)")
    parser.add_argument("--ops-dir", type=Path, default=os.getenv("CONTEXTINDEX_OPS_DIR"), help="the private ops repository (for --record)")
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    if args.image and (platform.system() != "Linux" or args.cached_model or args.restore or args.previous):
        parser.error("Compose requires a local Linux engine and fresh volumes")
    if args.output.exists():
        parser.error("Choose a new output directory")
    if args.record and not args.ops_dir:
        parser.error("--record needs --ops-dir (or CONTEXTINDEX_OPS_DIR): the database is in the private ops repository")
    args.label = args.label or ("Kaggle GPU" if os.getenv("KAGGLE_KERNEL_RUN_TYPE") else "CI runner (shared)"
                                if os.getenv("GITHUB_ACTIONS") or os.getenv("CI") else "Local machine")
    with tempfile.TemporaryDirectory(prefix="contextindex-bench-") as work:
        measure(args, Path(work).resolve())
    if args.record:
        from perf_record import record
        sys.exit(record(args.output, args.ops_dir, apply=True))
    print("Hand it to the performance database: python benchmark.py record", args.output, "--ops-dir <ops repository> --apply")


if __name__ == "__main__":
    main()
