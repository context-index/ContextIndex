// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Security;
using ContextIndex.Modules.Monitoring.Observability;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Modules.Notifications;
using ContextIndex.Modules.Notifications.Channels;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace ContextIndex.Infrastructure.Logging;

/// <summary>Result of the folder check (Administration → Observability).</summary>
public sealed record LogFolderCheck(string Folder, bool Writable, string? Problem, long? FreeBytes);

/// <summary>A deletion of log entries (also recorded in the audit log, which a log deletion never touches).</summary>
public sealed record LogDeletionResult(string Stream, int Files, long Entries, DateOnly? FirstDay, DateOnly? LastDay, string? LastDeletedHash);

/// <summary>What an e-mail sends.</summary>
public sealed record LogMailRequest
{
    public required string To { get; init; }
    /// <summary>Filtered entries (JSON Lines in the ZIP) …</summary>
    public LogQuery? Query { get; init; }
    /// <summary>… or the whole files of a stream and day range.</summary>
    public string? FilesStream { get; init; }
    public DateOnly? FilesFrom { get; init; }
    public DateOnly? FilesTo { get; init; }
}

public sealed record LogMailResult(bool Sent, string? Error, long AttachmentBytes);

/// <summary>Formats of the entry export.</summary>
public static class LogExportFormats
{
    public const string JsonLines = "jsonl";
    public const string Csv = "csv";
}

/// <summary>
/// Administrator operations of the log store: status, folder check, export, e-mail and deletion. Every state-changing action and
/// every export is written to the audit log (who, channel, action, target, counts; never log content or secrets).
/// </summary>
public sealed class LogStoreService(LogStore store, LogStoreReader reader, IAuditLog audit, NotificationSettingsStore mailSettings,
    ContextIndexDbContext db, INotificationTextLocalizer localizer)
{
    /// <summary>Largest ZIP attachment of an e-mail.</summary>
    public const long MaxAttachmentBytes = 10 * 1024 * 1024;
    /// <summary>Most entries of an export or e-mail.</summary>
    public const int MaxExportEntries = 1_000_000;
    /// <summary>The text an administrator types to confirm a deletion.</summary>
    public const string DeleteConfirmation = "DELETE";

    public LogStore Store => store;
    public LogStoreReader Reader => reader;

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator) throw new AccessDeniedException("Administrator access is required.");
    }

    public LogStoreStatus Status(AccessScope scope)
    {
        RequireAdministrator(scope);
        return store.Status;
    }

    /// <summary>The time of the oldest stored entry of a stream (null when empty).</summary>
    public DateTimeOffset? OldestEntry(AccessScope scope, string stream)
    {
        RequireAdministrator(scope);
        foreach (var file in reader.Files(stream).AsEnumerable().Reverse())
            foreach (var line in LogStoreReader.ReadLines(file.Path, file.Compressed))
                if (LogEntry.Parse(line.Bytes.Span, file.Name, line.Number) is { } entry) return entry.Timestamp;
        return null;
    }

    /// <summary>Whether <paramref name="folder"/> (null: the default) is writable, and its free space.</summary>
    public LogFolderCheck CheckFolder(AccessScope scope, string? folder)
    {
        RequireAdministrator(scope);
        var path = string.IsNullOrWhiteSpace(folder) ? store.DefaultFolder : folder.Trim();
        if (!Path.IsPathFullyQualified(path)) return new LogFolderCheck(path, false, "The folder must be an absolute path.", null);
        var writable = LogStore.IsWritable(path, out var problem);
        return new LogFolderCheck(path, writable, problem, DiskSpace.FreeBytes(path));
    }

    public LogPage Query(AccessScope scope, LogQuery query, string? cursor, int pageSize)
    {
        RequireAdministrator(scope);
        var page = reader.Query(query, cursor, pageSize);
        return scope.HiddenProjects.Count == 0 ? page : page with { Entries = page.Entries.Select(e => ForViewer(scope, e)).ToList() };
    }

    /// <summary>The text that replaces the message of an entry about another user's personal project.</summary>
    public const string PersonalProjectMessage = "(personal project: the message is visible in the owner's own pages only)";

    /// <summary>
    /// An entry as the viewer may see it: an entry about another user's personal project (client agent) keeps its metadata (time, level,
    /// category, ids) but not its message, exception, scope values or target, which can name files of that project.
    /// </summary>
    public static LogEntry ForViewer(AccessScope scope, LogEntry entry) =>
        entry.ProjectId is { } project && scope.IsHidden(project)
            ? entry with { Message = PersonalProjectMessage, Exception = null, Scope = new Dictionary<string, string?>(), Target = project }
            : entry;

    /// <summary>Writes the filtered entries (newest first) as JSON Lines or CSV; audited as <c>logs.exported</c>.</summary>
    public async Task<long> ExportAsync(AccessScope scope, LogQuery query, string format, Stream output, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        await store.FlushAsync();
        long count = 0;
        await using (var writer = new StreamWriter(output, new UTF8Encoding(format == LogExportFormats.Csv), 65536, leaveOpen: true))
        {
            if (format == LogExportFormats.Csv) await writer.WriteLineAsync(CsvHeader);
            foreach (var raw in reader.Export(query, MaxExportEntries))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var entry = ForViewer(scope, raw);
                await writer.WriteLineAsync(format == LogExportFormats.Csv ? CsvLine(entry) : JsonLine(entry));
                count++;
            }
        }
        await AuditAsync(scope, "logs.exported", query.Stream, $"format={format}; entries={count}; {Describe(query)}", cancellationToken);
        return count;
    }

    /// <summary>A ZIP of whole files of a day range; audited as <c>logs.downloaded</c>.</summary>
    public async Task<int> DownloadFilesAsync(AccessScope scope, string stream, DateOnly? from, DateOnly? to, Stream output, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        await store.FlushAsync();
        var files = reader.WriteFilesZip(stream, from, to, output);
        await AuditAsync(scope, "logs.downloaded", stream, $"files={files}; from={from:yyyy-MM-dd}; to={to:yyyy-MM-dd}", cancellationToken);
        return files;
    }

    /// <summary>
    /// Sends a ZIP of the filtered entries or of whole files by e-mail with the SMTP settings of Administration → Notifications.
    /// Refused when e-mail is not configured or the attachment exceeds <see cref="MaxAttachmentBytes"/>. Audited as <c>logs.emailed</c>.
    /// </summary>
    public async Task<LogMailResult> EmailAsync(AccessScope scope, LogMailRequest request, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!IsEmail(request.To.Trim())) return new LogMailResult(false, "The e-mail address is invalid.", 0);
        var settings = (await mailSettings.GetDeliverySettingsAsync(cancellationToken)).Email;
        if (string.IsNullOrEmpty(settings.Host) || string.IsNullOrEmpty(settings.FromAddress))
            return new LogMailResult(false, "E-mail is not configured (Administration → Notifications).", 0);
        await store.FlushAsync();
        using var attachment = new MemoryStream();
        string description;
        long count;
        using (var zip = new ZipArchive(attachment, ZipArchiveMode.Create, leaveOpen: true))
        {
            if (request.Query is { } query)
            {
                count = 0;
                var entry = zip.CreateEntry((query.Stream == LogStreams.Security ? "security" : "contextindex") + "-logs.jsonl", CompressionLevel.Optimal);
                await using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                    foreach (var item in reader.Export(query, MaxExportEntries))
                    {
                        await writer.WriteLineAsync(JsonLine(ForViewer(scope, item)));
                        if (++count % 1000 == 0 && attachment.Length > MaxAttachmentBytes) break;
                    }
                description = $"entries={count}; {Describe(query)}";
            }
            else
            {
                var stream = LogStreams.IsValid(request.FilesStream) ? request.FilesStream! : LogStreams.Application;
                using var files = new MemoryStream();
                count = reader.WriteFilesZip(stream, request.FilesFrom, request.FilesTo, files);
                var entry = zip.CreateEntry(stream + "-files.zip", CompressionLevel.NoCompression);
                await using (var target = entry.Open()) { files.Position = 0; await files.CopyToAsync(target, cancellationToken); }
                description = $"stream={stream}; files={count}; from={request.FilesFrom:yyyy-MM-dd}; to={request.FilesTo:yyyy-MM-dd}";
            }
        }
        if (attachment.Length > MaxAttachmentBytes)
        {
            await AuditAsync(scope, "logs.emailed", request.To.Trim(), $"refused: attachment {attachment.Length / 1024} KB above {MaxAttachmentBytes / 1024} KB; {description}",
                cancellationToken, success: false);
            return new LogMailResult(false, string.Create(CultureInfo.InvariantCulture,
                $"The attachment would be {attachment.Length / 1_048_576.0:0.0} MB; at most {MaxAttachmentBytes / 1_048_576} MB can be sent. Narrow the filters or the time range."), attachment.Length);
        }
        var password = string.IsNullOrEmpty(settings.UserName) ? null : await mailSettings.GetSecretAsync(NotificationSecrets.SmtpPassword, cancellationToken);
        var address = MailboxAddress.Parse(request.To.Trim()).Address.ToUpperInvariant();
        var culture = await (from user in db.Users
                             join preferences in db.NotificationUserSettings on user.Id equals preferences.UserId
                             where user.NormalizedEmail == address && preferences.Language != null
                             orderby user.Id
                             select preferences.Language).FirstOrDefaultAsync(cancellationToken)
            ?? await db.NotificationUserSettings.Where(s => s.UserId == scope.UserId).Select(s => s.Language).FirstOrDefaultAsync(cancellationToken)
            ?? (CultureInfo.CurrentUICulture.Name.Length == 0 ? "en" : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        var content = BuildMail(request, count, attachment.Length, scope.DisplayName, culture);
        var error = await SendAsync(settings, password, request.To.Trim(), attachment.ToArray(), content, cancellationToken);
        await AuditAsync(scope, "logs.emailed", request.To.Trim(), (error is null ? "" : "failed: " + error + "; ") + $"attachment={attachment.Length / 1024} KB; {description}",
            cancellationToken, success: error is null);
        return new LogMailResult(error is null, error, attachment.Length);
    }

    /// <summary>The channels of log entries with a name in the UI resources (<c>LogsChannel_&lt;name&gt;</c>).</summary>
    private static readonly string[] KnownChannels = ["ui", "api", "mcp", "oauth", "background"];

    private EmailContent BuildMail(LogMailRequest request, long count, long bytes, string requestedBy, string culture)
    {
        var language = CultureInfo.GetCultureInfo(culture);
        string T(string key, string fallback, params object[] args) => localizer.Text(culture, key, fallback, args);
        var query = request.Query;
        var security = (query?.Stream ?? request.FilesStream) == LogStreams.Security;
        var facts = new List<KeyValuePair<string, string>>
        {
            new(T("LogsEmailContent", "Content"), security ? T("ObsSecurityLog", "Security log") : T("ObsApplicationLog", "Application log")),
            new(query is null ? T("RunFilesLabel", "Files") : T("LogsEntries", "Entries"), count.ToString("N0", language)),
        };
        void Add(string key, string fallback, string? value)
        {
            if (!string.IsNullOrEmpty(value)) facts.Add(new(T(key, fallback), value));
        }
        Add("LogsFrom", "From", query?.From?.ToString("g", language) ?? request.FilesFrom?.ToString("d", language));
        Add("LogsTo", "To", query?.To?.ToString("g", language) ?? request.FilesTo?.ToString("d", language));
        // The level and channel filters are free text in the request: only the level the reader applies and the known channel names are looked
        // up (from constants, so request text never becomes a resource key or a format string); another channel is shown as it was entered.
        if (query?.MinLevel is { } minLevel)
        {
            var level = ObservabilityLogLevels.All[ObservabilityLogLevels.Ordinal(minLevel)];
            Add("LogsMinLevel", "Level", T("LogLevel_" + level, level));
        }
        Add("LogsCategory", "Category", query?.Category);
        Add("LogsTraceId", "Trace id", query?.TraceId);
        Add("LogsProject", "Project", query?.ProjectId);
        if (query?.Channel?.Trim() is { Length: > 0 } channel)
            Add("LogsChannel", "Channel", KnownChannels.FirstOrDefault(c => string.Equals(c, channel, StringComparison.OrdinalIgnoreCase)) is { } known
                ? T("LogsChannel_" + known, known)
                : channel);
        if (!string.IsNullOrWhiteSpace(query?.Text)) Add("LogsText", "Search text", T("Enabled", "Enabled"));
        if (query?.UserId is not null) Add("LogsUser", "User", T("Enabled", "Enabled"));
        Add("MailLogRequestedBy", "Requested by", requestedBy);
        Add("MailLogAttachment", "Attachment (KiB)", ((bytes + 1023) / 1024).ToString("N0", language));
        return new EmailContent
        {
            Culture = culture,
            Subject = T("MailLogSubject", "ContextIndex logs · {0}", DateTimeOffset.UtcNow.ToString("g", language) + " UTC"),
            Title = T("MailLogTitle", "Log export attached"),
            Eyebrow = T("Administration", "Administration") + " · " + T("NavLogs", "Logs"),
            Paragraphs = [T("MailLogBody", "The attached ZIP archive contains the requested logs in JSON Lines format.")],
            Facts = facts,
            Note = T("MailLogNote", "Treat these logs as confidential. Redacted entries may still contain file paths and user IDs."),
            SentBy = T(NotificationTextKeys.MailSentBy, "Sent by ContextIndex on {0}", Environment.MachineName),
        };
    }

    /// <summary>
    /// Sends the ZIP with MailKit and the notification SMTP settings. EmailSender (notifications) has no attachments; this is the same
    /// connection logic (plain, STARTTLS, implicit TLS) for one administrative message.
    /// </summary>
    private static async Task<string?> SendAsync(EmailChannelSettings settings, string? password, string to, byte[] zip, EmailContent content,
        CancellationToken cancellationToken)
    {
        var message = new MimeMessage();
        message.From.Add(new MailboxAddress(settings.FromName, settings.FromAddress!));
        message.To.Add(MailboxAddress.Parse(to));
        message.Subject = content.Subject;
        message.Headers.Add("Auto-Submitted", "auto-generated");
        var attachment = new MimePart("application", "zip")
        {
            Content = new MimeContent(new MemoryStream(zip)), ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
            ContentTransferEncoding = ContentEncoding.Base64, FileName = "contextindex-logs-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".zip",
        };
        message.Body = new Multipart("mixed") { EmailLayout.Body(content), attachment };
        using var client = new SmtpClient { Timeout = 60_000 };
        try
        {
            var security = settings.Security switch
            {
                SmtpSecurityModes.None => SecureSocketOptions.None,
                SmtpSecurityModes.Tls => SecureSocketOptions.SslOnConnect,
                _ => SecureSocketOptions.StartTls,
            };
            await client.ConnectAsync(settings.Host!, settings.Port, security, cancellationToken);
            if (!string.IsNullOrEmpty(settings.UserName)) await client.AuthenticateAsync(settings.UserName, password ?? "", cancellationToken);
            await client.SendAsync(message, cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var text = "Sending failed: " + ex.Message;
            return password is { Length: > 0 } ? text.Replace(password, "***", StringComparison.Ordinal) : text;
        }
    }

    /// <summary>
    /// Deletes the files of a stream: everything (<paramref name="olderThan"/> null) or the files of days before <paramref name="olderThan"/>.
    /// Requires the typed confirmation <see cref="DeleteConfirmation"/>. Recorded in the audit log (<c>logs.deleted</c> or
    /// <c>logs.security-deleted</c>: who, range, files, entries and, for the security log, the hash of the last deleted entry).
    /// </summary>
    public async Task<LogDeletionResult> DeleteAsync(AccessScope scope, string stream, DateOnly? olderThan, string? confirmation, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (!LogStreams.IsValid(stream)) throw new ArgumentException("Unknown log stream.");
        if (!string.Equals(confirmation?.Trim(), DeleteConfirmation, StringComparison.Ordinal))
            throw new ArgumentException("Type DELETE to confirm the deletion.");
        await store.FlushAsync();
        if (olderThan is null) await store.RotateAsync(stream);
        var files = reader.Files(stream).Where(f => !f.Active && (olderThan is null || f.Day < olderThan)).OrderBy(f => f.Day).ThenBy(f => f.Sequence).ToList();
        long entries = 0;
        string? lastHash = null;
        foreach (var file in files)
            foreach (var line in LogStoreReader.ReadLines(file.Path, file.Compressed))
            {
                entries++;
                if (stream == LogStreams.Security && SecurityChain.HashOf(line.Bytes.Span) is { } hash) lastHash = hash;
            }
        var deleted = 0;
        await store.RunOnWriterAsync(() =>
        {
            foreach (var file in files)
            {
                try { File.Delete(file.Path); deleted++; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        });
        var result = new LogDeletionResult(stream, deleted, entries, files.FirstOrDefault()?.Day, files.LastOrDefault()?.Day, lastHash);
        var details = string.Create(CultureInfo.InvariantCulture,
            $"range={(olderThan is null ? "all" : "before " + olderThan.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))}; files={deleted}; entries={entries}; first={result.FirstDay:yyyy-MM-dd}; last={result.LastDay:yyyy-MM-dd}")
            + (lastHash is null ? "" : "; last-hash=" + lastHash);
        await AuditAsync(scope, stream == LogStreams.Security ? "logs.security-deleted" : "logs.deleted", stream, details, cancellationToken);
        return result;
    }

    private async Task AuditAsync(AccessScope scope, string action, string target, string details, CancellationToken cancellationToken, bool success = true) =>
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = action, Target = target, Success = success,
            Details = Limit(details),
        }, cancellationToken);

    private static string Limit(string text) => text.Length > 2000 ? text[..2000] : text;

    private static bool IsEmail(string value)
    {
        if (value.Length > 254 || value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
        try { return new System.Net.Mail.MailAddress(value).Address == value; }
        catch (FormatException) { return false; }
    }

    /// <summary>The filters in the audit log (text filters are named, not repeated: they can contain anything).</summary>
    private static string Describe(LogQuery query) => string.Join("; ", new[]
    {
        "stream=" + query.Stream,
        query.MinLevel is null ? null : "minLevel=" + query.MinLevel,
        query.From is null ? null : "from=" + query.From.Value.ToString("O", CultureInfo.InvariantCulture),
        query.To is null ? null : "to=" + query.To.Value.ToString("O", CultureInfo.InvariantCulture),
        query.Category is null ? null : "category=" + query.Category,
        string.IsNullOrWhiteSpace(query.Text) ? null : "text-filter",
        query.TraceId is null ? null : "traceId=" + query.TraceId,
        query.UserId is null ? null : "user-filter",
        query.ProjectId is null ? null : "projectId=" + query.ProjectId,
        query.Channel is null ? null : "channel-filter=" + query.Channel,
    }.Where(s => s is not null));

    public const string CsvHeader = "timestamp,level,category,message,exception,event_id,trace_id,request_id,user_id,project_id,channel,action,actor,target,success,ip,credential";

    public static string CsvLine(LogEntry e) => string.Join(",", new[]
    {
        e.Timestamp.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), e.Level, e.Category, e.Message, e.Exception,
        e.EventId == 0 ? "" : e.EventId.ToString(CultureInfo.InvariantCulture), e.TraceId, e.RequestId, e.UserId, e.ProjectId, e.Channel,
        e.Action, e.Actor, e.Target, e.Success?.ToString(), e.IpAddress, e.Credential,
    }.Select(Csv));

    /// <summary>A CSV field: quoted when needed, and formula characters neutralized (the file is opened in Excel).</summary>
    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string JsonLine(LogEntry e) => JsonSerializer.Serialize(e with { File = "", Line = 0 }, Json);
}
