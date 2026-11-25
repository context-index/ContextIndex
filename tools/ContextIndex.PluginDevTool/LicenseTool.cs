using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;

namespace ContextIndex.PluginDevTool;

/// <summary>A seat the publisher granted (one line of the seat ledger).</summary>
/// <param name="Source"><c>license</c> (assigned in a license file) or <c>certificate</c> (a seat certificate).</param>
/// <param name="Machine">The hardware binding of the seat (component hashes from the activation request; never hardware values).</param>
public sealed record LedgerSeat(int Seat, string Email, string? InstanceId, string? HostFingerprint, string? InstallationKeyFingerprint, string? CertificateId,
    string Source, DateTimeOffset ActivatedAt, DateTimeOffset? ReleasedAt = null, string? ReleaseReceiptId = null, bool Revoked = false, string? Note = null,
    IReadOnlyDictionary<string, string>? Machine = null);

/// <summary>The seats of one subscription, and every license issued for it.</summary>
public sealed record LedgerSubscription
{
    public string Customer { get; init; } = "";
    public List<string> Licenses { get; init; } = [];
    public List<LedgerSeat> Seats { get; init; } = [];
    /// <summary>When seats of the subscription were moved to other hardware (the transfer limit counts them per period).</summary>
    public List<DateTimeOffset> Transfers { get; init; } = [];
}

/// <summary>
/// The publisher's seat ledger (a JSON file on the publisher's machine, never in a repository): which installation holds which seat.
/// It is the only place that sees every installation of a customer, so the seat count is enforced here; a server-side license service
/// later keeps the same records in its database.
/// </summary>
public sealed record SeatLedger
{
    public int Version { get; init; } = 1;
    public Dictionary<string, LedgerSubscription> Subscriptions { get; init; } = new(StringComparer.Ordinal);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static SeatLedger Load(string path) => File.Exists(path)
        ? JsonSerializer.Deserialize<SeatLedger>(File.ReadAllText(path), Json) ?? new SeatLedger()
        : new SeatLedger();

    public void Save(string path)
    {
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, Json));
        File.Move(temporary, path, overwrite: true);
    }

    public LedgerSubscription For(LicensePayload license)
    {
        if (!Subscriptions.TryGetValue(license.Subscription, out var subscription))
            Subscriptions[license.Subscription] = subscription = new LedgerSubscription { Customer = license.Customer?.Email ?? license.Licensee };
        if (!subscription.Licenses.Contains(license.LicenseId)) subscription.Licenses.Add(license.LicenseId);
        return subscription;
    }
}

/// <summary>
/// <c>contextindex-plugin-dev license issue|renew|add-seats|replace-seat|inspect</c> and <c>seat sign-activation</c>: format-2
/// licenses with seats for the publisher's machine (the private key PEM is read from a path and never written anywhere).
/// </summary>
public static class LicenseTool
{
    public const string Usage = """
          license issue --key <private.pem> --out <license.cilic> (--from <order.json> |
                        --plugin <id>[,<id>...] --customer-email <e-mail> [--customer-name N] [--organization O] --seats <n>
                        [--seat-kind installation|server] [--assign seat=1;email=a@b;instance=<id>[;host=<fingerprint>]]...
                        [--expires yyyy-MM-dd] [--not-before yyyy-MM-dd] [--grace-days n] [--features a,b] [--edition E]
                        [--license-id id] --service-url https://... [--refresh-url https://... --max-offline-days n])
                        [--hardware-match k | --no-hardware-binding] [--offline-activation] [--ledger <seats.json>] [--password-env VAR]
              Issues a signed format-2 license bound to the customer's e-mail with N seats. Seats are activated online against the
              license service (--service-url) and bound to the machine's hardware (k of the components must match, default 2; a
              random salt per subscription). --offline-activation (only by arrangement, for installations without internet access)
              allows activation request and seat certificate files and local activation of reserved seats; then --service-url
              may be left out.
          license renew <current.cilic> --key <private.pem> --expires yyyy-MM-dd --out <renewal.cilic> [--seats n] [--grace-days n]
                        [--ledger <seats.json>]
              New license of the same subscription (previousLicenseId = the current one); seats activated with certificates
              (ledger) are assigned in it, so every installation applies the one file without reinstalling.
          license add-seats <current.cilic> --key <private.pem> --add <n> --out <license.cilic> [--ledger <seats.json>]
          license replace-seat <current.cilic> --key <private.pem> --seat <n> (--receipt <receipt.ciseatrcpt> | --force)
                        --ledger <seats.json> --out <license.cilic> [--email E --instance <id> [--host <fingerprint>]]
              Frees a seat (the receipt proves the installation released it; --force revokes its certificate when the
              device is lost) and optionally assigns it to another installation.
          license inspect <file> [--public-key <public-key-file>] [--plugin <id>] [--instance <id>]
              Shows a license, a seat certificate, an activation request or a deactivation receipt (and verifies it).
          seat sign-activation <request.ciseatreq> --license <current.cilic> --key <private.pem> --ledger <seats.json>
                        --out <seat.ciseat> [--seat n] [--valid-until yyyy-MM-dd | --no-end] [--allow-hash-only]
                        [--transfers-per-period n] [--transfer-period-days d]
              Checks the request (installation signature, license, hardware binding, free seat in the ledger; a replacement
              receipt frees the old seat; a hardware transfer counts against the transfer limit, default 3 per 365 days) and
              issues a seat certificate bound to the request's hardware. It ends with the license term plus its grace period
              unless --valid-until or --no-end says otherwise. A license service runs the same checks online.
        """;

    public static int License(Arguments a) => a.Positional(0, "issue|renew|add-seats|replace-seat|inspect") switch
    {
        "issue" => Issue(a),
        "renew" => Renew(a, addSeats: false),
        "add-seats" => Renew(a, addSeats: true),
        "replace-seat" => ReplaceSeat(a),
        "inspect" => Inspect(a, 1),
        var other => throw new ArgumentException($"Unknown license command '{other}'."),
    };

    public static int Seat(Arguments a) => a.Positional(0, "sign-activation") switch
    {
        "sign-activation" => SignActivation(a),
        var other => throw new ArgumentException($"Unknown seat command '{other}'."),
    };

    private static readonly JsonSerializerOptions OrderJson = new(JsonSerializerDefaults.Web);

    private static int Issue(Arguments a)
    {
        LicensePayload payload;
        if (a.Value("from") is { } order)
        {
            // An order (from a shop or a future license server) is the payload JSON: customer, pluginIds, seats, term, features.
            payload = JsonSerializer.Deserialize<LicensePayload>(File.ReadAllText(order), OrderJson) ?? throw new ArgumentException("The order file is empty.");
        }
        else
        {
            var plugins = a.Values("plugin").SelectMany(p => p.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToList();
            if (plugins.Count == 0) throw new ArgumentException("--plugin <id> is required.");
            var refreshUrl = a.Value("refresh-url");
            payload = new LicensePayload
            {
                Customer = new LicenseCustomer(a.Required("customer-email"), a.Value("customer-name"), a.Value("organization")),
                PluginIds = plugins,
                Edition = a.Value("edition"),
                NotBefore = Date(a.Value("not-before")),
                ExpiresAt = Date(a.Value("expires")),
                GraceDays = a.Value("grace-days") is { } grace ? Int(grace) : 0,
                Features = (a.Value("features") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                Seats = new LicenseSeats
                {
                    Count = Int(a.Required("seats")), Kind = a.Value("seat-kind") ?? LicenseSeatKinds.Installation,
                    Assigned = a.Values("assign").Select(ParseAssignment).ToList(),
                },
                ServiceUrl = a.Value("service-url"),
                Refresh = refreshUrl is null ? null : new LicenseRefreshTerms(refreshUrl, Int(a.Required("max-offline-days"))),
            };
        }
        var offline = a.Has("offline-activation") || payload.OfflineActivation == true;
        if (payload.ServiceUrl is null && !offline)
            throw new ArgumentException("--service-url https://... is required: seats are activated online. Installations without internet access get " +
                                        "--offline-activation, only by arrangement.");
        payload = payload with
        {
            FormatVersion = 2,
            LicenseId = a.Value("license-id") ?? (string.IsNullOrEmpty(payload.LicenseId) ? NewId("LIC") : payload.LicenseId),
            IssuedAt = DateTimeOffset.UtcNow,
            Seats = payload.Seats ?? new LicenseSeats(),
            OfflineActivation = offline ? true : null,
            Hardware = a.Has("no-hardware-binding") ? null
                : payload.Hardware ?? LicenseHardwarePolicy.Create(a.Value("hardware-match") is { } match ? Int(match) : LicenseHardwarePolicy.DefaultMatch),
        };
        var file = LicenseIssuer.Issue(payload, File.ReadAllText(a.Required("key")), Password(a));
        var issued = LicenseVerifier.Peek(file).Payload!;
        if (a.Value("ledger") is { } ledgerPath)
        {
            var ledger = SeatLedger.Load(ledgerPath);
            var subscription = ledger.For(issued);
            foreach (var seat in issued.Seats!.Assigned.Where(s => s.InstanceId is not null))
                subscription.Seats.Add(new LedgerSeat(seat.Seat, seat.Email, seat.InstanceId, seat.HostFingerprint, null, null, "license", seat.AssignedAt));
            ledger.Save(ledgerPath);
        }
        return Write(a, file, issued, "issued");
    }

    private static int Renew(Arguments a, bool addSeats)
    {
        var (current, pem) = Current(a);
        var ledgerPath = a.Value("ledger");
        var ledger = ledgerPath is null ? null : SeatLedger.Load(ledgerPath);
        var seats = current.Seats!;
        var count = addSeats ? seats.Count + Int(a.Required("add")) : a.Value("seats") is { } n ? Int(n) : seats.Count;
        var assigned = seats.Assigned.ToList();
        var revoked = seats.Revoked.ToList();
        if (ledger is not null)
        {
            var subscription = ledger.For(current);
            // Seats activated with certificates are written into the renewal: one file for every installation, no new certificates.
            foreach (var group in subscription.Seats.Where(s => s.ReleasedAt is null && s.InstanceId is not null).GroupBy(s => s.Seat))
                assigned.RemoveAll(s => s.Seat == group.Key);
            foreach (var seat in subscription.Seats.Where(s => s.ReleasedAt is null && s.InstanceId is not null))
            {
                assigned.Add(new LicenseSeat(seat.Seat, seat.Email, seat.InstanceId, seat.HostFingerprint, seat.ActivatedAt, seat.Machine));
            }
            foreach (var released in subscription.Seats.Where(s => s.ReleasedAt is not null))
            {
                if (!subscription.Seats.Any(s => s.ReleasedAt is null && s.Seat == released.Seat))
                    assigned.RemoveAll(s => s.Seat == released.Seat && string.Equals(s.InstanceId, released.InstanceId, StringComparison.OrdinalIgnoreCase));
                if (released.Revoked && released.CertificateId is { } id && !revoked.Contains(id)) revoked.Add(id);
            }
        }
        if (assigned.Any(s => s.Seat > count))
            throw new ArgumentException($"Seats above {count} are in use ({string.Join(", ", assigned.Where(s => s.Seat > count).Select(s => s.Seat))}); free them before reducing the seats.");
        var payload = current with
        {
            LicenseId = a.Value("license-id") ?? NewId("LIC"),
            PreviousLicenseId = current.LicenseId,
            SubscriptionId = current.Subscription,
            IssuedAt = DateTimeOffset.UtcNow,
            NotBefore = null,
            ExpiresAt = addSeats ? current.ExpiresAt : Date(a.Required("expires")),
            GraceDays = a.Value("grace-days") is { } grace ? Int(grace) : current.GraceDays,
            Seats = seats with { Count = count, Assigned = assigned.OrderBy(s => s.Seat).ToList(), Revoked = revoked },
        };
        var file = LicenseIssuer.Issue(payload, pem, Password(a));
        var issued = LicenseVerifier.Peek(file).Payload!;
        if (ledger is not null)
        {
            ledger.For(issued);
            ledger.Save(ledgerPath!);
        }
        return Write(a, file, issued, addSeats ? $"issued with {count - seats.Count} more seat(s)" : "renewed");
    }

    private static int ReplaceSeat(Arguments a)
    {
        var (current, pem) = Current(a);
        var ledgerPath = a.Required("ledger");
        var ledger = SeatLedger.Load(ledgerPath);
        var subscription = ledger.For(current);
        var number = Int(a.Required("seat"));
        if (number < 1 || number > current.Seats!.Count) throw new ArgumentException($"Seat {number} is outside 1-{current.Seats!.Count}.");
        var revoked = current.Seats.Revoked.ToList();
        if (a.Value("receipt") is { } receiptPath)
        {
            Release(subscription, File.ReadAllBytes(receiptPath), current.Subscription, number);
        }
        else if (a.Has("force"))
        {
            // The installation is lost: its certificate is revoked in the new license (it stops working once the customer applies it).
            foreach (var (seat, index) in subscription.Seats.Select((s, i) => (s, i)).Where(x => x.s.Seat == number && x.s.ReleasedAt is null).ToList())
            {
                subscription.Seats[index] = seat with { ReleasedAt = DateTimeOffset.UtcNow, Revoked = true, Note = "replaced without a receipt (--force)" };
                if (seat.CertificateId is { } id && !revoked.Contains(id)) revoked.Add(id);
            }
        }
        else throw new ArgumentException("Give --receipt <receipt.ciseatrcpt> (the released seat) or --force (revoke it: the device is lost).");
        var assigned = current.Seats.Assigned.Where(s => s.Seat != number).ToList();
        if (a.Value("instance") is { } instance)
        {
            var email = a.Required("email");
            var seat = new LicenseSeat(number, email, instance, a.Value("host"), DateTimeOffset.UtcNow);
            assigned.Add(seat);
            subscription.Seats.Add(new LedgerSeat(number, email, instance, seat.HostFingerprint, null, null, "license", seat.AssignedAt));
        }
        else if (a.Value("email") is { } reserved)
        {
            assigned.Add(new LicenseSeat(number, reserved, null, null, DateTimeOffset.UtcNow));
        }
        var payload = current with
        {
            LicenseId = NewId("LIC"), PreviousLicenseId = current.LicenseId, SubscriptionId = current.Subscription, IssuedAt = DateTimeOffset.UtcNow, NotBefore = null,
            Seats = current.Seats with { Assigned = assigned.OrderBy(s => s.Seat).ToList(), Revoked = revoked },
        };
        var file = LicenseIssuer.Issue(payload, pem, Password(a));
        var issued = LicenseVerifier.Peek(file).Payload!;
        ledger.For(issued);
        ledger.Save(ledgerPath);
        return Write(a, file, issued, $"issued with seat {number} replaced");
    }

    private static int SignActivation(Arguments a)
    {
        var request = SeatFiles.ReadRequest(File.ReadAllBytes(a.Positional(1, "request.ciseatreq")));
        if (!request.Valid || request.Payload is not { } r) return Fail(request.Message);
        if (request.Integrity == "hash-only" && !a.Has("allow-hash-only"))
            return Fail("The request carries only an integrity hash (the installation has no key of its own); confirm with --allow-hash-only.");
        Console.WriteLine($"Request:   {r.RequestId} from installation {r.InstanceId} for {r.Email} - {request.Message}");
        var (license, pem) = Current(a, "license");
        if (r.SubscriptionId != license.Subscription) return Fail($"The request is for the subscription {r.SubscriptionId}, not for {license.Subscription}.");
        var ledgerPath = a.Required("ledger");
        var ledger = SeatLedger.Load(ledgerPath);
        var subscription = ledger.For(license);
        var seats = license.Seats!;
        if (seats.Kind == LicenseSeatKinds.Server && r.HostFingerprint is null) return Fail("A server seat needs the server's host fingerprint in the request.");
        if (license.Hardware is not null && r.Machine is null)
            return Fail("The license binds seats to hardware, but the request carries no hardware binding (hardware-invalid): update ContextIndex on the installation.");
        var transfer = r.Purpose == SeatActivationPurposes.HardwareTransfer;
        if (transfer)
        {
            // The transfer limit: seats of the subscription move to other hardware at most N times per period.
            var period = TimeSpan.FromDays(a.Value("transfer-period-days") is { } days ? Int(days) : 365);
            var allowed = a.Value("transfers-per-period") is { } limit ? Int(limit) : 3;
            var recent = subscription.Transfers.Where(t => t > DateTimeOffset.UtcNow - period).Order().ToList();
            if (recent.Count >= allowed)
                return Fail($"transfer-limit-reached: {recent.Count} hardware transfer(s) in the last {period.TotalDays:0} days; the next is possible from " +
                            $"{recent[0] + period:yyyy-MM-dd}.");
            if (!subscription.Seats.Any(s => s.ReleasedAt is null && string.Equals(s.InstanceId, r.InstanceId, StringComparison.OrdinalIgnoreCase)
                                             && (r.PreviousCertificateId is null || s.CertificateId == r.PreviousCertificateId))
                && !seats.Assigned.Any(s => string.Equals(s.InstanceId, r.InstanceId, StringComparison.OrdinalIgnoreCase)))
                return Fail("transfer-not-found: the installation holds no seat to transfer.");
        }
        int? number = a.Value("seat") is { } wanted ? Int(wanted) : r.Seat;
        if (r.ReplacesReceipt is { } attached)
        {
            var released = Release(subscription, Convert.FromBase64String(attached), license.Subscription, number);
            number ??= released;
            Console.WriteLine($"Replaces:  seat {released} (receipt verified, seat released)");
        }
        bool Active(LedgerSeat s) => s.ReleasedAt is null;
        // The same holder: the same installation (installation seats) or server (server seats). With hardware binding, another machine of the same
        // installation is an additional server of the seat - unless the request transfers the seat from the old hardware.
        bool SameHolder(LedgerSeat s) => string.Equals(s.InstanceId, r.InstanceId, StringComparison.OrdinalIgnoreCase)
                                         && (seats.Kind == LicenseSeatKinds.Installation || s.HostFingerprint == r.HostFingerprint);
        bool Superseded(LedgerSeat s) => SameHolder(s) && (transfer ? r.PreviousCertificateId is null || s.CertificateId == r.PreviousCertificateId
            : s.Machine is null || r.Machine is null || MachineFingerprint.SameBinding(s.Machine, r.Machine));
        var existing = subscription.Seats.FirstOrDefault(s => Active(s) && SameHolder(s));
        if (existing is not null && number is null) number = existing.Seat;
        // A seat the license assigns to another installation is taken unless the ledger shows that installation released it.
        bool ReleasedInLedger(LicenseSeat assigned) =>
            subscription.Seats.Any(s => s.Seat == assigned.Seat && string.Equals(s.InstanceId, assigned.InstanceId, StringComparison.OrdinalIgnoreCase) && s.ReleasedAt is not null)
            && !subscription.Seats.Any(s => s.Seat == assigned.Seat && string.Equals(s.InstanceId, assigned.InstanceId, StringComparison.OrdinalIgnoreCase) && Active(s));
        var taken = subscription.Seats.Where(s => Active(s) && !SameHolder(s)).Select(s => s.Seat)
            .Concat(seats.Assigned.Where(s => s.InstanceId is not null && !string.Equals(s.InstanceId, r.InstanceId, StringComparison.OrdinalIgnoreCase) && !ReleasedInLedger(s))
                .Select(s => s.Seat))
            .ToHashSet();
        number ??= Enumerable.Range(1, seats.Count).Cast<int?>().FirstOrDefault(n => !taken.Contains(n!.Value));
        if (number is null) return Fail($"All {seats.Count} seat(s) of {license.Subscription} are in use. Free a seat (replace-seat) or add seats (add-seats).");
        if (number < 1 || number > seats.Count) return Fail($"Seat {number} is outside 1-{seats.Count}.");
        if (taken.Contains(number.Value)) return Fail($"Seat {number} is held by another installation.");
        if (seats.Assigned.FirstOrDefault(s => s.Seat == number && s.InstanceId is null) is { } reserved && !string.Equals(reserved.Email, r.Email, StringComparison.OrdinalIgnoreCase))
            return Fail($"Seat {number} is reserved for {reserved.Email}.");
        var certificate = new SeatCertificate
        {
            CertificateId = NewId("SEAT"), LicenseId = license.LicenseId, SubscriptionId = license.Subscription, PluginIds = license.CoveredPluginIds, Seat = number.Value,
            Email = r.Email, InstanceId = r.InstanceId, HostFingerprint = r.HostFingerprint, InstallationKeyFingerprint = r.InstallationKeyFingerprint, RequestId = r.RequestId,
            IssuedAt = DateTimeOffset.UtcNow, ValidUntil = CertificateEnd(a, license), Machine = license.Hardware is null ? null : r.Machine,
        };
        var file = SeatFiles.IssueCertificate(certificate, pem, Password(a));
        for (var i = 0; i < subscription.Seats.Count; i++)
            if (Active(subscription.Seats[i]) && Superseded(subscription.Seats[i]))
                subscription.Seats[i] = subscription.Seats[i] with
                {
                    ReleasedAt = DateTimeOffset.UtcNow, Revoked = transfer, Note = (transfer ? "moved to new hardware by " : "superseded by ") + certificate.CertificateId,
                };
        if (transfer) subscription.Transfers.Add(DateTimeOffset.UtcNow);
        subscription.Seats.Add(new LedgerSeat(number.Value, r.Email, r.InstanceId, r.HostFingerprint, r.InstallationKeyFingerprint, certificate.CertificateId, "certificate",
            certificate.IssuedAt, Machine: certificate.Machine));
        ledger.Save(ledgerPath);
        var output = Path.GetFullPath(a.Required("out"));
        File.WriteAllBytes(output, file);
        Console.WriteLine($"{output}: seat certificate {certificate.CertificateId}, seat {number} of {seats.Count} for {r.Email} on installation {r.InstanceId}" +
                          (r.HostFingerprint is null ? "" : $", server {r.HostFingerprint}") +
                          (certificate.Machine is { } bound ? $", bound to {bound.Count} hardware component(s)" : "") + (transfer ? " (hardware transfer)" : ""));
        return 0;
    }

    /// <summary>
    /// The end of a seat certificate: <c>--valid-until</c>, none with <c>--no-end</c>, else the end of the license term plus its grace
    /// period (a renewal written with the ledger assigns the seat in the license itself, so no new certificate is needed).
    /// </summary>
    private static DateTimeOffset? CertificateEnd(Arguments a, LicensePayload license)
    {
        if (a.Has("no-end")) return null;
        if (Date(a.Value("valid-until")) is { } until) return until;
        return license.ExpiresAt?.AddDays(license.GraceDays);
    }

    /// <summary>Verifies a deactivation receipt against the ledger and releases its seat; returns the seat number.</summary>
    private static int Release(LedgerSubscription subscription, byte[] receiptFile, string subscriptionId, int? expectedSeat)
    {
        var receipt = SeatFiles.ReadReceipt(receiptFile);
        if (!receipt.Valid || receipt.Payload is not { } r) throw new ArgumentException(receipt.Message);
        if (r.SubscriptionId != subscriptionId) throw new ArgumentException("The receipt is for another subscription.");
        if (expectedSeat is { } seat && seat != r.Seat) throw new ArgumentException($"The receipt releases seat {r.Seat}, not seat {seat}.");
        var index = subscription.Seats.FindIndex(s => s.ReleasedAt is null && s.Seat == r.Seat && string.Equals(s.InstanceId, r.InstanceId, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            if (subscription.Seats.Any(s => s.ReleaseReceiptId == r.ReceiptId)) return r.Seat;
            throw new ArgumentException($"The ledger has no active seat {r.Seat} for the installation {r.InstanceId}.");
        }
        var held = subscription.Seats[index];
        if (held.InstallationKeyFingerprint is { } expected && expected != receipt.KeyFingerprint)
            throw new ArgumentException("The receipt is not signed by the installation key that activated the seat (a changed key ring needs --force).");
        if (held.CertificateId is { } certificate && r.CertificateId is { } released && certificate != released)
            throw new ArgumentException($"The receipt releases the certificate {released}, but the seat is held with {certificate}.");
        subscription.Seats[index] = held with { ReleasedAt = r.DeactivatedAt, ReleaseReceiptId = r.ReceiptId };
        return r.Seat;
    }

    public static int Inspect(Arguments a, int position)
    {
        var bytes = File.ReadAllBytes(a.Positional(position, "file"));
        var trusted = a.Value("public-key") is { } keyFile ? PublisherKeys.ParsePublicKey(File.ReadAllText(keyFile)) : null;
        switch (SeatFiles.DetectFormat(bytes))
        {
            case SeatFiles.CertificateFormat:
            {
                var check = trusted is null
                    ? new SeatFileCheck<SeatCertificate>(SeatFiles.PeekCertificate(bytes), false, "none", null, "not checked (pass --public-key)")
                    : SeatFiles.VerifyCertificate(bytes, f => f == PublisherKeys.Fingerprint(trusted) ? trusted : null);
                if (check.Payload is not { } c) return Fail("This is not a seat certificate.");
                Console.WriteLine($"Seat certificate {c.CertificateId}: seat {c.Seat} of {c.SubscriptionId} (license {c.LicenseId}) for {c.Email}");
                Console.WriteLine($"Installation:    {c.InstanceId}" + (c.HostFingerprint is null ? "" : $", server {c.HostFingerprint}"));
                Console.WriteLine($"Plugins:         {string.Join(", ", c.PluginIds)}; issued {c.IssuedAt:u}" + (c.ValidUntil is { } until ? $", valid until {until:u}" : ""));
                Console.WriteLine($"Hardware:        " + (c.Machine is { } bound ? $"{string.Join(", ", bound.Keys.Order(StringComparer.Ordinal))} (hashes)" : "not bound"));
                Console.WriteLine($"Signature:       {check.Message}");
                return trusted is null || check.Valid ? 0 : 3;
            }
            case SeatFiles.RequestFormat:
            {
                var check = SeatFiles.ReadRequest(bytes);
                if (check.Payload is not { } r) return Fail(check.Message);
                Console.WriteLine($"Activation request {r.RequestId}: {r.SubscriptionId} (license {r.LicenseId}) for {r.Email}" + (r.Seat is { } s ? $", seat {s}" : ""));
                Console.WriteLine($"Installation:    {r.InstanceId}" + (r.HostFingerprint is null ? "" : $", server {r.HostFingerprint}") + $"; requested {r.RequestedAt:u}");
                if (r.ReplacesReceipt is not null) Console.WriteLine("Replaces:        a released seat (receipt attached)");
                Console.WriteLine($"Purpose:         {r.Purpose}" + (r.PreviousCertificateId is { } previous ? $" (from certificate {previous})" : ""));
                Console.WriteLine($"Hardware:        " + (r.Machine is { } bound ? $"{string.Join(", ", bound.Keys.Order(StringComparer.Ordinal))} (hashes)" : "not bound"));
                Console.WriteLine($"Integrity:       {check.Message}");
                return check.Valid ? 0 : 3;
            }
            case SeatFiles.ReceiptFormat:
            {
                var check = SeatFiles.ReadReceipt(bytes);
                if (check.Payload is not { } r) return Fail(check.Message);
                Console.WriteLine($"Deactivation receipt {r.ReceiptId}: seat {r.Seat} of {r.SubscriptionId} ({r.Email}) released {r.DeactivatedAt:u}" +
                                  (r.CertificateId is null ? "" : $", certificate {r.CertificateId}"));
                Console.WriteLine($"Installation:    {r.InstanceId}" + (r.Reason is null ? "" : $"; reason: {r.Reason}"));
                Console.WriteLine($"Integrity:       {check.Message}");
                return check.Valid ? 0 : 3;
            }
        }
        var (document, payload) = LicenseVerifier.Peek(bytes);
        if (document is null || payload is null) return Fail("This is not a ContextIndex license, seat certificate, activation request or receipt.");
        Console.WriteLine($"License:   {payload.LicenseId} (format {document.FormatVersion})");
        Console.WriteLine($"Plugins:   {string.Join(", ", payload.CoveredPluginIds)}" + (payload.Edition is { } edition ? $"; edition {edition}" : ""));
        Console.WriteLine($"Licensee:  {payload.Licensee}" + (payload.Customer is { } customer ? $" <{customer.Email}>" : ""));
        if (payload.IsFormat2)
        {
            Console.WriteLine($"Lineage:   subscription {payload.Subscription}" + (payload.PreviousLicenseId is { } previous ? $", renews {previous}" : ""));
            var seats = payload.Seats!;
            Console.WriteLine($"Seats:     {seats.Count} {seats.Kind} seat(s), {seats.Assigned.Count} assigned" + (seats.Revoked.Count > 0 ? $", {seats.Revoked.Count} certificate(s) revoked" : ""));
            foreach (var seat in seats.Assigned)
                Console.WriteLine($"  seat {seat.Seat}: {seat.Email} " + (seat.InstanceId is null ? "(reserved, activated locally)" : $"installation {seat.InstanceId}") +
                                  (seat.HostFingerprint is null ? "" : $", server {seat.HostFingerprint}"));
            if (payload.ServiceUrl is { } service) Console.WriteLine($"Service:   {service}");
            Console.WriteLine($"Activation: {(payload.AllowsOfflineActivation ? "online or offline (offline by arrangement)" : "online only")}");
            Console.WriteLine($"Hardware:  " + (payload.Hardware is { } hardware ? $"{hardware.Match} of the bound components must match (PBKDF2, {hardware.Iterations} iterations)" : "not bound"));
        }
        else Console.WriteLine($"Bound to:  {payload.InstanceId ?? "any installation"}");
        Console.WriteLine($"Issued:    {payload.IssuedAt:u}; valid from {(payload.NotBefore ?? payload.IssuedAt):u}; " +
                          (payload.ExpiresAt is { } end ? $"expires {end:u} (+{payload.GraceDays} grace days)" : "perpetual"));
        if (payload.Features.Count > 0) Console.WriteLine($"Features:  {string.Join(", ", payload.Features)}");
        Console.WriteLine($"Key:       {PublisherKeys.FormatFingerprint(document.KeyFingerprint)}");
        if (trusted is null)
        {
            Console.WriteLine("Signature: not checked (pass --public-key)");
            return 0;
        }
        var verifier = new LicenseVerifier(Convert.ToBase64String(trusted));
        var check2 = verifier.Verify(bytes, a.Value("plugin") ?? payload.PluginId, a.Value("instance") ?? payload.InstanceId ?? payload.Seats?.Assigned.FirstOrDefault()?.InstanceId,
            DateTimeOffset.UtcNow, new LicenseVerificationOptions { RequireAccountMatch = false });
        Console.WriteLine($"Status:    {check2.State} - {check2.Message}");
        return check2.IsUsable || check2.State == Core.Plugins.PluginLicenseStates.SeatNotActivated && payload.IsFormat2 && a.Value("instance") is null ? 0 : 3;
    }

    /// <summary>The current license (verified with the public key of the private key given) and the private key PEM.</summary>
    private static (LicensePayload License, string Pem) Current(Arguments a, string? option = null)
    {
        var path = option is null ? a.Positional(1, "current.cilic") : a.Required(option);
        var bytes = File.ReadAllBytes(path);
        var pem = File.ReadAllText(a.Required("key"));
        using var key = PublisherKeys.ImportPrivateKey(pem, Password(a));
        var verifier = new LicenseVerifier(Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()));
        var (document, payload) = LicenseVerifier.Peek(bytes);
        if (document is null || payload is null) throw new ArgumentException($"'{path}' is not a license file.");
        var check = verifier.Verify(bytes, payload.PluginId, null, payload.IssuedAt, new LicenseVerificationOptions { RequireAccountMatch = false });
        if (check.State is Core.Plugins.PluginLicenseStates.Invalid or Core.Plugins.PluginLicenseStates.SignatureInvalid)
            throw new ArgumentException($"'{path}' was not issued with this key or was modified: {check.Message}");
        if (!payload.IsFormat2) throw new ArgumentException($"'{path}' is a format-1 license; issue a format-2 license with 'license issue'.");
        return (payload, pem);
    }

    private static int Write(Arguments a, byte[] file, LicensePayload issued, string what)
    {
        var output = Path.GetFullPath(a.Required("out"));
        File.WriteAllBytes(output, file);
        var seats = issued.Seats!;
        Console.WriteLine($"{output}: license {issued.LicenseId} {what} for {issued.Customer!.Email} ({issued.Licensee}), plugins {string.Join(", ", issued.CoveredPluginIds)}, " +
                          $"{seats.Count} {seats.Kind} seat(s) ({seats.Assigned.Count} assigned)" +
                          (issued.ExpiresAt is { } until ? $", expires {until:yyyy-MM-dd}" : ", perpetual") + (issued.GraceDays > 0 ? $" (+{issued.GraceDays} grace days)" : "") +
                          $"; subscription {issued.Subscription}" + (issued.PreviousLicenseId is { } previous ? $", renews {previous}" : ""));
        return 0;
    }

    private static LicenseSeat ParseAssignment(string text)
    {
        var parts = text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => p.Split('=', 2)).ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : "", StringComparer.OrdinalIgnoreCase);
        if (!parts.TryGetValue("seat", out var seat) || !parts.TryGetValue("email", out var email))
            throw new ArgumentException("--assign needs seat=<n>;email=<e-mail>[;instance=<id>][;host=<fingerprint>].");
        return new LicenseSeat(Int(seat), email, parts.GetValueOrDefault("instance"), parts.GetValueOrDefault("host"), DateTimeOffset.UtcNow);
    }

    private static string NewId(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..(prefix.Length + 13)].ToUpperInvariant();

    private static int Int(string text) => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);

    private static DateTimeOffset? Date(string? text) => text is null
        ? null
        : DateTimeOffset.ParseExact(text, ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm:ssZ"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    private static string? Password(Arguments a) => a.Value("password-env") is { } variable
        ? Environment.GetEnvironmentVariable(variable) ?? throw new ArgumentException($"The environment variable {variable} is not set.")
        : null;

    private static int Fail(string message)
    {
        Console.Error.WriteLine("error: " + message);
        return 2;
    }
}
