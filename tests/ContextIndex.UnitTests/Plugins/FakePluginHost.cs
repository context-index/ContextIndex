// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Plugins;

namespace ContextIndex.UnitTests.Plugins;

/// <summary>A clock tests move forwards and backwards.</summary>
internal sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>
/// In-memory <see cref="IPluginHost"/>: two store locations ("file", "database") whose raw values tests can delete or corrupt, a
/// license file, recorded-time evidence and the reported statuses.
/// </summary>
internal sealed class FakePluginHost(string pluginId, string instanceId, DateTimeOffset now) : IPluginHost
{
    public ManualTimeProvider Clock { get; } = new(now);
    public FakeStore Store { get; } = new();
    public byte[]? License { get; set; }
    public DateTimeOffset? Evidence { get; set; }
    public string Instance { get; set; } = instanceId;
    public List<PluginLicenseStatus> Reported { get; } = [];
    public Func<CancellationToken, Task<PluginLicenseStatus>>? Check { get; private set; }

    public string PluginId { get; } = pluginId;
    public IPluginProtectedStore ProtectedStore => Store;
    public TimeProvider Time => Clock;
    /// <summary>False: the host has not finished starting; its services throw <see cref="PluginHostUnavailableException"/> as the real host's do.</summary>
    public bool Started { get; set; } = true;
    public ValueTask<string> GetInstanceIdAsync(CancellationToken cancellationToken = default) => Started ? ValueTask.FromResult(Instance) : throw NotStarted();
    public ValueTask<byte[]?> ReadLicenseFileAsync(CancellationToken cancellationToken = default) => Started ? ValueTask.FromResult(License) : throw NotStarted();
    private static PluginHostUnavailableException NotStarted() => new("ContextIndex has not finished starting; host services are available once it has.");
    public ValueTask<DateTimeOffset?> GetLatestRecordedTimeAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(Evidence);
    public void ReportLicenseStatus(PluginLicenseStatus status) => Reported.Add(status);
    public void SetLicenseCheck(Func<CancellationToken, Task<PluginLicenseStatus>> check) => Check = check;

    internal sealed class FakeStore : IPluginProtectedStore
    {
        /// <summary>Location → key → stored bytes; a null array marks an unreadable (undecryptable) value.</summary>
        public Dictionary<string, Dictionary<string, byte[]?>> Data { get; } = new()
        {
            ["file"] = new(StringComparer.Ordinal), ["database"] = new(StringComparer.Ordinal),
        };

        public IReadOnlyList<string> Locations => ["file", "database"];

        public Task<IReadOnlyList<PluginProtectedValue>> ReadAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<PluginProtectedValue>>(Data.Select(l => l.Value.TryGetValue(key, out var value)
                ? new PluginProtectedValue(l.Key, value, value is null, null)
                : new PluginProtectedValue(l.Key, null, false, null)).ToList());

        public Task<IReadOnlyList<string>> WriteAsync(string key, byte[] value, CancellationToken cancellationToken = default)
        {
            foreach (var location in Data.Values) location[key] = value.ToArray();
            return Task.FromResult<IReadOnlyList<string>>([]);
        }
    }
}
