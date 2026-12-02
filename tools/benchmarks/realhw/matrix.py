# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""python benchmark.py matrix --plan: discover the hardware and list every cell of the device x backend x model matrix (dry run)."""
import argparse
import json
import os
import sys
from datetime import datetime
from pathlib import Path

from matrix_calm import MachineBusy, check_calm
from matrix_catalog import CATALOG_SOURCE, load_models
from matrix_discovery import Hardware, discover
from matrix_results import ops_machine, write_cells
from matrix_plan import DEFAULT_MODE, DEFAULT_STORES, MODES, STORES, build_plan, format_plan, to_json


def product_answers(port, key):
    """The running instance's answers (embedding-hardware, npu, models); each None when the instance does not answer."""
    from client import Client
    client = Client(port)
    client.key = key
    answers = {}
    for name, path in (("probe", "/api/v1/admin/embedding-hardware"), ("npu", "/api/v1/admin/npu"), ("models", "/api/v1/admin/models")):
        try:
            answers[name] = client.request(path)
        except OSError as error:
            answers[name] = None
            print(f"instance on port {port} did not answer {path}: {error}", file=sys.stderr)
    return answers


def parse(argv):
    parser = argparse.ArgumentParser(prog="benchmark.py matrix", description=__doc__)
    parser.add_argument("--plan", action="store_true", help="dry run: discover the hardware, print the cells, skips and estimates")
    parser.add_argument("--calm-check", action="store_true", help="only run the calm-machine check (CPU load over 10 %% refuses)")
    parser.add_argument("--mode", choices=list(MODES), default=DEFAULT_MODE,
                        help="quick: the default model on petclinic; standard (default): every catalog model on petclinic; "
                             "full: every catalog model on the dotnet/runtime subset")
    parser.add_argument("--quick", dest="mode", action="store_const", const="quick", help="alias for --mode quick")
    parser.add_argument("--max-cell-minutes", type=float, help="skip cells whose estimated duration (high end) is longer than this")
    parser.add_argument("--output", type=Path, default=Path("matrix-out"), help="directory for hardware.json and matrix.json")
    parser.add_argument("--state", type=Path, help="resumable state file (default: <output>/matrix-state.json)")
    parser.add_argument("--stores", default=",".join(DEFAULT_STORES), help="vector stores, comma separated: " + ", ".join(STORES))
    parser.add_argument("--port", type=int, help="a running instance on this loopback port supplies hardware detection and the model list")
    parser.add_argument("--api-key", default=os.getenv("CONTEXTINDEX_BENCH_API_KEY"), help="administrator API key of that instance")
    parser.add_argument("--hardware", type=Path, help="use a recorded hardware.json instead of discovering this machine (simulations)")
    parser.add_argument("--catalog-source", type=Path, default=CATALOG_SOURCE, help="ModelCatalog.cs when no instance answers")
    parser.add_argument("--no-packs", action="store_true", help="do not install acceleration packs: their backends are skipped")
    parser.add_argument("--all-combination-backends", action="store_true",
                        help="combinations use every backend of every member (the full product) instead of the defaults")
    parser.add_argument("--write-cells", action="store_true",
                        help="also write one result JSON per cell to <output>/cells (projections: no number in them is measured)")
    parser.add_argument("--ops-dir", type=Path, default=os.getenv("CONTEXTINDEX_OPS_DIR"),
                        help="the private ops repository: the cell JSON is validated against its result schema (never copied here)")
    parser.add_argument("--force", action="store_true", help="start although the machine is busy (recorded in the state)")
    parser.add_argument("--window", type=float, default=10, help="calm-check sampling window in seconds")
    parser.add_argument("--verbose", action="store_true", help="list every cell")
    parser.add_argument("--json", action="store_true", help="print the plan as JSON")
    return parser.parse_args(argv)


def main(argv=None):
    args = parse(sys.argv[1:] if argv is None else argv)
    if args.calm_check:
        try:
            report = check_calm(window=args.window, force=args.force)
        except MachineBusy as busy:
            print(busy)
            return 1
        print(json.dumps(report.to_dict(), indent=2))
        return 0
    if not args.plan:
        print("The run itself (installing each backend, measuring every cell) arrives with the next step; use --plan.", file=sys.stderr)
        return 2
    answers = product_answers(args.port, args.api_key) if args.port and args.api_key else {}
    probe, npu = answers.get("probe"), answers.get("npu")
    hardware = Hardware.from_dict(json.loads(args.hardware.read_text(encoding="utf-8"))) if args.hardware else discover(probe=probe, npu=npu)
    models, origin = load_models(answers.get("models"), args.catalog_source)
    stores = tuple(s for s in args.stores.split(",") if s)
    plans = {mode: build_plan(hardware, models, mode, stores, packs_allowed=not args.no_packs, npu_probe=npu, probe=probe,
                              catalog_origin=origin, postgres_available=bool(os.getenv("CONTEXTINDEX_BENCH_POSTGRES")),
                              all_combination_backends=args.all_combination_backends, max_cell_minutes=args.max_cell_minutes)
             for mode in sorted(MODES, key=lambda m: m != args.mode)}
    chosen = plans[args.mode]
    args.output.mkdir(parents=True, exist_ok=True)
    (args.output / "hardware.json").write_text(json.dumps(hardware.to_dict(), indent=2) + "\n", encoding="utf-8")
    (args.output / "matrix.json").write_text(to_json(chosen) + "\n", encoding="utf-8")
    print(to_json(chosen) if args.json else format_plan(plans, args.verbose))
    (args.output / "ops-machine.json").write_text(json.dumps(ops_machine(hardware), indent=2) + "\n", encoding="utf-8")
    print(f"\nWrote {args.output / 'hardware.json'}, {args.output / 'ops-machine.json'} and {args.output / 'matrix.json'}")
    if args.write_cells or args.ops_dir:
        date = datetime.now().astimezone().isoformat(timespec="seconds")
        paths, errors, notes = write_cells(chosen, args.output / "cells", date, args.ops_dir)
        print(f"Wrote {len(paths)} cell files to {args.output / 'cells'}")
        for note in notes:
            print("note:", note)
        for error in errors[:20]:
            print("INVALID:", error, file=sys.stderr)
        return 1 if errors else 0
    return 0


if __name__ == "__main__":
    sys.exit(main())
