#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# The keyless Sigstore identity of the release pipeline, and its cosign verifications (docs/RELEASING.md, docs/VERIFY-DOWNLOAD.md).
#
# A keyless signature carries a short-lived certificate for the identity of the workflow run that made it: the URL of the workflow file
# at the ref the run was started from. Releases are signed by .github/workflows/release.yml of this repository, started from main, from a
# release/X.Y branch (Run workflow) or by a pushed prerelease tag vX.Y.Z-PRE; the issuer is GitHub Actions' OIDC provider. Nothing else
# (another workflow, another branch, a fork) matches.
#
#   scripts/release/sigstore.sh identity <owner/repo>
#       Prints the certificate identity regexp (RE2 and POSIX ERE) for --certificate-identity-regexp.
#   scripts/release/sigstore.sh check-ref <workflow-ref>
#       Fails unless the identity of a run with this GITHUB_WORKFLOW_REF ("<owner/repo>/.github/workflows/release.yml@refs/...") matches
#       the identity regexp, so the pipeline never signs something users could not verify.
#   scripts/release/sigstore.sh verify-blob <file> <bundle> <owner/repo> [cosign flags...]
#   scripts/release/sigstore.sh verify-image <image>@sha256:<digest> <owner/repo> [cosign flags...]
#       cosign verify-blob / cosign verify with that identity and issuer (an image only by digest, never by tag).
set -euo pipefail
ISSUER=https://token.actions.githubusercontent.com
die() { echo "error: $*" >&2; exit 1; }

identity() {
  local repository=$1
  [[ "$repository" =~ ^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$ ]] || die "invalid repository '$repository' (owner/name)"
  local escaped=${repository//./\\.}
  printf '%s\n' "^https://github\\.com/$escaped/\\.github/workflows/release\\.yml@refs/(heads/main|heads/release/[0-9]+\\.[0-9]+|tags/v[0-9]+\\.[0-9]+\\.[0-9]+-[0-9A-Za-z.-]+)\$"
}

case "${1:-}" in
  identity)
    identity "${2:?usage: sigstore.sh identity <owner/repo>}"
    ;;
  check-ref)
    REF=${2:?usage: sigstore.sh check-ref <workflow-ref>}
    [[ "$REF" =~ ^([A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+)/ ]] || die "invalid workflow ref '$REF'"
    REGEXP=$(identity "${BASH_REMATCH[1]}")
    grep -Eq -- "$REGEXP" <<<"https://github.com/$REF" \
      || die "the signing identity https://github.com/$REF does not match $REGEXP; run the Release pipeline from main, release/X.Y or a prerelease tag"
    echo "signing identity: https://github.com/$REF"
    ;;
  verify-blob)
    FILE=${2:?file}; BUNDLE=${3:?bundle}; REPOSITORY=${4:?repository}; shift 4
    cosign verify-blob "$FILE" --bundle "$BUNDLE" \
      --certificate-identity-regexp "$(identity "$REPOSITORY")" --certificate-oidc-issuer "$ISSUER" "$@"
    ;;
  verify-image)
    REFERENCE=${2:?image@digest}; REPOSITORY=${3:?repository}; shift 3
    [[ "$REFERENCE" =~ @sha256:[0-9a-f]{64}$ ]] || die "verify the image by digest (<image>@sha256:<digest>), not '$REFERENCE'"
    cosign verify "$REFERENCE" \
      --certificate-identity-regexp "$(identity "$REPOSITORY")" --certificate-oidc-issuer "$ISSUER" "$@" > /dev/null
    echo "signature OK: $REFERENCE"
    ;;
  *) die "usage: sigstore.sh identity|check-ref|verify-blob|verify-image ..." ;;
esac
