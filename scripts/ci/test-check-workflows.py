# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Self-test of scripts/ci/check-workflows.py: the narrow exceptions of the policy.
- pull_request_target for cla.yml: the real cla.yml must pass; every change that could fetch or run pull request code with the
  repository's privileges must fail, and no other workflow may use pull_request_target.
- id-token: write in the test stage of release.yml (the keyless signature of SHA256SUMS.txt, also in dry runs): the real release.yml
  must pass; any other write permission, another or no environment, a stored secret, signing nothing or without verifying, id-token in
  another job or at the top level must fail (and so must a publishing job without the publishing decision).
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
test_environment = "    environment:\n      name: test\n"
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
pages = (here.parent.parent / ".github/workflows/docs-site.yml").read_text(encoding="utf-8")
pages_cases = {
    "write in the build job": pages.replace("      pages: read", "      pages: write"),
    "write at workflow level": pages.replace("  contents: read", "  pages: write", 1),
    "extra deploy permission": pages.replace("      pages: write", "      contents: write\n      pages: write"),
    "another environment": pages.replace("name: github-pages", "name: staging"),
    "no source check": pages.replace(" && needs.build.outputs.pages_ready == 'true'", ""),
    "another branch": pages.replace("refs/heads/main", "refs/heads/topic"),
    "another deploy step": pages + "      - run: echo extra\n",
}
if not passes({"docs-site.yml": pages})[0]:
    failures.append("the real docs-site.yml must pass")
for label, modified in pages_cases.items():
    if modified == pages or passes({"docs-site.yml": modified})[0]:
        failures.append(f"docs-site.yml must reject {label}")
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
for failure in failures:
    print("FAIL:", failure)
if failures:
    sys.exit(1)
print(f"workflow policy self-test OK ({len(cases) + 2 + len(release_cases) + 1 + len(pages_cases) + 1} cases)")
