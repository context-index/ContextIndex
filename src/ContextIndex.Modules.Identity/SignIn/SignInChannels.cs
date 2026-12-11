// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
namespace ContextIndex.Modules.Identity.SignIn;

/// <summary>What a one-time code sent by e-mail or SMS is for (the text of the message).</summary>
public enum SignInCodePurpose
{
    /// <summary>The second step of a sign-in.</summary>
    SignIn,
    /// <summary>Confirms a new address or phone number for codes.</summary>
    Verify,
}

/// <summary>The result of sending a code or link.</summary>
public sealed record SignInSendResult(bool Success, string? Error)
{
    public static readonly SignInSendResult Ok = new(true, null);
    public static SignInSendResult Failed(string error) => new(false, error);
}

/// <summary>
/// Security e-mails of the sign-in methods (codes and sign-in links), sent with the e-mail channel of the notifications and the HTML layout.
/// Implemented by the notifications module; without it nothing is available.
/// </summary>
public interface ISignInMailer
{
    /// <summary>
    /// True while e-mail works: the channel is set up and its last test message with the current settings succeeded (the condition of the
    /// e-mail password reset).
    /// </summary>
    Task<bool> CodesAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>True when e-mail works and links can point to a public address (configured, or <paramref name="fallbackBaseUrl"/>).</summary>
    Task<bool> LinksAvailableAsync(string? fallbackBaseUrl, CancellationToken cancellationToken = default);

    Task<SignInSendResult> SendCodeAsync(ApplicationUser user, string address, string code, SignInCodePurpose purpose, string culture,
        CancellationToken cancellationToken = default);

    /// <summary>Sends a sign-in link (<paramref name="link"/> is absolute; built with <see cref="LinkBaseUrlAsync"/>).</summary>
    Task<SignInSendResult> SendLinkAsync(ApplicationUser user, string address, string link, string culture, CancellationToken cancellationToken = default);

    /// <summary>The public address for links (null: none known).</summary>
    Task<string?> LinkBaseUrlAsync(string? fallbackBaseUrl, CancellationToken cancellationToken = default);
}

/// <summary>Sends text messages (SMS codes); <see cref="SmsSender"/> uses the provider of the sign-in policy.</summary>
public interface ISmsSender
{
    /// <summary>True while a provider is set up and its last test SMS with the current settings succeeded.</summary>
    Task<bool> AvailableAsync(CancellationToken cancellationToken = default);

    Task<SignInSendResult> SendAsync(string phoneNumber, string message, CancellationToken cancellationToken = default);
}

/// <summary>Hosts without the notifications module: e-mail codes and links are never available.</summary>
internal sealed class UnavailableSignInMailer : ISignInMailer
{
    public Task<bool> CodesAvailableAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<bool> LinksAvailableAsync(string? fallbackBaseUrl, CancellationToken cancellationToken = default) => Task.FromResult(false);
    public Task<SignInSendResult> SendCodeAsync(ApplicationUser user, string address, string code, SignInCodePurpose purpose, string culture,
        CancellationToken cancellationToken = default) => Task.FromResult(SignInSendResult.Failed("e-mail is not available"));
    public Task<SignInSendResult> SendLinkAsync(ApplicationUser user, string address, string link, string culture, CancellationToken cancellationToken = default) =>
        Task.FromResult(SignInSendResult.Failed("e-mail is not available"));
    public Task<string?> LinkBaseUrlAsync(string? fallbackBaseUrl, CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
}
