using System.Text.RegularExpressions;

namespace ContextIndex.Core.Auditing;

/// <summary>An audited action: its name ("area.action", past tense) and what it records.</summary>
/// <param name="Name">The action name stored in <see cref="AuditEvent.Action"/>.</param>
/// <param name="Description">What happened (English; the audit page of the documentation site lists every action from this catalog).</param>
/// <param name="Read">True for the security-relevant reads that are audited (exports and downloads); false for changes.</param>
public sealed record AuditActionInfo(string Name, string Description, bool Read = false)
{
    /// <summary>The area: the part before the first dot ("user" of "user.created").</summary>
    public string Area => Name[..Name.IndexOf('.')];
}

/// <summary>
/// Every audited action. Names are "area.action" in the past tense, lower case with hyphens ("chat.conversation-deleted"; a few areas
/// have a sub-area: "plugin.package.installed"). Coverage tests check that every action written anywhere in the code, every
/// <c>Audited(…)</c> HTTP endpoint and every state-changing CLI command is listed here, and the action list of website/docs/administration/security-and-audit.mdx is generated from it.
/// </summary>
public static partial class AuditActions
{
    private static readonly AuditActionInfo[] Catalog =
    [
        // Sign-in, sessions and access
        new("login.succeeded", "A user signed in (the factors: password, passkey or sign-in link, and the second factor or a remembered device)."),
        new("login.failed", "A sign-in failed (unknown user, wrong password, disabled account, a passkey that could not be verified)."),
        new("login.first-factor-succeeded", "The password or a sign-in link was correct; the second step follows."),
        new("login.second-factor-failed", "The second step failed (wrong, used or expired code, a passkey that could not be verified, too many attempts); never the code."),
        new("login.second-factor-cancelled", "A user cancelled the second step (signed in as someone else)."),
        new("login.recovery-code-used", "A recovery code replaced the second factor in a sign-in (the code is never recorded)."),
        new("login.code-sent", "A sign-in code was sent by e-mail or SMS (masked address or number), or not sent and why; never the code."),
        new("login.link-requested", "A sign-in link by e-mail was requested; sent, not sent or limited per account (the link is never recorded)."),
        new("login.link-failed", "A sign-in link was refused (unknown, used or expired, or opened in another browser than the one that asked for it)."),
        new("login.locked-out", "An account was locked after repeated failed sign-ins."),
        new("login.signed-out", "A user signed out."),
        new("login.external-succeeded", "A user signed in through the external identity provider."),
        new("login.external-failed", "An external sign-in failed."),
        new("login.external-denied", "An external sign-in was refused (account disabled or not allowed)."),
        new("login.external-rejected", "An external sign-in was rejected (issuer or claims not accepted)."),
        new("access.denied", "An administrative endpoint refused a caller without administrator permission."),
        new("setup.administrator-created", "The first administrator was created during setup."),
        new("setup.completed", "The first-run setup was completed."),
        new("setup.token-issued", "A one-time setup token was issued (web host start or contextindex setup-token --new); the token is never recorded."),
        new("setup.token-issue-refused", "Issuing a new setup token was refused."),
        new("setup.token-rejected", "A setup request with a missing, wrong or expired setup token was rejected."),
        new("setup.email-skipped", "The e-mail step of the first-run setup was skipped."),

        // Users, roles, grants, API keys
        new("user.created", "A user was created (role)."),
        new("user.updated", "A user was changed (display name, e-mail, role, enabled: old → new)."),
        new("user.deleted", "A user was deleted."),
        new("user.password-reset", "An administrator or the CLI reset a user's password."),
        new("user.password-changed", "A user changed their own password."),
        new("user.password-change-failed", "A user's own password change failed (wrong current password or policy)."),
        new("user.unlocked", "A locked account was unlocked."),
        new("user.provisioned-external", "A user was created on first external sign-in."),
        new("user.external-issuer-bound", "An existing user was bound to the external identity provider."),
        new("user.language-changed", "A user changed the language of the interface and of their notifications."),
        new("user.email-changed", "A user's e-mail address was changed."),
        new("user.password-reset-requested", "A password reset by e-mail was requested (the link is never recorded)."),
        new("user.password-reset-by-email", "A password was reset with an e-mailed link."),
        new("user.password-reset-link-failed", "A password reset link was refused (invalid, expired or already used)."),
        new("user.recovery-code-used", "A password was reset with a recovery code (the code is never recorded)."),
        new("user.recovery-code-failed", "A recovery code was refused."),
        new("user.recovery-codes-generated", "Recovery codes were generated."),
        new("user.recovery-codes-saved", "A user confirmed that the recovery codes are saved."),
        new("user.recovery-codes-save-failed", "Confirming the saved recovery codes failed."),
        new("user.recovery-codes-regenerated", "A user's recovery codes were regenerated (the old ones no longer work)."),
        new("user.recovery-codes-regenerate-failed", "Regenerating recovery codes failed."),
        new("user.recovery-codes-invalidated", "A user's recovery codes were invalidated."),
        new("user.reauthenticated", "A user confirmed their identity (current password or passkey) for changes of their sign-in methods."),
        new("user.reauthentication-failed", "Confirming the identity failed (wrong current password, too many attempts, a passkey that could not be verified)."),
        new("user.verification-code-sent", "A code to confirm a new e-mail address or phone number for sign-in codes was sent (masked); never the code."),
        new("user.sign-in-method-added", "A user added a sign-in method (passkey, authenticator app, codes by e-mail or SMS: kind, name, masked target); never a key."),
        new("user.sign-in-method-add-failed", "Adding a sign-in method was refused (wrong first code, no confirmation of identity, not allowed, verification failed)."),
        new("user.sign-in-method-renamed", "A sign-in method was renamed (name: old → new)."),
        new("user.sign-in-method-removed", "A sign-in method was removed (methods: old → new); remembered devices are forgotten."),
        new("user.sign-in-method-change-failed", "Renaming or removing a sign-in method was refused (e.g. the last second factor the policy requires)."),
        new("user.remembered-devices-forgotten", "A user made every remembered device ask for the second factor again."),
        new("user.sign-in-methods-reset", "An administrator or the CLI removed every second factor and passkey of a user (methods: old → none); sessions end."),
        new("permission.granted", "A project permission was granted or changed (old → new level)."),
        new("permission.revoked", "A project permission was revoked."),
        new("apikey.created", "An API key was created (projects, expiry); the secret is never recorded."),
        new("apikey.revoked", "An API key was revoked."),

        // Sign-in methods policy and SMS provider
        new("sign-in.policy-updated", "The sign-in policy was changed (second factor requirement, allowed methods, remembered devices, SMS provider: old → new)."),
        new("sign-in.secret-stored", "An SMS provider secret (Twilio auth token, gateway header value) was stored; the value is never recorded."),
        new("sign-in.secret-removed", "An SMS provider secret was removed."),
        new("sign-in.sms-tested", "A test SMS was sent with the provider settings (masked number), with the outcome."),

        // OAuth
        new("oauth.client-created", "An administrator registered an OAuth client."),
        new("oauth.client-registered", "A client registered itself (dynamic client registration)."),
        new("oauth.client-updated", "An OAuth client was changed (old → new)."),
        new("oauth.client-deleted", "An OAuth client was deleted."),
        new("oauth.consent-granted", "A user allowed an OAuth client to access ContextIndex."),
        new("oauth.consent-denied", "A user denied an OAuth client's request."),
        new("oauth.code-issued", "An authorization code was issued."),
        new("oauth.token-issued", "An access token was issued."),
        new("oauth.token-rejected", "A token request was rejected."),
        new("oauth.token-revoked", "A token was revoked."),

        // Projects, folders, indexing
        new("project.created", "A project was created (folders, schedule, embedding profile, storage)."),
        new("project.updated", "A project was changed (name, description, folders, links, schedule, filters, embedding profile: old → new)."),
        new("project.deletion-requested", "The deletion of a project was requested (the project is hidden and locked; a repeated request joins or retries it)."),
        new("project.deleted", "A project, its databases and its index data were deleted, or the deletion failed with its reason (source files are never touched)."),
        new("project.access-removed", "The permission grants of a deleted project were removed."),
        new("project.embedding-changed", "The embedding profile of a project was changed (old → new)."),
        new("project.embedding-bulk-changed", "The embedding profile of several projects was changed at once."),
        new("project.storage.provisioned", "The database of a project was created."),
        new("project.storage.fallback-confirmed", "SQLite was confirmed as the fallback when PostgreSQL could not provision a project database."),
        new("project.storage.shared", "A project was placed in the shared database."),
        new("project.storage.retired", "The database of a project was retired."),
        new("project.storage.change-started", "A change of a project's database was started."),
        new("project.storage.changed", "A change of a project's database completed."),
        new("project.storage.change-failed", "A change of a project's database failed (the project stays on its previous database)."),
        new("project.storage.reverted", "A project was switched back to its previous database."),
        new("project.storage.database-deleted", "A retired project database was deleted."),
        new("project.storage.shared-copy-removed", "The copy of a project in the shared database was removed."),
        new("project.storage.orphan-removed", "A leftover project database (a file or database without a project, or a row without its project) was removed by the storage cleanup."),
        new("indexing.run-queued", "An indexing run was queued (trigger: manual, API, schedule, watcher, startup, configuration change, CLI; full rebuild; retry of failed files)."),
        new("indexing.run-cancelled", "An indexing run was cancelled."),
        new("indexing.run-finished", "An indexing run finished (status, trigger, files, duration)."),
        new("indexing.run-paused", "A running indexing run was paused (its in-flight work was written; it continues where it stopped)."),
        new("indexing.run-resumed", "A paused indexing run was resumed (by request, or by a new indexing request for the project)."),
        new("indexing.embedding-scheduler-fell-back", "The configured embedding scheduler of an indexing-engine plugin could not be used (missing, unlicensed); the built-in one ran."),
        new("indexing.embedding-device-pool-changed", "The devices embedding device pools may use were changed (all suitable devices or a selection: old → new)."),
        new("indexing.embedding-device-pool-used", "An indexing run embedded on a device pool (several devices at once): each device's texts, throughput and share, and the devices refused or failed."),
        new("indexing.embedding-device-failed", "A device of an embedding device pool failed or paused while it worked and was taken out of the run; its batches went to the other devices."),
        new("indexing.log-exported", "The log of an indexing run was exported (JSON or CSV).", Read: true),

        // Search quality and monitoring
        new("reference-query.created", "A reference query for the search quality evaluation was added."),
        new("reference-query.deleted", "A reference query was deleted."),
        new("reference-query.evaluated", "The reference queries were evaluated and the results stored."),
        new("monitoring-settings.updated", "The monitoring settings were changed (old → new)."),
        new("monitoring.retention-completed", "An administrator deleted monitoring data older than the retention periods."),
        new("monitoring.alerts-evaluated", "An administrator evaluated the alert rules (may raise or resolve notifications)."),
        new("monitoring.requests-exported", "The API or MCP request analytics were exported (CSV or JSON).", Read: true),
        new("diagnostics.exported", "The diagnostics package was downloaded.", Read: true),

        // Observability and the log store (Administration → Observability, → Logs)
        new("observability.settings-updated", "The telemetry export or log store settings were changed (old → new; header values are never recorded)."),
        new("observability.headers-stored", "OTLP headers (API keys) were stored encrypted; only their names are recorded."),
        new("observability.headers-removed", "The stored OTLP headers were removed."),
        new("observability.short-interval-confirmed", "An export interval below 5 seconds was confirmed (old → new)."),
        new("observability.connection-tested", "A test signal was sent to an OTLP endpoint (endpoint, protocol, result per signal)."),
        new("logs.auto-delete-enabled", "Automatic deletion of log files was enabled (retention or delete-oldest at a size cap; confirmed twice)."),
        new("logs.exported", "Log entries were exported (JSON Lines or CSV; the filters are named, text filters are not repeated).", Read: true),
        new("logs.downloaded", "Whole log files of a day range were downloaded as ZIP.", Read: true),
        new("logs.emailed", "Log entries or files were sent by e-mail as a ZIP (recipient, size, filters)."),
        new("logs.deleted", "Application log files were deleted (range, files, entries; confirmed twice)."),
        new("logs.security-deleted", "Security log files were deleted (range, files, entries and the hash of the last deleted entry; confirmed twice)."),
        new("reports.summary-exported", "The summary report was downloaded (HTML or PDF).", Read: true),
        new("maintenance.retention-completed", "The daily maintenance deleted data older than the retention periods (counts per kind; audit entries are never deleted automatically)."),
        new("audit.exported", "The audit log was exported (CSV or JSON).", Read: true),
        new("audit.purged", "An administrator deleted audit entries older than a date (opt-in, confirmed twice)."),

        // System settings, storage and database
        new("settings.updated", "The system settings were changed (old → new)."),
        new("settings.infrastructure-api-keys-changed", "ContextIndex:Api:AllowInfrastructureWithApiKeys was turned on or off in the configuration (old → new, recorded at startup)."),
        new("storage.defaults-updated", "The default database of new projects was changed (old → new)."),
        new("database.selection-saved", "The management database was selected (takes effect after a restart)."),
        new("database.selection-refused", "A management database selection was refused."),
        new("database.connection-tested", "A management database connection was tested (setup or administration)."),
        new("database.schema-upgraded", "The management database schema was upgraded (startup or CLI migrate)."),
        new("database-connector.created", "A PostgreSQL connector was created."),
        new("database-connector.updated", "A PostgreSQL connector was changed (old → new; the password only as changed)."),
        new("database-connector.removed", "A PostgreSQL connector was removed."),
        new("database-connector.save-refused", "Saving a PostgreSQL connector was refused."),
        new("database-connector.tested", "A PostgreSQL connector was tested."),
        new("database-connector.tested-with-probe", "A PostgreSQL connector was tested including a provisioning probe."),
        new("backup.created", "A backup of the installation was created (manual or before an upgrade)."),

        // Embedding models and profiles
        new("model.license-accepted", "The license of an embedding model was accepted."),
        new("model.download-started", "The download of an embedding model was started."),
        new("model.download-completed", "An embedding model was downloaded and verified."),
        new("model.download-failed", "An embedding model download failed."),
        new("model.verified", "The files of an embedding model were verified."),
        new("model.deleted", "The files of an embedding model were deleted."),
        new("model.hf-license-accepted", "The license of an embedding model from Hugging Face was accepted (repository, license)."),
        new("model.hf-download-started", "The download of an embedding model from Hugging Face was started (repository, pinned commit, ONNX file, size)."),
        new("model.hf-download-cancelled", "A download of an embedding model from Hugging Face was cancelled (verified and partial files kept for a resume)."),
        new("model.hf-download-discarded", "A download of an embedding model from Hugging Face was cancelled and its partial files deleted."),
        new("model.hf-download-failed", "A download of an embedding model from Hugging Face failed (checksum, size, network, or the trial inference after the installation)."),
        new("model.hf-installed", "An embedding model from Hugging Face was downloaded, verified, installed and passed the trial inference."),
        new("model.hf-deleted", "An embedding model installed from Hugging Face was deleted."),
        new("embedding-profile.created", "An embedding profile was created."),
        new("embedding-profile.updated", "An embedding profile was changed (old → new)."),
        new("embedding-profile.deleted", "An embedding profile was deleted."),
        new("embedding-profile.tested", "An embedding profile was tested against its provider."),
        new("embedding-profile.reembed-queued", "Re-embedding with a profile was queued for its projects."),
        new("embedding-profile.model-unloaded", "The model of a local embedding profile was unloaded from memory (where it ran → not loaded) by an administrator, or by the system after its idle time or to free a GPU for a chat model (the reason is in the details); it is loaded again at its next use."),
        new("embedding-profile.model-load-cancelled", "An administrator cancelled the load of a local embedding profile's model (how long it had loaded; loading → not loaded, its memory released when ONNX Runtime returns); it is loaded again at its next use."),
        new("embedding-hardware.default-changed", "The default hardware of local embedding models was changed (automatic, CPU or a GPU: old → new)."),
        new("embedding-hardware.profile-changed", "The hardware of one local embedding profile was changed (the default, automatic, CPU or a GPU: old → new)."),
        new("embedding-hardware.idle-unload-changed", "The idle time after which loaded local embedding models are unloaded was changed (minutes, never or the configured default: old → new)."),
        new("embedding-hardware.directml-downloaded", "The DirectML redistributable (Microsoft.AI.DirectML) was downloaded from the NuGet feed and checked against the catalog's SHA-512 (or the check failed)."),
        new("embedding-hardware.directml-installed", "The DirectML redistributable was installed into the data directory after its licence was accepted (package, hash, licence hash)."),
        new("embedding-hardware.directml-removed", "The DirectML redistributable (or its waiting download) was removed from the data directory."),
        new("npu.provider-installed", "An NPU execution provider was installed on an administrator's request (Windows ML catalog, Microsoft Store), with the state before and after, or why it failed."),
        new("npu.model-preparation-started", "An embedding model's preparation for the NPU started (the NPU, its execution provider and the input shapes to compile)."),
        new("npu.model-prepared", "An embedding model's preparation for the NPU ended: supported, unsupported or failed, with the reason, the compile time, speed, share of the time on the NPU and the cosine against the CPU per shape."),
        new("npu.model-preparation-removed", "An embedding model's NPU preparation and its compiled shapes were removed (it runs on the GPU or the CPU again)."),
        new("embedding-hardware.fell-back", "A local embedding model could not use the GPU it was given (missing, too little memory, the chat models on it need its memory, loading or the GPU failed) and runs elsewhere."),
        new("embedding-hardware.consistency-changed", "The vector-space fallback policy (pause, continue-mark, switch-space) or the consistency threshold of local embedding models was changed (old → new)."),
        new("embedding-hardware.sessions-changed", "The ONNX Runtime sessions per GPU of local embedding models were changed (automatic or 1-4: old → new)."),
        new("embedding-hardware.placement-strategy-changed", "The embedding placement strategy of a local embedding profile was changed (built in or a plugin's, with its settings: old → new)."),
        new("embedding-hardware.placement-fell-back", "A profile's embedding placement plugin was not used (missing, unlicensed, too slow, failed or an invalid plan); the built-in placement is used."),
        new("embedding-hardware.vector-spaces-recorded", "The vector spaces that existed before they were tracked were recorded with the device that made their vectors (once, by the system)."),
        new("embedding-hardware.vector-space-established", "A local embedding profile's vector space got its first vectors: the device that made them is recorded (none → device)."),
        new("embedding-hardware.vector-fallback", "A local embedding model had to embed on a device whose vectors differ from its vector space's (consistency check below the threshold); the fallback policy applied (paused, marked or switching)."),
        new("embedding-hardware.resumed", "A paused or marking local embedding model is back on the device that made its vector space (device at hand → original device); indexing runs were queued."),
        new("embedding-hardware.vectors-repaired", "Vectors embedded on a fallback device were deleted for re-embedding on the device that made the vector space (marked → deleted)."),
        new("embedding-profile.vector-space-switched", "A local embedding profile was moved to a vector space of another device (old model key → new; every chunk is embedded again) by an administrator or the switch-space policy."),
        new("embedding-hardware.vector-checks-changed", "The spot check interval of loaded local embedding models or the days a missing device may be gone before a decision is asked were changed (old → new)."),
        new("embedding-hardware.reprobed", "The probe texts were embedded again on a device because its driver, ONNX Runtime, the operating system or the machine changed, and compared with the vectors the space holds (old → new, match or the policy applied)."),
        new("embedding-hardware.spot-checked", "A periodic or an administrator's spot check embedded the probe texts again on the device a local model runs on and compared them with the vectors its space holds (match, or the policy applied)."),
        new("embedding-hardware.machine-changed", "A vector space's vectors were made on another machine (the data folder moved): a device here with the same vectors took over, or a decision is asked."),
        new("embedding-hardware.device-gone", "The device that made a vector space's vectors has been missing for the configured days: the administrators are asked to re-embed here, continue and mark, or keep waiting."),
        new("embedding-profile.vector-space-decided", "An administrator answered a vector space's decision (re-embed here, continue and mark, keep waiting) after its device went missing or the machine changed."),

        // Chat (no questions, answers or memory text are ever recorded)
        new("chat.conversation-created", "A chat conversation was created (model, scope)."),
        new("chat.conversation-updated", "A conversation's settings were changed (model, projects, web search, reasoning, options: old → new; a new title only as changed)."),
        new("chat.conversation-deleted", "A conversation was deleted."),
        new("chat.conversations-deleted", "A user deleted all their conversations."),
        new("chat.question-asked", "A question was sent or an answer regenerated (model, no text)."),
        new("chat.answer-stopped", "A running answer was stopped."),
        new("chat.consent-granted", "A user allowed the chat to search additional projects (always or once)."),
        new("chat.consent-declined", "A user declined a chat project-access request."),
        new("chat.feedback-saved", "A user rated an answer (rating only)."),
        new("chat.memory-updated", "The memory of a conversation or of the user was changed or cleared (no text)."),
        new("chat.memory-proposal-accepted", "A proposed memory entry was accepted."),
        new("chat.memory-proposal-dismissed", "A proposed memory entry was dismissed."),
        new("chat.memory-exported", "The memory of a conversation or of the user was exported.", Read: true),
        new("chat.usage-exported", "A user exported their chat usage (CSV).", Read: true),
        new("chat.analytics-exported", "An administrator exported the chat analytics (CSV).", Read: true),
        new("chat.settings-changed", "The chat settings were changed (old → new)."),
        new("chat.remote-endpoints-consented", "An administrator consented to send questions and excerpts to model endpoints on other machines."),
        new("chat.web-search-consented", "An administrator consented to send questions to the web search provider."),
        new("chat.web-search-tested", "The web search provider was tested."),
        new("chat.secret-stored", "A chat secret (Hugging Face token, OpenAI key) was stored; the value is never recorded."),
        new("chat.secret-removed", "A chat secret was removed."),
        new("chat.gpu-retried", "An administrator retried the GPU after a failure."),
        new("chat.model-license-accepted", "The license of a chat model was accepted."),
        new("chat.model-download-started", "The download of a chat model was started."),
        new("chat.model-download-cancelled", "A chat model download was cancelled (partial file kept)."),
        new("chat.model-download-discarded", "A chat model download was cancelled and its partial file deleted."),
        new("chat.model-download-failed", "A chat model download failed."),
        new("chat.model-installed", "A chat model was downloaded and verified."),
        new("chat.model-deleted", "An installed chat model was deleted."),
        new("chat.model-verified", "A chat model file was verified."),
        new("chat.model-loaded", "A chat model was loaded."),
        new("chat.model-auto-loaded", "A chat model was loaded automatically."),
        new("chat.model-reloaded", "A chat model was reloaded."),
        new("chat.model-load-failed", "Loading a chat model failed."),
        new("chat.model-unloaded", "A chat model was unloaded (by an administrator, idle timeout, energy-saving schedule or to make room)."),
        new("chat.model-eject-requested", "Ejecting a chat model was requested while answers were running."),
        new("chat.model-load-cancelled", "An administrator cancelled a chat model's load in progress (the phase and share reached, how long the stop took; loading → not loaded, its memory released)."),
        new("chat.model-device-pinned", "A chat model was pinned to a device (old → new)."),
        new("chat.model-device-pin-fell-back", "A pinned device could not be used; the model was placed automatically."),
        new("chat.model-placement-fell-back", "The preferred placement of a chat model could not be used."),
        new("chat.model-placement-strategy-changed", "The placement strategy of chat models was changed."),

        // Plugins
        new("plugin.approved", "A plugin was approved."),
        new("plugin.revoked", "A plugin approval was revoked."),
        new("plugin.loaded", "A plugin was loaded."),
        new("plugin.load-failed", "Loading a plugin failed."),
        new("plugin.unloaded", "A plugin was unloaded."),
        new("plugin.restart-required", "A plugin change takes effect after a restart."),
        new("plugin.update-rolled-back", "A plugin update was rolled back."),
        new("plugin.rescanned", "The plugin directory was rescanned."),
        new("plugin.reindex-requested", "Re-indexing of all projects was requested after a plugin change."),
        new("plugin.package.installed", "A plugin package was installed."),
        new("plugin.package.updated", "A plugin package was updated."),
        new("plugin.package.unchanged", "A plugin package upload contained the installed version."),
        new("plugin.package.rejected", "A plugin package was rejected (signature, policy or content)."),
        new("plugin.package.uninstalled", "A plugin package was uninstalled."),
        new("plugin.license.uploaded", "A plugin license was uploaded."),
        new("plugin.license.removed", "A plugin license was removed."),
        new("plugin.license.renewed", "A plugin license was renewed or extended without reinstalling the plugin (old → new license, expiry and seats)."),
        new("plugin.license.seat-activated", "A reserved seat of a plugin license was activated locally on this installation (offline activation only)."),
        new("plugin.license.seat-activated-online", "A seat of a plugin license was activated online through the publisher's license service, or the attempt failed (outcome, service code; never hardware values)."),
        new("plugin.license.seat-transferred", "A seat bound to other hardware was moved to this machine online, or the attempt failed (outcome, service code; never hardware values)."),
        new("plugin.license.seat-request-exported", "A seat activation request was exported for the publisher or sent to the publisher's license service."),
        new("plugin.license.seat-certificate-imported", "A seat certificate from the publisher was imported (file or online), with the certificates it replaces."),
        new("plugin.license.seat-deactivated", "A seat of a plugin license was released on this installation; a signed deactivation receipt was created."),
        new("plugin.license.settings-changed", "The plugin license settings (expiry warning, e-mail matching rule) were changed (old → new)."),
        new("plugin.publisher-key.added", "A publisher key was trusted."),
        new("plugin.publisher-key.removed", "A publisher key was removed."),
        new("plugin.package-policy.changed", "The plugin package policy (unsigned packages) was changed (old → new)."),
        new("plugin.catalog.settings-changed", "The plugin catalog was switched on or off or its address changed (old → new)."),
        new("plugin.catalog.refreshed", "The signed plugin catalog was fetched and verified (entries, publisher), or the fetch or the verification failed."),
        new("plugin.catalog.installed", "A plugin was downloaded from the verified catalog, checked against its SHA-256 and installed (it still needs an approval), or the download, the check or the install failed."),
        new("plugin.free-terms.accepted", "An administrator accepted the free-plugin terms (a free plugin that may become paid later) before installing it: the terms version and text, upload or catalog."),

        // Extension points (plugin API 1.3)
        new("extension-point.selection-changed", "The contributions selected for an extension point changed, globally or for a project (old → new; empty: built in)."),
        new("extension-point.fell-back", "A selected extension-point contribution was not used (unlicensed, too slow, failed or an invalid answer); the built-in behaviour ran (at most once an hour per contribution and reason)."),
        new("execution-provider.device-selection-changed", "The execution provider of a GPU changed: automatic, the built-in one or an acceleration pack's provider (old → new)."),
        new("execution-provider.license-accepted", "An administrator accepted the vendor licences of an acceleration pack's component before installing it (licence names and addresses, component and version)."),
        new("execution-provider.component-installed", "An acceleration pack installed a component (a vendor runtime downloaded and verified, a Windows ML provider), or the install failed and why."),
        new("plugin.mcp-tool-called", "A plugin's MCP tool was called (tool, plugin, effect, outcome and the changes it reported: old → new)."),
        new("plugin.mcp-tool-denied", "A call of a plugin's MCP tool was refused (switched off, unlicensed or the credential lacks the mcp:write scope)."),
        new("vector-space.version-created", "A new vector space version of a project was created for an embedding profile (built in the background by a plugin)."),
        new("vector-space.build-cancelled", "The build of a vector space version was cancelled."),
        new("vector-space.version-ready", "A vector space version has a vector for every text of the project."),
        new("vector-space.version-failed", "Building a vector space version failed (reason)."),
        new("vector-space.version-activated", "A vector space version became the project's active one; the previous one was kept for a rollback (old → new profile)."),
        new("vector-space.rolled-back", "A project went back to its previous vector space version (old → new profile)."),
        new("vector-space.version-removed", "A retired or failed vector space version was removed; its vectors are deleted by the next maintenance."),
        new("project-composition.saved", "A project composition (members searched together) was created or changed (old → new members)."),
        new("project-composition.deleted", "A project composition was deleted (the member projects stay)."),
        new("indexing.run-deferred", "A queued indexing run was deferred by the indexing schedule plugin (reason, retry time); written for the first deferral of a run."),

        // Notifications
        new("notifications.settings-updated", "The notification channels and policies were changed (old → new; secrets only as changed)."),
        new("notifications.secret-stored", "A notification secret (SMTP password, bot token) was stored; the value is never recorded."),
        new("notifications.secret-removed", "A notification secret was removed."),
        new("notifications.test-sent", "A test notification was sent (Telegram, webhook or a user's own channel; failures with the reason; the SMTP test is notifications.email-tested)."),
        new("notifications.email-tested", "The SMTP settings were tested with a message (setup or administration), with the outcome."),
        new("notifications.webhook-created", "A webhook was created (system or personal)."),
        new("notifications.webhook-updated", "A webhook was changed (old → new; the secret only as changed)."),
        new("notifications.webhook-deleted", "A webhook was deleted."),
        new("notifications.telegram-set", "An administrator set a user's Telegram chat."),
        new("notifications.telegram-removed", "A Telegram chat was disconnected."),
        new("notifications.telegram-code-created", "A user created a Telegram link code."),
        new("notifications.telegram-linked", "A user connected their Telegram chat."),
        new("notifications.preferences-saved", "A user changed their notification subscriptions (old → new)."),
        new("notifications.preferences-reset", "A user reset their notification subscriptions to the defaults."),
        new("notifications.my-settings-saved", "A user changed their notification settings (quiet hours, time zone, language: old → new)."),
        new("notifications.acknowledged", "A notification was acknowledged."),
        new("notifications.delivery-retried", "An administrator retried a failed delivery."),
        new("notifications.delivery-failed", "A notification delivery failed permanently (channel, reason)."),
        new("notifications.deliveries-pruned", "Old notification deliveries were deleted."),

        // Updates and usage statistics
        new("updates.checked", "The update check ran (by an administrator or the scheduler)."),
        new("updates.settings-changed", "The update settings were changed (old → new)."),
        new("updates.download-started", "The download of a release was started."),
        new("updates.download-verified", "A downloaded release was verified."),
        new("updates.download-failed", "A release download failed."),
        new("updates.download-cancelled", "A release download was cancelled."),
        new("updates.download-cancel-requested", "An administrator requested cancelling the release download."),
        new("usage-statistics.enabled", "Anonymous usage statistics were switched on."),
        new("usage-statistics.disabled", "Anonymous usage statistics were switched off."),
        new("usage-statistics.sent", "The usage statistics report was sent."),
        new("usage-statistics.deleted", "The local usage statistics data was deleted."),
        new("usage-statistics.feature-usage-enabled", "Counting which features are used was switched on in the usage statistics."),
        new("usage-statistics.feature-usage-disabled", "Counting which features are used was switched off in the usage statistics."),
        new("usage-statistics.registered", "The installation registered with the usage statistics receiver."),
        new("usage-statistics.registration-failed", "Registering with the usage statistics receiver failed."),
        new("usage-statistics.send-failed", "Sending the usage statistics report failed."),
        new("usage-statistics.pruned", "Usage statistics data older than its retention was deleted."),
    ];

    /// <summary>Actions renamed to the past tense: old name → current name (stored entries keep their old name; filters include it).</summary>
    public static readonly IReadOnlyDictionary<string, string> Renamed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["logout"] = "login.signed-out",
        ["chat.gpu-retry"] = "chat.gpu-retried",
        ["chat.web-search-test"] = "chat.web-search-tested",
        ["chat.remote-endpoints-consent"] = "chat.remote-endpoints-consented",
        ["chat.web-search-consent"] = "chat.web-search-consented",
        ["embedding-profile.reembed"] = "embedding-profile.reembed-queued",
        ["monitoring.retention-run"] = "monitoring.retention-completed",
        ["chat.model-placement-strategy"] = "chat.model-placement-strategy-changed",
        ["chat.model-placement-fallback"] = "chat.model-placement-fell-back",
        ["chat.model-device-pin-fallback"] = "chat.model-device-pin-fell-back",
        ["user.recovery_code_used"] = "user.recovery-code-used",
    };

    private static readonly Dictionary<string, AuditActionInfo> ByName = Catalog.ToDictionary(a => a.Name, StringComparer.Ordinal);

    /// <summary>Every audited action, in catalog order (grouped by area).</summary>
    public static IReadOnlyList<AuditActionInfo> All => Catalog;

    /// <summary>The areas, in catalog order.</summary>
    public static IReadOnlyList<string> Areas { get; } = Catalog.Select(a => a.Area).Distinct(StringComparer.Ordinal).ToList();

    /// <summary>The catalog entry of an action (or of its current name when it was renamed), or null.</summary>
    public static AuditActionInfo? Find(string? name) =>
        name is null ? null : ByName.GetValueOrDefault(Renamed.GetValueOrDefault(name, name));

    /// <summary>The stored names of an action: its name and the names it had before a rename.</summary>
    public static IReadOnlyList<string> StoredNames(string name) =>
        [name, .. Renamed.Where(r => r.Value == name).Select(r => r.Key)];

    /// <summary>True for well-formed names ("area.action", lower case, digits and hyphens).</summary>
    public static bool IsWellFormed(string name) => NamePattern().IsMatch(name);

    [GeneratedRegex(@"^[a-z][a-z0-9-]*(\.[a-z0-9][a-z0-9-]*){1,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}
