"""Workflow policy check (no dependencies): every third-party action is pinned to a full commit SHA with a version comment,
every workflow declares top-level permissions, and only release.yml (tag pushes) may hold write permissions for packages/releases.
Usage: python3 scripts/ci/check-workflows.py [.github/workflows]"""
import pathlib
import re
import sys

root = pathlib.Path(sys.argv[1] if len(sys.argv) > 1 else ".github/workflows")
errors = []
uses = re.compile(r"^\s*(?:-\s*)?uses:\s*([^\s#]+)\s*(#.*)?$")
for workflow in sorted(root.glob("*.y*ml")):
    text = workflow.read_text(encoding="utf-8")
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
    if workflow.name != "release.yml" and re.search(r"(packages|attestations|id-token):\s*write|contents:\s*write", text):
        errors.append(f"{workflow.name}: write permissions outside release.yml")
    if workflow.name == "release.yml":
        trigger = text.split("\npermissions:", 1)[0]
        if re.search(r"^\s+(branches|pull_request)", trigger, re.MULTILINE) or "pull_request" in trigger:
            errors.append("release.yml: must only run for tags and manual dispatch")
        if "vars.RELEASE_PUBLISHING_ENABLED" not in text or "environment:" not in text:
            errors.append("release.yml: publishing must require RELEASE_PUBLISHING_ENABLED and the protected environment")
for error in errors:
    print("ERROR:", error)
if errors:
    sys.exit(1)
print(f"{len(list(root.glob('*.y*ml')))} workflows OK")
