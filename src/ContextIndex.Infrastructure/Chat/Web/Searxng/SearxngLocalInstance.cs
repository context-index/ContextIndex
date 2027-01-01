// Copyright (c) 2026-2027 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026-2027 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;

namespace ContextIndex.Infrastructure.Chat.Web.Searxng;

/// <summary>
/// Paths, URLs and generated files of a locally managed <a href="https://docs.searxng.org">SearXNG</a> instance (no Docker, no uWSGI):
/// pure and unit-tested, like <see cref="ContextIndex.Infrastructure.Hosting.ServiceDefinition"/>. SearXNG ships no release tags and no
/// PyPI package (<c>docs.searxng.org/admin/installation-searxng.html</c>): it is installed from a pinned commit of the project's source,
/// run under a Python virtual environment with <a href="https://github.com/emmett-framework/granian">Granian</a> (a Rust WSGI server with
/// prebuilt wheels for Windows, Linux and macOS, documented by SearXNG itself at <c>admin/installation-granian.html</c> as the future
/// replacement of uWSGI) instead of uWSGI, which has no Windows build. <see cref="ContextIndex.Infrastructure.Chat.Web.Searxng.SearxngInstaller"/>
/// runs the commands this class generates; <see cref="ContextIndex.Infrastructure.Chat.Web.Searxng.SearxngProcessSupervisor"/> starts and
/// supervises the running instance as a child process of the ContextIndex web host (the same pattern as other local helper processes):
/// no second operating-system service, scheduled task or daemon is registered for it.
/// </summary>
public static class SearxngLocalInstance
{
    /// <summary>
    /// The commit of github.com/searxng/searxng this installer downloads (the project keeps no tags or releases - verified against its
    /// GitHub tags and releases APIs, both empty - so a commit is the only reproducible reference). Bump this when the project ships
    /// security fixes; it is not refreshed automatically (ponytail: a fixed ceiling, not a rolling master checkout, so an install run twice
    /// is run twice from the same source).
    /// </summary>
    public const string PinnedCommit = "66aa12c6f5fa1a76d4be1918c6c1cd296f18a749";

    /// <summary>The port range the installer and supervisor pick from when the preferred port is unavailable.</summary>
    public const int DefaultPort = 8890;
    public const int MaxPortProbe = 8920;

    public static Uri SourceArchiveUrl(string commit) => new($"https://codeload.github.com/searxng/searxng/tar.gz/{RequireCommit(commit)}");

    /// <summary>The top-level folder name inside the tar.gz GitHub generates for a commit archive (<c>searxng-&lt;commit&gt;</c>).</summary>
    public static string ArchiveRootFolder(string commit) => $"searxng-{RequireCommit(commit)}";

    public static string InstallDirectory(string dataDirectory) => Path.Combine(dataDirectory, "searxng");
    public static string SourceDirectory(string dataDirectory) => Path.Combine(InstallDirectory(dataDirectory), "source");
    public static string VenvDirectory(string dataDirectory) => Path.Combine(InstallDirectory(dataDirectory), "venv");
    public static string SettingsFilePath(string dataDirectory) => Path.Combine(InstallDirectory(dataDirectory), "settings.yml");
    public static string LogFilePath(string dataDirectory) => Path.Combine(InstallDirectory(dataDirectory), "searxng.log");
    /// <summary>Records the installed commit and port so <see cref="SearxngInstaller.GetStatus"/> and the supervisor need not re-derive them.</summary>
    public static string MarkerFilePath(string dataDirectory) => Path.Combine(InstallDirectory(dataDirectory), "installed.json");

    /// <summary>The venv's own interpreter (never the system one, so packages never leak into or out of it).</summary>
    public static string VenvPythonExecutable(string dataDirectory) =>
        OperatingSystem.IsWindows() ? Path.Combine(VenvDirectory(dataDirectory), "Scripts", "python.exe") : Path.Combine(VenvDirectory(dataDirectory), "bin", "python3");

    /// <summary>
    /// Windows only: the venv's site-packages, where <see cref="WindowsPosixCompatibilityShim"/> is written. Python's own <c>site</c>
    /// module imports a <c>sitecustomize</c> module from every entry of <c>sys.path</c> at interpreter start, including site-packages, so
    /// this file runs before anything else - in particular before Granian imports <c>searx.webapp</c>.
    /// </summary>
    public static string WindowsSitePackagesDirectory(string dataDirectory) => Path.Combine(VenvDirectory(dataDirectory), "Lib", "site-packages");

    /// <summary>
    /// <c>sitecustomize.py</c> written into the venv on Windows only (ponytail: a narrow, documented shim for exactly the gap below -
    /// not a general POSIX emulation layer; widen it only if SearXNG is found to need another POSIX-only name the same way). SearXNG's
    /// own <c>searx/webapp.py</c> does <c>from searx.valkeydb import initialize as valkey_initialize</c> at module level, and
    /// <c>searx/valkeydb.py</c> does a top-level <c>import pwd</c> - a Unix-only module with no Windows build - so merely importing
    /// <c>searx.webapp</c> (which Granian does to serve it) raises <c>ModuleNotFoundError: No module named 'pwd'</c> on Windows before a
    /// single request is served, regardless of whether Valkey/Redis caching is configured (verified against that pinned commit's source;
    /// an independent run into the same failure during an earlier, separate attempt at this feature matches it exactly). The only use of
    /// `pwd` is inside <c>valkeydb.initialize()</c>'s exception handler, to name the current user in a log line when the optional cache
    /// cannot be reached - this installer's settings.yml configures no Valkey/Redis URL, so that handler is the only code path that can
    /// reach it, and it never affects a search. This shim therefore only needs to satisfy the import and, if that handler ever runs,
    /// return a harmless placeholder instead of raising a second, unrelated exception (<c>os.getuid</c> is equally POSIX-only and is used
    /// in that same line).
    /// </summary>
    public static string WindowsPosixCompatibilityShim() => """
        # Written by ContextIndex (contextindex searxng install) for SearXNG's unconditional "import pwd" on Windows
        # (searx/valkeydb.py, imported at module level by searx/webapp.py). Not a SearXNG file; do not report issues to that project.
        # Python's site module imports this automatically at interpreter start, before searx.webapp is imported.
        import sys

        if sys.platform == "win32":
            import os
            import types

            if "pwd" not in sys.modules:
                _pwd = types.ModuleType("pwd")

                class struct_passwd(tuple):
                    def __new__(cls, pw_uid=0, pw_name="unknown"):
                        self = tuple.__new__(cls, (pw_name, "x", pw_uid, 0, "", "", ""))
                        self.pw_name = pw_name
                        self.pw_uid = pw_uid
                        return self

                def getpwuid(uid):
                    return struct_passwd(pw_uid=uid, pw_name="unknown")

                _pwd.struct_passwd = struct_passwd
                _pwd.getpwuid = getpwuid
                sys.modules["pwd"] = _pwd

            if not hasattr(os, "getuid"):
                os.getuid = lambda: 0
        """.ReplaceLineEndings("\n") + "\n";

    public static Uri EndpointUrl(int port) => new($"http://127.0.0.1:{RequirePort(port)}");

    // ------------------------------------------------------------------------------------------------------------- bundled Python

    /// <summary>
    /// The release of <a href="https://github.com/astral-sh/python-build-standalone">python-build-standalone</a> this installer bundles
    /// when no Python 3 interpreter is found on PATH, so the one-click install needs nothing preinstalled (confirmed working for this
    /// exact combination - this Python build, the pinned SearXNG commit above, Granian and the pwd shim below - end to end on Windows in
    /// an earlier, separate attempt at this feature). Bump together with <see cref="PinnedCommit"/> reviews, not automatically.
    /// </summary>
    public const string PythonBuildStandaloneTag = "20261215";
    public const string PythonBuildStandaloneVersion = "3.11.18";

    /// <summary>
    /// The "install_only" archive for the current platform (shared, non-stripped: the default python-build-standalone recommends for
    /// general use), or null off the three platforms ContextIndex supports. Extracts to a single top-level <c>python/</c> folder,
    /// regardless of version - true of every "install_only" release of this project.
    /// </summary>
    public static (Uri Url, string ArchiveFileName)? BundledPythonAsset()
    {
        var triple = (OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), System.Runtime.InteropServices.RuntimeInformation.OSArchitecture) switch
        {
            (true, _, System.Runtime.InteropServices.Architecture.X64) => "x86_64-pc-windows-msvc",
            (_, true, System.Runtime.InteropServices.Architecture.Arm64) => "aarch64-apple-darwin",
            (_, true, System.Runtime.InteropServices.Architecture.X64) => "x86_64-apple-darwin",
            (false, false, System.Runtime.InteropServices.Architecture.X64) => "x86_64-unknown-linux-gnu",
            (false, false, System.Runtime.InteropServices.Architecture.Arm64) => "aarch64-unknown-linux-gnu",
            _ => null,
        };
        if (triple is null) return null;
        var fileName = $"cpython-{PythonBuildStandaloneVersion}+{PythonBuildStandaloneTag}-{triple}-install_only.tar.gz";
        return (new Uri($"https://github.com/astral-sh/python-build-standalone/releases/download/{PythonBuildStandaloneTag}/{fileName}"), fileName);
    }

    public static string BundledPythonDirectory(string dataDirectory) => Path.Combine(InstallDirectory(dataDirectory), "python");

    public static string BundledPythonExecutable(string dataDirectory) =>
        OperatingSystem.IsWindows() ? Path.Combine(BundledPythonDirectory(dataDirectory), "python.exe") : Path.Combine(BundledPythonDirectory(dataDirectory), "bin", "python3");

    /// <summary>
    /// The commands that create the virtual environment and install SearXNG's own requirements plus Granian into it, in order
    /// (<paramref name="systemPython"/>: the interpreter found on PATH, used only once, to create the venv).
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<string>> BootstrapCommands(string systemPython, string dataDirectory)
    {
        var venvPython = VenvPythonExecutable(dataDirectory);
        var source = SourceDirectory(dataDirectory);
        return
        [
            [systemPython, "-m", "venv", VenvDirectory(dataDirectory)],
            [venvPython, "-m", "pip", "install", "--upgrade", "pip"],
            // --no-build-isolation would need the build tools the official Linux-only manual install documents (build-essential etc.);
            // SearXNG's runtime requirements (lxml, Babel, ...) ship prebuilt wheels for Windows, Linux and macOS on PyPI, so a plain
            // "pip install -r requirements.txt" needs no compiler on any of the three platforms.
            [venvPython, "-m", "pip", "install", "-r", Path.Combine(source, "requirements.txt")],
            [venvPython, "-m", "pip", "install", "granian"],
        ];
    }

    /// <summary>
    /// Starts SearXNG under Granian (run as <c>-m granian</c>, not the venv's own granian executable, so Python adds the working
    /// directory to <c>sys.path</c> and <c>searx.webapp</c> is importable without installing SearXNG itself as a package). One worker:
    /// SearXNG's own Granian install guide (<c>admin/installation-granian.html</c>) advises against raising it, for resource use and its
    /// bot-detection state.
    /// </summary>
    public static IReadOnlyList<string> RunCommand(string dataDirectory, int port) =>
        [VenvPythonExecutable(dataDirectory), "-m", "granian", "--interface", "wsgi", "searx.webapp:app",
            "--host", "127.0.0.1", "--port", RequirePort(port).ToString(System.Globalization.CultureInfo.InvariantCulture), "--workers", "1"];

    /// <summary>The environment of the run command: the rendered settings file, and the working directory the caller must set to <see cref="SourceDirectory"/>.</summary>
    public static IReadOnlyDictionary<string, string> RunEnvironment(string dataDirectory) =>
        new Dictionary<string, string> { ["SEARXNG_SETTINGS_PATH"] = SettingsFilePath(dataDirectory) };

    /// <summary>
    /// The settings.yml ContextIndex writes (search.formats enables json - the format the chat's web search reads and most public
    /// instances block, which is why this installer exists; see docs.searxng.org/admin/settings/settings_search.html). Everything else
    /// is SearXNG's own default (use_default_settings).
    /// </summary>
    public static string RenderSettingsYaml(string secretKey, string instanceName)
    {
        if (string.IsNullOrWhiteSpace(secretKey) || secretKey.Any(char.IsWhiteSpace)) throw new ArgumentException("Invalid secret key.", nameof(secretKey));
        if (string.IsNullOrWhiteSpace(instanceName) || instanceName.Any(c => c is '"' or '\n' or '\r'))
            throw new ArgumentException("Invalid instance name.", nameof(instanceName));
        return $"""
            # Generated by ContextIndex (contextindex searxng install). Do not edit: a reinstall overwrites this file.
            use_default_settings: true

            general:
              instance_name: "{instanceName}"

            search:
              formats:
                - html
                - json

            server:
              secret_key: "{secretKey}"
              limiter: false
              image_proxy: true

            ui:
              static_use_hash: true
            """.ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>A random secret_key (64 hex characters = 32 bytes), given a byte source so the generator is swappable in tests.</summary>
    public static string GenerateSecretKey(Func<int, byte[]> randomBytes)
    {
        var bytes = randomBytes(32);
        if (bytes.Length != 32) throw new ArgumentException("Expected 32 random bytes.", nameof(randomBytes));
        var builder = new StringBuilder(64);
        foreach (var b in bytes) builder.Append(b.ToString("x2"));
        return builder.ToString();
    }

    /// <summary>The first free port from <paramref name="preferred"/> up to <see cref="MaxPortProbe"/>, probed with <paramref name="isFree"/>.</summary>
    public static int PickPort(int preferred, Func<int, bool> isFree)
    {
        RequirePort(preferred);
        for (var port = preferred; port <= MaxPortProbe; port++)
            if (isFree(port)) return port;
        throw new InvalidOperationException($"No free port between {preferred} and {MaxPortProbe}. Stop whatever uses them, or free one and try again.");
    }

    private static string RequireCommit(string commit)
    {
        if (string.IsNullOrWhiteSpace(commit) || commit.Length is < 7 or > 40 || !commit.All(Uri.IsHexDigit))
            throw new ArgumentException($"'{commit}' is not a git commit hash.", nameof(commit));
        return commit;
    }

    private static int RequirePort(int port)
    {
        if (port is <= 0 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), port, "Not a valid TCP port.");
        return port;
    }
}
