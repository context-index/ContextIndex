// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// Optional .NET Aspire orchestration for ContextIndex.
//  - Default ("sqlite" profile): runs the web host with SQLite and the Aspire dashboard. No Docker required.
//  - "postgres" profile (ContextIndex:UsePostgres=true): adds a PostgreSQL + pgvector container (requires Docker/Podman).
//  - MailDev (https://github.com/maildev/maildev): a development mail server started with npx (requires Node.js; no Docker). Its SMTP
//    port (1025) and web UI (1080) are endpoints in the dashboard; the web host sends e-mail to it (ContextIndex:DevMail, development only).
//    Debug builds default to --DevMail capture. Choose --DevMail saved to deliver through the saved SMTP server,
//    or --DevMail off to disable e-mail. This can be combined with --DevelopmentCloud.
using System.Globalization;

var builder = DistributedApplication.CreateBuilder(args);

// Registered by path (Aspire 17, Aspire.Hosting.Dotnet); the AppHost builds the web host when it starts.
var web = builder.AddDotnetProject("contextindex", Path.Combine(builder.AppHostDirectory, "..", "ContextIndex.Web", "ContextIndex.Web.csproj"))
    .WithEnvironment("DevelopmentCloud", builder.Configuration["DevelopmentCloud"] ?? "off")
    .WithEnvironment("ContextIndex__DataDirectory", Path.Combine(builder.AppHostDirectory, ".data", builder.Configuration["DevelopmentCloud"] switch
    {
        "local" => "local", "dev" => "dev", "staging" => "staging", _ => "",
    }))
    // The Aspire dashboard receives the logs too (its endpoint comes from OTEL_EXPORTER_OTLP_ENDPOINT, set by Aspire). Settings saved under
    // Administration → Observability override this.
    .WithEnvironment("ContextIndex__Observability__LogsEnabled", "true");

#if DEBUG
var devMail = (builder.Configuration["DevMail"] ?? builder.Configuration["ContextIndex:DevMail:Mode"] ??
    (string.Equals(builder.Configuration["ContextIndex:DevMail"], "false", StringComparison.OrdinalIgnoreCase) ? "off" : "capture")).Trim().ToLowerInvariant();
if (devMail is not ("capture" or "saved" or "off"))
    throw new InvalidOperationException("--DevMail accepts capture, saved or off.");
web.WithEnvironment("ContextIndex__DevMail__Mode", devMail)
    .WithEnvironment("ContextIndex__DevMail__AutoStart", "false");
if (devMail == "capture")
{
    const int smtpPort = 1025;
    const int webPort = 1080;
    // npx runs the pinned MailDev release from npm (downloaded once into the npm cache). On Windows npx is a .cmd script.
    var maildev = builder.AddExecutable("maildev", OperatingSystem.IsWindows() ? "npx.cmd" : "npx", builder.AppHostDirectory,
            "--yes", "maildev@2.2.1", "--smtp", smtpPort.ToString(CultureInfo.InvariantCulture), "--web", webPort.ToString(CultureInfo.InvariantCulture),
            "--ip", "127.0.0.1", "--web-ip", "127.0.0.1")
        // MailDev also accepts relay settings from its parent process.
        .WithEnvironment("MAILDEV_AUTO_RELAY", "")
        .WithEnvironment("MAILDEV_AUTO_RELAY_RULES", "")
        .WithEnvironment("MAILDEV_OUTGOING_HOST", "")
        .WithEndpoint(port: smtpPort, targetPort: smtpPort, scheme: "tcp", name: "smtp", isProxied: false)
        .WithHttpEndpoint(port: webPort, targetPort: webPort, name: "web", isProxied: false)
        .ExcludeFromManifest();
    web.WithEnvironment("ContextIndex__DevMail__SmtpHost", "127.0.0.1")
        .WithEnvironment("ContextIndex__DevMail__SmtpPort", smtpPort.ToString(CultureInfo.InvariantCulture))
        .WithEnvironment("ContextIndex__DevMail__WebUrl", "http://127.0.0.1:" + webPort.ToString(CultureInfo.InvariantCulture))
        .WaitFor(maildev);
}

#endif

if (string.Equals(builder.Configuration["ContextIndex:UsePostgres"], "true", StringComparison.OrdinalIgnoreCase))
{
    var postgres = builder.AddPostgres("postgres")
        .WithImage("pgvector/pgvector", "pg17")
        .WithDataVolume("contextindex-postgres");
    var database = postgres.AddDatabase("contextindex-db", "contextindex");
    web.WithReference(database)
        .WaitFor(database)
        .WithEnvironment("ContextIndex__Database__Provider", "PostgreSql")
        .WithEnvironment("ContextIndex__Database__ConnectionString", database.Resource.ConnectionStringExpression);
}

builder.Build().Run();
