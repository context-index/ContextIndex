"""Workflow policy check (no dependencies):
- every third-party action is pinned to a full commit SHA with a version comment, and every workflow declares top-level permissions;
- no workflow runs on self-hosted runners (the repository is public: code from pull requests must never reach a machine that keeps state);
- no workflow uses the privileged triggers pull_request_target or workflow_run (they run fork code with the base repository's token);
- only release.yml may hold write permissions, it is started only by tags and manual runs (never by branches or pull requests), and
  each of its jobs with write permissions runs in a protected environment (prerelease or release), only when publishing was decided.
Usage: python3 scripts/ci/check-workflows.py [.github/workflows]"""
import pathlib
import re
import sys

root = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".github/workflows")
errors = []
uses = re.compile(r"^\s*(?:-\s*)?uses:\s*([^\s#]+)\s*(#.*)?$")
write = re.compile(r"(packages|attestations|id-token|contents):\s*write")


def jobs_of(text):
    """Splits the 'jobs:' section into {job id: text of the job} (jobs are indented by two spaces)."""
    section = text.split("\njobs:\n", 1)
    if len(section) < 2:
        return {}
    parts = re.split(r"^  ([A-Za-z_][\w-]*):[ \t]*$", section[1], flags=re.MULTILINE)
    return {parts[i]: parts[i + 1] for i in range(1, len(parts) - 1, 2)}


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
    if re.search(r"self-hosted", code):
        errors.append(f"{workflow.name}: self-hosted runners are not allowed on the public repository (docs/RELEASING.md)")
    if re.search(r"\b(pull_request_target|workflow_run)\b", code):
        errors.append(f"{workflow.name}: pull_request_target/workflow_run run untrusted code with privileges and are not allowed")
    if workflow.name != "release.yml" and write.search(code):
        errors.append(f"{workflow.name}: write permissions outside release.yml")
    if workflow.name == "release.yml":
        trigger = code.split("\npermissions:", 1)[0]
        if re.search(r"^\s+(branches|branches-ignore|pull_request)\b", trigger, re.MULTILINE) or "pull_request" in trigger:
            errors.append("release.yml: must only run for tags and manual dispatch")
        if "vars.RELEASE_PUBLISHING_ENABLED" not in code:
            errors.append("release.yml: publishing must require the repository variable RELEASE_PUBLISHING_ENABLED")
        jobs = jobs_of(code)
        if not jobs:
            errors.append("release.yml: no jobs found")
        for job, body in jobs.items():
            if not write.search(body):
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
