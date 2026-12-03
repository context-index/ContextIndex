#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# The release job of the real compatibility of first-party plugins: runs the contract and smoke test of the previous first-party plugin
# versions (put at least the packages of N-1 and N-2 into <packages-dir>) against the ContextIndex of this checkout, writes the verification
# file, and - when a catalog index is given - adds this ContextIndex version to versions[].verifiedHosts of every version that passed and
# signs the index again (index.json.sig with the catalog publisher key from CONTEXTINDEX_CATALOG_SIGNING_KEY). ContextIndex trusts verifiedHosts
# only from a signed catalog.
# Usage: scripts/release/verify-plugin-compatibility.sh <packages-dir> <publisher-public-key-file> <results.json> [<catalog index.json> <publisher name>]
set -euo pipefail
PACKAGES=${1:?usage: verify-plugin-compatibility.sh <packages-dir> <publisher-public-key-file> <results.json> [<index.json> <publisher>]}
KEY_FILE=${2:?publisher public key file required}
RESULTS=${3:?results file required}
INDEX=${4:-}
PUBLISHER=${5:-ContextIndex}
ROOT=$(cd "$(dirname "$0")/../.." && pwd)
case "$RESULTS" in /*) ;; *) RESULTS="$PWD/$RESULTS" ;; esac
case "$PACKAGES" in /*) ;; *) PACKAGES="$PWD/$PACKAGES" ;; esac

status=0
CONTEXTINDEX_PLUGIN_SMOKE_PACKAGES="$PACKAGES" CONTEXTINDEX_PLUGIN_SMOKE_PUBLISHER_KEY="$(cat "$KEY_FILE")" CONTEXTINDEX_PLUGIN_SMOKE_RESULTS="$RESULTS" \
  dotnet test "$ROOT/tests/ContextIndex.IntegrationTests" -c Release -m:2 --filter "FullyQualifiedName~FirstPartyPluginSmokeTests" || status=$?
[ -f "$RESULTS" ] || { echo "error: the smoke test wrote no verification file" >&2; exit 1; }
cat "$RESULTS"

if [ -n "$INDEX" ]; then
  dotnet build "$ROOT/tools/release/ContextIndex.ReleaseTool" -m:2 -c Release -v:q
  TOOL="$ROOT/tools/release/ContextIndex.ReleaseTool/bin/Release/net11.0/ContextIndex.ReleaseTool.dll"
  # Only passed versions are added; a failed one keeps its verified hosts (it shows as untested with the new ContextIndex).
  dotnet "$TOOL" verified-hosts "$INDEX" --results "$RESULTS"
  dotnet "$TOOL" sign-catalog "$INDEX" --publisher "$PUBLISHER" --key-env CONTEXTINDEX_CATALOG_SIGNING_KEY
fi
exit "$status"
