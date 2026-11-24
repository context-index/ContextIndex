# Notifications

ContextIndex tells administrators and users about alerts and events by **e-mail (SMTP)**, **Telegram**, **webhooks** (generic
JSON, Microsoft Teams Workflows, Slack-compatible, Discord) and **in-app** in the notification bell. Administrators set up the
channels and the defaults under **Administration → Notifications** (`/admin/notifications`); everyone chooses their own
subscriptions under **My notifications** (`/account/notifications`). Both pages are in the global search (Ctrl+K).

Nothing is sent until an administrator sets up a channel; in-app messages work out of the box. Messages contain a **title, a short
body and a link** into ContextIndex - never project content (documents, code, chunks, chat text) and never secrets.

- [How it works](#how-it-works)
- [Event types](#event-types)
- [Permissions](#permissions)
- [Delivery](#delivery)
- [Channels](#channels): [e-mail](#e-mail-smtp), [Telegram](#telegram), [webhooks](#webhooks) ([Teams](#microsoft-teams-workflows),
  [Slack, Mattermost](#slack-mattermost-rocketchat), [Discord](#discord), [generic JSON](#generic-json)), [in-app](#in-app)
- [Security](#security)
- [Configuration](#configuration) · [API](#api) · [For developers](#for-developers)

## How it works

1. A module raises an **event** (`NotificationEvent`): a stable type id, a severity (info, warning, critical), English title and body,
   arguments for the localized templates, a link and - when it concerns one - the project or the user. Monitoring alerts are raised
   by the existing alert evaluation (same thresholds: Administration → Monitoring); there is no second threshold system.
2. The **publisher** decides who may receive it ([permissions](#permissions)), on which channels (the user's subscription, else the
   administrator's default), renders it **in each recipient's UI language** (the language last chosen with the language picker, or set
   on My notifications) and writes one row per recipient, channel and target into the **outbox** (`ci_notification_deliveries`).
   Deduplication, the rate limit and quiet hours are applied here.
3. The **dispatcher** (web host) sends due rows: four at a time, each claimed with a two-minute lease so that several instances never
   send the same row, temporary failures retried with exponential backoff. The same table is the **delivery log**.

The CLI and the stdio MCP server do not deliver notifications.

## Event types

Ids are stable (subscriptions refer to them). *Admins* = for administrators only by default (an administrator can open a type to
users in the event type matrix). *Scope*: which events a user (not an administrator) receives once the type is open to users.

| Group | Type id | Severity | Default channels | Admins | Scope | Source |
|---|---|---|---|---|---|---|
| System | `system.started` | info | in-app | yes | system | web host started |
| | `system.stopping` | info | in-app | yes | system | web host shutting down (delivered at the next start if the dispatcher has stopped) |
| | `system.crash_recovered` | warning | in-app, e-mail | yes | system | the previous run ended without a clean shutdown (marker file `contextindex.running` in the data directory) |
| | `database.unreachable` | critical | in-app, e-mail | yes | system | alert: the management database does not answer (kept in memory; sent when the database answers again) |
| | `storage.change_failed` | warning | in-app, e-mail | yes | project | a project database change was rolled back |
| | `storage.large_sqlite` | info/warning | in-app | yes | project | alert: a SQLite project grew large |
| | `indexing.failed` | critical | in-app, e-mail | no | project | alert: the last indexing run failed |
| | `indexing.file_errors` | warning | in-app | no | project | alert: files of the last run failed |
| | `index.stale` | warning | in-app | no | project | alert: no successful run for `StaleIndexHours` |
| | `indexing.watch_failed` | warning | in-app | no | project | alert: a folder of a project in watch mode is not watched for changes (watching could not be set up, for example the Linux inotify limit is reached, or stopped with an error); the project page shows it too |
| Resources | `resource.cpu`, `resource.memory`, `resource.disk` (in-app, e-mail), `resource.disk_active`, `resource.network_errors`, `resource.gpu_memory`, `resource.temperature` | warning/critical | in-app | yes | system | the monitoring alert thresholds |
| Usage | `api.error_spike`, `mcp.auth_failures` | warning | in-app | yes | system | alerts: HTTP API error rate, rejected MCP requests (unusual usage) |
| | `usage.rate_limited` | warning | in-app | yes | system | alert: requests rejected by the rate limits (the request quota) in 15 minutes ≥ *Rate-limited requests* (Administration → Monitoring, default 100, 0 = off) |
| AI models | `embedding.unavailable` | warning | in-app | yes | system | alert: an embedding model does not answer |
| | `ai.model.loaded`, `ai.model.unloaded`, `ai.model.energy_save_unload` | info | – | yes | system | the chat model runtime: a local model was loaded (device: CPU or GPU with partial layers), unloaded by an administrator's eject (forced: the running answers were stopped) or to make room for another model, or unloaded by energy saving (idle timeout or schedule, with the idle time) |
| | `ai.model.load_failed` | warning | in-app | yes | system | the chat model runtime: loading failed (the reason, file paths removed), or no room because too many models are loaded and none can be unloaded |
| | `ai.model.out_of_memory` | critical | in-app, e-mail | yes | system | the chat model runtime: a model does not fit into the memory budget for AI models (needed and free memory) |
| | `ai.model.download_finished`, `ai.model.download_failed` | info/warning | in-app | yes | user | model downloads: built-in embedding models and chat models (*Local AI models*; the administrator who started it is the user) |
| Updates | `update.available` | info | in-app, e-mail | yes | system | the opt-in update check found a newer release (once per version); warning when a newer release has a `Security` section in its notes ([UPDATES.md](UPDATES.md#notifications)) |
| Security | `security.lockout` | warning | in-app, e-mail | yes | user | an account was locked after failed sign-ins |
| | `security.api_key_created` | info | in-app | yes | user | a new API key |
| | `security.admin_change` | info | in-app | yes | system | administrative changes (users, roles, permissions, settings, OAuth clients, notification channels …), from the audit log |

Monitoring alerts are published when they open and again when their severity rises; while an alert stays open nothing is sent again.

## Permissions

Enforced on the server for every event and every change (the UI only shows what the server allows):

- **Administrators** may receive every type.
- **Users** see and receive only types that are not for administrators only, and of those only events **about a project they can
  read**, **about themselves** (their API key, their lockout, their download), or system-wide events of a type an administrator
  opened to everyone. Subscribing to an administrator type is refused (403).
- **Channels**: an administrator can reserve a channel for administrators (*Users may use it* off) and set a **minimum severity** per
  channel (Telegram defaults to warning). Personal webhooks exist only when *Allow personal webhooks* is on.
- **Mandatory**: the default channels of a mandatory type cannot be turned off by users.
- A user's choice wins over the default; a choice equal to the default is not stored (it follows later changes of the default).
- Permissions are the user's own (role and project grants, without the group claims of an external sign-in session).

## Delivery

- **Outbox and retries**: temporary failures (timeouts, HTTP 408/425/429/5xx, SMTP 4xx, unreachable hosts) are retried after 30 s,
  1, 2, 4 … minutes (at most one hour, up to 20 % jitter; a longer `Retry-After` wins) until *Attempts* (default 6) is used up.
  Permanent errors (HTTP 4xx, redirects, SMTP 5xx, authentication, blocked targets) fail at once. A row whose lease expired (crashed
  instance) is sent by the next run. *Send again* in the log queues a failed or suppressed row with a fresh set of attempts.
- **Deduplication**: the same event (deduplication key) reaches a target at most once per *Deduplication window* (default 30 minutes;
  a new version is announced once per 30 days).
- **Rate limit**: at most *Messages per recipient and hour* (default 30) per target and channel; critical events are always sent.
  Suppressed messages stay in the log with the reason.
- **Quiet hours** (per user, optional): e-mail, Telegram and webhook messages wait until the end; critical events and in-app messages
  are not delayed. They are evaluated in the user's time zone; without a saved one (or with one the server does not know) in the
  server's local time zone, which My notifications names under the time zone field.
- **Retention**: finished deliveries are deleted after *Keep the delivery log* (default 30 days).
- **Localization**: titles and bodies use the `NtfTitle_<type>` / `NtfBody_<type>` resources in the nine UI languages; system
  webhooks use the language chosen per webhook.

## Channels

Every channel has a **Send test** button: administrators test e-mail (to themselves or an address), Telegram (checks the token with
`getMe`) and each system webhook; users test their own targets on My notifications. Tests are sent at once and appear in the delivery log.

### E-mail (SMTP)

ContextIndex sends multipart messages (HTML and plain text, `Auto-Submitted: auto-generated`) with [MailKit](https://github.com/jstedfast/MailKit),
all in one [e-mail layout](#e-mail-layout).

| Setting | Example |
|---|---|
| SMTP server, port | `smtp.office365.com`, 587 |
| Connection security | **STARTTLS** (required; port 587), **TLS** (implicit, SMTPS; port 465) or **None** (only for a relay on the same machine or a trusted network) |
| User name, password | optional; the password is stored encrypted |
| Sender address, name | `contextindex@example.com`, `ContextIndex` |

Examples:

- **Microsoft 365**: `smtp.office365.com:587`, STARTTLS, a mailbox with SMTP AUTH enabled (or a connector/relay).
- **Gmail / Google Workspace**: `smtp.gmail.com:587`, STARTTLS, an app password.
- **Local relay (Postfix)**: `127.0.0.1:25`, None, no user.
- **SMTPS provider** (Mailgun, SendGrid …): port 465, TLS, the provider's SMTP credentials.

Recipients are the e-mail addresses of the user profiles (set by an administrator under Users & access, or from the external identity
provider). Certificates are validated by the operating system's trust store.

**Test message.** *Send test e-mail* sends a test message with the saved settings and records the result (audited as
`notifications.email-tested`). The optional e-mail step of the first-run setup uses the same settings and test. **Password reset by
e-mail** (on by default) lets "Forgot password?" on the sign-in page send reset links - only while the last test message with the current
server, port, security, user and sender succeeded (a new SMTP password counts as untested). Reset e-mails are sent directly, not through
the outbox, so their links never appear in the delivery log ([SECURITY.md](SECURITY.md#forgotten-passwords)).

#### E-mail layout

Every e-mail - notifications of all types, the test message and the password reset - uses one layout with a plain-text alternative
(`multipart/alternative`; the HTML part is `multipart/related` with the logo):

- **Mail clients**: table layout with inline styles (Outlook, Gmail, Apple Mail), 600 px wide at most and the full width on phones,
  `color-scheme`/`supported-color-schemes` and a dark colour scheme for clients that support `prefers-color-scheme`, right-to-left and
  right-aligned for Arabic.
- **Offline and private**: the ContextIndex logo is an inline image (`Content-ID: logo@contextindex`); nothing is loaded from outside
  (no remote images, fonts or tracking).
- **Content**: brand header, a coloured line by severity (info teal, warning amber, critical red), severity and type above the title, the
  body, one button for the link (and the address as text for clients that block buttons), facts where useful (e.g. the account and
  validity of a reset link), a footer with the instance (`Sent by ContextIndex on <name>`: `ContextIndex:Monitoring:InstanceName` or the
  machine name), why the recipient gets the e-mail and the link to the notification settings. All texts are in the recipient's language.
- **Templates**: `layout.html` in `ContextIndex.Modules.Notifications` with a small template mechanism: `{{name}}` inserts a value
  HTML-encoded, `{{{name}}}` inserts a fragment the mechanism built itself from encoded values; an unknown placeholder is an error.
  Links are inserted only for `http`/`https` addresses.

### Telegram

1. In Telegram, talk to **@BotFather**, send `/newbot`, choose a name and a user name ending in `bot`, and copy the **token**
   (`123456789:AA…`).
2. Administration → Notifications → Telegram: paste the token, turn on *Send Telegram messages*, **Save**, then **Check bot and send
   test** (the bot's name is shown).
3. Each user connects their chat on **My notifications → Telegram → Connect Telegram**: ContextIndex shows a one-time code (8
   characters, 15 minutes, stored as a hash) and a `t.me/<bot>?start=<code>` link. Sending `/start CODE` to the bot connects the chat
   (ContextIndex reads the bot's new messages with `getUpdates` every 10 seconds while a code is pending, or at once with **Check**) and
   the bot confirms. Alternatively an administrator enters a user's **chat id** (group ids start with `-`; a public channel can be
   `@name` - add the bot to the group or channel first).

Messages use MarkdownV2 (every special character escaped), link previews off. The bot token is part of the Bot API URL: it is never
logged (ContextIndex does not use the HTTP client logging for Telegram, and every error is sanitized). `getUpdates` does not work while
the bot has a Telegram webhook set (`deleteWebhook` first). A self-hosted [Bot API server](https://github.com/tdlib/telegram-bot-api)
can be configured with `ContextIndex:Notifications:TelegramApiBaseUrl`.

### Webhooks

System webhooks (Administration → Notifications → Webhooks) receive the selected event types (or all) from a minimum severity, in a
chosen language. With *Allow personal webhooks* each user can add one webhook as their own target (their subscriptions decide what is
sent). Every webhook has a **format**, optionally a **secret header** (name and value, e.g. `X-Webhook-Token`) and a **signing key**.

Requests are `POST` with `Content-Type: application/json`, `User-Agent: ContextIndex/<version>`, `X-ContextIndex-Event: <type>` and
`X-ContextIndex-Delivery: <id>`. With a signing key:

```
X-ContextIndex-Timestamp: 1763721000
X-ContextIndex-Signature: sha256=<hex HMAC-SHA256(key, "<timestamp>.<body>")>
```

A receiver recomputes the HMAC over the raw body, compares it in constant time and rejects old timestamps (e.g. older than 5 minutes):

```python
import hmac, hashlib, time
def verify(key: bytes, timestamp: str, body: bytes, signature: str) -> bool:
    expected = "sha256=" + hmac.new(key, timestamp.encode() + b"." + body, hashlib.sha256).hexdigest()
    return abs(time.time() - int(timestamp)) < 300 and hmac.compare_digest(expected, signature)
```

Any 2xx answer is success; redirects are not followed.

#### Microsoft Teams (Workflows)

The Office 365 connectors ("Incoming Webhook" connector, `MessageCard` payloads) are **retired** by Microsoft; ContextIndex supports the
replacement, **Workflows** (Power Automate), which accepts Adaptive Cards:

1. In Teams, open the channel → **…** → **Workflows** (or the Workflows app) → choose the template **"Post to a channel when a webhook
   request is received"**.
2. Name the workflow, select the team and channel, **Add workflow**, and copy the URL shown at the end
   (`https://prod-NN.<region>.logic.azure.com/workflows/…/invoke?…&sig=…` or a `*.environment.api.powerplatform.com` URL).
3. In ContextIndex, **Add webhook**: paste the URL, format **Microsoft Teams (Workflows)**, choose the event types, **Save**, then **Test**.

ContextIndex sends `{"type":"message","attachments":[{"contentType":"application/vnd.microsoft.card.adaptive","content":{…AdaptiveCard 1.4…}}]}`
with the title (colored by severity), the body, a fact set (severity, type, time) and an *Open in ContextIndex* button. The URL contains a
signature: it is stored encrypted and never shown again (only `https://prod-NN….logic.azure.com`). On-premises or private endpoints need
*Allow internal webhook targets*.

#### Slack, Mattermost, Rocket.Chat

Create an **incoming webhook** (Slack: an app with *Incoming Webhooks*; Mattermost: Integrations → Incoming Webhooks) and use the format
**Slack-compatible**: `text` (fallback, rendered by Mattermost) plus Block Kit `blocks` (header, section, context, a button). `&`, `<` and
`>` are escaped, so names cannot form links or mentions.

#### Discord

Server Settings → Integrations → Webhooks → **New Webhook** → *Copy Webhook URL*, format **Discord**: one embed (title, description,
link, color by severity, timestamp), Markdown escaped, `allowed_mentions` empty (never pings anyone).

#### Generic JSON

```json
{"schema":"contextindex.notification.v1","id":"…event id…","deliveryId":42,"type":"indexing.failed","severity":"critical",
 "title":"Indexing of shop failed","body":"The last indexing run failed. Open the run log for details.",
 "url":"https://ci.example.com/indexing?project=shop","occurredAt":"2026-11-21T10:30:00.0000000+00:00","language":"en","source":"ContextIndex"}
```

### In-app

Personal messages appear in the **notification bell** for their recipient only (marked *For you*, with an *Open* link); acknowledging
one resolves it. Alerts that the bell already shows to the recipient (system alerts for administrators, project alerts for readers)
are not added a second time. Personal entries are removed after the monitoring notification retention.

## Security

- **SSRF protection for webhooks**: https only, unless *Allow http* is on; no user info in URLs. The host must resolve **only** to
  public addresses - loopback, private (RFC 1918, unique local), link-local (including cloud metadata `169.254.169.254`), CGNAT and
  documentation ranges are refused unless *Allow internal webhook targets* is on (on-premises Teams, Mattermost); unspecified, multicast
  and broadcast addresses are always refused. The check runs when a webhook is saved, again before every request, and the connection
  itself only reaches allowed addresses (DNS rebinding cannot bypass it). No redirects, no HTTP proxy, a timeout (default 10 s) and at
  most 64 KiB of the answer are read.
- **Secrets** - SMTP password, bot token, webhook URLs, secret header values and signing keys - are encrypted with the installation's
  ASP.NET Core Data Protection key ring (as the connector passwords and the chat secrets; purpose `ContextIndex.Notifications.Secrets.v1`),
  write-only in the UI and the API (only *is set* is returned), never logged and removed from error messages (also URL paths and
  queries). Changes are audited without values. A changed key ring makes them unreadable: enter them again.
- **No content**: messages carry titles (project and model names, user names for security events), a short body and a link; never
  documents, code, search queries, chat text, audit details or secrets.
- Telegram verification codes are random, single-use, valid for 15 minutes and stored as SHA-256 hashes.
- Every endpoint requires a browser session (API keys and OAuth tokens never), changes need the CSRF header, and the administrator role
  is re-checked on every administrator request.

## Configuration

`ContextIndex:Notifications` (appsettings or environment variables `ContextIndex__Notifications__…`):

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `true` | `false` drops all events (no dispatcher) |
| `TelegramApiBaseUrl` | `https://api.telegram.org` | a self-hosted Bot API server (trusted as configured) |
| `DispatchIntervalSeconds` | `5` | how often the dispatcher looks for due rows without a signal |

`ContextIndex:PublicBaseUrl` is the default public address for links (the settings page can override it). Everything else is set in the UI
and stored in the database (`ci_settings` key `notifications`).

## API

See [API.md](API.md#notifications).

## For developers

Raise an event through `INotificationPublisher` (Core, `ContextIndex.Core.Notifications`); add new types to `NotificationEventTypes`,
`NotificationCatalog` and the `NtfType_`/`NtfTitle_`/`NtfBody_` resources (nine languages). Publishing never throws.

**AI model runtime**: inject `IAiModelNotifications` (registered in every host; a no-op outside the web host) and call:

| Method | Type |
|---|---|
| `ModelLoadedAsync(model, device)` | `ai.model.loaded` |
| `ModelUnloadedAsync(model, reason?)` | `ai.model.unloaded` |
| `ModelLoadFailedAsync(model, reason)` | `ai.model.load_failed` |
| `OutOfMemoryAsync(model, device, requiredBytes?, availableBytes?)` | `ai.model.out_of_memory` |
| `EnergySaveUnloadAsync(model, idle)` | `ai.model.energy_save_unload` |
| `DownloadFinishedAsync(model, bytes, userId?)` | `ai.model.download_finished` |
| `DownloadFailedAsync(model, reason, userId?)` | `ai.model.download_failed` |
| `InstanceLoadedAsync`, `InstanceUnloadedAsync`, `InstanceLoadFailedAsync`, `InstanceEnergySaveUnloadAsync` (model, instance id, …) | the same types, per instance |

The instance-aware methods carry the model's **instance id** in `NotificationEvent.Data` (`model`, `instance`). The core has one instance
per model (`0`: texts and deduplication exactly as the model-level methods); replicas of a placement plugin add "(instance N)" to the text
and are deduplicated per instance. The runtime uses the instance-aware methods.

Pass model ids or display names, device names and short reasons without file paths, prompts or secrets (texts are cut to one line of
120 characters). The deduplication key is type + model, so a model that fails repeatedly is reported once per window.

These events are wired. The shared chat model runtime (`ChatModelRuntime`) notifies:

| Moment | Event | Model / device / reason |
|---|---|---|
| a local model was loaded (by an administrator, automatically for a question, or again with new settings) | `ai.model.loaded` | model name; `CPU`, `GPU <device>` or `GPU <device> (20/37 layers)` |
| an administrator ejected it | `ai.model.unloaded` | "Ejected by an administrator." (forced: "…; the running answers were stopped.") |
| the least recently used idle model made room for another one | `ai.model.unloaded` | "Unloaded to make room for <model>." |
| energy saving unloaded it (idle timeout or a schedule's window) | `ai.model.energy_save_unload` | the minutes it was idle |
| loading failed | `ai.model.load_failed` | the reason, file system paths replaced by `[path]` |
| no room: too many loaded models and none can be unloaded | `ai.model.load_failed` | "No room: N models are loaded (at most M) …" |
| no room: the memory budget is too small | `ai.model.out_of_memory` | device "Memory budget for AI models", needed and free memory |

The chat model downloads (`ChatModelDownloadService`) notify `ai.model.download_finished` (display name, size, the administrator who
started it) and `ai.model.download_failed` (HTTP, checksum and file-type messages; other errors as "see the server log", never a local
path); the embedding model downloads notify the same types. The runtime sends its notifications in the background: a slow or failing
notification never delays or fails a load, an unload or an answer (failures are logged). Endpoint models (Ollama, OpenAI-compatible) hold
no memory on the server and are not notified.
