#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# The body of a GitHub release, and the image digest recorded in it.
#
#   scripts/release/release-body.sh body <notes-file> <image> <image-tag> <digest> <repository> [promoted-from-tag]
#       Prints the release notes (CHANGELOG section: highlights first, then the downloads per platform with direct links), then - for a promotion - which
#       beta's commit it was built from, then the container image (tag and digest) and how to verify the assets and the image
#       (checksums, the cosign signatures with the exact signing identity, the owner's signature SHA256SUMS.txt.sig, build provenance).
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
    OWNER_KEY=$(grep -m1 -oE '^PINNED=[0-9a-f]{64}$' "$(dirname "$0")/verify-owner-signature.sh" | cut -d= -f2 || true)
    [ -n "$OWNER_KEY" ] || die "no pinned owner key fingerprint in verify-owner-signature.sh"
    ISSUER=https://token.actions.githubusercontent.com
    FILES=https://github.com/$REPOSITORY/releases/download/v$IMAGE_TAG
    # GitHub accepts 125,000 characters. Reserve space for the verification and promotion footer.
    TEXT=$(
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
    )
    # The downloads table goes right after the highlights (the first thing the in-app release notes show), else on top: the
    # asset list of a release is one long flat list and the full notes are long.
    CUT=$(awk '/^### Highlights[[:space:]]*$/ { h = 1; next } h && /^### / { print NR; exit }' <<<"$TEXT")
    if [ -n "$CUT" ]; then
      head -n "$((CUT - 1))" <<<"$TEXT"
    elif grep -q '^### Highlights' <<<"$TEXT"; then
      printf '%s\n\n' "$TEXT"
    fi
    # The platforms of the archives (scripts/release/check-checksums.py, RIDS and AGENT_RIDS) and their limits (docs:
    # getting-started/system-requirements#windows-arm64-and-intel-macs).
    echo "### Downloads"
    echo
    echo "| Platform | Server and CLI | Client agent |"
    echo "|---|---|---|"
    echo "| Windows x64 | [\`.msi\`]($FILES/contextindex-$IMAGE_TAG-win-x64.msi) · [\`.zip\`]($FILES/contextindex-$IMAGE_TAG-win-x64.zip) | [\`.msi\`]($FILES/contextindex-agent-$IMAGE_TAG-win-x64.msi) · [\`.zip\`]($FILES/contextindex-agent-$IMAGE_TAG-win-x64.zip) |"
    echo "| Windows ARM64 ¹ | [\`.msi\`]($FILES/contextindex-$IMAGE_TAG-win-arm64.msi) · [\`.zip\`]($FILES/contextindex-$IMAGE_TAG-win-arm64.zip) | [\`.msi\`]($FILES/contextindex-agent-$IMAGE_TAG-win-arm64.msi) · [\`.zip\`]($FILES/contextindex-agent-$IMAGE_TAG-win-arm64.zip) |"
    echo "| macOS, Apple Silicon | [\`.pkg\`]($FILES/contextindex-$IMAGE_TAG-osx-arm64.pkg) · [\`.tar.gz\`]($FILES/contextindex-$IMAGE_TAG-osx-arm64.tar.gz) | [\`.pkg\`]($FILES/contextindex-agent-$IMAGE_TAG-osx-arm64.pkg) · [\`.tar.gz\`]($FILES/contextindex-agent-$IMAGE_TAG-osx-arm64.tar.gz) |"
    echo "| macOS, Intel ² | not available | [\`.pkg\`]($FILES/contextindex-agent-$IMAGE_TAG-osx-x64.pkg) · [\`.tar.gz\`]($FILES/contextindex-agent-$IMAGE_TAG-osx-x64.tar.gz) |"
    echo "| Linux x64 | [\`.deb\`]($FILES/contextindex-$IMAGE_TAG-linux-x64.deb) · [\`.rpm\`]($FILES/contextindex-$IMAGE_TAG-linux-x64.rpm) · [\`.tar.gz\`]($FILES/contextindex-$IMAGE_TAG-linux-x64.tar.gz) | [\`.deb\`]($FILES/contextindex-agent-$IMAGE_TAG-linux-x64.deb) · [\`.rpm\`]($FILES/contextindex-agent-$IMAGE_TAG-linux-x64.rpm) · [\`.tar.gz\`]($FILES/contextindex-agent-$IMAGE_TAG-linux-x64.tar.gz) |"
    echo "| Linux ARM64 | [\`.deb\`]($FILES/contextindex-$IMAGE_TAG-linux-arm64.deb) · [\`.rpm\`]($FILES/contextindex-$IMAGE_TAG-linux-arm64.rpm) · [\`.tar.gz\`]($FILES/contextindex-$IMAGE_TAG-linux-arm64.tar.gz) | [\`.deb\`]($FILES/contextindex-agent-$IMAGE_TAG-linux-arm64.deb) · [\`.rpm\`]($FILES/contextindex-agent-$IMAGE_TAG-linux-arm64.rpm) · [\`.tar.gz\`]($FILES/contextindex-agent-$IMAGE_TAG-linux-arm64.tar.gz) |"
    echo "| Docker with PostgreSQL (one start file) | [\`.zip\`]($FILES/contextindex-$IMAGE_TAG-docker.zip) | — |"
    echo "| .NET tools (.NET 11 SDK) | [\`.nupkg\`]($FILES/ContextIndex.Cli.$IMAGE_TAG.nupkg) and one package per platform | [\`.nupkg\`]($FILES/ContextIndex.Agent.$IMAGE_TAG.nupkg) and one package per platform |"
    echo
    echo "¹ Embeddings use DirectML (GPU) as on Windows x64; the local AI chat runs on the CPU only (llama.cpp has no Vulkan build for ARM64)."
    echo "² Intel Macs get only the client agent: ONNX Runtime has no Intel Mac build after 1.23.2, so the server does not run there."
    echo "[System requirements](https://docs.contextindex.ch/docs/getting-started/system-requirements#windows-arm64-and-intel-macs)."
    echo
    if [ -n "$CUT" ]; then
      tail -n "+$CUT" <<<"$TEXT"
    elif ! grep -q '^### Highlights' <<<"$TEXT"; then
      printf '%s\n' "$TEXT"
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
    # The NVIDIA variant has its own digest (signed and attested like this one); only the main image's digest is recorded above.
    echo "NVIDIA GPU (\`linux/amd64\`; the start files choose it by themselves): \`$IMAGE:$IMAGE_TAG-gpu-nvidia\`"
    echo
    # Collapsed how-tos (owner 2026-12-10): pulling and running on every operating system and Docker version.
    echo "<details><summary>Pull the image (Linux, macOS, Windows; Docker and Podman)</summary>"
    echo
    echo "The image is multi-architecture (\`linux/amd64\`, \`linux/arm64\`): Docker picks the right one by itself, also on Apple Silicon."
    echo "Any Docker that handles multi-architecture images works: Docker Engine 20.10 or newer on Linux, Docker Desktop 4 or newer on"
    echo "Windows (Linux containers, WSL 2 backend) and macOS, or Podman 4 or newer."
    echo
    echo '```bash'
    echo "docker pull $IMAGE:$IMAGE_TAG"
    echo "# the exact build, independent of the tag:"
    echo "docker pull $IMAGE@$DIGEST"
    echo "# Podman:"
    echo "podman pull $IMAGE:$IMAGE_TAG"
    echo "# force an architecture (e.g. amd64 emulation on an arm64 machine):"
    echo "docker pull --platform linux/amd64 $IMAGE:$IMAGE_TAG"
    echo '```'
    echo
    echo "</details>"
    echo
    echo "<details><summary>Run it (one command; Linux/macOS shell and Windows PowerShell)</summary>"
    echo
    echo "Linux and macOS (bash/zsh):"
    echo
    echo '```bash'
    echo "docker run -d --name contextindex --restart unless-stopped \\"
    echo "  -p 127.0.0.1:5184:8080 \\"
    echo "  -v contextindex-data:/data \\"
    echo "  -v \"\$HOME/src/shop:/sources/shop:ro\" \\"
    echo "  $IMAGE:$IMAGE_TAG"
    echo "docker logs contextindex   # the one-time setup token for http://127.0.0.1:5184"
    echo '```'
    echo
    echo "Windows (PowerShell, Docker Desktop):"
    echo
    echo '```powershell'
    echo "docker run -d --name contextindex --restart unless-stopped \`"
    echo "  -p 127.0.0.1:5184:8080 \`"
    echo "  -v contextindex-data:/data \`"
    echo "  -v \"C:\\src\\shop:/sources/shop:ro\" \`"
    echo "  $IMAGE:$IMAGE_TAG"
    echo "docker logs contextindex"
    echo '```'
    echo
    echo "For daily use, the Compose files of the release (\`compose.release.yaml\`, with PostgreSQL: \`compose.release.postgres.yaml\`) keep the"
    echo "version in \`.env\` and harden the container (the commands use \`docker compose\`, Compose v2)."
    echo "With PostgreSQL, \`contextindex-$IMAGE_TAG-docker.zip\` does it for you: extract it and run \`start-contextindex.ps1\` (Windows)"
    echo "or \`sh start-contextindex.sh\` (Linux, macOS)."
    echo "Step by step: [Docker and Docker Compose](https://docs.contextindex.ch/docs/installation/docker)."
    echo
    echo "</details>"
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
    echo
    echo "\`SHA256SUMS.txt.sig\` is the owner's own signature of \`SHA256SUMS.txt\`, added offline shortly after the release is published"
    echo "(ECDSA P-256, SHA-256; public key [keys/release-signing.pub](https://github.com/$REPOSITORY/blob/v$IMAGE_TAG/keys/release-signing.pub),"
    echo "SPKI SHA-256 \`$OWNER_KEY\`). The release pipeline has no access to this key."
    echo
    echo '```bash'
    echo "curl -fsSL -o release-signing.pem https://raw.githubusercontent.com/$REPOSITORY/v$IMAGE_TAG/keys/release-signing.pub"
    echo "openssl pkey -pubin -in release-signing.pem -outform DER | sha256sum   # $OWNER_KEY"
    echo "openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt   # Verified OK"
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
