# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
"""Self-test of scripts/ci/check-workflows.py: the narrow exceptions of the policy.
- pull_request_target for cla.yml: the real cla.yml must pass; every change that could fetch or run pull request code with the
  repository's privileges must fail, and no other workflow may use pull_request_target.
- id-token: write in the test stage of release.yml (the keyless signature of SHA256SUMS.txt, also in dry runs): the real release.yml
  must pass; any other write permission, another or no environment, a stored secret, signing nothing or without verifying, id-token in
  another job or at the top level must fail (and so must a publishing job without the publishing decision).
- actions: write for rerun-capacity.yml: the real workflow must pass; another trigger (push, pull_request, workflow_run), another write
  scope, no main guard, a secret, another run step or action, persisted credentials, another runner or job must fail; and a write scope
  in a workflow without a WRITE_SCOPES entry (ci.yml) must fail.
- docs-screenshots.yml writes to no repository: the real workflow must pass; another trigger, any write scope, missing permissions, a push,
  a token, a secret, a pull request reference or persisted credentials must fail.
Usage: python3 scripts/ci/test-check-workflows.py"""
import pathlib
import subprocess
import sys
import tempfile

here = pathlib.Path(__file__).resolve().parent
check = here / "check-workflows.py"
cla = (here.parent.parent / ".github" / "workflows" / "cla.yml").read_text(encoding="utf-8").replace("\r\n", "\n")
release = (here.parent.parent / ".github" / "workflows" / "release.yml").read_text(encoding="utf-8").replace("\r\n", "\n")
step = "      - name: Contributor Copyright Assignment Agreement\n"


def passes(files):
    with tempfile.TemporaryDirectory() as folder:
        for name, text in files.items():
            (pathlib.Path(folder) / name).write_text(text, encoding="utf-8")
        result = subprocess.run([sys.executable, str(check), folder], capture_output=True, text=True)
        return result.returncode == 0, result.stdout


cases = {
    "a checkout of the pull request": cla.replace(step, "      - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1\n" + step),
    "a run step": cla.replace(step, "      - run: echo hello\n" + step),
    "a reference to the pull request's head": cla.replace("lock-pullrequest-aftermerge: true", "lock-pullrequest-aftermerge: true\n          ref: ${{ github.event.pull_request.head.sha }}"),
    "contents: write": cla.replace("contents: read", "contents: write"),
    "another trigger": cla.replace("on:\n", "on:\n  push:\n"),
    "workflow_run": cla.replace("on:\n", "on:\n  workflow_run:\n    workflows: [CI]\n"),
    "a self-hosted runner": cla.replace("runs-on: ubuntu-latest", "runs-on: self-hosted"),
    "an unpinned action": cla.replace("contributor-assistant/github-action@ca4a40a7d1004f18d9960b404b97e5f30a505a08", "contributor-assistant/github-action@v2"),
    "a different action": cla.replace("contributor-assistant/github-action@", "someone-else/github-action@"),
    "a second job": cla + "  other:\n    runs-on: ubuntu-latest\n    steps:\n      - uses: contributor-assistant/github-action@ca4a40a7d1004f18d9960b404b97e5f30a505a08 # v2.6.1\n",
}


def in_signing_job(old, new):
    """release.yml with a change inside the test-stage signing job only."""
    start = release.index("\n  integrity:\n")
    end = release.index("\n  image:\n", start)
    return release[:start] + release[start:end].replace(old, new) + release[end:]


signing_permissions = "    permissions:\n      contents: read\n      id-token: write # keyless signing of SHA256SUMS.txt (OIDC); nothing else\n"
test_environment = "    environment:\n      name: test\n      deployment: false # no deployment record on the public page for the test stage\n"
release_cases = {
    "contents: write in the signing job": in_signing_job("      contents: read\n      id-token: write", "      contents: write\n      id-token: write"),
    "packages: write in the signing job": in_signing_job(signing_permissions, signing_permissions + "      packages: write\n"),
    "actions: write in the signing job": in_signing_job(signing_permissions, signing_permissions + "      actions: write\n"),
    "the signing job without the environment test": in_signing_job(test_environment + signing_permissions, signing_permissions),
    "the signing job in another environment": in_signing_job(test_environment, "    environment:\n      name: staging\n"),
    "a stored secret in the signing job": in_signing_job("        run: cosign sign-blob", "        env:\n          EXTRA: ${{ secrets.SOMETHING }}\n        run: cosign sign-blob"),
    "a signing job that does not verify": in_signing_job("verify-blob", "verify-nothing"),
    "id-token without signing": in_signing_job("cosign sign-blob", "cosign version"),
    "id-token in another test-stage job": release.replace(
        "    needs: [plan, archives, cli-tool]\n    runs-on: ubuntu-latest\n",
        "    needs: [plan, archives, cli-tool]\n    runs-on: ubuntu-latest\n    permissions:\n      contents: read\n      id-token: write\n", 1),
    "a top-level write permission": release.replace("permissions:\n  contents: read\n\nconcurrency:", "permissions:\n  contents: read\n  id-token: write\n\nconcurrency:", 1),
    "a publishing job without the publish condition": release.replace(
        "if: needs.plan.outputs.action == 'prerelease' && needs.plan.outputs.publish == 'true'", "if: needs.plan.outputs.action == 'prerelease'", 1),
}
failures = []
ok, output = passes({"release.yml": release})
if not ok:
    failures.append(f"the real release.yml must pass:\n{output}")
for label, text in release_cases.items():
    if text == release:
        failures.append(f"case '{label}' did not change release.yml (the test is out of date)")
    elif passes({"release.yml": text})[0]:
        failures.append(f"release.yml with {label} must fail")
ok, output = passes({"cla.yml": cla})
if not ok:
    failures.append(f"the real cla.yml must pass:\n{output}")
for label, text in cases.items():
    if text == cla:
        failures.append(f"case '{label}' did not change cla.yml (the test is out of date)")
    elif passes({"cla.yml": text})[0]:
        failures.append(f"cla.yml with {label} must fail")
if passes({"other.yml": cla})[0]:
    failures.append("a workflow other than cla.yml must not use pull_request_target")
workflows = here.parent.parent / ".github" / "workflows"
pages = (workflows / "docs-site.yml").read_text(encoding="utf-8")
gpu = (workflows / "gpu-platforms.yml").read_text(encoding="utf-8")
pages_cases = {
    "write in the build job": pages.replace("      pages: read", "      pages: write"),
    "write at workflow level": pages.replace("  contents: read", "  pages: write", 1),
    "extra deploy permission": pages.replace("      pages: write", "      contents: write\n      pages: write"),
    "another environment": pages.replace("name: github-pages", "name: staging"),
    "no source check": pages.replace(" && needs.build.outputs.pages_ready == 'true'", ""),
    "another branch": pages.replace("refs/heads/main", "refs/heads/topic"),
    "another deploy step": pages + "      - run: echo extra\n",
    "another deploy input": pages.replace("          timeout: ", "          artifact_name: other\n          timeout: "),
    "non-numeric deploy timeout": pages.replace("          timeout: 2400000", "          timeout: ${{ inputs.t }}"),
}
gpu_cases = {
    "hardware in the product repository": gpu.replace("github.repository != 'context-index/ContextIndex' && ", ""),
    "public hardware caller": gpu.replace("github.event.repository.private == true && ", ""),
    "any repository owner": gpu.replace("github.repository_owner == 'context-index' && ", ""),
    "automatic hardware run": gpu.replace("github.event_name == 'workflow_dispatch' && ", ""),
    "hardware on any ref": gpu.replace("github.ref == 'refs/heads/main' && ", ""),
    "self-hosted platform matrix": gpu.replace("os: [ubuntu-24.04, macos-15]", "os: [self-hosted, macos-15]"),
    "unexpected hardware job": gpu.replace("  hardware-chat:\n", "  other:\n"),
}
rerun = (workflows / "rerun-capacity.yml").read_text(encoding="utf-8").replace("\r\n", "\n")
rerun_cases = {
    "a push trigger": rerun.replace("on:\n", "on:\n  push:\n"),
    "a pull_request trigger": rerun.replace("on:\n", "on:\n  pull_request:\n"),
    "workflow_run": rerun.replace("on:\n", "on:\n  workflow_run:\n    workflows: [CI]\n"),
    "a top-level write permission": rerun.replace("permissions:\n  contents: read\n", "permissions:\n  contents: read\n  actions: write\n", 1),
    "contents: write": rerun.replace("      contents: read\n      actions: write", "      contents: write\n      actions: write"),
    "another write scope": rerun.replace("      actions: write", "      actions: write\n      pull-requests: write"),
    "no main guard": rerun.replace(" && github.ref == 'refs/heads/main'", ""),
    "a guard that admits other refs": rerun.replace("github.ref == 'refs/heads/main'", "github.ref == 'refs/heads/main' || true"),
    "a stored secret": rerun.replace("${{ github.token }}", "${{ secrets.ADMIN_TOKEN }}"),
    "another run step": rerun.replace("        run: python3 scripts/ci/rerun-capacity.py $DRY_RUN", "        run: bash -c \"$SCRIPT\""),
    "a second run step": rerun + "      - run: echo more\n",
    "persisted credentials": rerun.replace("persist-credentials: false", "persist-credentials: true"),
    "another action": rerun.replace("      - uses: actions/checkout@", "      - uses: someone/action@3d3c42e5aac5ba805825da76410c181273ba90b1 # v1\n      - uses: actions/checkout@"),
    "a pull request reference": rerun.replace("GH_REPO: ${{ github.repository }}", "GH_REPO: ${{ github.event.pull_request.head.repo.full_name }}"),
    "a self-hosted runner": rerun.replace("runs-on: ubuntu-latest", "runs-on: macos-latest"),
    "a second job": rerun + "  other:\n    runs-on: ubuntu-latest\n    steps:\n      - run: echo\n",
}
shots = (workflows / "docs-screenshots.yml").read_text(encoding="utf-8").replace("\r\n", "\n")
shots_cases = {
    "a push trigger": shots.replace("on:\n", "on:\n  push:\n", 1),
    "a pull_request trigger": shots.replace("on:\n", "on:\n  pull_request:\n", 1),
    "a top-level write permission": shots.replace("permissions:\n  contents: read\n", "permissions:\n  contents: write\n", 1),
    "a write scope in a job": shots.replace("    runs-on: windows-latest\n", "    runs-on: windows-latest\n    permissions:\n      contents: write\n", 1),
    "all write scopes in a job": shots.replace("    runs-on: windows-latest\n", "    runs-on: windows-latest\n    permissions: write-all\n", 1),
    "no top-level permissions": shots.replace("permissions:\n  contents: read\n", "", 1),
    "a stored secret": shots.replace("IN_IDS: ", "IN_TOKEN: ${{ secrets.ADMIN_TOKEN }}\n          IN_IDS: ", 1),
    "a token": shots.replace("IN_IDS: ", "IN_TOKEN: ${{ github.token }}\n          IN_IDS: ", 1),
    "a pull request reference": shots.replace("IN_IDS: ", "IN_HEAD: ${{ github.event.pull_request.head.sha }}\n          IN_IDS: ", 1),
    "persisted credentials": shots.replace("persist-credentials: false", "persist-credentials: true", 1),
    "a push": shots + '      - run: git -C "$RUNNER_TEMP/images" push origin HEAD:refs/heads/docs-screenshots\n',
}
# actions: write anywhere else (WRITE_SCOPES): a workflow without an entry may hold no write scope at all.
ci = (workflows / "ci.yml").read_text(encoding="utf-8").replace("\r\n", "\n")
if passes({"ci.yml": ci.replace("permissions:\n  contents: read\n", "permissions:\n  contents: read\n  actions: write\n", 1)})[0]:
    failures.append("ci.yml with actions: write must fail")
if passes({"other.yml": rerun})[0]:
    failures.append("the exception for rerun-capacity.yml must be scoped to that workflow")
extra_checks = 2
for name, original, mutations in [("docs-site.yml", pages, pages_cases), ("gpu-platforms.yml", gpu, gpu_cases),
                                  ("rerun-capacity.yml", rerun, rerun_cases), ("docs-screenshots.yml", shots, shots_cases)]:
    extra_checks += 2 + len(mutations)
    ok, output = passes({name: original})
    if not ok:
        failures.append(f"the real {name} must pass:\n{output}")
    # docs-screenshots.yml holds no write scope: there is no exception to scope.
    if name != "docs-screenshots.yml" and passes({"other.yml": original})[0]:
        failures.append(f"the exception for {name} must be scoped to that workflow")
    for label, modified in mutations.items():
        if modified == original or passes({name: modified})[0]:
            failures.append(f"{name}: case '{label}' must change the workflow and be rejected")
for failure in failures:
    print("FAIL:", failure)
if failures:
    sys.exit(1)
print(f"workflow policy self-test OK ({len(cases) + 2 + len(release_cases) + 1 + extra_checks} cases)")
