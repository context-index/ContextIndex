// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ContextIndex.Cli.Framework;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.Extensions.DependencyInjection;
using static ContextIndex.Cli.Framework.Api;

namespace ContextIndex.Cli.Commands;

/// <summary>
/// <c>contextindex plugins licenses|license|license-set|license-remove|license-settings|seat-*</c>: the license actions of Administration →
/// Plugins (renewal without reinstalling, seats, online activation and hardware transfer, the offline files where the publisher arranged
/// them) in both modes: local mode works on the data directory with the same validation and audit log, remote mode calls the HTTP API.
/// Seat activation needs an internet connection on the machine that activates (the server in remote mode).
/// </summary>
public static class PluginLicenseCommands
{
    private const string Licenses = "api/v1/admin/plugins/licenses";
    private static AccessScope Scope => CliIdentity.Administrator;

    private static readonly CliOption Email = CliOption.Text("email", "e-mail", "The e-mail of the person the seat is for (an enabled account of the installation).");
    private static readonly CliOption Seat = CliOption.Text("seat", "n", "The seat number (a reserved seat, or the seat being replaced); default: any free seat.");
    private static readonly CliOption Out = CliOption.Text("out", "file", "Where to write the file.");

    public static IEnumerable<CliCommand> All()
    {
        yield return new("plugins licenses", "", "Installed plugin licenses with their state (valid, expiring soon, grace, seat not activated, hardware changed, ...).",
            CliModes.Both, [], "GET /api/v1/admin/plugins/licenses", [], ListAsync);
        yield return new("plugins license", "<plugin-id>", "One license: state, customer, term, seats, account match and hardware binding.", CliModes.Both, [],
            "GET /api/v1/admin/plugins/licenses/{pluginId}", [], ShowAsync);
        yield return new("plugins license-set", "<plugin-id> <license.cilic>", "Install, replace or renew a license (a renewal applies without reinstalling the plugin).",
            CliModes.Both, [], "PUT /api/v1/admin/plugins/licenses/{pluginId}", ["plugin.license.uploaded", "plugin.license.renewed"], SetAsync);
        yield return new("plugins license-remove", "<plugin-id>", "Remove a plugin license (the plugin's data is kept).", CliModes.Both, [],
            "DELETE /api/v1/admin/plugins/licenses/{pluginId}", ["plugin.license.removed"], RemoveAsync, Confirm: true);
        yield return new("plugins license-settings", "", "Show or change the license settings: expiry warning, e-mail rule; shows whether offline activation is allowed.",
            CliModes.Both,
            [CliOption.Text("warning-days", "n", "Warn this many days before a license expires (1-365)."),
             CliOption.Text("email-rule", "rule", "any-administrator or specific-user."), CliOption.Text("user", "user-id", "The account of the specific-user rule.")],
            "GET /api/v1/admin/plugins/license-settings, PUT /api/v1/admin/plugins/license-settings", ["plugin.license.settings-changed"], SettingsAsync,
            Details: "Offline activation is a server setting (ContextIndex:Plugins:Licensing:AllowOfflineActivation, off by default, only by arrangement with " +
                     "the publisher); it is shown here but cannot be changed with the CLI.");
        yield return new("plugins seat-activate-online", "<plugin-id>", "Activate a seat online through the publisher's license service (needs an internet connection).",
            CliModes.Both, [Email, Seat], "POST /api/v1/admin/plugins/licenses/{pluginId}/seats/activate-online", ["plugin.license.seat-activated-online"],
            c => ActivateAsync(c, transfer: false),
            Details: "The request is signed with the installation key and carries this machine's hardware binding (component hashes only). A reserved seat is " +
                     "claimed by giving its number with --seat.");
        yield return new("plugins seat-transfer", "<plugin-id>", "Move this installation's seat that is bound to other hardware (hardware changed) to this machine, online.",
            CliModes.Both, [Email], "POST /api/v1/admin/plugins/licenses/{pluginId}/seats/transfer", ["plugin.license.seat-transferred"],
            c => ActivateAsync(c, transfer: true),
            Details: "The publisher counts hardware transfers against the transfer limit of the subscription.");
        yield return new("plugins seat-claim", "<plugin-id> <seat>", "Activate a reserved seat locally (offline activation only, by arrangement with the publisher).",
            CliModes.Both, [], "POST /api/v1/admin/plugins/licenses/{pluginId}/seats/claim", ["plugin.license.seat-activated"], ClaimAsync);
        yield return new("plugins seat-request", "<plugin-id>", "Write an activation request file for the publisher (offline activation only).", CliModes.Both,
            [Email, Out, Seat, CliOption.Text("replaces", "receipt-file", "Seat replacement: the deactivation receipt of the released seat.")],
            "POST /api/v1/admin/plugins/licenses/{pluginId}/seats/request", ["plugin.license.seat-request-exported"], RequestAsync);
        yield return new("plugins seat-import", "<plugin-id> <seat.ciseat>", "Import a seat certificate file from the publisher (offline activation only).", CliModes.Both, [],
            "PUT /api/v1/admin/plugins/licenses/{pluginId}/seats/certificate", ["plugin.license.seat-certificate-imported"], ImportAsync);
        yield return new("plugins seat-deactivate", "<plugin-id>", "Release this machine's seat and write the signed deactivation receipt.", CliModes.Both,
            [Out, CliOption.Text("certificate", "id", "A specific seat certificate (for example one bound to old hardware)."),
             CliOption.Text("reason", "text", "Why the seat is released (at most 500 characters)."),
             CliOption.Flag("online", "Report the release to the license service (the default when the license names one)."),
             CliOption.Flag("no-online", "Do not report the release online (send the receipt yourself).")],
            "POST /api/v1/admin/plugins/licenses/{pluginId}/seats/deactivate", ["plugin.license.seat-deactivated"], DeactivateAsync, Confirm: true);
        yield return new("plugins seat-receipt", "<plugin-id> <receipt-id>", "Write a deactivation receipt created earlier (to send it again).", CliModes.Both, [Out],
            "GET /api/v1/admin/plugins/licenses/{pluginId}/seats/receipts/{receiptId}", [], ReceiptAsync);
    }

    private static string Plugin(CliContext c) => c.Argument(0, "plugin id");

    private static PluginLicenseService Service(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<PluginLicenseService>();

    private static async Task<int> ListAsync(CliContext c)
    {
        IReadOnlyList<PluginLicenseEntry> all;
        if (c.IsRemote)
        {
            var node = await c.Remote.GetAsync(Licenses);
            if (c.Json) { c.PrintNode(node); return 0; }
            all = node.Deserialize<List<PluginLicenseEntry>>(CliOutput.Web) ?? [];
        }
        else
        {
            using var scope = c.CreateScope();
            all = await Service(scope).ListAsync(CancellationToken.None);
            if (c.Json) { c.Print(all); return 0; }
        }
        foreach (var (pluginId, license) in all)
            c.Line($"{pluginId}  {license.Lifecycle}  {license.LicenseId}  {license.Licensee}  " +
                   (license.ExpiresAt is { } until ? $"expires {until:yyyy-MM-dd} ({license.DaysLeft} day(s))" : "perpetual") +
                   (license.Details is { } d ? $"  seats {d.Seats.Count} {d.Seats.Kind}, this installation: {(d.Seats.ThisSeat is { } s ? $"seat {s.Seat} ({s.Source})" : "none")}" : ""));
        if (all.Count == 0) c.Line("No plugin licenses installed.");
        return 0;
    }

    private static async Task<int> ShowAsync(CliContext c)
    {
        if (c.IsRemote) return await PrintRemoteAsync(c, await c.Remote.GetAsync($"{Licenses}/{E(Plugin(c))}"));
        using var scope = c.CreateScope();
        Print(c, await Service(scope).GetAsync(Plugin(c), CancellationToken.None));
        return 0;
    }

    private static async Task<int> SetAsync(CliContext c)
    {
        var file = Path.GetFullPath(c.Argument(1, "license file"));
        if (!File.Exists(file)) throw new CliException($"'{file}' does not exist.");
        var bytes = await File.ReadAllBytesAsync(file);
        if (c.IsRemote)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            using var response = await c.Remote.SendRawAsync(HttpMethod.Put, RemoteApi.Query($"{Licenses}/{E(Plugin(c))}", ("fileName", Path.GetFileName(file))), content);
            return await PrintRemoteAsync(c, JsonNode.Parse(await response.Content.ReadAsStringAsync()));
        }
        using var scope = c.CreateScope();
        Print(c, await Service(scope).UploadAsync(Scope, Plugin(c), bytes, Path.GetFileName(file), CancellationToken.None));
        return 0;
    }

    private static async Task<int> RemoveAsync(CliContext c)
    {
        c.Confirm($"Remove the license of {Plugin(c)}? The plugin's data is kept.");
        if (c.IsRemote) return await PrintRemoteAsync(c, await c.Remote.DeleteAsync($"{Licenses}/{E(Plugin(c))}"));
        using var scope = c.CreateScope();
        Print(c, await Service(scope).RemoveAsync(Scope, Plugin(c), CancellationToken.None));
        return 0;
    }

    private static async Task<int> SettingsAsync(CliContext c)
    {
        const string path = "api/v1/admin/plugins/license-settings";
        var change = c.Has("warning-days") || c.Has("email-rule") || c.Has("user");
        PluginLicenseSettings settings;
        using var scope = c.IsRemote ? null : c.CreateScope();
        settings = c.IsRemote
            ? (await c.Remote.GetAsync(path)).Deserialize<PluginLicenseSettings>(CliOutput.Web)!
            : await Service(scope!).GetSettingsAsync(Scope, CancellationToken.None);
        if (change)
        {
            var current = settings.Options;
            var next = new PluginLicenseOptions(c.IntValue("warning-days") ?? current.ExpiryWarningDays,
                c.Value("email-rule") ?? (c.Has("user") ? LicenseEmailRules.SpecificUser : current.EmailRule), c.Value("user") ?? current.UserId);
            settings = c.IsRemote
                ? (await c.Remote.PutAsync(path, CliContext.ToNode(next))).Deserialize<PluginLicenseSettings>(CliOutput.Web)!
                : await Service(scope!).SetSettingsAsync(Scope, next, CancellationToken.None);
        }
        c.Print(settings, x =>
        {
            x.Line($"Expiry warning: {settings.Options.ExpiryWarningDays} day(s) before (and 7 days, 1 day)");
            x.Line($"E-mail rule:    {settings.Options.EmailRule}" + (settings.Options.UserId is { } user ? $" (user {user})" : ""));
            x.Line($"Offline activation: {(settings.OfflineActivationAllowed ? "allowed on this server (only for licenses the publisher issued for offline use)" : "off - seats are activated online")}");
        });
        return 0;
    }

    private static async Task<int> ActivateAsync(CliContext c, bool transfer)
    {
        var body = new SeatActivationBody(c.Value("email") ?? throw new CliException("--email is required."), transfer ? null : c.IntValue("seat"), null, transfer);
        if (c.IsRemote)
            return await PrintRemoteAsync(c, await c.Remote.PostAsync($"{Licenses}/{E(Plugin(c))}/seats/{(transfer ? "transfer" : "activate-online")}", CliContext.ToNode(body)));
        using var scope = c.CreateScope();
        Print(c, await Service(scope).ActivateOnlineAsync(Scope, Plugin(c), body, CancellationToken.None));
        return 0;
    }

    private static async Task<int> ClaimAsync(CliContext c)
    {
        if (!int.TryParse(c.Argument(1, "seat"), NumberStyles.None, CultureInfo.InvariantCulture, out var seat)) throw new CliException("The seat is a number.");
        if (c.IsRemote) return await PrintRemoteAsync(c, await c.Remote.PostAsync($"{Licenses}/{E(Plugin(c))}/seats/claim", new JsonObject { ["seat"] = seat }));
        using var scope = c.CreateScope();
        Print(c, await Service(scope).ClaimSeatAsync(Scope, Plugin(c), new SeatClaimRequest(seat), CancellationToken.None));
        return 0;
    }

    private static async Task<int> RequestAsync(CliContext c)
    {
        var output = c.Value("out") ?? throw new CliException("--out <file.ciseatreq> is required.");
        var replaces = c.Value("replaces") is { } receipt ? Convert.ToBase64String(await File.ReadAllBytesAsync(Path.GetFullPath(receipt))) : null;
        var body = new SeatActivationBody(c.Value("email") ?? throw new CliException("--email is required."), c.IntValue("seat"), replaces);
        return await WriteFileAsync(c, output, "seats/request", HttpMethod.Post, body,
            scope => Service(scope).CreateActivationRequestAsync(Scope, Plugin(c), body, CancellationToken.None));
    }

    private static async Task<int> ImportAsync(CliContext c)
    {
        var bytes = await File.ReadAllBytesAsync(Path.GetFullPath(c.Argument(1, "seat certificate file")));
        if (c.IsRemote)
        {
            var content = new ByteArrayContent(bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await c.Remote.SendRawAsync(HttpMethod.Put, $"{Licenses}/{E(Plugin(c))}/seats/certificate", content);
            return await PrintRemoteAsync(c, JsonNode.Parse(await response.Content.ReadAsStringAsync()));
        }
        using var scope = c.CreateScope();
        Print(c, await Service(scope).ImportSeatCertificateAsync(Scope, Plugin(c), bytes, CancellationToken.None));
        return 0;
    }

    private static async Task<int> DeactivateAsync(CliContext c)
    {
        var output = c.Value("out") ?? throw new CliException("--out <file.ciseatrcpt> is required (the receipt for the publisher).");
        c.Confirm($"Release the seat of {Plugin(c)} on this machine? The plugin stops its licensed work here (its data is kept).");
        bool? online = c.Has("no-online") ? false : c.Has("online") ? true : null;
        var body = new SeatDeactivationBody(c.Value("certificate"), c.Value("reason"), online);
        return await WriteFileAsync(c, output, "seats/deactivate", HttpMethod.Post, body,
            scope => Service(scope).DeactivateSeatAsync(Scope, Plugin(c), body, CancellationToken.None));
    }

    private static async Task<int> ReceiptAsync(CliContext c)
    {
        var output = c.Value("out") ?? throw new CliException("--out <file.ciseatrcpt> is required.");
        var receipt = c.Argument(1, "receipt id");
        return await WriteFileAsync(c, output, $"seats/receipts/{E(receipt)}", HttpMethod.Get, null,
            scope => Service(scope).GetReceiptAsync(Scope, Plugin(c), receipt, CancellationToken.None));
    }

    /// <summary>A command whose answer is a file (activation request, receipt): written to <paramref name="output"/>.</summary>
    private static async Task<int> WriteFileAsync(CliContext c, string output, string path, HttpMethod method, object? body,
        Func<IServiceScope, Task<PluginLicenseFileResult>> local)
    {
        var target = Path.GetFullPath(output);
        string message;
        if (c.IsRemote)
        {
            using var response = await c.Remote.SendRawAsync(method, $"{Licenses}/{E(Plugin(c))}/{path}",
                body is null ? null : new StringContent(CliContext.ToNode(body)!.ToJsonString(), Encoding.UTF8, "application/json"));
            await File.WriteAllBytesAsync(target, await response.Content.ReadAsByteArrayAsync());
            message = "Written.";
        }
        else
        {
            using var scope = c.CreateScope();
            var result = await local(scope);
            await File.WriteAllBytesAsync(target, result.Content);
            message = result.Message;
        }
        c.Print(new { file = target, message }, x => x.Line($"{target}: {message}"));
        return 0;
    }

    private static Task<int> PrintRemoteAsync(CliContext c, JsonNode? node)
    {
        if (c.Json) c.PrintNode(node);
        else if (node.Deserialize<PluginLicenseInfo>(CliOutput.Web) is { } license) Human(c, license);
        return Task.FromResult(0);
    }

    private static void Print(CliContext c, PluginLicenseInfo license) => c.Print(license, x => Human(x, license));

    private static void Human(CliContext c, PluginLicenseInfo license)
    {
        c.Line($"State:     {license.Lifecycle}" + (license.Status?.Message is { } message ? $" - {message}" : license.HostMessage is { } host ? $" - {host}" : ""));
        if (!license.Installed) return;
        c.Line($"License:   {license.LicenseId} (format {license.FormatVersion}) for {license.Licensee}");
        c.Line("Term:      " + (license.ExpiresAt is { } until ? $"until {until.ToString("u", CultureInfo.InvariantCulture)} ({license.DaysLeft} day(s) left)" : "perpetual"));
        if (license.Details is not { } d) return;
        c.Line($"Customer:  {d.Customer.Email}" + (d.Account.CustomerMatched ? $" - matches {d.Account.CustomerAccount}" : $" - MISMATCH: {d.Account.CustomerReason}"));
        c.Line($"Plugins:   {string.Join(", ", d.PluginIds)}" + (d.Edition is { } edition ? $"; edition {edition}" : ""));
        c.Line($"Lineage:   subscription {d.SubscriptionId}" + (d.PreviousLicenseId is { } previous ? $", renews {previous}" : ""));
        if (d.Activation is { } activation)
            c.Line("Activation: " + (activation.OfflineAvailable ? "online or offline (arranged with the publisher)" : "online") +
                   (activation.ServiceHost is { } service ? $" via {service}" : " - the license names no license service"));
        c.Line($"Seats:     {d.Seats.Count} {d.Seats.Kind} seat(s); installation {d.Seats.InstanceId}, server {d.Seats.HostFingerprint}");
        c.Line("This seat: " + (d.Seats.ThisSeat is { } s ? $"seat {s.Seat} for {s.Email} ({s.Source}{(s.CertificateId is null ? "" : " " + s.CertificateId)})" : "not activated"));
        if (d.Hardware is { } hardware)
            c.Line($"Hardware:  {hardware.Required} of the bound components must match; this machine: {string.Join(", ", hardware.Components)}" +
                   (hardware.Matched is { } matched ? $"; {matched} of {hardware.Bound} match" : "") +
                   (hardware.Changed ? $" - HARDWARE CHANGED (seat {hardware.ChangedSeat}): contextindex plugins seat-transfer" : ""));
        foreach (var e in d.Account.SeatEmails.Where(e => !e.Matched)) c.Line($"Mismatch:  seat e-mail {e.Email}: {e.Reason}");
        foreach (var cert in d.Seats.Certificates)
            c.Line($"  certificate {cert.CertificateId} seat {cert.Seat} {cert.Email} " +
                   $"{(cert.DeactivatedAt is null ? "active" : "released " + cert.DeactivatedAt.Value.ToString("u", CultureInfo.InvariantCulture))} ({cert.Verification})");
        foreach (var r in d.Seats.Receipts) c.Line($"  receipt {r.ReceiptId} seat {r.Seat} ({r.Kind}) {r.ReleasedAt.ToString("u", CultureInfo.InvariantCulture)} by {r.ReleasedBy}");
    }
}
