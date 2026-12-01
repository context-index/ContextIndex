// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using ContextIndex.Modules.Notifications;

namespace ContextIndex.Web;

internal static class DevelopmentMail
{
    public static MailDeliveryRoute Route(IConfiguration configuration, IHostEnvironment environment)
    {
#if DEBUG
        if (environment.IsDevelopment())
        {
            var section = configuration.GetSection("ContextIndex:DevMail");
            var mode = section["Mode"]?.Trim().ToLowerInvariant() ?? (section.Exists() ? "capture" : "saved");
            if (mode == "off") return new MailDeliveryRoute("off");
            if (mode == "capture")
            {
                var host = section["SmtpHost"] ?? "127.0.0.1";
                if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) host = "127.0.0.1";
                if (!IPAddress.TryParse(host, out var address) || !IPAddress.IsLoopback(address))
                    throw new InvalidOperationException("DevMail capture requires a loopback SMTP host.");
                var port = section.GetValue("SmtpPort", 1025);
                if (port is < 1 or > 65535) throw new InvalidOperationException("Invalid DevMail SMTP port.");
                if (!Uri.TryCreate(section["WebUrl"] ?? "http://127.0.0.1:1080", UriKind.Absolute, out var inbox)
                    || inbox.Scheme is not ("http" or "https") || !inbox.IsLoopback || inbox.UserInfo.Length != 0)
                    throw new InvalidOperationException("DevMail requires a local HTTP or HTTPS inbox URL.");
                return new MailDeliveryRoute(mode, address.ToString(), port, inbox);
            }
            if (mode != "saved") throw new InvalidOperationException("DevMail Mode accepts capture, saved or off.");
        }
#endif
        return MailDeliveryRoute.Saved;
    }
}
