# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# The media tool (tools/media/README.md): pwsh tools/media/media.ps1 status | affected | regenerate … (arguments are passed on).
$ErrorActionPreference = 'Stop'
$repo = Resolve-Path (Join-Path $PSScriptRoot '..\..')
& dotnet run --project (Join-Path $repo 'tools\media\ContextIndex.Media\ContextIndex.Media.csproj') -c Release -- @args
exit $LASTEXITCODE
