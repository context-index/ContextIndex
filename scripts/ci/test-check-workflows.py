"""Self-test of scripts/ci/check-workflows.py: the narrow pull_request_target exception for cla.yml.
The real cla.yml must pass; every change that could fetch or run pull request code with the repository's privileges must fail,
and no other workflow may use pull_request_target.
Usage: python3 scripts/ci/test-check-workflows.py"""
import pathlib
import subprocess
import sys
import tempfile

here = pathlib.Path(__file__).resolve().parent
check = here / "check-workflows.py"
cla = (here.parent.parent / ".github" / "workflows" / "cla.yml").read_text(encoding="utf-8").replace("\r\n", "\n")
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
failures = []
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
print(f"workflow policy self-test OK ({len(cases) + 2} cases)")
