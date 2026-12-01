// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Auditing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Core.Text;
using ContextIndex.Modules.Indexing.Embedding;
using ContextIndex.Modules.Projects;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>The outcome of testing an embedding profile against its provider.</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="Ok">True when the provider answered with a vector.</param>
/// <param name="Message">The provider's availability message, or why the test failed.</param>
/// <param name="Dimensions">The length of the test vector (0 when the test failed).</param>
public sealed record EmbeddingProfileTestResult(string ProfileId, bool Ok, string Message, int Dimensions);

/// <summary>Re-embedding queued for the projects of a profile.</summary>
/// <param name="ProfileId">The profile.</param>
/// <param name="ProjectIds">The projects that use the profile.</param>
/// <param name="QueuedRuns">The indexing runs queued (projects with chunks lacking vectors of the profile's model).</param>
public sealed record EmbeddingProfileReembedResult(string ProfileId, IReadOnlyList<string> ProjectIds, int QueuedRuns);

/// <summary>The result of verifying the files of an installed embedding model.</summary>
public sealed record EmbeddingModelVerification(string ModelId, bool Valid, string Message);

/// <summary>
/// Administration of embedding profiles and model files that the Models page (Administration → AI models) does, for the HTTP API and the
/// command line: delete a profile, test it against its provider (which also loads a local model), queue re-embedding for its projects and
/// verify a model's files. Every action writes the same audit entry as the page.
/// </summary>
public sealed class EmbeddingProfileAdministration(IEmbeddingProfileStore profiles, IEmbeddingService embeddings, EmbeddingModelUsageService usage,
    EmbeddingHardwareService hardware, ModelDownloadService downloads, IAuditLog audit)
{
    private const string TestText = "ContextIndex embedding test: Bestellung storniert / order cancelled.";

    /// <summary>Profiles with their projects, chunks and chunks still lacking vectors of the profile's model.</summary>
    public Task<IReadOnlyList<EmbeddingProfileUsage>> GetUsageAsync(AccessScope scope, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        return usage.GetUsageAsync(cancellationToken);
    }

    /// <summary>Deletes a profile (its projects fall back to the default) and forgets its hardware choice. Audited: embedding-profile.deleted.</summary>
    public async Task DeleteAsync(AccessScope scope, string profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (await profiles.GetAsync(profileId, cancellationToken) is null) throw new NotFoundException(ServiceMessages.EmbeddingProfileNotFound);
        await profiles.DeleteAsync(profileId, cancellationToken);
        await audit.WriteAsync(new AuditEvent { Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.deleted", Target = profileId },
            cancellationToken);
        embeddings.Invalidate();
        await hardware.ForgetProfileAsync(profileId, scope.DisplayName, cancellationToken);
    }

    /// <summary>
    /// Embeds a test sentence with the profile's provider (a local model is loaded by it, which is the page's "Load now"). Audited with the
    /// outcome: embedding-profile.tested.
    /// </summary>
    public async Task<EmbeddingProfileTestResult> TestAsync(AccessScope scope, string profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (await profiles.GetAsync(profileId, cancellationToken) is null) throw new NotFoundException(ServiceMessages.EmbeddingProfileNotFound);
        EmbeddingProfileTestResult result;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(120));
        try
        {
            var provider = await embeddings.GetProviderAsync(profileId, timeout.Token);
            if (provider is null) result = new(profileId, false, "The profile is disabled or its model is missing.", 0);
            else if (await provider.CheckAvailabilityAsync(timeout.Token) is { Available: false } unavailable) result = new(profileId, false, unavailable.Message, 0);
            else
            {
                var vectors = await provider.EmbedAsync([TestText], EmbeddingPurpose.Query, timeout.Token);
                var dimensions = vectors.Count > 0 ? vectors[0].Length : 0;
                result = new(profileId, dimensions > 0, (await provider.CheckAvailabilityAsync(timeout.Token)).Message, dimensions);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            result = new(profileId, false, ex is OperationCanceledException ? "The test did not finish within 120 seconds." : ex.Message, 0);
        }
        // The test reaches the profile's provider (possibly a remote endpoint): audited with its outcome.
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.tested", Target = profileId, Success = result.Ok, Details = result.Message,
        }, CancellationToken.None);
        return result;
    }

    /// <summary>Queues an indexing run for every project of the profile with chunks lacking its vectors. Audited: embedding-profile.reembed-queued.</summary>
    public async Task<EmbeddingProfileReembedResult> ReembedAsync(AccessScope scope, string profileId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        var profileUsage = (await usage.GetUsageAsync(cancellationToken)).FirstOrDefault(u => u.Profile.Id == profileId)
                           ?? throw new NotFoundException(ServiceMessages.EmbeddingProfileNotFound);
        var queued = await usage.EnqueueAsync(profileUsage.ProjectIds, scope.DisplayName, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "embedding-profile.reembed-queued", Target = profileId,
            Details = string.Join(", ", profileUsage.ProjectIds),
        }, cancellationToken);
        return new EmbeddingProfileReembedResult(profileId, profileUsage.ProjectIds, queued);
    }

    /// <summary>Verifies the files of an installed embedding model (catalog or Hugging Face) against their hashes. Audited: model.verified.</summary>
    public async Task<EmbeddingModelVerification> VerifyModelAsync(AccessScope scope, string modelId, CancellationToken cancellationToken)
    {
        RequireAdministrator(scope);
        if (ModelCatalog.Find(modelId) is null) throw new NotFoundException($"Unknown model '{modelId}'.");
        var (valid, message) = await downloads.VerifyAsync(modelId, cancellationToken);
        await audit.WriteAsync(new AuditEvent
        {
            Actor = scope.DisplayName, ActorId = scope.UserId, Action = "model.verified", Target = modelId, Success = valid, Details = message,
        }, CancellationToken.None);
        return new EmbeddingModelVerification(modelId, valid, message);
    }

    private static void RequireAdministrator(AccessScope scope)
    {
        if (!scope.IsAdministrator || scope.IsReadOnlyApiKey) throw new AccessDeniedException(ServiceMessages.AdministratorRequired);
    }
}
