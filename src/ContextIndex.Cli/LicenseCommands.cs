using System.Globalization;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Cli;

/// <summary>
/// <c>contextindex plugins licenses|license|license-set|license-remove|license-settings|seat-*</c>: the license actions of
/// Administration → Plugins (renew without reinstalling, seats, activation request and receipt files) for operators with access to
/// the server, with the same validation and audit log. Offline installations exchange the files with the publisher by hand.
/// </summary>
public static class LicenseCommands
{
    public const string Usage = """
        Usage: contextindex plugins <command>
          licenses                                   Installed plugin licenses with their state.
          license <plugin-id> [--json]               One license: state, customer, term, seats, account match.
          license-set <plugin-id> <license.cilic>    Install, replace or renew a license (renewals apply without reinstalling).
          license-remove <plugin-id>                 Remove a license (the plugin's data is kept).
          license-settings [--warning-days n] [--email-rule any-administrator|specific-user] [--user <user-id>]
          seat-claim <plugin-id> <seat>              Activate a reserved seat of the license locally.
          seat-request <plugin-id> --email <e-mail> --out <file.ciseatreq> [--seat n] [--replaces <receipt.ciseatrcpt>]
          seat-activate-online <plugin-id> --email <e-mail> [--seat n]
          seat-import <plugin-id> <seat.ciseat>       Import the seat certificate from the publisher.
          seat-deactivate <plugin-id> --out <file.ciseatrcpt> [--certificate id] [--reason text] [--online]
          seat-receipt <plugin-id> <receipt-id> --out <file.ciseatrcpt>
        """;

    public static readonly IReadOnlySet<string> Commands = new HashSet<string>(StringComparer.Ordinal)
    {
        "licenses", "license", "license-set", "license-remove", "license-settings", "seat-claim", "seat-request", "seat-activate-online", "seat-import",
        "seat-deactivate", "seat-receipt",
    };

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private static AccessScope Scope => CliIdentity.Administrator;

    public static async Task<int> RunAsync(IServiceProvider services, ParsedCommand parsed)
    {
        var sub = parsed.Arguments[0];
        using var scope = services.CreateScope();
        var licenses = scope.ServiceProvider.GetRequiredService<PluginLicenseService>();
        string Plugin() => parsed.Arguments.Count >= 2 ? parsed.Arguments[1] : throw new ArgumentException("A plugin id is required.\n" + Usage);
        var ct = CancellationToken.None;
        switch (sub)
        {
            case "licenses":
            {
                var all = await licenses.ListAsync(ct);
                foreach (var (pluginId, license) in all)
                    Console.WriteLine($"{pluginId}  {license.Lifecycle}  {license.LicenseId}  {license.Licensee}  " +
                                      (license.ExpiresAt is { } until ? $"expires {until:yyyy-MM-dd} ({license.DaysLeft} day(s))" : "perpetual") +
                                      (license.Details is { } d ? $"  seats {d.Seats.Count} {d.Seats.Kind}, this installation: {(d.Seats.ThisSeat is { } s ? $"seat {s.Seat} ({s.Source})" : "none")}" : ""));
                if (all.Count == 0) Console.WriteLine("No plugin licenses installed.");
                return 0;
            }
            case "license":
                Print(await licenses.GetAsync(Plugin(), ct), parsed.Has("json"));
                return 0;
            case "license-set":
            {
                if (parsed.Arguments.Count < 3) return Fail(Usage);
                var file = Path.GetFullPath(parsed.Arguments[2]);
                if (!File.Exists(file)) return Fail($"'{file}' does not exist.");
                Print(await licenses.UploadAsync(Scope, Plugin(), await File.ReadAllBytesAsync(file), Path.GetFileName(file), ct), false);
                return 0;
            }
            case "license-remove":
                Print(await licenses.RemoveAsync(Scope, Plugin(), ct), false);
                return 0;
            case "license-settings":
            {
                var current = (await licenses.GetSettingsAsync(Scope, ct)).Options;
                if (parsed.Has("warning-days") || parsed.Has("email-rule") || parsed.Has("user"))
                {
                    var days = parsed.Value("warning-days") is { } text ? int.Parse(text, CultureInfo.InvariantCulture) : current.ExpiryWarningDays;
                    var rule = parsed.Value("email-rule") ?? (parsed.Has("user") ? LicenseEmailRules.SpecificUser : current.EmailRule);
                    current = (await licenses.SetSettingsAsync(Scope, new PluginLicenseOptions(days, rule, parsed.Value("user") ?? current.UserId), ct)).Options;
                }
                Console.WriteLine($"Expiry warning: {current.ExpiryWarningDays} day(s) before (and 7 days, 1 day)");
                Console.WriteLine($"E-mail rule:    {current.EmailRule}" + (current.UserId is { } user ? $" (user {user})" : ""));
                return 0;
            }
            case "seat-claim":
            {
                if (parsed.Arguments.Count < 3 || !int.TryParse(parsed.Arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var seat)) return Fail(Usage);
                Print(await licenses.ClaimSeatAsync(Scope, Plugin(), new SeatClaimRequest(seat), ct), false);
                return 0;
            }
            case "seat-request":
            {
                var output = parsed.Value("out") ?? throw new ArgumentException("--out <file.ciseatreq> is required.");
                var replaces = parsed.Value("replaces") is { } receipt ? Convert.ToBase64String(await File.ReadAllBytesAsync(Path.GetFullPath(receipt))) : null;
                var result = await licenses.CreateActivationRequestAsync(Scope, Plugin(), new SeatActivationBody(Required(parsed, "email"), Seat(parsed), replaces), ct);
                await File.WriteAllBytesAsync(Path.GetFullPath(output), result.Content);
                Console.WriteLine($"{Path.GetFullPath(output)}: {result.Message}");
                return 0;
            }
            case "seat-activate-online":
                Print(await licenses.ActivateOnlineAsync(Scope, Plugin(), new SeatActivationBody(Required(parsed, "email"), Seat(parsed)), ct), false);
                return 0;
            case "seat-import":
            {
                if (parsed.Arguments.Count < 3) return Fail(Usage);
                Print(await licenses.ImportSeatCertificateAsync(Scope, Plugin(), await File.ReadAllBytesAsync(Path.GetFullPath(parsed.Arguments[2])), ct), false);
                return 0;
            }
            case "seat-deactivate":
            {
                var output = parsed.Value("out") ?? throw new ArgumentException("--out <file.ciseatrcpt> is required (the receipt for the publisher).");
                var result = await licenses.DeactivateSeatAsync(Scope, Plugin(), new SeatDeactivationBody(parsed.Value("certificate"), parsed.Value("reason"), parsed.Has("online")), ct);
                await File.WriteAllBytesAsync(Path.GetFullPath(output), result.Content);
                Console.WriteLine($"{Path.GetFullPath(output)}: {result.Message}");
                return 0;
            }
            case "seat-receipt":
            {
                if (parsed.Arguments.Count < 3) return Fail(Usage);
                var output = parsed.Value("out") ?? throw new ArgumentException("--out <file.ciseatrcpt> is required.");
                var result = await licenses.GetReceiptAsync(Scope, Plugin(), parsed.Arguments[2], ct);
                await File.WriteAllBytesAsync(Path.GetFullPath(output), result.Content);
                Console.WriteLine($"{Path.GetFullPath(output)}: {result.Message}");
                return 0;
            }
            default:
                return Fail(Usage);
        }
    }

    private static string Required(ParsedCommand parsed, string name) => parsed.Value(name) ?? throw new ArgumentException($"--{name} is required.");

    private static int? Seat(ParsedCommand parsed) => parsed.Value("seat") is { } text ? int.Parse(text, CultureInfo.InvariantCulture) : null;

    private static void Print(PluginLicenseInfo license, bool json)
    {
        if (json)
        {
            Console.WriteLine(JsonSerializer.Serialize(license, Json));
            return;
        }
        Console.WriteLine($"State:     {license.Lifecycle}" + (license.Status?.Message is { } message ? $" - {message}" : license.HostMessage is { } host ? $" - {host}" : ""));
        if (!license.Installed) return;
        Console.WriteLine($"License:   {license.LicenseId} (format {license.FormatVersion}) for {license.Licensee}");
        Console.WriteLine($"Term:      " + (license.ExpiresAt is { } until ? $"until {until:u} ({license.DaysLeft} day(s) left)" : "perpetual"));
        if (license.Details is not { } d) return;
        Console.WriteLine($"Customer:  {d.Customer.Email}" + (d.Account.CustomerMatched ? $" - matches {d.Account.CustomerAccount}" : $" - MISMATCH: {d.Account.CustomerReason}"));
        Console.WriteLine($"Plugins:   {string.Join(", ", d.PluginIds)}" + (d.Edition is { } edition ? $"; edition {edition}" : ""));
        Console.WriteLine($"Lineage:   subscription {d.SubscriptionId}" + (d.PreviousLicenseId is { } previous ? $", renews {previous}" : ""));
        Console.WriteLine($"Seats:     {d.Seats.Count} {d.Seats.Kind} seat(s); installation {d.Seats.InstanceId}, server {d.Seats.HostFingerprint}");
        Console.WriteLine($"This seat: " + (d.Seats.ThisSeat is { } s ? $"seat {s.Seat} for {s.Email} ({s.Source}{(s.CertificateId is null ? "" : " " + s.CertificateId)})" : "not activated"));
        foreach (var e in d.Account.SeatEmails.Where(e => !e.Matched)) Console.WriteLine($"Mismatch:  seat e-mail {e.Email}: {e.Reason}");
        foreach (var c in d.Seats.Certificates)
            Console.WriteLine($"  certificate {c.CertificateId} seat {c.Seat} {c.Email} {(c.DeactivatedAt is null ? "active" : "released " + c.DeactivatedAt.Value.ToString("u", CultureInfo.InvariantCulture))} ({c.Verification})");
        foreach (var r in d.Seats.Receipts) Console.WriteLine($"  receipt {r.ReceiptId} seat {r.Seat} ({r.Kind}) {r.ReleasedAt:u} by {r.ReleasedBy}");
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        return 2;
    }
}
