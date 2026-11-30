using System.Globalization;
using System.Text;
using System.Text.Json;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.PluginDevTool;

/// <summary>
/// <c>contextindex-plugin-dev</c>: publisher tooling. Everything runs locally; private keys are read from files on the publisher's
/// machine and never written anywhere else (keygen refuses to write into a Git work tree).
/// </summary>
public static class Program
{
    public const string Usage = """
        contextindex-plugin-dev - tooling for ContextIndex plugin publishers

          keygen --out <dir> [--algorithm ECDSA-P256-SHA256|ECDSA-P384-SHA384] [--password-env VAR] [--allow-inside-repository]
              Creates publisher.private.pem (keep it secret, back it up offline) and publisher.public.txt (Base64 key for
              administrators and for the plugin) and prints the fingerprint to communicate out of band.
          fingerprint <public-key-file>
          pack <plugin-build-folder> --out <plugin.cipkg> [--key <private.pem> | --key-env VAR] [--publisher <name>] [--password-env VAR]
                    [--host-version <semver> [--version <semver>]]
              Builds a package from a folder containing contextindex-plugin.json; signs it when a key is given. --host-version stamps
              the exact ContextIndex version the package is built for (manifest hostVersion, plugin API 1.6) and --version the plugin
              version into the folder's manifest before packing (first-party plugins: both are the ContextIndex version).
          sign <plugin.cipkg> --out <signed.cipkg> (--key <private.pem> | --key-env VAR) --publisher <name> [--password-env VAR]
          attest <publish-folder> --version <version> --commit <sha> (--key <private.pem> | --key-env VAR) [--built-at <UTC>]
          sign-catalog <index.json> --out <index.json.sig> (--key <private.pem> | --key-env VAR) --publisher <name> [--password-env VAR]
              Signs a plugin catalog index (format contextindex-plugin-catalog) with a detached signature, as ContextIndex verifies it.
          verify <plugin.cipkg> [--trust <public-key-file> ...]
              Validates a package like ContextIndex does and reports its signature state.
          issue-license --key <private.pem> --plugin <id> --licensee <name> (--instance <installation-id> | --any-instance)
                        --out <license.cilic> [--expires yyyy-MM-dd] [--not-before yyyy-MM-dd] [--grace-days n] [--features a,b]
                        [--license-id id] [--refresh-url https://... --max-offline-days n] [--trial <days>] [--password-env VAR]
              --trial issues a development trial licence (trial: true, no grace period, expires after <days> days from now) in the
              licensing library's trial format, as the licence service issues trials; not with --expires, --not-before,
              --grace-days or --refresh-url. For development and tests only: customers get trials from the licence service.
          inspect-license <license.cilic> [--public-key <public-key-file>] [--plugin <id>] [--instance <id>]
              issue-license and inspect-license handle format-1 licenses (one installation); new licenses use 'license'.

        Licenses with customer e-mail and seats (format 2):
        """ + LicenseTool.Usage + """

        Passwords of encrypted private keys are read from the environment variable named by --password-env. --key-env reads the
        private key itself (PEM) from an environment variable, so release pipelines never write it to a file.
        """;

    public static int Main(string[] args)
    {
        try
        {
            // --help (also after a command, e.g. "keygen --help") and -h print the usage and succeed; only a missing command is an error.
            if (args.Any(a => a is "--help" or "-h")) return Help(0);
            var parsed = Arguments.Parse(args);
            return parsed.Command switch
            {
                "keygen" => KeyGen(parsed),
                "fingerprint" => Fingerprint(parsed),
                "pack" => Pack(parsed),
                "sign" => Sign(parsed),
                "attest" => Attest(parsed),
                "sign-catalog" => SignCatalog(parsed),
                "verify" => Verify(parsed),
                "issue-license" => IssueLicense(parsed),
                "inspect-license" => InspectLicense(parsed),
                "license" => LicenseTool.License(parsed),
                "seat" => LicenseTool.Seat(parsed),
                null or "help" => Help(parsed.Command is null ? 1 : 0),
                _ => Fail($"Unknown command '{parsed.Command}'.\n\n{Usage}"),
            };
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or IOException or System.Text.Json.JsonException or UnauthorizedAccessException or PluginPackageException or InvalidOperationException)
        {
            return Fail(ex.Message);
        }
    }

    private static int Help(int code)
    {
        Console.WriteLine(Usage);
        return code;
    }

    private static int KeyGen(Arguments a)
    {
        var output = Path.GetFullPath(a.Required("out"));
        if (!a.Has("allow-inside-repository") && InsideGitWorkTree(output) is { } repository)
            return Fail($"'{output}' is inside the Git work tree {repository}. Private keys must never be stored in a repository; choose another directory.");
        Directory.CreateDirectory(output);
        var privatePath = Path.Combine(output, "publisher.private.pem");
        var publicPath = Path.Combine(output, "publisher.public.txt");
        if (File.Exists(privatePath)) return Fail($"'{privatePath}' exists already; refusing to overwrite a private key.");
        var pair = PublisherKeys.Generate(a.Value("algorithm") ?? PublisherKeys.EcdsaP256, Password(a));
        using (var stream = new FileStream(privatePath, FileMode.CreateNew, FileAccess.Write))
        {
            stream.Write(Encoding.ASCII.GetBytes(pair.PrivateKeyPem));
        }
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(privatePath, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.WriteAllText(publicPath, pair.PublicKey + "\n");
        Console.WriteLine($"Private key: {privatePath}{(a.Value("password-env") is null ? " (not encrypted - consider --password-env)" : " (encrypted)")}");
        Console.WriteLine($"Public key:  {publicPath}");
        Console.WriteLine($"Algorithm:   {pair.Algorithm}");
        Console.WriteLine($"Fingerprint: {PublisherKeys.FormatFingerprint(pair.Fingerprint)}");
        Console.WriteLine("Give administrators the public key and confirm the fingerprint through a second channel. Never share or commit the private key.");
        return 0;
    }

    private static int Fingerprint(Arguments a)
    {
        var fingerprint = PublisherKeys.Fingerprint(File.ReadAllText(a.Positional(0, "public-key-file")));
        Console.WriteLine(PublisherKeys.FormatFingerprint(fingerprint));
        return 0;
    }

    private static int Pack(Arguments a)
    {
        var source = Path.GetFullPath(a.Positional(0, "plugin-build-folder"));
        var output = Path.GetFullPath(a.Required("out"));
        if (IsInside(source, output)) return Fail("The package must not be written into the folder it is built from.");
        var key = SigningKey(a, optional: true);
        if (a.Value("host-version") is { } hostVersion) StampVersions(source, hostVersion, a.Value("version"));
        else if (a.Has("version")) return Fail("--version is only stamped together with --host-version.");
        using var stream = new FileStream(output, FileMode.Create, FileAccess.Write);
        var manifest = PluginPackageBuilder.Create(source, stream, key);
        Console.WriteLine($"{output}: {manifest.Id} {manifest.Version}" + (manifest.HostVersion is { } built ? $" for ContextIndex {built}" : "") +
                          (key is null ? " (unsigned)" : $" signed by '{key.Publisher}'"));
        return 0;
    }

    /// <summary>
    /// Writes <c>hostVersion</c> (and <c>version</c> when given) into the build folder's <c>contextindex-plugin.json</c>: the exact ContextIndex
    /// version a first-party package is built for (version lockstep). Both must be semantic versions without build metadata.
    /// </summary>
    public static void StampVersions(string folder, string hostVersion, string? version)
    {
        foreach (var (name, value) in new[] { ("host-version", (string?)hostVersion), ("version", version) })
            if (value is not null && (!ContextIndex.Core.Versioning.SemanticVersion.TryParse(value, out var parsed) || parsed.Build is not null))
                throw new ArgumentException($"--{name} must be a semantic version without build metadata (e.g. 2.0.0 or 2.1.0-beta.1).");
        var path = Path.Combine(folder, ManifestFileName);
        if (!File.Exists(path)) throw new ArgumentException($"{ManifestFileName} is missing in {folder}.");
        var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path)) as System.Text.Json.Nodes.JsonObject
                   ?? throw new ArgumentException($"{ManifestFileName} is not a JSON object.");
        node["hostVersion"] = hostVersion;
        if (version is not null) node["version"] = version;
        File.WriteAllText(path, node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    private const string ManifestFileName = "contextindex-plugin.json";

    /// <summary>The catalog id signed into catalog signatures (ContextIndex's plugin catalog and the cloud catalog).</summary>
    public const string CatalogId = "contextindex.plugin-catalog";

    /// <summary>Signs a catalog index (detached signature over the SHA-256 of <c>index.json</c>, the catalog id and its version), as ContextIndex verifies it.</summary>
    private static int Attest(Arguments a)
    {
        var folder = Path.GetFullPath(a.Positional(0, "publish-folder"));
        var key = SigningKey(a, optional: false)!;
        var document = BuildAttestation.Sign(folder, a.Required("version"), a.Required("commit"), Date(a.Value("built-at")) ?? DateTimeOffset.UtcNow,
            key.PrivateKeyPem, key.Password);
        var path = Path.Combine(folder, BuildAttestation.FileName);
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(document, BuildAttestation.Json));
        Console.WriteLine($"{path}: {document.Identity.BuildId} ({document.Files.Count} files)");
        return 0;
    }

    private static int SignCatalog(Arguments a)
    {
        var input = Path.GetFullPath(a.Positional(0, "index.json"));
        var output = Path.GetFullPath(a.Required("out"));
        if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase)) return Fail("--out must be a different file.");
        var key = SigningKey(a, optional: false)!;
        var bytes = File.ReadAllBytes(input);
        var (format, version) = CatalogHeader(bytes);
        if (format != "contextindex-plugin-catalog") return Fail("The index is not a ContextIndex plugin catalog (format contextindex-plugin-catalog).");
        if (version is not { Length: > 0 }) return Fail("The index has no version.");
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["index.json"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)),
        };
        File.WriteAllBytes(output, PackageSigner.Sign(hashes, CatalogId, version, key.Publisher, key.PrivateKeyPem, key.Password));
        Console.WriteLine($"{output}: catalog {version} signed by '{key.Publisher}'");
        return 0;
    }

    private static (string? Format, string? Version) CatalogHeader(byte[] bytes)
    {
        using var document = System.Text.Json.JsonDocument.Parse(bytes);
        var root = document.RootElement;
        string? Text(string name) => root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty(name, out var value) &&
                                     value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() : null;
        return (Text("format"), Text("version"));
    }

    private static int Sign(Arguments a)
    {
        var input = Path.GetFullPath(a.Positional(0, "plugin.cipkg"));
        var output = Path.GetFullPath(a.Required("out"));
        if (string.Equals(input, output, StringComparison.OrdinalIgnoreCase)) return Fail("--out must be a different file.");
        var key = SigningKey(a, optional: false)!;
        using var source = File.OpenRead(input);
        using var target = new FileStream(output, FileMode.Create, FileAccess.Write);
        var manifest = PluginPackageBuilder.Sign(source, target, key);
        Console.WriteLine($"{output}: {manifest.Id} {manifest.Version} signed by '{key.Publisher}'");
        return 0;
    }

    private static int Verify(Arguments a)
    {
        var input = Path.GetFullPath(a.Positional(0, "plugin.cipkg"));
        var trusted = a.Values("trust").Select(f => PublisherKeys.ParsePublicKey(File.ReadAllText(f)))
            .ToDictionary(spki => PublisherKeys.Fingerprint(spki), spki => new TrustedPublisherKey("trusted key", spki), StringComparer.Ordinal);
        using var stream = File.OpenRead(input);
        var contents = PluginPackageArchive.Read(stream);
        var manifest = PluginPackageBuilder.ParseManifest(contents.Manifest);
        var result = PackageSigner.Verify(contents.Signature, contents.Hashes, manifest.Id, manifest.Version, f => trusted.GetValueOrDefault(f));
        Console.WriteLine($"Package:   {manifest.Id} {manifest.Version} ({contents.Files.Count} files) - structure valid");
        Console.WriteLine($"Signature: {result.State}" + (result.Publisher is null ? "" : $" - publisher '{result.Publisher}'") +
                          (result.Fingerprint is null ? "" : $", key {PublisherKeys.FormatFingerprint(result.Fingerprint)}"));
        Console.WriteLine(result.Detail);
        return result.State is PackageSignatureState.Invalid ? 3 : 0;
    }

    private static int IssueLicense(Arguments a)
    {
        var anyInstance = a.Has("any-instance");
        var instance = a.Value("instance");
        if (anyInstance == (instance is not null)) return Fail("Give exactly one of --instance <installation-id> and --any-instance.");
        var refreshUrl = a.Value("refresh-url");
        if (a.Value("trial") is { } trialDays)
        {
            if (!int.TryParse(trialDays, NumberStyles.None, CultureInfo.InvariantCulture, out var days) || days is < 1 or > 365)
                return Fail("--trial takes the number of days (1-365).");
            if (new[] { "expires", "not-before", "grace-days", "refresh-url", "max-offline-days" }.FirstOrDefault(a.Has) is { } conflicting)
                return Fail($"--trial sets the end itself (no grace period): it cannot be combined with --{conflicting}.");
            var trial = LicenseTrials.Payload(a.Required("plugin"), a.Required("licensee"), instance, DateTimeOffset.UtcNow, days,
                (a.Value("features") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            if (a.Value("license-id") is { } trialId) trial = trial with { LicenseId = trialId };
            var trialOutput = Path.GetFullPath(a.Required("out"));
            File.WriteAllBytes(trialOutput, LicenseIssuer.Issue(trial, File.ReadAllText(a.Required("key")), Password(a)));
            Console.WriteLine($"{trialOutput}: DEVELOPMENT trial licence {trial.LicenseId} for '{trial.Licensee}', plugin {trial.PluginId}, " +
                              (trial.InstanceId is null ? "any installation" : "installation " + trial.InstanceId) + $", ends {trial.ExpiresAt:yyyy-MM-dd HH:mm}Z " +
                              $"({days} day(s), no grace period)");
            return 0;
        }
        var payload = new LicensePayload
        {
            LicenseId = a.Value("license-id") ?? "LIC-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant(),
            PluginId = a.Required("plugin"),
            Licensee = a.Required("licensee"),
            InstanceId = instance,
            IssuedAt = DateTimeOffset.UtcNow,
            NotBefore = Date(a.Value("not-before")),
            ExpiresAt = Date(a.Value("expires")),
            GraceDays = a.Value("grace-days") is { } grace ? int.Parse(grace, CultureInfo.InvariantCulture) : 0,
            Features = (a.Value("features") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            Refresh = refreshUrl is null ? null : new LicenseRefreshTerms(refreshUrl, int.Parse(a.Required("max-offline-days"), CultureInfo.InvariantCulture)),
        };
        var output = Path.GetFullPath(a.Required("out"));
        File.WriteAllBytes(output, LicenseIssuer.Issue(payload, File.ReadAllText(a.Required("key")), Password(a)));
        Console.WriteLine($"{output}: license {payload.LicenseId} for '{payload.Licensee}', plugin {payload.PluginId}, " +
                          (payload.InstanceId is null ? "any installation" : "installation " + payload.InstanceId) +
                          (payload.ExpiresAt is { } until ? $", expires {until:yyyy-MM-dd}" : ", perpetual") +
                          (payload.GraceDays > 0 ? $" (+{payload.GraceDays} grace days)" : ""));
        return 0;
    }

    private static int InspectLicense(Arguments a)
    {
        var bytes = File.ReadAllBytes(a.Positional(0, "license.cilic"));
        var (document, payload) = LicenseVerifier.Peek(bytes);
        if (document is null || payload is null) return Fail("This is not a ContextIndex license file.");
        Console.WriteLine($"License:   {payload.LicenseId}");
        Console.WriteLine($"Plugin:    {payload.PluginId}");
        Console.WriteLine($"Licensee:  {payload.Licensee}");
        Console.WriteLine($"Bound to:  {payload.InstanceId ?? "any installation"}");
        Console.WriteLine($"Issued:    {payload.IssuedAt:u}; valid from {(payload.NotBefore ?? payload.IssuedAt):u}; " +
                          (payload.ExpiresAt is { } until ? $"expires {until:u} (+{payload.GraceDays} grace days)" : "perpetual"));
        if (payload.Features.Count > 0) Console.WriteLine($"Features:  {string.Join(", ", payload.Features)}");
        Console.WriteLine($"Key:       {PublisherKeys.FormatFingerprint(document.KeyFingerprint)}");
        if (a.Value("public-key") is not { } keyFile)
        {
            Console.WriteLine("Signature: not checked (pass --public-key)");
            return 0;
        }
        var check = new LicenseVerifier(File.ReadAllText(keyFile)).Verify(bytes, a.Value("plugin") ?? payload.PluginId, a.Value("instance") ?? payload.InstanceId, DateTimeOffset.UtcNow);
        Console.WriteLine($"Status:    {check.State} - {check.Message}");
        return check.IsUsable ? 0 : 3;
    }

    private static PackageSigningKey? SigningKey(Arguments a, bool optional)
    {
        var keyFile = a.Value("key");
        var keyVariable = a.Value("key-env");
        if (keyFile is not null && keyVariable is not null) throw new ArgumentException("Use either --key or --key-env, not both.");
        if (keyFile is null && keyVariable is null)
        {
            if (optional) return null;
            throw new ArgumentException("--key <private.pem> or --key-env VAR is required.");
        }
        var pem = keyFile is not null
            ? File.ReadAllText(keyFile)
            : Environment.GetEnvironmentVariable(keyVariable!) is { Length: > 0 } fromEnvironment
                ? fromEnvironment
                : throw new ArgumentException($"The environment variable {keyVariable} is not set.");
        return new PackageSigningKey(pem, a.Command == "attest" ? "ContextIndex" : a.Required("publisher"), Password(a));
    }

    private static string? Password(Arguments a) => a.Value("password-env") is { } variable
        ? Environment.GetEnvironmentVariable(variable) ?? throw new ArgumentException($"The environment variable {variable} is not set.")
        : null;

    private static DateTimeOffset? Date(string? text) => text is null
        ? null
        : DateTimeOffset.ParseExact(text, ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ssZ"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static string? InsideGitWorkTree(string directory)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
            if (Directory.Exists(Path.Combine(current.FullName, ".git")) || File.Exists(Path.Combine(current.FullName, ".git"))) return current.FullName;
        return null;
    }

    private static bool IsInside(string directory, string path) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        return 2;
    }
}

/// <summary>Minimal argument parsing: a command, positional arguments and <c>--name value</c> / <c>--flag</c> options.</summary>
public sealed class Arguments
{
    private static readonly HashSet<string> Flags = ["any-instance", "allow-inside-repository", "help", "force", "allow-hash-only", "no-end"];
    private readonly List<string> positional = [];
    private readonly List<(string Name, string? Value)> options = [];

    public string? Command { get; private set; }

    public static Arguments Parse(string[] args)
    {
        var result = new Arguments();
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (arg.StartsWith("--", StringComparison.Ordinal) && arg.Length > 2)
            {
                var name = arg[2..];
                string? value = null;
                if (!Flags.Contains(name))
                {
                    if (i + 1 >= args.Length) throw new ArgumentException($"--{name} needs a value.");
                    value = args[++i];
                }
                result.options.Add((name, value));
            }
            else if (result.Command is null) result.Command = arg;
            else result.positional.Add(arg);
        }
        return result;
    }

    public bool Has(string name) => options.Any(o => o.Name == name);
    public string? Value(string name) => options.LastOrDefault(o => o.Name == name).Value;
    public IEnumerable<string> Values(string name) => options.Where(o => o.Name == name && o.Value is not null).Select(o => o.Value!);
    public string Required(string name) => Value(name) ?? throw new ArgumentException($"--{name} is required.");
    public string Positional(int index, string name) => index < positional.Count ? positional[index] : throw new ArgumentException($"<{name}> is required.");
}
