// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using ContextIndex.Core.Text;
using ContextIndex.Infrastructure.Storage;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Components.Shared;

/// <summary>
/// The content of the pgvector setup guide (<see cref="PgvectorSetupGuide"/>): the installation methods in the order that suits
/// the detected server, the commands with the detected major version filled in and the prompt for an AI assistant. Commands follow
/// the pgvector README (https://github.com/pgvector/pgvector#installation) and are never translated.
/// </summary>
public static class PgvectorGuide
{
    /// <summary>The pgvector release current when this ContextIndex version was built (the README's clone tag).</summary>
    public const string ReleaseTag = "v0.8.7";

    public const string ReadmeUrl = "https://github.com/pgvector/pgvector#installation";
    public const string AptUrl = "https://wiki.postgresql.org/wiki/Apt";
    public const string YumUrl = "https://yum.postgresql.org/";

    /// <summary>The verification query of the guide and the AI prompt.</summary>
    public const string VerifySql = "SELECT extversion FROM pg_extension WHERE extname='vector';";

    public const string EnableSql = "CREATE EXTENSION IF NOT EXISTS vector;";

    /// <summary>Installation methods (tab keys).</summary>
    public static class Methods
    {
        public const string Windows = "windows";
        public const string Debian = "debian";
        public const string Rhel = "rhel";
        public const string MacOs = "macos";
        public const string Docker = "docker";
        public const string Cloud = "cloud";
        public const string Ai = "ai";

        public static readonly IReadOnlyList<string> Install = [Windows, Debian, Rhel, MacOs, Docker, Cloud];
    }

    /// <summary>The issue a connection test reports, or null when pgvector does not block new project databases.</summary>
    public static string? IssueOf(ConnectorTestReport report)
    {
        if (report.Status(ConnectorCheckIds.PgvectorAvailable) == CheckStatus.Failed) return PgvectorIssues.Missing;
        var installable = report.Checks.FirstOrDefault(c => c.Id == ConnectorCheckIds.PgvectorInstallable);
        // "Trusted, but the role cannot create databases" is the CREATEDB problem (explained by its own check), not pgvector's.
        return installable is { Status: CheckStatus.NotPermitted } && installable.Message != ServiceMessages.PgVectorTrustedNoCreate
            ? PgvectorIssues.NotInstallable
            : null;
    }

    /// <summary>The check under which the guide is shown for an issue.</summary>
    public static string CheckOf(string issue) =>
        issue == PgvectorIssues.Missing ? ConnectorCheckIds.PgvectorAvailable : ConnectorCheckIds.PgvectorInstallable;

    /// <summary>The method that suits the detected server best, or null when nothing was detected.</summary>
    public static string? Recommended(PostgresSetupFacts? facts) => facts switch
    {
        null => null,
        { ManagedService: not null } => Methods.Cloud,
        { OperatingSystem: ServerOperatingSystems.Windows } => Methods.Windows,
        { OperatingSystem: ServerOperatingSystems.MacOs } => Methods.MacOs,
        { OperatingSystem: ServerOperatingSystems.Linux, Distribution: "rhel" } => Methods.Rhel,
        { OperatingSystem: ServerOperatingSystems.Linux, Distribution: "alpine" } => Methods.Docker,
        { OperatingSystem: ServerOperatingSystems.Linux } => Methods.Debian,
        _ => null,
    };

    /// <summary>The installation methods, the recommended one first.</summary>
    public static IReadOnlyList<string> Order(PostgresSetupFacts? facts) =>
        Recommended(facts) is { } first ? [first, .. Methods.Install.Where(m => m != first)] : Methods.Install;

    /// <summary>The detected major version as text, or a placeholder for the commands when it is unknown.</summary>
    public static string Major(PostgresSetupFacts? facts) => facts is { MajorVersion: > 0 } ? facts.MajorVersion.ToString(System.Globalization.CultureInfo.InvariantCulture) : "<major>";

    public static string WindowsCommands(PostgresSetupFacts? facts) => $"""
        set "PGROOT=C:\Program Files\PostgreSQL\{Major(facts)}"
        cd %TEMP%
        git clone --branch {ReleaseTag} https://github.com/pgvector/pgvector.git
        cd pgvector
        nmake /F Makefile.win
        nmake /F Makefile.win install
        """.ReplaceLineEndings("\n");

    public static string DebianCommand(PostgresSetupFacts? facts) => $"sudo apt install postgresql-{Major(facts)}-pgvector";

    public static string RhelCommand(PostgresSetupFacts? facts) => $"sudo dnf install pgvector_{Major(facts)}";

    public const string HomebrewCommand = "brew install pgvector";

    public static string SourceCommands => $"""
        cd /tmp
        git clone --branch {ReleaseTag} https://github.com/pgvector/pgvector.git
        cd pgvector
        make
        make install # may need sudo
        """.ReplaceLineEndings("\n");

    public static string DockerImage(PostgresSetupFacts? facts) => $"pgvector/pgvector:pg{Major(facts)}";

    public static string DockerCommand(PostgresSetupFacts? facts) => $"docker pull {DockerImage(facts)}";

    public static string DockerCompose(PostgresSetupFacts? facts) => $"""
        services:
          postgres:
            image: {DockerImage(facts)}
        """.ReplaceLineEndings("\n");

    /// <summary>
    /// The psql command that creates pgvector in template1: host and port of the tested server, a superuser (the tested role when it
    /// is one) and never a password (psql asks for it). On Windows the EDB installer's psql.exe, which is usually not on the PATH.
    /// </summary>
    public static string PsqlCommand(PostgresSetupFacts? facts)
    {
        var host = facts?.Host is { Length: > 0 } h ? h : "localhost";
        var port = (facts is { Port: > 0 } ? facts.Port : 5432).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var user = facts is { Superuser: true, Role: { Length: > 0 } superuser } ? superuser : "postgres";
        var psql = facts?.OperatingSystem == ServerOperatingSystems.Windows ? $@"""C:\Program Files\PostgreSQL\{Major(facts)}\bin\psql.exe""" : "psql";
        return $"{psql} -h {Quote(host)} -p {port} -U {Quote(user)} -d template1 -c \"{EnableSql}\"";
    }

    private static string Quote(string value) => value.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_' or ':' or '[' or ']') ? value : $"\"{value.Replace("\"", "", StringComparison.Ordinal)}\"";

    /// <summary>The operating system's name (product names are not translated; "unknown" is).</summary>
    public static string OperatingSystemName(IStringLocalizer localizer, PostgresSetupFacts? facts) => facts?.OperatingSystem switch
    {
        ServerOperatingSystems.Windows => "Windows",
        ServerOperatingSystems.Linux => facts.Distribution switch
        {
            "debian" => "Linux (Debian/Ubuntu)",
            "rhel" => "Linux (RHEL/Fedora)",
            "alpine" => "Linux (Alpine)",
            _ => "Linux",
        },
        ServerOperatingSystems.MacOs => facts.Distribution == "homebrew" ? "macOS (Homebrew)" : "macOS",
        ServerOperatingSystems.FreeBsd => "FreeBSD",
        _ => localizer["PgvOsUnknown"],
    };

    /// <summary>The managed service's name, or null.</summary>
    public static string? ManagedServiceName(PostgresSetupFacts? facts) => facts?.ManagedService switch
    {
        "aws-rds" => "Amazon RDS / Aurora",
        "azure" => "Azure Database for PostgreSQL",
        "google-cloud-sql" => "Google Cloud SQL",
        _ => null,
    };

    /// <summary>
    /// A ready-made prompt for an AI assistant with the detected facts, the failing check and the goal. It names the role but never
    /// contains a password or connection string.
    /// </summary>
    public static string AiPrompt(IStringLocalizer localizer, PostgresSetupFacts? facts, string issue, string? failingCheck)
    {
        var unknown = localizer["PgvUnknown"].Value;
        string YesNo(bool? value) => value is null ? unknown : value.Value ? localizer["Yes"] : localizer["No"];
        var text = new StringBuilder();
        text.AppendLine(localizer["PgvPromptIntro"]);
        if (!string.IsNullOrWhiteSpace(failingCheck)) text.AppendLine(localizer["PgvPromptCheck", failingCheck]);
        text.AppendLine();
        text.AppendLine(localizer["PgvPromptFacts"]);
        text.AppendLine(localizer["PgvPromptVersion", facts is null ? unknown : facts.VersionText ?? "PostgreSQL " + facts.Version]);
        text.AppendLine(localizer["PgvPromptOs", OperatingSystemName(localizer, facts) + (facts?.Platform is { } platform ? $" ({platform})" : "")]);
        if (ManagedServiceName(facts) is { } service) text.AppendLine(localizer["PgvPromptHosting", service]);
        text.AppendLine(localizer["PgvPromptSuperuser", facts?.Role ?? unknown, YesNo(facts?.Superuser)]);
        text.AppendLine(localizer["PgvPromptPgvector", facts is null ? unknown
            : facts.PgvectorStatus == PgvectorStatuses.Missing || issue == PgvectorIssues.Missing ? localizer["PgvPromptPgvectorMissing"]
            : localizer["PgvPromptPgvectorAvailable", facts.PgvectorVersion ?? unknown]]);
        text.AppendLine(localizer["PgvPromptTemplate", YesNo(facts?.PgvectorInTemplate1)]);
        text.AppendLine();
        text.AppendLine(localizer["PgvPromptGoal"]);
        text.AppendLine(localizer["PgvPromptAsk"]);
        text.AppendLine(localizer["PgvPromptVerify"]);
        text.Append(VerifySql);
        return text.ToString().ReplaceLineEndings("\n");
    }
}
