---
title: "Plugins"
description: "The first-party plugins of ContextIndex, one page each: what each adds, whether it is free, what it needs, how to install it from the plugin catalog, its settings and what was measured."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

ContextIndex works without any plugin. The **first-party plugins** add hardware acceleration and the dark
theme. They are published by ContextIndex, signed with its publisher key and released with
every ContextIndex version under exactly the same version ([version lockstep](../administration/plugins.mdx#version-lockstep)).

How plugins are loaded, approved, licensed and connected to the extension points is the plugin system itself, described under
Administration: [Plugins](../administration/plugins.mdx), [Plugin data](../administration/plugin-data.mdx) and
[Plugin pages, cards and themes](../administration/plugin-ui.mdx).

To see what an installed plugin needs next, run `contextindex plugins status <plugin-id>`.

Open a plugin’s name to see its overview, permissions, licence, data and technical details.

Search by name, publisher or contribution. Use the filters to find plugins that need attention, then open the next action in the row. Use the upload button to install a package.

## The plugins {#the-plugins}

| Plugin | What it adds |
|---|---|
| [NVIDIA acceleration](./nvidia-acceleration.mdx) | NVIDIA’s CUDA and TensorRT for RTX for embedding models, llama.cpp’s CUDA build for chat models. |
| [AMD acceleration](./amd-acceleration.mdx) | AMD’s MIGraphX for embedding models on Radeon GPUs. |
| [Intel acceleration](./intel-acceleration.mdx) | Intel’s OpenVINO for embedding models on Intel GPUs. |
| [Dark Mode](./dark-mode.mdx) | The dark theme of ContextIndex. |

[GPU support by operating system](./gpu-support.mdx) · [Performance report](https://performance.contextindex.ch/en/)

Each page starts with the same overview (**At a glance**): compatibility, installing, settings, measurements and
usage statistics.

## Installing from the plugin catalog {#install}

1. Open [<span class="ci-ui" data-key="PluginStoreTitle">Plugin store</span>](../administration/plugin-store.mdx) and find the plugin by name or ID. Check the package requirements against this server.
2. Choose <span class="ci-ui" data-key="PluginCatalogInstall">Install</span>. Review any [free-plugin terms](../administration/plugins.mdx#free-plugin-terms) before downloading.
3. Review the publisher, permissions and package, then choose <span class="ci-ui" data-key="PluginApprove">Approve</span>. For a plugin that needs a licence of its own, add the [licence](../administration/plugins.mdx#licenses).
4. Under <span class="ci-ui" data-key="PluginFeatures">Features</span>, enable the contributions listed on the plugin’s page.

The same works with an uploaded package and with the CLI (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`); see [CLI: plugins](../cli/plugins.md).

## Free plugins and licences {#pricing}

- **Free plugins** (the acceleration packs and Dark Mode) cost nothing. You confirm their
  [free-plugin terms](../administration/plugins.mdx#free-plugin-terms) before the install; your confirmation is stored with the install record.
  They get a [free licence for this computer](../administration/plugins.mdx#free-licence) automatically, commercial use included; without it
  they stay inactive.
- **Other plugins** need a licence of their own; some offer a free **Personal** licence for non-commercial use.
- Without a usable licence such a plugin does no work: ContextIndex behaves as without it.

## Usage statistics {#usage-statistics}

When anonymous usage statistics are on, the first-party plugins count their uses as `feature:plugin.<plugin>.*`: counts and classes only,
never names, texts, paths or users ([Plugin meters](../administration/usage-statistics.mdx#plugin-meters)).

After approval, the status shows whether the plugin is ready, needs a licence or needs a restart. Open Technical to inspect hashes before you approve.

Filter by installed packages or available updates. After installing a package, review and approve it in the same drawer.

[Code extensions](../administration/settings.mdx#analyzer-registry) · [Hardware](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Vector spaces](../user-guide/projects.mdx#vector-spaces)
