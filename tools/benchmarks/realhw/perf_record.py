# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
"""`benchmark.py machine` and `benchmark.py record`: the machine record of this PC and the hand-over of a run to the maintainers' database.

The schema, the registry and the database live in the private ops repository and are never copied here: `record` starts that
repository's own tool (performance/db/perf.py record) as a separate process and passes the result folder. Without --apply it only
validates and says what it would write. Nothing is sent anywhere: the tool writes the local database and prints the wrangler
command for the private D1 database, which the coordinator runs.
"""
import argparse
import json
import os
import subprocess
import sys
from pathlib import Path


def ops_tool(ops_dir):
    """performance/db/perf.py of the ops repository (--ops-dir may name the repository or its performance folder)."""
    base = Path(ops_dir)
    for candidate in (base / "performance" / "db" / "perf.py", base / "db" / "perf.py"):
        if candidate.is_file():
            return candidate
    return None


def record(folder, ops_dir, apply=False, extra=()):
    """Hand a run (a `run` output folder, or a matrix output folder) to the ops tool. Returns its exit code."""
    tool = ops_tool(ops_dir) if ops_dir else None
    if tool is None:
        print("The ops repository is not at hand (--ops-dir or CONTEXTINDEX_OPS_DIR): keep the folder and record it on the coordinator's "
              f"machine with: python performance/db/perf.py record {folder}" + (" --apply" if apply else ""), file=sys.stderr)
        return 2
    return subprocess.run([sys.executable, str(tool), "record", str(folder), *(["--apply"] if apply else []), *extra]).returncode


def machine_main(argv):
    parser = argparse.ArgumentParser(prog="benchmark.py machine", description="Detect this machine and print its registry record (JSON).")
    parser.add_argument("--port", type=int, help="a running instance on this loopback port supplies hardware detection")
    parser.add_argument("--api-key", default=os.getenv("CONTEXTINDEX_BENCH_API_KEY"), help="administrator API key of that instance")
    parser.add_argument("--runner", choices=["local", "kaggle", "ci"], help="default: detected (Kaggle and CI set their environment)")
    parser.add_argument("--output", type=Path, help="also write the record to this file")
    args = parser.parse_args(argv)
    probe = npu = None
    if args.port and args.api_key:
        from matrix import product_answers
        answers = product_answers(args.port, args.api_key)
        probe, npu = answers.get("probe"), answers.get("npu")
    from machine import detect
    text = json.dumps(detect(probe, npu, runner=args.runner), indent=2, ensure_ascii=False) + "\n"
    if args.output:
        args.output.write_text(text, encoding="utf-8")
    print(text, end="")
    return 0


def record_main(argv):
    parser = argparse.ArgumentParser(prog="benchmark.py record", description=record.__doc__)
    parser.add_argument("folder", type=Path, help="the output folder of `run` (result.json + hardware.json) or of `matrix --write-cells`")
    parser.add_argument("--ops-dir", type=Path, default=os.getenv("CONTEXTINDEX_OPS_DIR"), help="the private ops repository")
    parser.add_argument("--apply", action="store_true", help="write the run into the ops database; without it only validate")
    args = parser.parse_args(argv)
    return record(args.folder, args.ops_dir, args.apply)
