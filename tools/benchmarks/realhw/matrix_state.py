# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
"""The resumable state of a matrix run: one JSON file, rewritten atomically after every cell.

A cell is "done" only when its runner returned; a failed or interrupted cell is run again on the next start. The state is bound to
the hardware fingerprint and the mode, so results of another machine or another corpus are never mixed into one matrix.
"""
import json
import os
import tempfile
import time
from pathlib import Path

VERSION = 1


class StateMismatch(Exception):
    pass


class MatrixState:
    def __init__(self, path, hardware_id, mode, clock=time.time):
        self.path = Path(path)
        self.clock = clock
        self.hardware_id, self.mode = hardware_id, mode
        self.cells = {}
        self.meta = {}
        if self.path.exists():
            data = json.loads(self.path.read_text(encoding="utf-8"))
            if data.get("version") != VERSION:
                raise StateMismatch(f"{self.path} has state version {data.get('version')}, expected {VERSION}")
            if data["hardware_id"] != hardware_id or data["mode"] != mode:
                raise StateMismatch(f"{self.path} belongs to {data['hardware_id']} / {data['mode']}, this run is {hardware_id} / {mode}: "
                                    "choose another --state file or remove it")
            self.cells, self.meta = data["cells"], data.get("meta", {})

    def is_done(self, cell_id):
        return self.cells.get(cell_id, {}).get("status") == "done"

    def record(self, cell_id, status, **info):
        self.cells[cell_id] = dict(status=status, finished=self.clock(), **info)
        self.save()

    def set_meta(self, **values):
        self.meta.update(values)
        self.save()

    def save(self):
        self.path.parent.mkdir(parents=True, exist_ok=True)
        payload = json.dumps(dict(version=VERSION, hardware_id=self.hardware_id, mode=self.mode, cells=self.cells, meta=self.meta), indent=2)
        handle, temporary = tempfile.mkstemp(dir=self.path.parent, prefix=self.path.name + ".", suffix=".tmp")
        try:
            with os.fdopen(handle, "w", encoding="utf-8") as stream:
                stream.write(payload)
            os.replace(temporary, self.path)
        except BaseException:
            Path(temporary).unlink(missing_ok=True)
            raise

    def counts(self):
        counts = {}
        for cell in self.cells.values():
            counts[cell["status"]] = counts.get(cell["status"], 0) + 1
        return counts


def run_plan(plan, runner, state, clock=time.monotonic):
    """Run every planned cell that is not done yet, in plan order. runner(cell) returns a dict (the cell's outcome) or raises.
    Skipped cells are recorded as skipped (with their reason) but never run. Returns (ran, resumed, failed) cell ids."""
    ran, resumed, failed = [], [], []
    for cell in plan.cells:
        if cell.status == "skipped":
            if state.cells.get(cell.id, {}).get("status") != "skipped":
                state.record(cell.id, "skipped", reason=cell.reason)
            continue
        if state.is_done(cell.id):
            resumed.append(cell.id)
            continue
        started = clock()
        try:
            outcome = runner(cell) or {}
        except Exception as error:  # a failed cell is recorded and retried on the next start; the run goes on
            state.record(cell.id, "failed", error=f"{type(error).__name__}: {error}", duration_s=round(clock() - started, 3))
            failed.append(cell.id)
            continue
        state.record(cell.id, "done", duration_s=round(clock() - started, 3), **outcome)
        ran.append(cell.id)
    return ran, resumed, failed
