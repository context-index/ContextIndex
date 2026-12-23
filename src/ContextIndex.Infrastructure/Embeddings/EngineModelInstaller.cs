// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Globalization;
using ContextIndex.Engine;
using EngineModels = ContextIndex.Engine.Models;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Installs catalog embedding models with the installer of ContextIndex Engine (docs/design/ENGINE-ADOPTION.md, slice 5): an interrupted
/// download continues where it stopped, intact files of a damaged model are kept, and the previous version stays until the new one is complete.
/// <para>It shares the models directory with everything installed before. A model lies in the same folder in both layouts
/// (<see cref="ModelCatalog.SafeDirectoryName"/> of a catalog id is the id); the engine adds <c>model.json</c> to it and keeps its working
/// folders (<c>.engine-staging</c>, <c>.engine-downloads</c>, <c>.replaced</c>, <c>.locks</c>) next to it. A model without <c>model.json</c> (installed by an
/// earlier version, or copied by hand) stays usable; installing it again only checks its files and adds the record.</para>
/// </summary>
internal static class EngineModelInstaller
{
    /// <summary>The name of this product in the record (<c>model.json</c>) of a model it installs.</summary>
    internal const string Application = "ContextIndex";

    /// <summary>
    /// A mirror can fetch a file of several gigabytes from its upstream before it sends the first byte, so this is far above the engine's
    /// default of one minute.
    /// </summary>
    private static readonly TimeSpan StallTimeout = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The engine downloads over HTTPS, or over HTTP from this computer. A mirror with plain HTTP on another computer is still served by the
    /// previous installer.
    /// </summary>
    public static bool Supports(string? mirrorBaseUrl)
    {
        if (string.IsNullOrWhiteSpace(mirrorBaseUrl)) return true;
        if (!Uri.TryCreate(mirrorBaseUrl.Trim(), UriKind.Absolute, out var mirror)) return false;
        if (mirror.UserInfo.Length > 0 || mirror.Query.Length > 0) return false;
        return mirror.Scheme == Uri.UriSchemeHttps || (mirror.Scheme == Uri.UriSchemeHttp && mirror.IsLoopback);
    }

    /// <summary>The catalog model as a manifest of the engine: the same id, files, checksums, commit and licence.</summary>
    public static EngineModels.ModelManifest ManifestOf(CatalogModel model) => new()
    {
        Id = model.Id,
        DisplayName = model.DisplayName,
        EngineFormat = EngineModels.ModelFormats.OnnxEmbedding,
        Licence = new EngineModels.ModelLicence(model.License)
        {
            Url = model.LicenseUrl.Length > 0 ? model.LicenseUrl : null,
            RequiresAcceptance = model.RequiresLicenseAcceptance,
        },
        Repository = new Uri(model.Repository).AbsolutePath.Trim('/'),
        Revision = model.Revision,
        Files = [.. model.Files.Select(f => new EngineModels.ModelFile(f.LocalName, f.Sha256, f.SizeBytes) { RemotePath = f.RemotePath })],
    };

    /// <summary>
    /// Finishes or undoes what a process that died during an installation left: a model that was just being replaced goes back to its place,
    /// incomplete files are removed, partial downloads stay for a week. Makes no request; does nothing when there is nothing to do.
    /// </summary>
    public static void Recover(string modelsDirectory)
    {
        try
        {
            if (!new[] { ".engine-staging", ".replaced", ".engine-downloads" }.Any(name => Directory.Exists(Path.Join(modelsDirectory, name)))) return;
            Task.Run(async () => await EngineModels.ModelInstaller.OpenAsync(new EngineModels.ModelInstallerOptions { ModelsFolder = modelsDirectory }))
                .GetAwaiter().GetResult();
        }
        catch (EngineModels.ModelException)
        {
            // An unreadable models directory never stops the start; the next download reports the reason.
        }
    }

    /// <summary>Installs or repairs a model; the caller checked that its license is accepted.</summary>
    /// <param name="model">The catalog model.</param>
    /// <param name="modelsDirectory">The models directory.</param>
    /// <param name="client">Sends the requests; must not follow redirects.</param>
    /// <param name="mirrorBaseUrl">The configured mirror (<see cref="Supports"/>); empty for Hugging Face.</param>
    /// <param name="downloadHosts">The hosts the repository or mirror may redirect to.</param>
    /// <param name="ensureAllowed">Checks an address (first argument) before it is contacted; the second is the repository or mirror.</param>
    /// <param name="progress">Receives the bytes that are complete; called on the thread of the installation.</param>
    /// <param name="cancellationToken">Cancels the installation; what was downloaded is kept for the next attempt.</param>
    /// <exception cref="InvalidDataException">A file is not the pinned one, an address is refused, or the models directory cannot take the model.</exception>
    /// <exception cref="HttpRequestException">The server does not deliver, or the transfer was interrupted.</exception>
    public static async Task InstallAsync(CatalogModel model, string modelsDirectory, HttpClient client, string? mirrorBaseUrl, IReadOnlyList<string> downloadHosts,
        Func<Uri, Uri, CancellationToken, Task> ensureAllowed, Action<long> progress, CancellationToken cancellationToken)
    {
        var origin = string.IsNullOrWhiteSpace(mirrorBaseUrl) ? new Uri(new Uri(model.Repository).GetLeftPart(UriPartial.Authority)) : new Uri(mirrorBaseUrl.Trim());
        using var http = new HttpClient(new CheckedHandler(client, address => ensureAllowed(address, origin, cancellationToken))) { Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            var source = new EngineModels.HuggingFaceClient(http, new EngineModels.HuggingFaceOptions
            {
                BaseAddress = origin,
                AllowedDownloadHosts = [.. downloadHosts.Select(host => host.Trim())],
            });
            var installer = await EngineModels.ModelInstaller.OpenAsync(new EngineModels.ModelInstallerOptions
            {
                ModelsFolder = modelsDirectory,
                Application = Application,
                // The engine asks before it deletes files that no record of this product lists: here an older or damaged version of the model
                // that an earlier installer or the administrator put there, which an installation has always replaced. What another
                // application installed stays (ModelFolderHasOtherFiles).
                ConfirmReplaceAsync = (replacement, _) => ValueTask.FromResult(replacement.InstalledBy is null or Application),
                Catalog = new EngineModels.ModelCatalog([ManifestOf(model)]),
                AcceptLicenceAsync = (_, _) => ValueTask.FromResult(true),
                StallTimeout = StallTimeout,
            }, cancellationToken);
            await installer.InstallAsync(model.Id, source, new SynchronousProgress(progress), cancellationToken);
        }
        catch (EngineModels.ModelException exception)
        {
            throw Translate(exception, model, downloadHosts);
        }
    }

    /// <summary>
    /// The exceptions and wording the callers, the audit log and the documentation know. No message contains a local path: they are also sent
    /// as notifications.
    /// </summary>
    private static Exception Translate(EngineModels.ModelException exception, CatalogModel model, IReadOnlyList<string> downloadHosts)
    {
        string Argument(string name) => exception.EngineMessage.Args.GetValueOrDefault(name, "");
        var file = model.Files.FirstOrDefault(f => f.LocalName == Argument("File"));
        var name = file?.RemotePath ?? model.Id;
        return exception.ErrorCode switch
        {
            EngineMessageCodes.ModelFileCorrupt => new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"Checksum mismatch for {name}: the received file is not the expected one, or it is larger than expected (expected {file?.Sha256}, {file?.SizeBytes} bytes)."), exception),
            EngineMessageCodes.ModelDownloadHostRefused => new InvalidDataException(
                $"Refusing to follow a redirect to {Argument("Host")}: only HTTPS from {string.Join(", ", downloadHosts)} is allowed.", exception),
            EngineMessageCodes.ModelTransferInterrupted => new HttpRequestException(
                $"The download of {name} was interrupted. Start the download again to continue it.", exception),
            EngineMessageCodes.ModelFileMissing => new HttpRequestException($"The download server does not have {name}.", exception),
            // The reason of the connection ("connection refused", "no such host") says more than the engine's summary.
            EngineMessageCodes.ModelDownloadFailed when exception.InnerException is HttpRequestException connection => new HttpRequestException(connection.Message, exception),
            EngineMessageCodes.ModelDownloadFailed or EngineMessageCodes.ModelDownloadDenied => new HttpRequestException(exception.Message, exception),
            EngineMessageCodes.ModelDiskFull => new InvalidDataException(
                $"Not enough free disk space for {model.Id}: {(long.TryParse(Argument("RequiredBytes"), CultureInfo.InvariantCulture, out var bytes) ? bytes : model.TotalBytes) / 1024 / 1024} MB are needed.",
                exception),
            _ => new InvalidDataException(exception.Message, exception),
        };
    }

    /// <summary>
    /// Checks every address before it is contacted, also those of redirects, and sends the request with the client of the host. The engine
    /// checks the host names; that they resolve to public addresses only is a rule of this product.
    /// </summary>
    private sealed class CheckedHandler(HttpClient client, Func<Uri, Task> ensureAllowed) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await ensureAllowed(request.RequestUri!);
            // A request message can be sent only once, so the inner client gets a copy (these are GET requests without content).
            using var copy = new HttpRequestMessage(request.Method, request.RequestUri) { Version = request.Version, VersionPolicy = request.VersionPolicy };
            foreach (var header in request.Headers) copy.Headers.TryAddWithoutValidation(header.Key, header.Value);
            return await client.SendAsync(copy, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
    }

    /// <summary><see cref="Progress{T}"/> reports later on another thread, so a report could follow the end of the installation.</summary>
    private sealed class SynchronousProgress(Action<long> report) : IProgress<EngineModels.ModelInstallProgress>
    {
        public void Report(EngineModels.ModelInstallProgress value) => report(value.DoneBytes);
    }
}
