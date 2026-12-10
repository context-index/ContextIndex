# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Self-test of scripts/ci/rerun-capacity.py: only runs whose every unsuccessful job was cancelled because no runner was acquired are
rerun, at most three times, never pull requests, forks, other workflows, old runs or runs with a real failure.
Usage: python3 scripts/ci/test-rerun-capacity.py"""
import datetime
import importlib.util
import pathlib
import sys

spec = importlib.util.spec_from_file_location("rerun_capacity", pathlib.Path(__file__).resolve().parent / "rerun-capacity.py")
rerun = importlib.util.module_from_spec(spec)
spec.loader.exec_module(rerun)

REPO = "context-index/ContextIndex"
NOW = datetime.datetime(2026, 12, 10, 16, 30, tzinfo=datetime.timezone.utc)
NOT_ACQUIRED = [{"annotation_level": "failure", "message": "The job was not acquired by Runner of type hosted even after multiple attempts"},
                {"annotation_level": "notice", "message": "Due to capacity constraints, jobs targeting macOS arm64 runners may experience longer queue times."}]


def run(**changes):
    value = {"id": 100, "path": ".github/workflows/release.yml", "status": "completed", "conclusion": "failure", "event": "workflow_dispatch",
             "head_branch": "main", "run_attempt": 1, "updated_at": "2026-12-10T15:26:40Z",
             "head_repository": {"full_name": REPO}, "repository": {"full_name": REPO}}
    value.update(changes)
    return value


ok_job = {"id": 1, "name": "Test · archive linux-x64", "conclusion": "success", "steps": [{"name": "Build"}]}
skipped_job = {"id": 2, "name": "Test · SBOMs of the archives", "conclusion": "skipped", "steps": []}
mac_job = {"id": 3, "name": "Test · installer pkg osx-arm64", "conclusion": "cancelled", "steps": []}
failed_job = {"id": 4, "name": "Build & test (ubuntu-latest)", "conclusion": "failure", "steps": [{"name": "Unit tests"}]}
started_mac_job = dict(mac_job, steps=[{"name": "Set up job"}])
jobs = [ok_job, skipped_job, mac_job]
annotations = {3: NOT_ACQUIRED}
newest = {("main", "push"): 200}

cases = [
    ("the release run whose macOS job got no runner", True, run(), jobs, annotations),
    ("a CI push run on main, the newest of its branch", True, run(id=200, path=".github/workflows/ci.yml", event="push"), jobs, annotations),
    ("the second automatic rerun (attempt 3)", True, run(run_attempt=3), jobs, annotations),
    ("after three reruns (attempt 4)", False, run(run_attempt=4), jobs, annotations),
    ("a real failure next to the capacity cancel", False, run(), jobs + [failed_job], annotations),
    ("a cancelled job without the annotation (superseded, cancelled by hand)", False, run(), jobs, {}),
    ("a cancelled job that had started", False, run(), [ok_job, started_mac_job], annotations),
    ("a pull request", False, run(event="pull_request"), jobs, annotations),
    ("a run of a fork", False, run(head_repository={"full_name": "someone/ContextIndex"}), jobs, annotations),
    ("another workflow", False, run(path=".github/workflows/docs-site.yml"), jobs, annotations),
    ("a run still in progress", False, run(status="in_progress", conclusion=None), jobs, annotations),
    ("a successful run", False, run(conclusion="success"), [ok_job], {}),
    ("a run older than the look-back window", False, run(updated_at="2026-12-08T10:00:00Z"), jobs, annotations),
    ("a CI run superseded by a newer push", False, run(id=150, path=".github/workflows/ci.yml", event="push"), jobs, annotations),
    ("no unsuccessful job", False, run(), [ok_job, skipped_job], {}),
]
failures = []
for label, expected, value, value_jobs, value_annotations in cases:
    decision, reason = rerun.decide(value, value_jobs, value_annotations, REPO, newest, NOW)
    if decision != expected:
        failures.append(f"{label}: expected {'rerun' if expected else 'skip'}, got {'rerun' if decision else 'skip'} ({reason})")
for failure in failures:
    print("FAIL:", failure)
if failures:
    sys.exit(1)
print(f"rerun-capacity self-test OK ({len(cases)} cases)")
