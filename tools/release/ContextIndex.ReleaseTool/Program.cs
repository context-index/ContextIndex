// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.ReleaseTool;

public static class Program
{
    private const string Usage =
        "Usage: attest <publish-folder> --version <version> --commit <sha> (--key <file> | --key-env <variable>) [--password-env <variable>] [--built-at <UTC>]\n" +
        "       verified-hosts <catalog index.json> --results <verification.json>\n" +
        "       sign-catalog <catalog index.json> --publisher <name> (--key <file> | --key-env <variable>) [--password-env <variable>]";

    public static int Main(string[] args)
    {
        if (args.Length >= 2 && args.Length % 2 == 0 && args[0] is "verified-hosts" or "sign-catalog") return Catalog(args);
        if (args.Length < 2 || args[0] != "attest" || args.Length % 2 != 0)
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        try
        {
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 2; i < args.Length; i += 2)
            {
                var name = args[i];
                if (name is not ("--version" or "--commit" or "--key" or "--key-env" or "--password-env" or "--built-at") || !options.TryAdd(name, args[i + 1]))
                    throw new ArgumentException($"Unknown or repeated option {name}.");
            }

            string Required(string name) => options.GetValueOrDefault(name) ?? throw new ArgumentException($"{name} is required.");
            static string EnvironmentValue(string variable) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } value
                ? value : throw new ArgumentException($"Environment variable {variable} is empty.");

            if (options.ContainsKey("--key") == options.ContainsKey("--key-env"))
                throw new ArgumentException("Supply exactly one of --key and --key-env.");
            var pem = options.TryGetValue("--key", out var keyFile) ? File.ReadAllText(keyFile) : EnvironmentValue(Required("--key-env"));
            var password = options.TryGetValue("--password-env", out var variable) ? EnvironmentValue(variable) : null;
            var builtAt = options.TryGetValue("--built-at", out var date)
                ? DateTimeOffset.ParseExact(date, ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ssZ"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)
                : DateTimeOffset.UtcNow;
            var folder = Path.GetFullPath(args[1]);
            var document = BuildAttestation.Sign(folder, Required("--version"), Required("--commit"), builtAt, pem, password);
            var path = Path.Combine(folder, BuildAttestation.FileName);
            File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(document, BuildAttestation.Json));
            Console.WriteLine(path);
            return 0;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    /// <summary>
    /// <c>verified-hosts</c>: adds the ContextIndex version of a verification file to <c>versions[].verifiedHosts</c> of the passed plugin
    /// versions in a catalog index (in place). <c>sign-catalog</c>: writes <c>index.json.sig</c> next to the index.
    /// </summary>
    private static int Catalog(string[] args)
    {
        try
        {
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (var i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--results" or "--publisher" or "--key" or "--key-env" or "--password-env") || !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException($"Unknown or repeated option {args[i]}.");
            var indexPath = Path.GetFullPath(args[1]);
            if (args[0] == "verified-hosts")
            {
                var index = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(indexPath)) as System.Text.Json.Nodes.JsonObject
                            ?? throw new FormatException("The catalog index is not a JSON object.");
                var results = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(options.GetValueOrDefault("--results") ?? throw new ArgumentException("--results is required.")))
                                  as System.Text.Json.Nodes.JsonObject ?? throw new FormatException("The verification file is not a JSON object.");
                var (merged, added) = PluginCatalogVerification.Merge(index, results);
                File.WriteAllText(indexPath, merged.ToJsonString(PluginCatalogVerification.Json));
                foreach (var line in added) Console.WriteLine("verified: " + line);
                return 0;
            }
            if (options.ContainsKey("--key") == options.ContainsKey("--key-env")) throw new ArgumentException("Supply exactly one of --key and --key-env.");
            var pem = options.TryGetValue("--key", out var keyFile) ? File.ReadAllText(keyFile) : Variable(options["--key-env"]);
            var password = options.TryGetValue("--password-env", out var variable) ? Variable(variable) : null;
            var signature = PluginCatalogVerification.Sign(File.ReadAllBytes(indexPath), options.GetValueOrDefault("--publisher") ?? throw new ArgumentException("--publisher is required."),
                pem, password);
            File.WriteAllBytes(indexPath + ".sig", signature);
            Console.WriteLine(indexPath + ".sig");
            return 0;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or IOException or UnauthorizedAccessException or CryptographicException
                                          or InvalidOperationException or JsonException or KeyNotFoundException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }

        static string Variable(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new ArgumentException($"Environment variable {name} is empty.");
    }
}
