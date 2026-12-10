#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# The body of a GitHub release, and the image digest recorded in it.
#
#   scripts/release/release-body.sh body <notes-file> <image> <image-tag> <digest> <repository> [promoted-from-tag]
#       Prints the release notes (CHANGELOG section, highlights first), then - for a promotion - which beta's commit it was built
#       from, then the container image (tag and digest) and how to verify the assets and the image
#       (checksums, the cosign signatures with the exact signing identity, build provenance).
#   scripts/release/release-body.sh digest <image> < body
#       Prints the digest of <image> recorded in a release body ("<image>@sha256:<64 hex>"); fails unless there is exactly one.
#       The promotion verifies the provenance of the beta's image by this digest instead of trusting a tag that could have moved.
set -euo pipefail
die() { echo "error: $*" >&2; exit 1; }
# The release notes page of the documentation site: every version, newest first (English: no language segment).
RELEASE_NOTES_URL=https://docs.contextindex.ch/docs/release-notes
case "${1:-}" in
  body)
    NOTES=${2:?notes file}; IMAGE=${3:?image}; IMAGE_TAG=${4:?image tag}; DIGEST=${5:?digest}; REPOSITORY=${6:?repository}
    FROM=${7:-}
    [[ "$DIGEST" =~ ^sha256:[0-9a-f]{64}$ ]] || die "invalid digest '$DIGEST'"
    IDENTITY=$("$(dirname "$0")/sigstore.sh" identity "$REPOSITORY")
    ISSUER=https://token.actions.githubusercontent.com
    # GitHub accepts 125,000 characters. Reserve space for the verification and promotion footer.
    if [ "$(wc -c < "$NOTES")" -le 120000 ]; then
      cat "$NOTES"
    else
      LC_ALL=C awk '
        /^### Highlights[[:space:]]*$/ { highlights = 1 }
        highlights && /^### / && !/^### Highlights[[:space:]]*$/ { exit }
        highlights { bytes += length($0) + 1; if (bytes > 119000) exit; print }
      ' "$NOTES"
      printf '\n[CHANGELOG.md](https://github.com/%s/blob/v%s/CHANGELOG.md)\n' "$REPOSITORY" "$IMAGE_TAG"
    fi
    echo
    # Every version on one page of the documentation site (docs-site/scripts/release-notes.cjs, generated from CHANGELOG.md), at the
    # anchor of this version ("0.9.0-beta.3" -> "#0-9-0-beta-3").
    ANCHOR=$(printf '%s' "$IMAGE_TAG" | tr 'A-Z' 'a-z' | sed -e 's/[^a-z0-9][^a-z0-9]*/-/g' -e 's/^-//' -e 's/-$//')
    echo "All release notes: <$RELEASE_NOTES_URL#$ANCHOR>"
    echo
    if [ -n "$FROM" ]; then
      echo "## Build"
      echo
      echo "Built from the same commit as the tested beta [$FROM](https://github.com/$REPOSITORY/releases/tag/$FROM), with the"
      echo "version $IMAGE_TAG: the build is reproducible except for the version."
      echo
    fi
    echo "## Container image"
    echo
    echo '```'
    echo "$IMAGE:$IMAGE_TAG"
    echo "$IMAGE@$DIGEST"
    echo '```'
    echo
    echo "## Verify the download"
    echo
    echo "\`SHA256SUMS.txt\` lists the SHA-256 of every file of this release; \`SHA256SUMS.txt.sigstore.json\` is its keyless Sigstore"
    echo "signature by the Release pipeline of $REPOSITORY, and the image is signed by digest. Step by step for Windows, macOS and"
    echo "Linux: [Verify a download](https://github.com/$REPOSITORY/blob/v$IMAGE_TAG/docs/VERIFY-DOWNLOAD.md)."
    echo
    echo '```bash'
    echo "sha256sum -c SHA256SUMS.txt --ignore-missing"
    echo "cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \\"
    echo "  --certificate-identity-regexp '$IDENTITY' \\"
    echo "  --certificate-oidc-issuer $ISSUER"
    echo "cosign verify $IMAGE@$DIGEST \\"
    echo "  --certificate-identity-regexp '$IDENTITY' \\"
    echo "  --certificate-oidc-issuer $ISSUER"
    echo "gh attestation verify <file> --repo $REPOSITORY"
    echo '```'
    ;;
  digest)
    IMAGE=${2:?image}
    FOUND=$(tr -d '\r' | grep -oE "(^|[^A-Za-z0-9./_-])${IMAGE//./\\.}@sha256:[0-9a-f]{64}" | grep -oE 'sha256:[0-9a-f]{64}' | sort -u || true)
    [ -n "$FOUND" ] || die "no digest of $IMAGE in the release body"
    [ "$(printf '%s\n' "$FOUND" | wc -l)" -eq 1 ] || die "more than one digest of $IMAGE in the release body"
    echo "$FOUND"
    ;;
  *) die "usage: release-body.sh body|digest ..." ;;
esac
