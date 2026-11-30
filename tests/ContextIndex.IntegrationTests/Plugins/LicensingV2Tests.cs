using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Identity;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// License format 2 in a running host with the licensed sample plugin: the customer e-mail matched with local accounts, seats assigned
/// in the license, released with a signed receipt, requested with a signed activation request and granted by a seat certificate,
/// renewal without reinstalling, the lifecycle states, notifications and the audit trail - through the HTTP API.
/// </summary>
public sealed class LicensingV2Tests : IAsyncLifetime
{
    private const string Id = "sample-licensed-gherkin";
    private const string Buyer = "buyer@example.com";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;
    private readonly PublisherKeyPair publisher = PackageWebFactory.DevelopmentPublisher;

    public async ValueTask InitializeAsync()
    {
        // These tests use the offline path (activation request and seat certificate files, local claims): allowed by the server setting and by
        // licenses issued for offline use. The online path is covered by LicenseServiceTests.
        factory = new PackageWebFactory(new Dictionary<string, string?> { ["ContextIndex:Plugins:Licensing:AllowOfflineActivation"] = "true" });
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private async Task SetEmailAsync(string userName, string email)
    {
        using var scope = factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByNameAsync(userName);
        Assert.True((await users.SetEmailAsync(user!, email)).Succeeded);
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

    private LicensePayload Payload(string licenseId, string instance, Func<LicensePayload, LicensePayload>? change = null)
    {
        var payload = new LicensePayload
        {
            FormatVersion = 2, LicenseId = licenseId, Customer = new LicenseCustomer(Buyer, "Bea Buyer", "Example GmbH"), PluginIds = [Id],
            IssuedAt = DateTimeOffset.UtcNow.AddMinutes(-5), ExpiresAt = DateTimeOffset.UtcNow.AddDays(200), GraceDays = 5, Features = ["scenarios"],
            Seats = new LicenseSeats { Count = 2, Assigned = [new LicenseSeat(1, Buyer, instance, null, DateTimeOffset.UtcNow.AddMinutes(-5))] },
            OfflineActivation = true,
        };
        return change is null ? payload : change(payload);
    }

    private async Task<JsonElement> PutLicenseAsync(byte[] license, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}?fileName=license.cilic", new ByteArrayContent(license), Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<JsonElement> LicenseAsync() => await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/plugins/licenses/{Id}", Ct);

    private static string State(JsonElement license) => license.GetProperty("status").GetProperty("state").GetString()!;

    [Fact]
    public async Task A_format_2_license_runs_through_its_whole_lifecycle_without_reinstalling_the_plugin()
    {
        var instance = await InstallSampleAsync();
        await factory.CreateLinesProjectAsync("specs", ".feature", "Feature: Checkout\n\n  Scenario: Pay by card\n");
        var first = LicenseIssuer.Issue(Payload("LIC-A", instance), publisher.PrivateKeyPem);

        // The license e-mail matches no account yet: installed, but the plugin refuses (e-mail mismatch) and the page says why.
        var mismatch = await PutLicenseAsync(first);
        Assert.Equal(PluginLicenseStates.EmailMismatch, State(mismatch));
        Assert.Equal(2, mismatch.GetProperty("formatVersion").GetInt32());
        Assert.False(mismatch.GetProperty("details").GetProperty("account").GetProperty("customerMatched").GetBoolean());
        Assert.Contains("No account", mismatch.GetProperty("details").GetProperty("account").GetProperty("customerReason").GetString(), StringComparison.Ordinal);

        // The administrator's account has the buyer's e-mail: valid, seat 1 assigned in the license.
        await SetEmailAsync("admin", Buyer);
        var valid = await PutLicenseAsync(first);
        Assert.Equal(PluginLicenseStates.Valid, State(valid));
        Assert.Equal(PluginLicenseStates.Valid, valid.GetProperty("lifecycle").GetString());
        Assert.Equal(PluginLicenseStates.Valid, valid.GetProperty("hostState").GetString());
        var seat = valid.GetProperty("details").GetProperty("seats").GetProperty("thisSeat");
        Assert.Equal((1, "license"), (seat.GetProperty("seat").GetInt32(), seat.GetProperty("source").GetString()));
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("specs")).Status);

        // The specific-user rule with another account: e-mail mismatch; back to any administrator.
        var other = await factory.CreateUserAsync("bob", Roles.Reader);
        await SetEmailAsync("bob", "bob@example.com");
        var rule = await admin.PutAsJsonAsync("/api/v1/admin/plugins/license-settings", new { expiryWarningDays = 30, emailRule = "specific-user", userId = other }, Ct);
        Assert.Equal(HttpStatusCode.OK, rule.StatusCode);
        Assert.Equal(PluginLicenseStates.EmailMismatch, State(await LicenseAsync()));
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/v1/admin/plugins/license-settings",
            new { expiryWarningDays = 30, emailRule = "any-administrator" }, Ct)).StatusCode);
        Assert.Equal(PluginLicenseStates.Valid, State(await LicenseAsync()));

        // Release the seat: a receipt signed by the installation key; the plugin stops licensed work at once (data kept).
        var released = await admin.PostAsJsonAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/deactivate", new { reason = "moving to a new server" }, Ct);
        Assert.True(released.StatusCode == HttpStatusCode.OK, await released.Content.ReadAsStringAsync(Ct));
        var receiptFile = await released.Content.ReadAsByteArrayAsync(Ct);
        var receipt = SeatFiles.ReadReceipt(receiptFile);
        Assert.True(receipt.Valid, receipt.Message);
        Assert.Equal("installation", receipt.Integrity);
        Assert.Equal((1, instance), (receipt.Payload!.Seat, receipt.Payload.InstanceId));
        Assert.Equal(PluginLicenseStates.SeatNotActivated, State(await LicenseAsync()));
        var again = await admin.GetAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/receipts/{receipt.Payload.ReceiptId}", Ct);
        Assert.True(SeatFiles.ReadReceipt(await again.Content.ReadAsByteArrayAsync(Ct)).Valid);

        // An activation request for an e-mail without an account is refused; for the buyer it is signed with the same installation key.
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/request", new { email = "nobody@example.com" }, Ct)).StatusCode);
        var requested = await admin.PostAsJsonAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/request",
            new { email = Buyer, replacesReceipt = Convert.ToBase64String(receiptFile) }, Ct);
        Assert.True(requested.StatusCode == HttpStatusCode.OK, await requested.Content.ReadAsStringAsync(Ct));
        var request = SeatFiles.ReadRequest(await requested.Content.ReadAsByteArrayAsync(Ct));
        Assert.True(request.Valid, request.Message);
        Assert.Equal(receipt.KeyFingerprint, request.KeyFingerprint);
        Assert.Equal("LIC-A", request.Payload!.SubscriptionId);

        // The publisher answers with a seat certificate; tampered or foreign certificates are refused by the host.
        SeatCertificate Certificate(string target, int number = 2) => new()
        {
            CertificateId = "SEAT-" + Guid.NewGuid().ToString("N")[..8], LicenseId = "LIC-A", SubscriptionId = "LIC-A", PluginIds = [Id], Seat = number, Email = Buyer,
            InstanceId = target, InstallationKeyFingerprint = request.KeyFingerprint, RequestId = request.Payload.RequestId, IssuedAt = DateTimeOffset.UtcNow.AddMinutes(-1),
        };
        Task<HttpResponseMessage> PutCertificate(byte[] file) => admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/certificate", new ByteArrayContent(file), Ct);
        var good = SeatFiles.IssueCertificate(Certificate(instance), publisher.PrivateKeyPem);
        var forged = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(good).Replace("\"signature\": \"", "\"signature\": \"AAAA", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, (await PutCertificate(forged)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutCertificate(SeatFiles.IssueCertificate(Certificate(Guid.NewGuid().ToString()), publisher.PrivateKeyPem))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PutCertificate(SeatFiles.IssueCertificate(Certificate(instance, 3), publisher.PrivateKeyPem))).StatusCode);
        var imported = await PutCertificate(good);
        Assert.True(imported.StatusCode == HttpStatusCode.OK, await imported.Content.ReadAsStringAsync(Ct));
        var certified = await imported.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.Valid, State(certified));
        Assert.Equal("certificate", certified.GetProperty("details").GetProperty("seats").GetProperty("thisSeat").GetProperty("source").GetString());
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("specs")).Status);

        // Renewal: a new license file of the same subscription applies without reinstalling; the seat certificate stays valid.
        var renewal = LicenseIssuer.Issue(Payload("LIC-B", instance, p => p with
        {
            SubscriptionId = "LIC-A", PreviousLicenseId = "LIC-A", ExpiresAt = DateTimeOffset.UtcNow.AddDays(5), Seats = p.Seats! with { Assigned = [] },
        }), publisher.PrivateKeyPem);
        var renewed = await PutLicenseAsync(renewal);
        Assert.Equal(PluginLicenseStates.Valid, State(renewed));
        Assert.Equal("LIC-B", renewed.GetProperty("licenseId").GetString());
        Assert.Equal("expiring-soon", renewed.GetProperty("lifecycle").GetString());
        Assert.InRange(renewed.GetProperty("daysLeft").GetInt32(), 4, 5);
        Assert.Equal("LIC-A", renewed.GetProperty("details").GetProperty("previousLicenseId").GetString());
        // Going back to the older license of the subscription is refused.
        await PutLicenseAsync(first, HttpStatusCode.BadRequest);

        // The expiry warning reaches the notifications (once per threshold).
        var monitor = factory.Services.GetRequiredService<PluginLicenseMonitor>();
        Assert.Equal(1, await monitor.CheckAsync(Ct));
        var list = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins/licenses", Ct);
        Assert.Equal("expiring-soon", list.EnumerateArray().Single(e => e.GetProperty("pluginId").GetString() == Id).GetProperty("license").GetProperty("lifecycle").GetString());

        // Every action is audited (who, what, old → new).
        var audit = await factory.AuditAsync("plugin.license.");
        foreach (var action in new[] { "plugin.license.uploaded", "plugin.license.renewed", "plugin.license.settings-changed", "plugin.license.seat-deactivated",
                     "plugin.license.seat-request-exported", "plugin.license.seat-certificate-imported" })
            Assert.Contains(audit, a => a.Action == action && a.Success);
        Assert.Contains(audit, a => a.Action == "plugin.license.renewed" && a.Details!.Contains("LIC-A", StringComparison.Ordinal) && a.Details.Contains("→", StringComparison.Ordinal));
        Assert.Contains(audit, a => a.Action == "plugin.license.seat-certificate-imported" && !a.Success);

        // API keys never administer licenses.
        var userId = await factory.EnsureAdminAsync();
        using var keyClient = factory.CreateKeyClient(await factory.CreateKeyAsync(userId));
        Assert.Equal(HttpStatusCode.Forbidden, (await keyClient.PostAsJsonAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/deactivate", new { }, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_reserved_seat_is_activated_locally_and_counted_against_the_installation()
    {
        var instance = await InstallSampleAsync();
        await SetEmailAsync("admin", Buyer);
        var license = LicenseIssuer.Issue(Payload("LIC-R", instance, p => p with
        {
            Seats = new LicenseSeats { Count = 1, Assigned = [new LicenseSeat(1, Buyer, null, null, DateTimeOffset.UtcNow.AddMinutes(-5))] },
        }), publisher.PrivateKeyPem);
        Assert.Equal(PluginLicenseStates.SeatNotActivated, State(await PutLicenseAsync(license)));
        var claimed = await admin.PostAsJsonAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/claim", new { seat = 1 }, Ct);
        Assert.True(claimed.StatusCode == HttpStatusCode.OK, await claimed.Content.ReadAsStringAsync(Ct));
        var info = await claimed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.Valid, State(info));
        Assert.Equal("claim", info.GetProperty("details").GetProperty("seats").GetProperty("thisSeat").GetProperty("source").GetString());
        // One seat: a certificate for another seat number is refused (the license has one seat); the publisher's certificate for the claimed seat
        // confirms it and takes over (signed instead of honour-based).
        SeatCertificate Certificate(int seat) => new()
        {
            CertificateId = "SEAT-X" + seat, LicenseId = "LIC-R", SubscriptionId = "LIC-R", PluginIds = [Id], Seat = seat, Email = Buyer, InstanceId = instance, IssuedAt = DateTimeOffset.UtcNow,
        };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/certificate",
            new ByteArrayContent(SeatFiles.IssueCertificate(Certificate(2), publisher.PrivateKeyPem)), Ct)).StatusCode);
        var confirmed = await admin.PutAsync($"/api/v1/admin/plugins/licenses/{Id}/seats/certificate",
            new ByteArrayContent(SeatFiles.IssueCertificate(Certificate(1), publisher.PrivateKeyPem)), Ct);
        Assert.True(confirmed.StatusCode == HttpStatusCode.OK, await confirmed.Content.ReadAsStringAsync(Ct));
        Assert.Equal("certificate", (await confirmed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("details").GetProperty("seats").GetProperty("thisSeat")
            .GetProperty("source").GetString());
        Assert.Contains(await factory.AuditAsync("plugin.license.seat-activated"), a => a.Success);
    }

    [Fact]
    public async Task Operators_manage_licenses_and_seats_with_the_command_line_tool()
    {
        var work = Path.Combine(Path.GetTempPath(), "ci-license-cli-" + Guid.NewGuid().ToString("N")[..8]);
        var data = Path.Combine(work, "data");
        Directory.CreateDirectory(work);
        try
        {
            var environment = new Dictionary<string, string>();
            TestKeyProtection.Configure(work, (key, value) => environment[key.Replace(":", "__", StringComparison.Ordinal)] = value);
            var settings = await CliRunner.RunAsync(data, environment, "plugins", "license-settings", "--warning-days", "14");
            Assert.True(settings.ExitCode == 0, settings.Error + settings.Output);
            Assert.Contains("Expiry warning: 14 day(s)", settings.Output, StringComparison.Ordinal);
            Assert.Contains("No plugin licenses installed.", (await CliRunner.RunAsync(data, environment, "plugins", "licenses")).Output, StringComparison.Ordinal);

            // The installation id of the CLI's data directory (the license is bound to it with a seat).
            var list = await CliRunner.RunAsync(data, new Dictionary<string, string>(environment) { ["ContextIndex__Plugins__Enabled"] = "true" }, "plugins", "list");
            var instance = list.Output.Split('\n').First(l => l.StartsWith("Installation id:", StringComparison.Ordinal))["Installation id:".Length..].Trim();
            var file = Path.Combine(work, "license.cilic");
            await File.WriteAllBytesAsync(file, LicenseIssuer.Issue(Payload("LIC-C", instance), publisher.PrivateKeyPem), Ct);
            var set = await CliRunner.RunAsync(data, environment, "plugins", "license-set", Id, file);
            Assert.True(set.ExitCode == 0, set.Error + set.Output);
            Assert.Contains("LIC-C (format 2)", set.Output, StringComparison.Ordinal);
            Assert.Contains("MISMATCH", set.Output, StringComparison.Ordinal); // no account with the buyer's e-mail in this data directory
            Assert.Contains("seat 1 for buyer@example.com (license)", set.Output, StringComparison.Ordinal);

            var receipt = Path.Combine(work, "receipt.ciseatrcpt");
            var deactivated = await CliRunner.RunAsync(data, environment, "plugins", "seat-deactivate", Id, "--out", receipt, "--reason", "replaced laptop", "--yes");
            Assert.True(deactivated.ExitCode == 0, deactivated.Error + deactivated.Output);
            var check = SeatFiles.ReadReceipt(await File.ReadAllBytesAsync(receipt, Ct));
            Assert.True(check.Valid, check.Message);
            Assert.Equal("replaced laptop", check.Payload!.Reason);
            var shown = await CliRunner.RunAsync(data, environment, "plugins", "license", Id);
            Assert.Contains("This seat: not activated", shown.Output, StringComparison.Ordinal);
            Assert.Contains($"receipt {check.Payload.ReceiptId}", shown.Output, StringComparison.Ordinal);
            var refused = await CliRunner.RunAsync(data, environment, "plugins", "seat-request", Id, "--email", Buyer, "--out", Path.Combine(work, "r.ciseatreq"));
            Assert.NotEqual(0, refused.ExitCode);
            // Offline activation is off on this data directory (the default): the activation request file is refused with the reason.
            Assert.Contains("Offline activation is switched off", refused.Error, StringComparison.Ordinal);
            var online = await CliRunner.RunAsync(data, environment, "plugins", "seat-activate-online", Id, "--email", Buyer);
            Assert.NotEqual(0, online.ExitCode);
            Assert.Contains("names no license service", online.Error, StringComparison.Ordinal);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}

/// <summary>The publisher side of format 2: <c>contextindex-plugin-dev license …</c> and <c>seat sign-activation</c> with a seat ledger.</summary>
public sealed class PublisherLicenseToolTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string work = Path.Combine(Path.GetTempPath(), "ci-publisher-" + Guid.NewGuid().ToString("N")[..8]);

    public PublisherLicenseToolTests() => Directory.CreateDirectory(work);

    public void Dispose()
    {
        try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private static async Task<CliRunner.Result> ToolAsync(params string[] arguments)
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var tool = Path.Combine(root, "tools", "ContextIndex.PluginDevTool", "bin", output.Parent!.Name, output.Name, "contextindex-plugin-dev.dll");
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(tool);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync(Ct);
        var stderr = process.StandardError.ReadToEndAsync(Ct);
        await process.WaitForExitAsync(Ct);
        return new CliRunner.Result(process.ExitCode, await stdout, await stderr);
    }

    private static void Ok(CliRunner.Result result) => Assert.True(result.ExitCode == 0, result.Error + result.Output);

    [Fact]
    public async Task Publishers_issue_renew_add_seats_sign_activations_and_replace_seats()
    {
        var keys = Path.Combine(work, "keys");
        Ok(await ToolAsync("keygen", "--out", keys, "--allow-inside-repository"));
        var key = Path.Combine(keys, "publisher.private.pem");
        var publicKey = Path.Combine(keys, "publisher.public.txt");
        var ledger = Path.Combine(work, "seats.json");
        var installationA = Guid.NewGuid().ToString();
        var installationB = Guid.NewGuid().ToString();
        var license = Path.Combine(work, "license.cilic");

        // A purchase: 2 seats for 1 year, bound to the buyer's e-mail; seat 1 assigned to installation A.
        Ok(await ToolAsync("license", "issue", "--key", key, "--out", license, "--plugin", "acme.tool,acme.tables", "--customer-email", "buyer@example.com",
            "--organization", "Example GmbH", "--seats", "2", "--assign", $"seat=1;email=buyer@example.com;instance={installationA}",
            "--expires", DateTime.UtcNow.AddDays(365).ToString("yyyy-MM-dd"), "--grace-days", "14", "--license-id", "LIC-T", "--ledger", ledger,
            "--service-url", "https://licensing.example.test/"));
        // Without a license service the publisher must arrange offline activation explicitly.
        Assert.Contains("--service-url", (await ToolAsync("license", "issue", "--key", key, "--out", Path.Combine(work, "x.cilic"), "--plugin", "acme.tool",
            "--customer-email", "buyer@example.com", "--seats", "1")).Error, StringComparison.Ordinal);
        var inspect = await ToolAsync("license", "inspect", license, "--public-key", publicKey);
        Ok(inspect);
        Assert.Contains("License:   LIC-T (format 2)", inspect.Output, StringComparison.Ordinal);
        Assert.Contains("2 installation seat(s), 1 assigned", inspect.Output, StringComparison.Ordinal);
        Assert.Contains("Status:    valid", inspect.Output, StringComparison.Ordinal);
        Assert.Contains("Hardware:  2 of the bound components must match", inspect.Output, StringComparison.Ordinal);
        Assert.Contains("Activation: online only", inspect.Output, StringComparison.Ordinal);
        var policy = LicenseVerifier.Peek(await File.ReadAllBytesAsync(license, Ct)).Payload!.Hardware!;

        // Installation B asks for a seat (signed request) -> seat certificate for seat 2; a third installation finds no free seat.
        using var keyB = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        // Requests carry the component hashes of the requesting machine (here: made-up hardware values per installation).
        IReadOnlyDictionary<string, string> Hardware(string instance, string disk = "disk-1") => MachineIdentity.FromValues(new Dictionary<string, string>
        {
            [MachineFingerprint.OsMachineId] = "os-" + instance, [MachineFingerprint.SystemBoard] = "board-" + instance, [MachineFingerprint.DiskSerial] = disk + instance,
        }).Fingerprint(policy, instance);
        SeatActivationRequest RequestFor(string instance, string? receipt = null) => new()
        {
            RequestId = "REQ-" + Guid.NewGuid().ToString("N")[..8], LicenseId = "LIC-T", SubscriptionId = "LIC-T", PluginIds = ["acme.tool", "acme.tables"], InstanceId = instance,
            Email = "dev@example.com", RequestedAt = DateTimeOffset.UtcNow, ReplacesReceipt = receipt, Machine = Hardware(instance),
        };
        var requestB = Path.Combine(work, "b.ciseatreq");
        await File.WriteAllBytesAsync(requestB, SeatFiles.CreateRequest(RequestFor(installationB), keyB), Ct);
        var seatB = Path.Combine(work, "b.ciseat");
        var signed = await ToolAsync("seat", "sign-activation", requestB, "--license", license, "--key", key, "--ledger", ledger, "--out", seatB);
        Ok(signed);
        Assert.Contains("seat 2 of 2", signed.Output, StringComparison.Ordinal);
        var certificate = SeatFiles.VerifyCertificate(await File.ReadAllBytesAsync(seatB, Ct), _ => PublisherKeys.ParsePublicKey(File.ReadAllText(publicKey)));
        Assert.True(certificate.Valid, certificate.Message);
        Assert.Equal(installationB, certificate.Payload!.InstanceId);
        Assert.True(MachineFingerprint.SameBinding(Hardware(installationB), certificate.Payload.Machine));
        // By default the certificate ends with the license term plus its grace period.
        var issued = LicenseVerifier.Peek(await File.ReadAllBytesAsync(license, Ct)).Payload!;
        Assert.Equal(issued.ExpiresAt!.Value.AddDays(14), certificate.Payload.ValidUntil);
        var requestC = Path.Combine(work, "c.ciseatreq");
        await File.WriteAllBytesAsync(requestC, SeatFiles.CreateRequest(RequestFor(Guid.NewGuid().ToString()), null), Ct);
        Assert.Contains("--allow-hash-only", (await ToolAsync("seat", "sign-activation", requestC, "--license", license, "--key", key, "--ledger", ledger, "--out", Path.Combine(work, "c.ciseat"))).Error,
            StringComparison.Ordinal);
        var full = await ToolAsync("seat", "sign-activation", requestC, "--license", license, "--key", key, "--ledger", ledger, "--out", Path.Combine(work, "c.ciseat"), "--allow-hash-only");
        Assert.Equal(2, full.ExitCode);
        Assert.Contains("All 2 seat(s)", full.Error, StringComparison.Ordinal);

        // Add a seat, then renew: the renewal assigns the certificate seat of B in the license itself.
        var more = Path.Combine(work, "more.cilic");
        Ok(await ToolAsync("license", "add-seats", license, "--key", key, "--add", "1", "--out", more, "--ledger", ledger));
        var renewal = Path.Combine(work, "renewal.cilic");
        Ok(await ToolAsync("license", "renew", more, "--key", key, "--expires", DateTime.UtcNow.AddDays(730).ToString("yyyy-MM-dd"), "--out", renewal, "--ledger", ledger));
        var renewed = LicenseVerifier.Peek(await File.ReadAllBytesAsync(renewal, Ct)).Payload!;
        Assert.Equal(("LIC-T", 3), (renewed.Subscription, renewed.Seats!.Count));
        Assert.NotNull(renewed.PreviousLicenseId);
        Assert.Contains(renewed.Seats.Assigned, s => s.Seat == 2 && s.InstanceId == installationB);

        // B releases its seat (signed receipt) and the seat moves to installation C with a replacement request.
        var receipt = SeatFiles.CreateReceipt(new SeatDeactivationReceipt
        {
            ReceiptId = "RCPT-T", CertificateId = certificate.Payload.CertificateId, LicenseId = "LIC-T", SubscriptionId = "LIC-T", Seat = 2, Email = "dev@example.com",
            InstanceId = installationB, DeactivatedAt = DateTimeOffset.UtcNow,
        }, keyB);
        var installationC = Guid.NewGuid().ToString();
        var requestMove = Path.Combine(work, "move.ciseatreq");
        await File.WriteAllBytesAsync(requestMove, SeatFiles.CreateRequest(RequestFor(installationC, Convert.ToBase64String(receipt)), null), Ct);
        var moved = await ToolAsync("seat", "sign-activation", requestMove, "--license", renewal, "--key", key, "--ledger", ledger, "--out", Path.Combine(work, "move.ciseat"),
            "--allow-hash-only");
        Ok(moved);
        Assert.Contains("Replaces:  seat 2", moved.Output, StringComparison.Ordinal);
        // A lost device: the publisher frees seat 1 without a receipt (--force) and assigns it to installation D in a new license.
        var installationD = Guid.NewGuid().ToString();
        var replaced = Path.Combine(work, "replaced.cilic");
        Ok(await ToolAsync("license", "replace-seat", renewal, "--key", key, "--seat", "1", "--force", "--ledger", ledger, "--out", replaced,
            "--email", "buyer@example.com", "--instance", installationD));
        var afterReplace = LicenseVerifier.Peek(await File.ReadAllBytesAsync(replaced, Ct)).Payload!;
        Assert.DoesNotContain(afterReplace.Seats!.Assigned, s => s.Seat == 1 && s.InstanceId == installationA);
        Assert.Contains(afterReplace.Seats.Assigned, s => s.Seat == 1 && s.InstanceId == installationD);
        // A receipt signed with another key than the one that activated a seat is refused.
        using var thief = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var stolen = Path.Combine(work, "stolen.ciseatrcpt");
        var moveCertificate = SeatFiles.PeekCertificate(await File.ReadAllBytesAsync(Path.Combine(work, "move.ciseat"), Ct))!;
        await File.WriteAllBytesAsync(stolen, SeatFiles.CreateReceipt(new SeatDeactivationReceipt
        {
            ReceiptId = "RCPT-X", CertificateId = certificate.Payload.CertificateId, LicenseId = "LIC-T", SubscriptionId = "LIC-T", Seat = 2, Email = "dev@example.com",
            InstanceId = installationB, DeactivatedAt = DateTimeOffset.UtcNow,
        }, thief), Ct);
        Assert.Equal(installationC, moveCertificate.InstanceId);
        var refused = await ToolAsync("license", "replace-seat", replaced, "--key", key, "--seat", "2", "--receipt", stolen, "--ledger", ledger, "--out", Path.Combine(work, "y.cilic"));
        Assert.Equal(2, refused.ExitCode);

        // Installation C gets a new mainboard and disk: a hardware transfer moves its seat; the transfer limit (here 1 per period) refuses a second one.
        async Task<CliRunner.Result> TransferAsync(string disk)
        {
            var file = Path.Combine(work, $"transfer-{disk}.ciseatreq");
            await File.WriteAllBytesAsync(file, SeatFiles.CreateRequest(RequestFor(installationC) with
            {
                Purpose = SeatActivationPurposes.HardwareTransfer, PreviousCertificateId = moveCertificate.CertificateId, Machine = Hardware(installationC, disk),
            }, null), Ct);
            return await ToolAsync("seat", "sign-activation", file, "--license", replaced, "--key", key, "--ledger", ledger, "--out", Path.Combine(work, $"transfer-{disk}.ciseat"),
                "--allow-hash-only", "--transfers-per-period", "1");
        }
        var transferred = await TransferAsync("new-disk");
        Ok(transferred);
        Assert.Contains("(hardware transfer)", transferred.Output, StringComparison.Ordinal);
        var newBinding = SeatFiles.PeekCertificate(await File.ReadAllBytesAsync(Path.Combine(work, "transfer-new-disk.ciseat"), Ct))!;
        Assert.Equal(2, newBinding.Seat);
        Assert.True(MachineFingerprint.SameBinding(Hardware(installationC, "new-disk"), newBinding.Machine));
        var limited = await TransferAsync("third-disk");
        Assert.Equal(2, limited.ExitCode);
        Assert.Contains("transfer-limit-reached", limited.Error, StringComparison.Ordinal);
        var inspectSeat = await ToolAsync("license", "inspect", seatB, "--public-key", publicKey);
        Ok(inspectSeat);
        Assert.Contains("Seat certificate", inspectSeat.Output, StringComparison.Ordinal);
        Assert.Contains("Integrity:", (await ToolAsync("license", "inspect", requestB)).Output, StringComparison.Ordinal);
        // A license issued with another key cannot be renewed with this one.
        var otherKeys = Path.Combine(work, "other");
        Ok(await ToolAsync("keygen", "--out", otherKeys, "--allow-inside-repository"));
        Assert.Equal(2, (await ToolAsync("license", "renew", license, "--key", Path.Combine(otherKeys, "publisher.private.pem"), "--expires", "2030-01-01", "--out",
            Path.Combine(work, "x.cilic"))).ExitCode);
    }
}
