# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Checks the .NET tool packages of the CLI or the client agent (no dependencies; docs/DEPLOYMENT.md, "CLI as a .NET tool").

`dotnet pack src/ContextIndex.Cli` (and `src/ContextIndex.Agent`) writes RID-specific tool packages; osx-x64 is packed by its own
`dotnet pack -r osx-x64` (another ONNX Runtime version, Directory.Build.props):
- ContextIndex.Cli.<version>.nupkg: the pointer package (package type DotnetTool) without implementation; its DotnetToolSettings.xml
  maps every supported RID to its package;
- ContextIndex.Cli.<rid>.<version>.nupkg per RID (package type DotnetToolRidPackage): the framework-dependent CLI started with
  `dotnet contextindex.dll` (no apphost), with only that platform's native libraries (ONNX Runtime, SQLite) next to it.
--tool agent checks ContextIndex.Agent the same way: command contextindex-agent, the .NET runtime only (no ASP.NET Core), SQLite as the
only native library.

Checked: the set of packages, ids and versions, package types, the tool settings (command `contextindex`, runner, entry point, RID map),
the runtime configuration (net11.0, ASP.NET Core shared framework), the native libraries of the package's own platform (ONNX Runtime, SQLite,
the Tree-sitter runtime and the analyzer's grammars, no other grammar) and none of other platforms, no apphost, license and third-party
notices, and the nuget.org package size limit.
Usage: python3 scripts/release/check-cli-tool-packages.py <directory> <version> [--tool cli|agent]"""
import json
import pathlib
import re
import sys
import xml.etree.ElementTree as ET
import zipfile

FRAMEWORK = "net11.0"
# The Tree-sitter runtime and the grammars the analyzer loads (TreeSitterLanguages.Grammars, Directory.Build.targets); no other grammar ships.
TREE_SITTER = ["tree-sitter"] + [f"tree-sitter-{g}" for g in ("typescript", "tsx", "javascript", "python", "java", "go", "rust", "php", "ruby", "c", "cpp", "scala", "bash", "haskell", "julia")]


def tree_sitter(prefix, suffix):
    return [prefix + name + suffix for name in TREE_SITTER]


# The platforms of the release archives (docs/RELEASING.md) and the native libraries each package must carry.
CLI_NATIVE = {
    "win-x64": ["onnxruntime.dll", "onnxruntime_providers_shared.dll", "e_sqlite3.dll"] + tree_sitter("", ".dll"),
    "win-arm64": ["onnxruntime.dll", "onnxruntime_providers_shared.dll", "e_sqlite3.dll"] + tree_sitter("", ".dll"),
    "linux-x64": ["libonnxruntime.so", "libonnxruntime_providers_shared.so", "libe_sqlite3.so"] + tree_sitter("lib", ".so"),
    "linux-arm64": ["libonnxruntime.so", "libonnxruntime_providers_shared.so", "libe_sqlite3.so"] + tree_sitter("lib", ".so"),
    # ONNX Runtime 1.23.2, the last release with macOS x86_64 files (Directory.Packages.props, OnnxRuntimeOsxX64Version).
    "osx-x64": ["libonnxruntime.dylib", "libe_sqlite3.dylib"] + tree_sitter("lib", ".dylib"),
    "osx-arm64": ["libonnxruntime.dylib", "libe_sqlite3.dylib"] + tree_sitter("lib", ".dylib"),
}
# The tools: package id, command, the shared framework the runtime configuration must reference, the native libraries per platform.
TOOLS = {
    "cli": {"id": "ContextIndex.Cli", "command": "contextindex", "framework": "Microsoft.AspNetCore.App", "native": CLI_NATIVE},
    "agent": {"id": "ContextIndex.Agent", "command": "contextindex-agent", "framework": "Microsoft.NETCore.App",
              "native": {rid: [("" if rid.startswith("win") else "lib") + "e_sqlite3" + {"win": ".dll", "linux": ".so", "osx": ".dylib"}[rid.split("-")[0]]]
                         for rid in CLI_NATIVE}},
}
PACKAGE_ID = TOOLS["cli"]["id"]
COMMAND = TOOLS["cli"]["command"]
SHARED_FRAMEWORK = TOOLS["cli"]["framework"]
NATIVE = TOOLS["cli"]["native"]


def select(tool):
    """Switches the module-level settings to the given tool (cli or agent)."""
    global PACKAGE_ID, COMMAND, SHARED_FRAMEWORK, NATIVE
    settings = TOOLS[tool]
    PACKAGE_ID, COMMAND, SHARED_FRAMEWORK, NATIVE = settings["id"], settings["command"], settings["framework"], settings["native"]
TREE_SITTER_FILE = re.compile(r"^(?:lib)?tree-sitter(?:-[a-z-]+)?\.(?:dll|so|dylib)$")
NATIVE_SUFFIX = re.compile(r"\.(dll|so|dylib)$")
MAX_PACKAGE_BYTES = 250 * 1024 * 1024  # nuget.org limit, should the packages ever be published there


def local(tag):
    return tag.rsplit("}", 1)[-1]


def nuspec(archive, errors, name):
    specs = [n for n in archive.namelist() if n.endswith(".nuspec") and "/" not in n]
    if len(specs) != 1:
        errors.append(f"{name}: expected one .nuspec, found {specs}")
        return {}
    root = ET.fromstring(archive.read(specs[0]))
    metadata = next((e for e in root if local(e.tag) == "metadata"), None)
    if metadata is None:
        errors.append(f"{name}: .nuspec without metadata")
        return {}
    values = {local(e.tag): (e.text or "").strip() for e in metadata}
    values["packageTypes"] = [t.get("name") for e in metadata if local(e.tag) == "packageTypes" for t in e]
    return values


def tool_settings(archive, path, errors, name):
    if path not in archive.namelist():
        errors.append(f"{name}: {path} missing")
        return None
    return ET.fromstring(archive.read(path).decode("utf-8-sig"))


def check_common(archive, spec, expected_id, expected_type, version, errors, name):
    if spec.get("id") != expected_id:
        errors.append(f"{name}: id {spec.get('id')!r}, expected {expected_id!r}")
    if spec.get("version") != version:
        errors.append(f"{name}: version {spec.get('version')!r}, expected {version!r}")
    if spec.get("packageTypes") != [expected_type]:
        errors.append(f"{name}: package types {spec.get('packageTypes')}, expected [{expected_type!r}]")
    for required in ("LICENSE.md", "THIRD-PARTY-NOTICES.md", "README.md"):
        if required not in archive.namelist():
            errors.append(f"{name}: {required} missing")


def check_pointer(path, version, errors):
    name = path.name
    with zipfile.ZipFile(path) as archive:
        check_common(archive, nuspec(archive, errors, name), PACKAGE_ID, "DotnetTool", version, errors, name)
        implementation = [n for n in archive.namelist() if n.startswith("tools/") and not n.endswith("DotnetToolSettings.xml")]
        if implementation:
            errors.append(f"{name}: the pointer package must not contain the implementation: {implementation[:5]}")
        settings = tool_settings(archive, "tools/any/any/DotnetToolSettings.xml", errors, name)
        if settings is None:
            return
        commands = [c.get("Name") for c in settings.iter() if local(c.tag) == "Command"]
        if commands != [COMMAND]:
            errors.append(f"{name}: commands {commands}, expected [{COMMAND!r}]")
        rids = {p.get("RuntimeIdentifier"): p.get("Id") for p in settings.iter() if local(p.tag) == "RuntimeIdentifierPackage"}
        expected = {rid: f"{PACKAGE_ID}.{rid}" for rid in NATIVE}
        if rids != expected:
            errors.append(f"{name}: RID packages {rids}, expected {expected}")


def check_rid(path, rid, version, errors):
    name = path.name
    prefix = f"tools/{FRAMEWORK}/{rid}/"
    with zipfile.ZipFile(path) as archive:
        names = archive.namelist()
        check_common(archive, nuspec(archive, errors, name), f"{PACKAGE_ID}.{rid}", "DotnetToolRidPackage", version, errors, name)
        tools = [n for n in names if n.startswith("tools/")]
        outside = [n for n in tools if not n.startswith(prefix)]
        if outside:
            errors.append(f"{name}: files outside {prefix}: {outside[:5]}")
        settings = tool_settings(archive, prefix + "DotnetToolSettings.xml", errors, name)
        if settings is not None:
            commands = [(c.get("Name"), c.get("EntryPoint"), c.get("Runner")) for c in settings.iter() if local(c.tag) == "Command"]
            if commands != [(COMMAND, f"{COMMAND}.dll", "dotnet")]:
                errors.append(f"{name}: commands {commands}, expected [({COMMAND!r}, '{COMMAND}.dll', 'dotnet')]")
        for required in (f"{COMMAND}.dll", f"{COMMAND}.deps.json", f"{COMMAND}.runtimeconfig.json"):
            if prefix + required not in names:
                errors.append(f"{name}: {prefix}{required} missing")
        for apphost in (COMMAND, f"{COMMAND}.exe"):
            if prefix + apphost in names:
                errors.append(f"{name}: contains the apphost {apphost} (the tool runs with `dotnet {COMMAND}.dll`)")
        if prefix + f"{COMMAND}.runtimeconfig.json" in names:
            options = json.loads(archive.read(prefix + f"{COMMAND}.runtimeconfig.json").decode("utf-8-sig"))["runtimeOptions"]
            if options.get("tfm") != FRAMEWORK:
                errors.append(f"{name}: runtimeconfig tfm {options.get('tfm')!r}, expected {FRAMEWORK!r}")
            frameworks = {f.get("name") for f in options.get("frameworks", [options.get("framework", {})])}
            if SHARED_FRAMEWORK not in frameworks:
                errors.append(f"{name}: runtimeconfig does not reference {SHARED_FRAMEWORK} ({sorted(frameworks)})")
        natives = sorted(n[len(prefix):] for n in tools if n.startswith(prefix) and NATIVE_SUFFIX.search(n) and "/" not in n[len(prefix):]
                         and not (n.endswith(".dll") and is_managed(archive, n)))
        for required in NATIVE[rid]:
            if required not in natives:
                errors.append(f"{name}: native library {required} missing (found {natives})")
        suffix = {"win": ".dll", "linux": ".so", "osx": ".dylib"}[rid.split("-")[0]]
        wrong_platform = [n for n in natives if not n.endswith(suffix)]
        if wrong_platform:
            errors.append(f"{name}: native libraries for another operating system: {wrong_platform}")
        unused = [n for n in natives if TREE_SITTER_FILE.match(n) and n not in NATIVE[rid]]
        if unused:
            errors.append(f"{name}: Tree-sitter grammars the analyzer does not use: {unused}")
        foreign = [n for n in tools if "/runtimes/" in n]
        if foreign:
            errors.append(f"{name}: contains native libraries of other platforms: {foreign[:5]}")
        return natives


def is_managed(archive, entry):
    """A .NET assembly has a CLI header; native Windows DLLs do not (PE optional header data directory 14)."""
    data = archive.read(entry)
    try:
        pe = int.from_bytes(data[0x3C:0x40], "little")
        if data[pe:pe + 4] != b"PE\0\0":
            return False
        optional = pe + 24
        magic = int.from_bytes(data[optional:optional + 2], "little")
        directories = optional + (96 if magic == 0x10B else 112)
        return int.from_bytes(data[directories + 14 * 8:directories + 14 * 8 + 4], "little") != 0
    except (IndexError, ValueError):
        return False


def main(argv):
    if len(argv) == 5 and argv[3] == "--tool" and argv[4] in TOOLS:
        select(argv[4])
    elif len(argv) != 3:
        print(__doc__.rsplit("Usage: ", 1)[-1], file=sys.stderr)
        return 2
    directory, version = pathlib.Path(argv[1]), argv[2]
    errors = []
    expected = {f"{PACKAGE_ID}.{version}.nupkg": None, **{f"{PACKAGE_ID}.{rid}.{version}.nupkg": rid for rid in NATIVE}}
    present = {p.name for p in directory.glob(f"{PACKAGE_ID}.*.nupkg")}
    missing = sorted(set(expected) - present)
    unexpected = sorted(present - set(expected))
    if missing:
        errors.append(f"missing packages: {missing}")
    if unexpected:
        errors.append(f"unexpected packages: {unexpected}")
    for file_name, rid in expected.items():
        path = directory / file_name
        if not path.is_file():
            continue
        if path.stat().st_size > MAX_PACKAGE_BYTES:
            errors.append(f"{file_name}: {path.stat().st_size} bytes, above the nuget.org limit of {MAX_PACKAGE_BYTES}")
        if rid is None:
            check_pointer(path, version, errors)
            print(f"{file_name}: pointer package, {path.stat().st_size} bytes")
        else:
            natives = check_rid(path, rid, version, errors)
            print(f"{file_name}: {rid}, {path.stat().st_size} bytes, native {natives}")
    for error in errors:
        print(f"error: {error}", file=sys.stderr)
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
