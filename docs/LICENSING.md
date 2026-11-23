# Licensing for plugin publishers

ContextIndex is source-available under [CISAL 1.0](../LICENSE.md) and has no license checks of its own. Developing and distributing
plugins requires a written authorization (CISAL Section 7). Authorized publishers of **closed-source plugins** can enforce their own
license terms inside their plugin with the helpers in `ContextIndex.Plugins.Licensing` (CISAL 1.0, built-in .NET cryptography only). This
page describes the license format, how enforcement works, what the host provides, the developer tooling and - honestly - what the
mechanism can and cannot prevent.

> No payments, checkout, subscription management, marketplace or license server are part of ContextIndex. Publishers issue license
> files themselves (`contextindex-plugin-dev issue-license`) and may run an optional refresh service (contract below).

## Threat model and limitations (read first)

A plugin runs on a machine its user controls. **No offline protection is unbreakable there:**

- .NET assemblies can be decompiled; the check can be found and patched out of the plugin, and the embedded public key replaced with
  the attacker's own (then the attacker can sign licenses for the patched copy).
- ContextIndex itself is source-available code: anyone with a copy can technically modify the host so that it hands a plugin a fake installation id, a
  fake clock, a fake license file or empty "evidence".
- Someone with full control can delete every clock high-water mark (plugin data directory **and** the database rows **and** audit
  entries) before turning the clock back, or restore an old backup of all of them.

What the helpers do is **raise the bar** so that casual misuse (copying a license to another installation, editing a license file,
turning the clock back, deleting one copy of the state) fails visibly and requires deliberate reverse engineering to defeat.
Recommended for publishers:

1. **Obfuscate** release builds of the plugin (including the embedded clock secret) and consider strong-name/Authenticode signing.
2. Back the technical measure with **legal terms** (EULA) - the technical check documents intent and makes violations deliberate.
3. Use **online refresh** (`refresh` terms, below) for licenses where it matters: a server-side record the user cannot roll back.
4. Keep checks in several places of your own code, not only in `LicenseGuard`; never ship the private key.

What the mechanism guarantees to customers: an invalid or expired license **never destroys data**. The plugin refuses new work
(`PluginWorkRefusedException`); the host keeps previously indexed results, plugin data and the license history, and shows the reason on
*Administration → Plugins*.

## Pieces

| Piece | Where | Purpose |
|---|---|---|
| Publisher key pair | publisher's machine (`contextindex-plugin-dev keygen`) | ECDSA P-256 (or P-384). The private key signs packages and licenses; the public key is embedded in the plugin and given to administrators (with its SHA-256 fingerprint). |
| License file (`.cilic`) | issued by the publisher, uploaded by an administrator | Signed JSON: what is licensed, to whom, for which installation, for how long. |
| Installation id | management database (`ci_settings` key `instance.id`) | Random GUID created once per installation, shown on *Administration → Plugins* and to plugins (`IPluginHost.GetInstanceIdAsync`). Licenses are bound to it. It is not a secret and not a hardware fingerprint; all servers sharing one database share it. |
| `LicenseGuard` | inside the plugin | Verifies the license with the embedded key at an effective time that cannot be turned back; reports the status to the host; refuses work when not usable. |
| Protected store | host (`IPluginHost.ProtectedStore`) | Per-plugin values encrypted with ASP.NET Core Data Protection (purpose per plugin and key), kept in two places: `<data>/plugin-data/<plugin>/protected/` and the table `ci_plugin_protected_values`. |

## License file format

```json
{
  "format": "contextindex-license",
  "formatVersion": 1,
  "algorithm": "ECDSA-P256-SHA256",
  "keyFingerprint": "<SHA-256 of the publisher's SubjectPublicKeyInfo, hex>",
  "payload": "<Base64 of the UTF-8 JSON payload>",
  "signature": "<Base64 IEEE P1363 ECDSA signature over 'contextindex-license/1\n' + payload>"
}
```

The payload is signed exactly as transmitted (Base64), so no JSON canonicalization is needed:

| Field | Meaning |
|---|---|
| `licenseId` | Publisher's id of the license (shown in the UI and audit log). |
| `pluginId` | Manifest id of the plugin; a license for another plugin is invalid (and rejected by the host on upload). |
| `licensee` | Customer name shown to administrators. |
| `instanceId` | Installation id the license is bound to; `null` = any installation (use sparingly, e.g. trials). |
| `issuedAt`, `notBefore` | Start of validity (`notBefore` defaults to `issuedAt`; 10 minutes of clock skew are tolerated). |
| `expiresAt` | End of validity; `null` = perpetual. |
| `graceDays` | Days after `expiresAt` in which the plugin keeps working and shows *Grace period* (0-365). |
| `features` | Feature names the plugin may check (`LicenseGuard.EnsureLicensedAsync("export")`). |
| `refresh` | Optional `{ "url": "https://…", "maxOfflineDays": n }`: the license must be renewed online within `n` days of `issuedAt` (see below). |

States (`PluginLicenseStates`): `valid`, `grace`, `expired`, `not-yet-valid`, `missing`, `invalid` (unreadable, wrong signature or key,
other plugin), `wrong-instance`, `tampering-suspected`, `refresh-required`. Only `valid` and `grace` are usable.

## Clock-rollback protection

`TamperEvidentClock` keeps a monotonic **high-water mark** ("the latest time this plugin has seen"):

- stored under the key `license.clock` in **both** protected-store locations, each value authenticated with HMAC-SHA256 (key derived
  with HKDF from a secret compiled into the plugin, bound to the plugin id and the installation id - a value copied from another
  installation does not verify) and encrypted by the host's Data Protection key ring;
- combined with **evidence from the host database**: the newest audit entry and indexing run timestamps
  (`IPluginHost.GetLatestRecordedTimeAsync`), which do not go backwards when the system clock does;
- if the current time is more than the tolerance (default 1 hour, for NTP/time-zone corrections) **behind** the high-water mark, the
  state is `tampering-suspected` and licensed functions stop; the effective time used for expiry checks is never earlier than the
  high-water mark, so a turned-back clock cannot revive an expired license;
- a location that was deleted or modified is rewritten from an intact one (noted); if **every** location holding data is modified or
  undecryptable, tampering is suspected.

A clock that was set *forward* by mistake raises the high-water mark too; after correcting it, the plugin reports tampering until
real time passes that mark. Publishers can resolve such cases by issuing a new license or advising the customer to delete the plugin's
protected values (the database evidence still applies).

## Online refresh (optional)

When a license has `refresh` terms and the plugin passes an `ILicenseRefreshClient` (for example `HttpsLicenseRefreshClient`), the guard
renews the license after half of the offline period and requires a renewal after the full period (`refresh-required`). Without a
refresh client, licenses with refresh terms become `refresh-required` once the offline period ends - so only use refresh terms when the
plugin ships with a client. Plugins must not contact the network otherwise; the refresh endpoint is the publisher's, not ContextIndex's.

**Contract** (publisher-operated; not implemented by ContextIndex):

- `POST <refresh.url>` with `Content-Type: application/json` and body
  `{ "licenseId": "…", "pluginId": "…", "instanceId": "…", "license": "<Base64 of the current license file>" }`.
- `200 OK` with a **new license file** in the body (at most 64 KB) - same `licenseId`, a later `issuedAt`, signed with the publisher
  key; `204 No Content` or `404 Not Found` = no renewal (the current license stays in use until its offline period ends); other
  statuses are errors (reported in the status message, retried at the next check).
- HTTPS only; the renewed license is verified like any other and stored in the plugin's protected store (`license.refreshed`).

## Writing a licensed plugin

The sample `samples/ContextIndex.Samples.LicensedAnalyzer` is a complete example (a Gherkin analyzer). Its public key constant is empty in
this repository (every license is then invalid); the integration and end-to-end tests compile it with a key generated at runtime.

```csharp
public void Register(IPluginRegistration registration)
{
    var guard = new LicenseGuard(registration.Host, new LicenseGuardOptions
    {
        PluginId = Id,
        PublisherPublicKeys = [PublisherPublicKey],       // Base64 from publisher.public.txt - public, never the private key
        ClockSecret = ClockSecret,                        // ≥ 16 bytes, plugin-specific, obfuscated in release builds
        // RefreshClient = new HttpsLicenseRefreshClient(new HttpClient()),
    });
    registration.AddContentAnalyzer(new MyAnalyzer(guard));
}

// in the analyzer:
await guard.EnsureLicensedAsync(cancellationToken: cancellationToken); // throws PluginWorkRefusedException when not usable
```

- Ship `ContextIndex.Plugins.Licensing.dll` **with** the plugin (it is loaded into the plugin's own load context and is part of the
  approved, signed package); reference `ContextIndex.Plugins.Sdk` with `ExcludeAssets="runtime"`.
- Host services (`registration.Host`) are available once ContextIndex has started; the guard checks lazily (first analysis, or when the
  administrator uploads/removes a license - the host calls the check registered with `SetLicenseCheck`). Results are cached for
  `CacheDuration` (default 5 minutes).
- `PluginWorkRefusedException` is recorded by the indexer as a warning (not a failure, no circuit breaker). Documents that were indexed
  before stay as they are; new files are re-analyzed by the next run after a valid license is installed. A full rebuild while the
  license is not usable indexes the files without the plugin's results.
- **Model-placement plugins** (multi-GPU splits and replicas, [PLUGIN-SDK.md](PLUGIN-SDK.md#model-placement-plugin-api-11)) work the same
  way: call `EnsureLicensedAsync` at the start of `PlanAsync`. The host passes the latest status the plugin reported
  (`PlacementContext.License`) and does not call a licensed plugin whose reported license is not usable. Without a usable license the
  model is loaded with ContextIndex's automatic placement and the model card says *Plugin X is not licensed: using automatic placement*;
  nothing stops, and the plugin's placement applies again at the next load after a valid license is installed.

## Developer tooling: `contextindex-plugin-dev`

Built from `tools/ContextIndex.PluginDevTool` (`dotnet run --project tools/ContextIndex.PluginDevTool -- <command>`, or packed as a .NET
tool). Everything runs locally.

| Command | Purpose |
|---|---|
| `keygen --out <dir> [--algorithm ECDSA-P384-SHA384] [--password-env VAR]` | New key pair: `publisher.private.pem` (PKCS#8; encrypted with the password from the environment variable) and `publisher.public.txt`; prints the fingerprint. Refuses to write into a Git work tree (`--allow-inside-repository` overrides) and never overwrites a private key. |
| `fingerprint <public-key-file>` | Fingerprint to communicate to administrators out of band. |
| `pack <build-output> --out x.cipkg [--key k.pem --publisher "Name"]` | Builds a package from a folder containing `contextindex-plugin.json`; signs it with a key. |
| `sign <x.cipkg> --out signed.cipkg --key k.pem --publisher "Name"` | Signs (or re-signs) an existing package. |
| `verify <x.cipkg> [--trust public.txt]` | Validates the package like ContextIndex and reports the signature state (exit code 3 for invalid signatures). |
| `issue-license --key k.pem --plugin id --licensee "Name" (--instance <id> \| --any-instance) --out l.cilic [--expires yyyy-MM-dd] [--grace-days n] [--features a,b] [--refresh-url https://… --max-offline-days n]` | Issues a license file. |
| `inspect-license <l.cilic> [--public-key public.txt] [--instance <id>]` | Shows a license and, with the key, verifies it. |

Private keys belong on the publisher's machine (or an HSM/secret store), never in a repository, a package, a container image or a CI log.
Back them up offline: a lost key cannot sign updates or licenses, and installed plugins only accept their embedded key.
