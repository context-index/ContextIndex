# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
"""Evaluates `dotnet list package --vulnerable --include-transitive --format json`: exit 1 on High/Critical findings."""
import json
import sys

report = json.load(open(sys.argv[1], encoding="utf-8-sig"))
findings = set()
for project in report.get("projects", []):
    for framework in project.get("frameworks", []):
        for package in framework.get("topLevelPackages", []) + framework.get("transitivePackages", []):
            for vulnerability in package.get("vulnerabilities", []):
                findings.add((vulnerability.get("severity", "Unknown"), package["id"], package.get("resolvedVersion", "?"),
                              vulnerability.get("advisoryurl", "")))
blocking = {f for f in findings if f[0] in ("High", "Critical")}
for finding in sorted(findings):
    severity, package, version, url = finding
    print(f"{'ERROR' if finding in blocking else 'warning'}: {package} {version}: {severity} {url}")
if blocking:
    sys.exit(f"{len(blocking)} High/Critical vulnerable package(s); update or pin them in Directory.Packages.props.")
print(f"No High/Critical vulnerable packages ({len(findings)} lower-severity finding(s)).")
