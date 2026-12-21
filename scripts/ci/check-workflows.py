# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
"""Workflow policy check (no dependencies):
- every third-party action is pinned to a full commit SHA with a version comment, and every workflow declares top-level permissions;
- no workflow runs on self-hosted runners (the repository is public: code from pull requests must never reach a machine that keeps state);
- no workflow uses the privileged triggers pull_request_target or workflow_run (they run fork code with the base repository's token),
  with one narrow exception: cla.yml (the contributor agreement check) may use pull_request_target as long as it never fetches or
  runs code from the pull request: triggers issue_comment/pull_request_target only, one job on ubuntu-latest with exactly one step
  (contributor-assistant/github-action pinned to a commit SHA), no actions/checkout, no run steps, no reference to the pull
  request's head, no contents write (docs/RELEASING.md, "Contributor agreement check");
- only the guarded docs-site.yml Pages deployment may request pages and id-token write outside release.yml;
- every other workflow may hold only the write scopes listed for it in WRITE_SCOPES (none for the rest);
- rerun-capacity.yml (reruns the jobs no hosted runner picked up) may hold actions: write only while it runs the default branch's code
  and nothing else: triggers schedule/workflow_dispatch only, one job on ubuntu-latest guarded by the main ref, no stored secrets, no
  reference to a pull request, checkout without persisted credentials, and its only run step is scripts/ci/rerun-capacity.py;
- docs-screenshots.yml (the documentation screenshots) may hold contents: write only in its job merge, which pushes images to the
  screenshot branches and nothing else: started by hand only, top-level permissions read-only, no stored secrets, no reference to a
  pull request, every checkout without persisted credentials, pushes only to the branches of DOCS_SCREENSHOT_BRANCHES;
- release.yml may hold write permissions, it is started only by tags and manual runs (never by branches or pull requests), its
  top-level permissions are read-only, and each of its jobs with write permissions runs in a protected environment (prerelease or
  release), only when publishing was decided. One narrow exception: a job whose only write permission is id-token (the OIDC token for a
  keyless Sigstore signature) may run in the test stage, also in a dry run, when it runs in the environment test (whose deployment rules
  admit only main, release/* and v*), uses no stored secrets and verifies what it signs (cosign verify-blob) (docs/RELEASING.md,
  "Security of the pipeline").
Usage: python3 scripts/ci/check-workflows.py [.github/workflows]"""
import pathlib
import re
import sys

root = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".github/workflows")
errors = []
uses = re.compile(r"^\s*(?:-\s*)?uses:\s*([^\s#]+)\s*(#.*)?$")
write = re.compile(r"(packages|attestations|id-token|contents):\s*write")
# Every permission scope GitHub knows; any of them set to write counts (the four above are the ones the pipeline uses).
any_write = re.compile(r"^\s*([a-z-]+):\s*write\b", re.MULTILINE)


def jobs_of(text):
    """Splits the 'jobs:' section into {job id: text of the job} (jobs are indented by two spaces)."""
    section = text.split("\njobs:\n", 1)
    if len(section) < 2:
        return {}
    parts = re.split(r"^  ([A-Za-z_][\w-]*):[ \t]*$", section[1], flags=re.MULTILINE)
    return {parts[i]: parts[i + 1] for i in range(1, len(parts) - 1, 2)}


CLA_ACTION = re.compile(r"contributor-assistant/github-action@[0-9a-f]{40}")
# The write scopes a workflow outside release.yml and docs-site.yml may request (each checked further where noted).
WRITE_SCOPES = {
    "cla.yml": {"actions", "pull-requests", "statuses"},  # cla_exception_problems
    "codeql.yml": {"security-events"},
    "mirror.yml": {"actions", "issues"},  # the dispatch relay to main; the mirror secrets live in the environment "mirror"
    "rerun-capacity.yml": {"actions"},  # rerun_capacity_problems
    "docs-screenshots.yml": {"contents"},  # docs_screenshots_problems
}
# The only branches docs-screenshots.yml may push to (the screenshot branch and the trial branch).
DOCS_SCREENSHOT_BRANCHES = {"docs-screenshots", "maintainer/docs-screenshots-trial"}


def docs_screenshots_problems(code):
    """Why docs-screenshots.yml may not hold contents: write (empty list: only its merge job, only for the screenshot branches)."""
    problems = []
    head, _, body = code.partition("\njobs:\n")
    trigger = head.split("\npermissions:", 1)[0]
    events = set(re.findall(r"^  ([A-Za-z_]+):", trigger.split("\non:", 1)[-1], re.MULTILINE))
    if events != {"workflow_dispatch"}:
        problems.append(f"only the trigger workflow_dispatch is allowed, found {sorted(events)}")
    if any_write.search(head):
        problems.append("its top-level permissions must be read-only")
    for job, text in jobs_of(code).items():
        scopes = set(any_write.findall(text))
        if job == "merge" and scopes != {"contents"}:
            problems.append("the job merge may hold contents: write and nothing else")
        if job != "merge" and scopes:
            problems.append(f"job '{job}' may not hold write permissions")
    if "secrets." in code:
        problems.append("it must not use stored secrets")
    if re.search(r"pull_request|github\.head_ref|merge_commit_sha", code):
        problems.append("it must not reference pull requests")
    if len(re.findall(r"uses: actions/checkout@", code)) != code.count("persist-credentials: false"):
        problems.append("every checkout must set persist-credentials: false")
    merge = jobs_of(code).get("merge", "")
    branches = set(re.findall(r"\bbranch=([^\s;\"']+)", merge))
    if not branches or not branches <= DOCS_SCREENSHOT_BRANCHES:
        problems.append(f"the job merge may push only to {sorted(DOCS_SCREENSHOT_BRANCHES)}")
    if any(ref != '"HEAD:refs/heads/$branch"' for ref in re.findall(r'"HEAD:[^"]*"', merge)) or "git push" in re.sub(r"push -q \"\$url\" \"HEAD:refs/heads/\$branch\"", "", merge):
        problems.append("the job merge may only push HEAD to the chosen screenshot branch")
    return problems


def rerun_capacity_problems(code):
    """Why rerun-capacity.yml may not hold actions: write (empty list: it runs only the default branch's own script)."""
    problems = []
    head, _, body = code.partition("\njobs:\n")
    trigger = head.split("\npermissions:", 1)[0]
    events = set(re.findall(r"^  ([A-Za-z_]+):", trigger.split("\non:", 1)[-1], re.MULTILINE))
    if not events or not events <= {"schedule", "workflow_dispatch"}:
        problems.append(f"only the triggers schedule and workflow_dispatch are allowed, found {sorted(events)}")
    if any_write.search(head):
        problems.append("its top-level permissions must be read-only")
    jobs = jobs_of(code)
    if len(jobs) != 1:
        problems.append("it must have exactly one job")
    for job, text in jobs.items():
        if set(any_write.findall(text)) != {"actions"}:
            problems.append(f"job '{job}' may hold actions: write and nothing else")
        guard = re.search(r"^    if: (.*)$", text, re.MULTILINE)
        if not guard or "github.ref == 'refs/heads/main'" not in guard.group(1) or "||" in guard.group(1):
            problems.append(f"job '{job}' must run only on refs/heads/main")
    if any(value.strip() != "ubuntu-latest" for value in re.findall(r"^\s*runs-on:(.*)$", code, re.MULTILINE)):
        problems.append("it must run on ubuntu-latest")
    if "secrets." in code:
        problems.append("it must not use stored secrets")
    if re.search(r"pull_request|github\.head_ref|merge_commit_sha", code):
        problems.append("it must not reference pull requests")
    runs = re.findall(r"^\s*(?:-\s*)?run:\s*(.*)$", code, re.MULTILINE)
    if runs != ["python3 scripts/ci/rerun-capacity.py $DRY_RUN"]:
        problems.append("its only run step must be python3 scripts/ci/rerun-capacity.py $DRY_RUN")
    actions = [m.group(1) for m in (uses.match(line) for line in code.splitlines()) if m]
    if any(not a.startswith("actions/checkout@") for a in actions) or "persist-credentials: false" not in code:
        problems.append("its only action is actions/checkout with persist-credentials: false")
    return problems


def check_pages(code):
    """Allow Pages credentials only in the guarded deployment job from public upstream main."""
    jobs = jobs_of(code)
    if any_write.search(code.split("\njobs:\n", 1)[0]):
        errors.append("docs-site.yml: top-level permissions must be read-only")
    for job, body in jobs.items():
        scopes = set(any_write.findall(body))
        if not scopes:
            continue
        guard = ("github.repository == 'context-index/ContextIndex' && github.event.repository.private == false"
                 " && github.ref == 'refs/heads/main' && needs.build.outputs.pages_ready == 'true'")
        steps = body.partition("\n    steps:\n")[2].strip()
        if (job != "deploy" or scopes != {"pages", "id-token"}
                or f"    if: {guard}" not in body.splitlines()
                or not re.search(r"^    environment:\n      name: github-pages$", body, re.MULTILINE)
                # The single deploy step; its only allowed input is a numeric timeout (the whole site takes Pages more than 10 minutes).
                or not re.fullmatch(r"- id: deployment\n        uses: actions/deploy-pages@[0-9a-f]{40} +# v[^\n]+"
                                    r"(\n        with:\n          timeout: \d+(?: +# [^\n]*)?)?", steps)):
            errors.append(f"docs-site.yml: job '{job}' may only deploy the Pages artifact from public upstream main")


def check_runners(name, code):
    # The product repository always uses hosted runners. Only a private caller can supply its own GPU.
    if name == "gpu-platforms.yml":
        gate = ("github.repository != 'context-index/ContextIndex' && github.repository_owner == 'context-index' && "
                "github.event.repository.private == true && github.event_name == 'workflow_dispatch' && "
                "github.ref == 'refs/heads/main' && inputs.gpu_runner != ''")
        for job, extra, labels in [
            ("hardware-embeddings", " && inputs.verify_linux_embeddings", '[self-hosted, linux, "${{ inputs.gpu_runner }}"]'),
            ("hardware-chat", "", '[self-hosted, "${{ inputs.gpu_runner }}"]'),
        ]:
            guarded = f"\n  {job}:\n    if: {gate}{extra}\n    runs-on: {labels}\n"
            if code.count(guarded) != 1:
                errors.append(f"{name}: {job} requires a manual run on private main with a named runner")
            code = code.replace(guarded, "\n")
    if "self-hosted" in code:
        errors.append(f"{name}: self-hosted runners are not allowed on the public repository")


def cla_exception_problems(name, code):
    """Why a workflow may NOT use pull_request_target (empty list: the narrow cla.yml exception applies).
    The exception holds only while the workflow can never fetch or execute code from the pull request."""
    if name != "cla.yml":
        return ["only cla.yml may use it (contributor agreement check)"]
    problems = []
    trigger = code.split("\npermissions:", 1)[0]
    events = set(re.findall(r"^  ([A-Za-z_]+):", trigger.split("\non:", 1)[-1], re.MULTILINE))
    if not events <= {"issue_comment", "pull_request_target"}:
        problems.append(f"only the triggers issue_comment and pull_request_target are allowed, found {sorted(events)}")
    if "actions/checkout" in code:
        problems.append("it must not use actions/checkout")
    if re.search(r"^\s*(?:-\s*)?run:", code, re.MULTILINE):
        problems.append("it must not have run steps")
    if re.search(r"github\.(event\.pull_request\.head|head_ref)|merge_commit_sha", code):
        problems.append("it must not reference the pull request's head")
    if re.search(r"contents:\s*write", code):
        problems.append("it must not have contents: write")
    if len(jobs_of(code)) != 1:
        problems.append("it must have exactly one job")
    if any(value.strip() != "ubuntu-latest" for value in re.findall(r"^\s*runs-on:(.*)$", code, re.MULTILINE)):
        problems.append("it must run on ubuntu-latest")
    steps = re.findall(r"^\s*-\s+(?:name|uses|run|id|if|with|env):", code, re.MULTILINE)
    actions = [m.group(1) for m in (uses.match(line) for line in code.splitlines()) if m]
    if len(steps) != 1 or len(actions) != 1 or not CLA_ACTION.fullmatch(actions[0]):
        problems.append("it must have exactly one step: contributor-assistant/github-action pinned to a commit SHA")
    return problems


for workflow in sorted(root.glob("*.y*ml")):
    text = workflow.read_text(encoding="utf-8")
    code = "\n".join(line for line in text.splitlines() if not line.lstrip().startswith("#"))
    if not re.search(r"^permissions:", text, re.MULTILINE):
        errors.append(f"{workflow.name}: no top-level 'permissions:' (default token permissions are too broad)")
    for number, line in enumerate(text.splitlines(), 1):
        match = uses.match(line)
        if not match:
            continue
        target, comment = match.group(1), match.group(2)
        if target.startswith("./"):
            continue  # local reusable workflow
        if not re.fullmatch(r"[\w.-]+/[\w./-]+@[0-9a-f]{40}", target):
            errors.append(f"{workflow.name}:{number}: '{target}' is not pinned to a full commit SHA")
        elif not comment or not re.search(r"v\d", comment):
            errors.append(f"{workflow.name}:{number}: pinned action without a '# vX.Y.Z' comment")
    check_runners(workflow.name, code)
    if re.search(r"\bworkflow_run\b", code):
        errors.append(f"{workflow.name}: workflow_run runs untrusted code with privileges and is not allowed")
    if re.search(r"\bpull_request_target\b", code):
        for problem in cla_exception_problems(workflow.name, code):
            errors.append(f"{workflow.name}: pull_request_target runs with the repository's privileges; {problem}")
    if workflow.name == "docs-site.yml":
        check_pages(code)
    elif workflow.name == "docs-screenshots.yml":
        for problem in docs_screenshots_problems(code):
            errors.append(f"docs-screenshots.yml: holds contents: write; {problem}")
    elif workflow.name != "release.yml" and write.search(code):
        errors.append(f"{workflow.name}: write permissions outside release.yml")
    if workflow.name not in ("release.yml", "docs-site.yml"):
        extra = set(any_write.findall(code)) - WRITE_SCOPES.get(workflow.name, set())
        if extra:
            errors.append(f"{workflow.name}: write permissions {sorted(extra)} are not allowed for this workflow (WRITE_SCOPES)")
    if workflow.name == "rerun-capacity.yml":
        for problem in rerun_capacity_problems(code):
            errors.append(f"rerun-capacity.yml: holds actions: write; {problem}")
    if workflow.name == "release.yml":
        trigger = code.split("\npermissions:", 1)[0]
        if re.search(r"^\s+(branches|branches-ignore|pull_request)\b", trigger, re.MULTILINE) or "pull_request" in trigger:
            errors.append("release.yml: must only run for tags and manual dispatch")
        if "vars.RELEASE_PUBLISHING_ENABLED" not in code:
            errors.append("release.yml: publishing must require the repository variable RELEASE_PUBLISHING_ENABLED")
        if any_write.search(code.split("\njobs:\n", 1)[0]):
            errors.append("release.yml: top-level permissions must be read-only (each job requests what it needs)")
        jobs = jobs_of(code)
        if not jobs:
            errors.append("release.yml: no jobs found")
        for job, body in jobs.items():
            scopes = set(any_write.findall(body))
            if not scopes:
                continue
            if scopes == {"id-token"} and re.search(r"environment:\s*\n\s+name:\s*test\s*$|environment:\s*test\s*$", body, re.MULTILINE):
                # The test-stage signing job: keyless signature of the checksum file, also in dry runs; it publishes nothing.
                if "secrets." in body:
                    errors.append(f"release.yml: job '{job}' signs in the test stage and must not use stored secrets")
                if not re.search(r"cosign sign-blob", body):
                    errors.append(f"release.yml: job '{job}' holds id-token: write in the test stage but signs nothing (cosign sign-blob)")
                if not re.search(r"cosign verify-blob|scripts/release/sigstore\.sh verify-blob", body):
                    errors.append(f"release.yml: job '{job}' signs in the test stage but does not verify the signature (cosign verify-blob)")
                continue
            if not re.search(r"environment:\s*\n\s+name:\s*(prerelease|release)\s*$|environment:\s*(prerelease|release)\s*$", body, re.MULTILINE):
                errors.append(f"release.yml: job '{job}' has write permissions outside the protected environments prerelease/release")
            if "needs.plan.outputs.publish == 'true'" not in body:
                errors.append(f"release.yml: job '{job}' has write permissions but does not require needs.plan.outputs.publish == 'true'")
for error in errors:
    print("ERROR:", error)
if errors:
    sys.exit(1)
print(f"{len(list(root.glob('*.y*ml')))} workflows OK")
