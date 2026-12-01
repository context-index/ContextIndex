// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Collections.Concurrent;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using ContextIndex.Infrastructure.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Embeddings;

/// <summary>
/// Built-in local ONNX provider. The hardware comes from the administrators' choices (<see cref="IEmbeddingDevicePlanner"/>) within the
/// limits of <c>ContextIndex:Embeddings</c>.
/// </summary>
public sealed class OnnxEmbeddingProviderFactory(ContextIndexOptions options, ILoggerFactory loggers, IEmbeddingDevicePlanner? planner = null, TimeProvider? time = null)
    : IEmbeddingProviderFactory
{
    public string ProviderId => "onnx";
    public string DisplayName => "Local ONNX model (offline)";
    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) =>
        new OnnxEmbeddingProvider(profile, context.ModelsDirectory, OnnxEmbeddingProvider.DefaultParallelism, options.Embeddings,
            loggers.CreateLogger<OnnxEmbeddingProvider>(), planner, time);
}

public sealed class OllamaEmbeddingProviderFactory(IHttpClientFactory http) : IEmbeddingProviderFactory
{
    public string ProviderId => "ollama";
    public string DisplayName => "Ollama (local server)";
    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new OllamaEmbeddingProvider(profile, http.CreateClient("embeddings"));
}

public sealed class OpenAiCompatibleEmbeddingProviderFactory(IHttpClientFactory http) : IEmbeddingProviderFactory
{
    public string ProviderId => "openai-compatible";
    public string DisplayName => "OpenAI-compatible local server (LM Studio, llama.cpp, vLLM)";
    public IEmbeddingProvider Create(EmbeddingProfile profile, EmbeddingProviderContext context) => new OpenAiCompatibleEmbeddingProvider(profile, http.CreateClient("embeddings"));
}

/// <summary>
/// Resolves the embedding provider of a project (per-project override, else the global default) and caches provider
/// instances per profile. Changing a profile's model changes its model key, so vectors are never mixed.
/// </summary>
public sealed class EmbeddingService(IServiceScopeFactory scopeFactory, IEnumerable<IEmbeddingProviderFactory> factories, IDataPaths paths, EmbeddingActivity? activity = null)
    : IEmbeddingService, IDisposable
{
    private readonly ConcurrentDictionary<string, (string Fingerprint, IEmbeddingProvider Provider)> providers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string? ProfileId, DateTimeOffset At)> projectProfiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IEmbeddingProviderFactory> factoryMap =
        factories.GroupBy(f => f.ProviderId, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<IEmbeddingProviderFactory> Factories => factoryMap.Values;

    public async Task<IEmbeddingProvider?> GetProviderForProjectAsync(string projectId, CancellationToken cancellationToken)
    {
        string? profileId;
        if (projectProfiles.TryGetValue(projectId, out var cached) && DateTimeOffset.UtcNow - cached.At < TimeSpan.FromSeconds(30))
        {
            profileId = cached.ProfileId;
        }
        else
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
            profileId = await db.Projects.AsNoTracking().Where(p => p.Id == projectId).Select(p => p.EmbeddingProfileId).FirstOrDefaultAsync(cancellationToken);
            projectProfiles[projectId] = (profileId, DateTimeOffset.UtcNow);
        }
        return await ResolveAsync(profileId, cancellationToken);
    }

    public Task<IEmbeddingProvider?> GetProviderAsync(string profileId, CancellationToken cancellationToken) => ResolveAsync(profileId, cancellationToken);

    public async Task<IReadOnlyCollection<string>> GetActiveModelKeysAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var profiles = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
        var db = scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>();
        var all = await profiles.ListAsync(cancellationToken);
        var used = await db.Projects.AsNoTracking().Where(p => p.EmbeddingProfileId != null).Select(p => p.EmbeddingProfileId!).Distinct().ToListAsync(cancellationToken);
        // The vector spaces a profile switched away from keep their vectors for a while (switching back reuses them).
        var retained = scope.ServiceProvider.GetService<EmbeddingVectorGuard>()?.RetainedKeys() ?? [];
        return all.Where(p => p.Enabled && (p.IsDefault || used.Contains(p.Id))).Select(p => p.ModelKey).Concat(retained).Distinct().ToList();
    }

    /// <summary>The provider instance of a profile when one was created (nothing is created or loaded).</summary>
    public IEmbeddingProvider? Cached(string profileId) => providers.TryGetValue(profileId, out var entry) ? entry.Provider : null;

    /// <summary>The local models of the created providers (nothing is created or loaded), by profile id.</summary>
    public IReadOnlyList<(string ProfileId, IResidentEmbeddingModel Model)> ResidentModels() =>
        providers.Select(p => (p.Key, MeteredEmbeddingProvider.Unwrap(p.Value.Provider) as IResidentEmbeddingModel))
            .Where(p => p.Item2 is not null).Select(p => (p.Key, p.Item2!)).ToList();

    public void Invalidate()
    {
        foreach (var entry in providers.Values) (entry.Provider as IDisposable)?.Dispose();
        providers.Clear();
        projectProfiles.Clear();
    }

    private async Task<IEmbeddingProvider?> ResolveAsync(string? profileId, CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IEmbeddingProfileStore>();
        var profile = profileId is null ? await store.GetDefaultAsync(cancellationToken) : await store.GetAsync(profileId, cancellationToken);
        if (profile is null || !profile.Enabled) return null;
        var fingerprint = $"{profile.ModelKey}|{profile.Endpoint}|{profile.AllowRemoteEndpoint}|{profile.QueryPrefix}|{profile.PassagePrefix}|{profile.MaxInputTokens}|{profile.BatchSize}";
        if (providers.TryGetValue(profile.Id, out var existing) && existing.Fingerprint == fingerprint) return existing.Provider;
        if (!factoryMap.TryGetValue(profile.Provider, out var factory)) return new UnavailableProvider(profile, $"Unknown embedding provider '{profile.Provider}'.");
        IEmbeddingProvider provider;
        try
        {
            provider = new MeteredEmbeddingProvider(factory.Create(profile, new EmbeddingProviderContext { ModelsDirectory = paths.ModelsDirectory, Services = scope.ServiceProvider }),
                profile.Id, activity, scope.ServiceProvider.GetService<Extensions.EmbeddingCacheGate>());
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or UriFormatException)
        {
            provider = new UnavailableProvider(profile, ex.Message);
        }
        if (providers.TryGetValue(profile.Id, out var old)) (old.Provider as IDisposable)?.Dispose();
        providers[profile.Id] = (fingerprint, provider);
        return provider;
    }

    public void Dispose() => Invalidate();

    /// <summary>Represents a misconfigured profile; semantic search degrades to keyword search with a clear message.</summary>
    private sealed class UnavailableProvider(EmbeddingProfile profile, string message) : IEmbeddingProvider
    {
        public string ModelKey => profile.ModelKey;
        public int Dimensions => profile.Dimensions;
        public Task<EmbeddingAvailability> CheckAvailabilityAsync(CancellationToken cancellationToken) => Task.FromResult(new EmbeddingAvailability(false, message));
        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> inputs, EmbeddingPurpose purpose, CancellationToken cancellationToken) =>
            throw new InvalidOperationException(message);
    }
}
