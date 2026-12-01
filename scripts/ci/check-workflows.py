# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Workflow policy check (no dependencies):
- every third-party action is pinned to a full commit SHA with a version comment, and every workflow declares top-level permissions;
- no workflow runs on self-hosted runners (the repository is public: code from pull requests must never reach a machine that keeps state);
- no workflow uses the privileged triggers pull_request_target or workflow_run (they run fork code with the base repository's token),
  with one narrow exception: cla.yml (the contributor agreement check) may use pull_request_target as long as it never fetches or
  runs code from the pull request: triggers issue_comment/pull_request_target only, one job on ubuntu-latest with exactly one step
  (contributor-assistant/github-action pinned to a commit SHA), no actions/checkout, no run steps, no reference to the pull
  request's head, no contents write (docs/RELEASING.md, "Contributor agreement check");
- the docs-site.yml deployment on public main may request Pages and OIDC write permissions for the pinned Pages deploy action;
- release.yml is started only by tags and manual runs (never by branches or pull requests), its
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


def check_pages(code):
    """Allow Pages credentials only in the public-main deployment, with no checkout or shell steps."""
    jobs = jobs_of(code)
    deploy = jobs.get("deploy", "")
    header = code.split("\njobs:\n", 1)[0]
    if not re.search(r"^permissions:\n  contents: read\s*\n(?:\S|$)", header, re.MULTILINE):
        errors.append("docs-site.yml: default permissions must be contents: read")
    for job, body in jobs.items():
        if job != "deploy" and re.search(r"^    permissions:", body, re.MULTILINE):
            errors.append(f"docs-site.yml: job '{job}' must be read-only")
    # Match the complete privileged job. A future action upgrade can change its SHA without changing this rule.
    expected = (
        r"    name: Deploy to GitHub Pages\n"
        r"    needs: build\n"
        r"    if: github\.event\.repository\.private == false && github\.ref == 'refs/heads/main'\n"
        r"    runs-on: ubuntu-latest\n"
        r"    timeout-minutes: \d+\n"
        r"    permissions:\n      pages: write\n      id-token: write\n"
        r"    environment:\n      name: github-pages\n"
        r"      url: \$\{\{ steps\.deployment\.outputs\.page_url \}\}\n"
        r"    steps:\n      - id: deployment\n"
        r"        uses: actions/deploy-pages@[a-f0-9]{40} +# v[^\n]+"
    )
    if not re.fullmatch(expected, deploy.strip("\n")):
        errors.append("docs-site.yml: expected the gated, single-action github-pages deployment")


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
    elif workflow.name != "release.yml" and write.search(code):
        errors.append(f"{workflow.name}: write permissions outside release.yml")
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
