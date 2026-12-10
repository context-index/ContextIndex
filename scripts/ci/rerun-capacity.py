# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Reruns the jobs of CI and release runs that GitHub cancelled because no hosted runner picked them up (macOS arm64 capacity:
"The job was not acquired by Runner of type hosted even after multiple attempts"). Started by .github/workflows/rerun-capacity.yml.

A run is rerun (POST .../rerun-failed-jobs: its cancelled jobs and the jobs that depend on them) only when ALL of these hold:
- it is a run of ci.yml or release.yml in this repository, completed within the last LOOKBACK_HOURS, started by a push, a manual run or a tag
  (never a pull request: forks never reach this script), from a branch or tag of this repository;
- its latest attempt is at most MAX_ATTEMPT - 1 (so at most MAX_ATTEMPT - 1 = 3 automatic reruns of one run);
- every job of the latest attempt that did not succeed or was skipped is cancelled, never started (no steps) and carries the
  annotation of a runner that was not acquired; at least one such job exists. A run with a real failure (a test, a build) is never
  rerun: retries would hide it.
- for ci.yml: it is the newest run of its branch and event (a newer push supersedes it).
Every decision is printed. --dry-run prints them without rerunning anything.
  rerun-capacity.py [--dry-run]            (GH_REPO=owner/name, GH_TOKEN: a token with actions: write; uses the gh CLI)
"""
import datetime
import json
import os
import subprocess
import sys

WORKFLOWS = ("ci.yml", "release.yml")
EVENTS = {"push", "workflow_dispatch"}
LOOKBACK_HOURS = 24
MAX_ATTEMPT = 4
NOT_ACQUIRED = "was not acquired by runner"
OK = {"success", "skipped", "neutral"}


def capacity_cancelled(job, annotations):
    """A job GitHub cancelled because no runner picked it up: cancelled before its first step, with the annotation saying so."""
    return (job.get("conclusion") == "cancelled" and not job.get("steps")
            and any(NOT_ACQUIRED in (a.get("message") or "").lower() for a in annotations))


def eligible(run, repo, newest_ids, now):
    """(may be rerun?, reason) from the run alone (before its jobs are read); newest_ids: the newest ci.yml run id per (branch, event)."""
    name = os.path.basename(run.get("path") or "")
    if name not in WORKFLOWS:
        return False, f"workflow {name or '?'} is not rerun"
    if run.get("status") != "completed" or run.get("conclusion") not in ("failure", "cancelled"):
        return False, f"{run.get('status')} / {run.get('conclusion')}"
    if run.get("event") not in EVENTS:
        return False, f"event {run.get('event')} is not rerun"
    if (run.get("head_repository") or {}).get("full_name") != repo or (run.get("repository") or {}).get("full_name") != repo:
        return False, "not a branch of this repository"
    updated = datetime.datetime.fromisoformat(run["updated_at"].replace("Z", "+00:00"))
    if now - updated > datetime.timedelta(hours=LOOKBACK_HOURS):
        return False, f"completed more than {LOOKBACK_HOURS} hours ago"
    attempt = int(run.get("run_attempt") or 1)
    if attempt >= MAX_ATTEMPT:
        return False, f"attempt {attempt}: no more automatic reruns (at most {MAX_ATTEMPT - 1})"
    if name == "ci.yml" and newest_ids.get((run.get("head_branch"), run.get("event"))) != run["id"]:
        return False, "a newer run of the same branch exists"
    return True, ""


def decide(run, jobs, annotations, repo, newest_ids, now):
    """(rerun?, reason) for one run; jobs of its latest attempt; annotations: {job id: [annotation]}."""
    ok, reason = eligible(run, repo, newest_ids, now)
    if not ok:
        return False, reason
    attempt = int(run.get("run_attempt") or 1)
    unsuccessful = [j for j in jobs if j.get("conclusion") not in OK]
    if not unsuccessful:
        return False, "no unsuccessful job"
    other = [j for j in unsuccessful if not capacity_cancelled(j, annotations.get(j["id"], []))]
    if other:
        return False, "real failure(s), not rerun: " + ", ".join(f"{j.get('name')} ({j.get('conclusion')})" for j in other[:5])
    return True, f"attempt {attempt}: no runner acquired for " + ", ".join(j.get("name") or "?" for j in unsuccessful)


def gh(*args):
    result = subprocess.run(["gh", "api", *args], capture_output=True, text=True, check=True)
    return json.loads(result.stdout) if result.stdout.strip() else None


def main(argv):
    dry_run = "--dry-run" in argv
    repo = os.environ["GH_REPO"]
    now = datetime.datetime.now(datetime.timezone.utc)
    since = (now - datetime.timedelta(hours=LOOKBACK_HOURS)).strftime("%Y-%m-%dT%H:%M:%SZ")
    reruns = 0
    for workflow in WORKFLOWS:
        runs = gh(f"repos/{repo}/actions/workflows/{workflow}/runs?per_page=100&created=%3E%3D{since}")["workflow_runs"]
        newest = {}
        for run in runs:
            key = (run.get("head_branch"), run.get("event"))
            if key not in newest or run["id"] > newest[key]:
                newest[key] = run["id"]
        for run in runs:
            if run.get("status") != "completed" or run.get("conclusion") not in ("failure", "cancelled"):
                continue  # successful or still running: not worth a line
            # Only ids, numbers and job names (from the workflow files) are printed: no commit titles or branch names in the log.
            label = f"{workflow} run {run['id']} attempt {run.get('run_attempt') or 1}"
            ok, reason = eligible(run, repo, newest, now)
            if not ok:
                print(f"{label}: skip: {reason}")
                continue
            jobs = gh(f"repos/{repo}/actions/runs/{run['id']}/attempts/{run.get('run_attempt') or 1}/jobs?per_page=100")["jobs"]
            annotations = {job["id"]: gh(f"repos/{repo}/check-runs/{job['id']}/annotations?per_page=100") or []
                           for job in jobs if job.get("conclusion") == "cancelled" and not job.get("steps")}
            rerun, reason = decide(run, jobs, annotations, repo, newest, now)
            print(f"{label}: {'RERUN' if rerun else 'skip'}: {reason}")
            if rerun and not dry_run:
                subprocess.run(["gh", "api", "-X", "POST", f"repos/{repo}/actions/runs/{run['id']}/rerun-failed-jobs"], check=True)
                print(f"::notice title=Rerun (no runner acquired)::{label} rerun")
                reruns += 1
    print(f"{reruns} run(s) rerun" + (" (dry run: none)" if dry_run else ""))


if __name__ == "__main__":
    main(sys.argv[1:])
