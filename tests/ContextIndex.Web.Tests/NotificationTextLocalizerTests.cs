// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Notifications;
using ContextIndex.Core.Text;
using ContextIndex.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace ContextIndex.Web.Tests;

/// <summary>Notification texts in the recipient's language, including arguments that are service messages.</summary>
public sealed class NotificationTextLocalizerTests : IAsyncDisposable
{
    private readonly Bunit.BunitContext context = TestHost.Create();

    public async ValueTask DisposeAsync() => await context.DisposeAsync();

    private ResxNotificationTextLocalizer Localizer => new(context.Services.GetRequiredService<IStringLocalizerFactory>());

    [Fact]
    public void The_reasons_of_a_failed_connection_check_are_translated_one_by_one()
    {
        var full = ServiceMessages.Format(ServiceMessages.PgTooManyClients, "db:5432");
        var createDb = ServiceMessages.Format(ServiceMessages.PgNoCreateDb, "ci", "\"ci\"");
        var notification = new NotificationEvent
        {
            Type = NotificationEventTypes.DatabaseConnectorCheckFailed, Title = "PostgreSQL connection check failed (db:5432)",
            Body = full + " " + createDb + " New PostgreSQL project databases cannot be created until this is fixed (Administration → Database connections).",
            Arguments = ["db:5432", full + "\n" + createDb],
        };

        var (title, body) = Localizer.Render("de", notification);

        Assert.Equal("PostgreSQL-Verbindungsprüfung fehlgeschlagen (db:5432)", title);
        Assert.StartsWith("Der Server db:5432 nimmt keine weitere Verbindung an", body, StringComparison.Ordinal);
        Assert.Contains("'ci'", body, StringComparison.Ordinal);
        Assert.DoesNotContain("accepts no further connection", body, StringComparison.Ordinal);
        Assert.DoesNotContain("\n", body, StringComparison.Ordinal);

        // English: the same reasons, joined with a space.
        var (_, english) = Localizer.Render("en", notification);
        Assert.StartsWith(full + " " + createDb, english, StringComparison.Ordinal);
    }

    /// <summary>Administration → Database shows the management database test result through the same translation (nested messages included).</summary>
    [Fact]
    public void Management_database_test_results_are_translated()
    {
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("de");
        var localizer = context.Services.GetRequiredService<IStringLocalizer<SharedResource>>();
        var message = ServiceMessages.Format(ServiceMessages.DbDatabaseCreatedOnStart, "contextindex", ServiceMessages.Format(ServiceMessages.DbPgWithVector, "17.2", "0.8.0"));
        Assert.Equal("Die Datenbank 'contextindex' existiert noch nicht und wird beim Start von ContextIndex angelegt. PostgreSQL 17.2 mit pgvector 0.8.0.",
            localizer.Localize(message));
        Assert.Equal("SQLite 3.46.1 mit FTS5.", localizer.Localize(ServiceMessages.Format(ServiceMessages.DbSqliteReady, "3.46.1")));
    }

    [Fact]
    public void Arguments_that_are_no_service_messages_are_kept()
    {
        var localizer = Localizer;
        Assert.Equal("shop", localizer.LocalizeArgument("shop"));
        Assert.Equal("db:5432", localizer.LocalizeArgument("db:5432"));
        Assert.Equal("12", localizer.LocalizeArgument("12"));
    }
}
