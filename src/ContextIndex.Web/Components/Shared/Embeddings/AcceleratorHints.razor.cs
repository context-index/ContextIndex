// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Usage;
using ContextIndex.Modules.Monitoring.SystemResources;
using ContextIndex.Infrastructure.Cloud;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.Web.Components.Shared.Embeddings;

public partial class AcceleratorHints
{
    [Inject]
    private IServiceProvider Services { get; set; } = default!;

    [Parameter]
    public bool NeedsDriver { get; set; }

    [Parameter]
    public string? NvidiaVulkanReason { get; set; }

    private bool ContainerHint => this.NvidiaVulkanReason is NvidiaVulkanDiagnostic.MissingGraphics
        or NvidiaVulkanDiagnostic.MissingContainerIcd or NvidiaVulkanDiagnostic.ContainerDriver;

    /// <summary>WSL 2: the GPU is the Windows one; no Linux driver or Vulkan package of the distribution changes that.</summary>
    private bool Wsl2Hint => this.NvidiaVulkanReason is NvidiaVulkanDiagnostic.Wsl2;

    private bool ShowDriver => this.NeedsDriver || this.NvidiaVulkanReason is not null;

    [Parameter]
    public bool Chat { get; set; }

    [Parameter]
    public IReadOnlyList<PluginOffer> Offers { get; set; } = [];

    private bool showedDriver;
    private bool showedOffers;

    protected override void OnParametersSet()
    {
        var counters = this.Services.GetService<FeatureUsageCounters>();
        if (this.ShowDriver && !this.showedDriver) counters?.Count(FeatureUsageKeys.Feature, "accelerators.vulkan-hint.shown");
        if (this.Offers.Count > 0 && !this.showedOffers) counters?.Count(FeatureUsageKeys.Feature, "accelerators.suggestions.shown");
        this.showedDriver = this.ShowDriver;
        this.showedOffers = this.Offers.Count > 0;
    }

    private void CountClick() => this.Services.GetService<FeatureUsageCounters>()?.Count(FeatureUsageKeys.Feature, "accelerators.store.opened");

    /// <summary>Distribution and vendor labels with their package commands: proper nouns and shell commands, never translated.</summary>
    internal sealed record DriverCommands(string Label, string[] Commands);

    internal static readonly DriverCommands[] VulkanMesaCommands =
    [
        new("Ubuntu / Debian · AMD / Intel", ["sudo apt install mesa-vulkan-drivers vulkan-tools"]),
        new("Fedora / RHEL · AMD / Intel", ["sudo dnf install mesa-vulkan-drivers vulkan-tools"]),
        new("Arch · AMD / Intel", ["sudo pacman -S vulkan-radeon vulkan-tools", "sudo pacman -S vulkan-intel vulkan-tools"]),
        new("openSUSE · AMD / Intel", ["sudo zypper install libvulkan_radeon vulkan-tools", "sudo zypper install libvulkan_intel vulkan-tools"]),
    ];

    internal static readonly DriverCommands[] VulkanNvidiaCommands =
    [
        new("Ubuntu", ["sudo ubuntu-drivers install", "sudo apt install vulkan-tools"]),
        new("Debian", ["sudo apt install nvidia-driver nvidia-vulkan-icd vulkan-tools"]),
        new("RHEL 8/9", ["sudo dnf module enable nvidia-driver:open-dkms", "sudo dnf install nvidia-open vulkan-tools"]),
        new("Fedora", ["sudo dnf install nvidia-open vulkan-tools"]),
        new("Arch", ["sudo pacman -S nvidia-open nvidia-utils vulkan-tools"]),
        new("openSUSE", ["sudo zypper install nvidia-open vulkan-tools"]),
    ];
}
