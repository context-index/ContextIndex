// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Identity;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// Online seat activation against a local fake license service (<see cref="FakeLicenseService"/>, the contract of <see cref="LicenseServiceProtocol"/>) with
/// the licensed sample plugin in a running host: activation binds the seat to this machine's hardware (component hashes only - no raw
/// hardware id in any request, log, audit entry or stored setting), the offline path is refused by default, no connection gives a clear
/// error after the retries, refusals carry the service's code, and a seat bound to other hardware is transferred online within the
/// publisher's transfer limit.
/// </summary>
public sealed class LicenseServiceTests : IAsyncLifetime
{
    private const string Id = "sample-licensed-gherkin";
    private const string Buyer = "buyer@example.com";
    private const string Service = "https://licensing.example.test/api";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly PublisherKeyPair publisher = PackageWebFactory.DevelopmentPublisher;
    private readonly LogCapture logs = new();
    private FakeLicenseService service = null!;
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    private async Task StartAsync(bool allowOffline = false)
    {
        service = new FakeLicenseService(publisher);
        factory = new PackageWebFactory(new Dictionary<string, string?>
        {
            ["ContextIndex:Plugins:Licensing:AllowOfflineActivation"] = allowOffline ? "true" : "false",
            ["ContextIndex:Plugins:Licensing:ServiceAttempts"] = "3",
            ["ContextIndex:Plugins:Licensing:ServiceRetryDelayMilliseconds"] = "10",
        }, services =>
        {
            services.AddLogging(b => b.AddProvider(logs).SetMinimumLevel(LogLevel.Trace));
            services.AddHttpClient(LicenseServiceClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => service);
        });
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True((await users.SetEmailAsync((await users.FindByNameAsync("admin"))!, Buyer)).Succeeded);
    }

    public async ValueTask DisposeAsync()
    {
        admin?.Dispose();
        if (factory is not null) await factory.DisposeAsync();
    }

    private async Task<string> InstallSampleAsync()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var sample = Path.Combine(root, "samples", "ContextIndex.Samples.LicensedAnalyzer");
        var source = File.ReadAllText(Path.Combine(sample, "LicensedGherkinPlugin.cs"))
            .Replace("internal const string PublisherPublicKey = \"\";", $"internal const string PublisherPublicKey = \"{publisher.PublicKey}\";", StringComparison.Ordinal);
        var licensing = typeof(LicenseGuard).Assembly.Location;
        var package = TestPackages.PackForCurrentHost(new Dictionary<string, byte[]>
        {
            ["ContextIndex.Samples.LicensedAnalyzer.dll"] = TestPackages.Compile("ContextIndex.Samples.LicensedAnalyzer", source, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = File.ReadAllBytes(Path.Combine(sample, PluginPackageArchive.ManifestFileName)),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "Sample publisher"));
        var content = new ByteArrayContent(package);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        var installed = await admin.PostAsync("/api/v1/admin/plugins/packages?fileName=licensed.cipkg", content, Ct);
        Assert.True(installed.StatusCode == HttpStatusCode.OK, await installed.Content.ReadAsStringAsync(Ct));
        var overview = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);
        var plugin = overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == Id && p.GetProperty("fileOnDisk").GetBoolean());
        var approved = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = Id,
        }, Ct);
        Assert.True(approved.StatusCode == HttpStatusCode.OK, await approved.Content.ReadAsStringAsync(Ct));
        return overview.GetProperty("instanceId").GetString()!;
    }

    /// <summary>A license with online activation (service URL) and hardware binding; reserved seat 2 for the buyer.</summary>
    private byte[] License(string licenseId = "LIC-ON", bool offline = false)
    {
        var license = LicenseIssuer.Issue(new LicensePayload
        {
            FormatVersion = 2, LicenseId = licenseId, Customer = new LicenseCustomer(Buyer, "Bea Buyer", "Example GmbH"), PluginIds = [Id],
            IssuedAt = DateTimeOffset.UtcNow.AddMinutes(-5), ExpiresAt = DateTimeOffset.UtcNow.AddDays(200), GraceDays = 5, Features = ["scenarios"],
            Seats = new LicenseSeats { Count = 2, Assigned = [new LicenseSeat(2, Buyer, null, null, DateTimeOffset.UtcNow.AddMinutes(-5))] },
            ServiceUrl = Service, Hardware = LicenseHardwarePolicy.Create(iterations: LicenseHardwarePolicy.MinIterations), OfflineActivation = offline ? true : null,
        }, publisher.PrivateKeyPem);
        service.Register(license);
        return license;
    }

    private async Task<JsonElement> PutLicenseAsync(byte[] license)
    {
        var response = await admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}?fileName=license.cilic", new ByteArrayContent(license), Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<(HttpStatusCode Status, string Body)> PostAsync(string path, object body)
    {
        var response = await admin.PostAsJsonAsync($"/api/v1/admin/plugins/licenses/{Id}/{path}", body, Ct);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(Ct));
    }

    private static string State(JsonElement license) => license.GetProperty("status").GetProperty("state").GetString()!;

    private async Task<JsonElement> LicenseAsync() => await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/plugins/licenses/{Id}", Ct);

    /// <summary>Raw local identifiers that must never leave the installation: the OS machine id and the data folder's instance key.</summary>
    private List<string> RawIdentifiers()
    {
        var raw = new List<string>();
        if (OperatingSystem.IsWindows())
        {
            using var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            if (key?.GetValue("MachineGuid") is string guid) raw.Add(guid);
        }
        else if (File.Exists("/etc/machine-id"))
        {
            raw.Add(File.ReadAllText("/etc/machine-id").Trim());
        }
        var instanceKey = Path.Combine(factory.DataDirectory, LocalLicenseMachine.FolderName, LocalLicenseMachine.KeyFileName);
        if (File.Exists(instanceKey)) raw.Add(File.ReadAllText(instanceKey).Trim());
        return raw.Where(r => r.Length >= 8).ToList();
    }

    [Fact]
    public async Task Online_activation_binds_the_seat_to_this_machine_and_no_raw_hardware_id_leaves_the_installation()
    {
        await StartAsync();
        await InstallSampleAsync();
        await factory.CreateLinesProjectAsync("specs", ".feature", "Feature: Checkout\n\n  Scenario: Pay by card\n");
        var installed = await PutLicenseAsync(License());
        Assert.Equal(PluginLicenseStates.SeatNotActivated, State(installed));
        var activation = installed.GetProperty("details").GetProperty("activation");
        Assert.True(activation.GetProperty("onlineRequired").GetBoolean());
        Assert.Equal("licensing.example.test", activation.GetProperty("serviceHost").GetString());

        // The offline path is off by default: activation request, seat certificate file and local claims are refused with the reason.
        var request = await PostAsync("seats/request", new { email = Buyer });
        Assert.Equal(HttpStatusCode.BadRequest, request.Status);
        Assert.Contains("Offline activation is switched off", request.Body, StringComparison.Ordinal);
        var claim = await PostAsync("seats/claim", new { seat = 2 });
        Assert.Equal(HttpStatusCode.BadRequest, claim.Status);
        Assert.Contains("Reserved seats can only be claimed online", claim.Body, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/certificate", new ByteArrayContent("{}"u8.ToArray()), Ct)).StatusCode);
        Assert.Empty(service.Calls);

        // Online: the reserved seat 2 is claimed through the license service; the certificate is bound to this machine's hardware.
        var activated = await PostAsync("seats/activate-online", new { email = Buyer, seat = 2 });
        Assert.True(activated.Status == HttpStatusCode.OK, activated.Body);
        var info = JsonDocument.Parse(activated.Body).RootElement;
        Assert.Equal(PluginLicenseStates.Valid, State(info));
        var seats = info.GetProperty("details").GetProperty("seats");
        Assert.Equal((2, "certificate"), (seats.GetProperty("thisSeat").GetProperty("seat").GetInt32(), seats.GetProperty("thisSeat").GetProperty("source").GetString()));
        var hardware = info.GetProperty("details").GetProperty("hardware");
        Assert.Equal(2, hardware.GetProperty("required").GetInt32());
        Assert.Equal(hardware.GetProperty("bound").GetInt32(), hardware.GetProperty("matched").GetInt32());
        Assert.False(hardware.GetProperty("changed").GetBoolean());
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("specs")).Status);

        // The request followed the contract: protocol header, idempotency key = request id, signed request with component hashes only.
        var call = Assert.Single(service.Calls);
        Assert.Equal("/api/v1/activations", call.Path);
        Assert.Equal(LicenseServiceProtocol.RequestContentType, call.ContentType);
        Assert.Equal("1", call.Headers[LicenseServiceProtocol.ProtocolHeader]);
        var sent = SeatFiles.ReadRequest(call.Body);
        Assert.True(sent.Valid, sent.Message);
        Assert.Equal("installation", sent.Integrity);
        Assert.Equal(sent.Payload!.RequestId, call.Headers[LicenseServiceProtocol.IdempotencyHeader]);
        Assert.Equal((SeatActivationPurposes.Activation, 2), (sent.Payload.Purpose, sent.Payload.Seat));
        Assert.NotNull(sent.Payload.Machine);
        Assert.All(sent.Payload.Machine!.Values, h => Assert.Matches("^[0-9a-f]{32}$", h));
        Assert.StartsWith("ContextIndex/", call.Headers["User-Agent"], StringComparison.Ordinal);

        // Releasing reports the receipt online (the default when the license names a service).
        var released = await PostAsync("seats/deactivate", new { reason = "new laptop" });
        Assert.True(released.Status == HttpStatusCode.OK, released.Body);
        Assert.Equal("/api/v1/deactivations", service.Calls.Last().Path);
        Assert.Equal(PluginLicenseStates.SeatNotActivated, State(await LicenseAsync()));

        // Audited with the outcome and the binding's component names - never values.
        var audit = await factory.AuditAsync("plugin.license.");
        var entry = Assert.Single(audit, a => a.Action == "plugin.license.seat-activated-online");
        Assert.True(entry.Success);
        Assert.Contains("hardware binding:", entry.Details, StringComparison.Ordinal);
        Assert.Contains("online via licensing.example.test", entry.Details, StringComparison.Ordinal);
        Assert.Contains(audit, a => a.Action == "plugin.license.seat-deactivated" && a.Details!.Contains("confirmed the release", StringComparison.Ordinal));

        // No raw hardware id in any request, log entry, audit entry, stored setting or API answer.
        var raw = RawIdentifiers();
        Assert.NotEmpty(raw);
        string settings;
        using (var scope = factory.Services.CreateScope())
            settings = string.Join("\n", await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().Settings.AsNoTracking().Select(s => s.Key + "=" + s.Value).ToListAsync(Ct));
        var everything = string.Join("\n", service.AllSentText, logs.AllText, string.Join("\n", audit.Select(a => a.Details)), settings, activated.Body, released.Body);
        foreach (var value in raw) Assert.DoesNotContain(value, everything, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("licensing.example.test", logs.AllText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_connection_activation_fails_with_a_clear_error_after_retries_and_refusals_carry_the_service_code()
    {
        await StartAsync();
        await InstallSampleAsync();
        await PutLicenseAsync(License("LIC-NET"));

        service.Offline = true;
        var offline = await PostAsync("seats/activate-online", new { email = Buyer });
        Assert.Equal(HttpStatusCode.BadRequest, offline.Status);
        Assert.Contains("No connection to the license service licensing.example.test", offline.Body, StringComparison.Ordinal);
        Assert.Contains("requires an internet connection", offline.Body, StringComparison.Ordinal);
        Assert.Equal(3, service.Calls.Count); // ServiceAttempts = 3
        Assert.Single(service.Calls.Select(c => c.Headers[LicenseServiceProtocol.IdempotencyHeader]).Distinct()); // retries repeat the same request
        Assert.Equal(PluginLicenseStates.SeatNotActivated, State(await LicenseAsync()));
        Assert.Contains(await factory.AuditAsync("plugin.license.seat-activated-online"), a => !a.Success && a.Details!.Contains("unreachable", StringComparison.Ordinal));

        // Temporary refusals (503, 429) are retried; the third attempt succeeds.
        service.Offline = false;
        service.Scripted.Enqueue((HttpStatusCode.ServiceUnavailable, LicenseServiceErrors.ServiceUnavailable));
        service.Scripted.Enqueue((HttpStatusCode.TooManyRequests, LicenseServiceErrors.RateLimited));
        var retried = await PostAsync("seats/activate-online", new { email = Buyer });
        Assert.True(retried.Status == HttpStatusCode.OK, retried.Body);
        Assert.Equal(PluginLicenseStates.Valid, State(JsonDocument.Parse(retried.Body).RootElement));

        // Permanent refusals are not retried and say what to do.
        var before = service.Calls.Count;
        service.Scripted.Enqueue((HttpStatusCode.Conflict, LicenseServiceErrors.SeatUnavailable));
        var full = await PostAsync("seats/activate-online", new { email = Buyer });
        Assert.Equal(HttpStatusCode.BadRequest, full.Status);
        Assert.Contains("All seats of the license LIC-NET are in use", full.Body, StringComparison.Ordinal);
        Assert.Equal(before + 1, service.Calls.Count);
        service.Scripted.Enqueue((HttpStatusCode.Forbidden, LicenseServiceErrors.LicenseRevoked));
        Assert.Contains("no longer accepts the license LIC-NET (license-revoked)", (await PostAsync("seats/activate-online", new { email = Buyer })).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_seat_bound_to_other_hardware_reports_hardware_changed_and_is_transferred_online_within_the_transfer_limit()
    {
        // Offline activation arranged (server setting and license) to import a certificate that is bound to another machine.
        await StartAsync(allowOffline: true);
        var instance = await InstallSampleAsync();
        var license = License("LIC-HW", offline: true);
        await PutLicenseAsync(license);
        var policy = LicenseVerifier.Peek(license).Payload!.Hardware!;
        var otherMachine = MachineIdentity.FromValues(new Dictionary<string, string>
        {
            [MachineFingerprint.OsMachineId] = "old-os", [MachineFingerprint.SystemBoard] = "old-board", [MachineFingerprint.DiskSerial] = "old-disk",
        }).Fingerprint(policy, instance);
        var oldCertificate = SeatFiles.IssueCertificate(new SeatCertificate
        {
            CertificateId = "SEAT-OLD-HW", LicenseId = "LIC-HW", SubscriptionId = "LIC-HW", PluginIds = [Id], Seat = 1, Email = Buyer, InstanceId = instance,
            IssuedAt = DateTimeOffset.UtcNow.AddMinutes(-2), Machine = otherMachine,
        }, publisher.PrivateKeyPem);
        var imported = await admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/certificate", new ByteArrayContent(oldCertificate), Ct);
        Assert.True(imported.StatusCode == HttpStatusCode.OK, await imported.Content.ReadAsStringAsync(Ct));
        var changed = await imported.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.True(State(changed) == PluginLicenseStates.HardwareChanged, changed.ToString());
        Assert.Equal(PluginLicenseStates.HardwareChanged, changed.GetProperty("hostState").GetString());
        var hardware = changed.GetProperty("details").GetProperty("hardware");
        Assert.True(hardware.GetProperty("changed").GetBoolean());
        Assert.Equal(1, hardware.GetProperty("changedSeat").GetInt32());

        // The publisher's transfer limit is reached: refused with the date of the next transfer.
        service.TransfersPerPeriod = 0;
        var limited = await PostAsync("seats/transfer", new { email = Buyer });
        Assert.Equal(HttpStatusCode.BadRequest, limited.Status);
        Assert.Contains("the next transfer is possible from 2027-01-01", limited.Body, StringComparison.Ordinal);

        // Within the limit: the seat moves to this machine; the old certificate is replaced.
        service.TransfersPerPeriod = 3;
        var moved = await PostAsync("seats/transfer", new { email = Buyer });
        Assert.True(moved.Status == HttpStatusCode.OK, moved.Body);
        var info = JsonDocument.Parse(moved.Body).RootElement;
        Assert.Equal(PluginLicenseStates.Valid, State(info));
        var sent = SeatFiles.ReadRequest(service.Calls.Last().Body).Payload!;
        Assert.Equal((SeatActivationPurposes.HardwareTransfer, "SEAT-OLD-HW", 1), (sent.Purpose, sent.PreviousCertificateId, sent.Seat));
        Assert.Contains(info.GetProperty("details").GetProperty("seats").GetProperty("certificates").EnumerateArray(),
            c => c.GetProperty("certificateId").GetString() == "SEAT-OLD-HW" && c.GetProperty("deactivatedAt").ValueKind != JsonValueKind.Null);

        // Nothing left to transfer.
        Assert.Contains("holds no seat that is bound to other hardware", (await PostAsync("seats/transfer", new { email = Buyer })).Body, StringComparison.Ordinal);
        var audit = await factory.AuditAsync("plugin.license.seat-transferred");
        Assert.Contains(audit, a => a.Success && a.Details!.Contains("SEAT-OLD-HW", StringComparison.Ordinal));
        Assert.Contains(audit, a => !a.Success && a.Details!.Contains("transfer-limit-reached", StringComparison.Ordinal));
    }
}
