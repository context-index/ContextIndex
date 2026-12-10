#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Verifies the owner's signature of a release's SHA256SUMS.txt (SHA256SUMS.txt.sig, docs: installation/verify-download).
#
# After a release is published, the owner signs its SHA256SUMS.txt offline with the release signing key (ECDSA P-256 over SHA-256,
# DER encoded signature). The release pipeline never has that key. The public key is keys/release-signing.pem; its SPKI SHA-256 is
# pinned below, so a changed key file is refused.
#
#   scripts/release/verify-owner-signature.sh [SHA256SUMS.txt] [--sig <file>] [--key <public key PEM>] [--fingerprint <spki sha256>]
#       Defaults: ./SHA256SUMS.txt, <file>.sig, keys/release-signing.pem of this checkout, the pinned fingerprint.
#       Then check the files themselves: sha256sum -c SHA256SUMS.txt --ignore-missing
# Needs openssl (OpenSSL or LibreSSL) and sha256sum or shasum.
set -euo pipefail
PINNED=8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
die() { echo "error: $*" >&2; exit 1; }
SUMS=SHA256SUMS.txt; SIG=; KEY="$(cd "$(dirname "$0")/../.." && pwd)/keys/release-signing.pem"; EXPECT=$PINNED
while [ $# -gt 0 ]; do
  case "$1" in
    --sig) SIG=${2:?--sig <file>}; shift 2 ;;
    --key) KEY=${2:?--key <file>}; shift 2 ;;
    --fingerprint) EXPECT=${2:?--fingerprint <hex>}; shift 2 ;;
    -h|--help) sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    -*) die "unknown option $1" ;;
    *) SUMS=$1; shift ;;
  esac
done
SIG=${SIG:-$SUMS.sig}
command -v openssl >/dev/null || die "openssl not found"
for f in "$SUMS" "$SIG" "$KEY"; do [ -f "$f" ] || die "missing file: $f"; done
[[ "$EXPECT" =~ ^[0-9a-f]{64}$ ]] || die "invalid fingerprint '$EXPECT' (64 lowercase hex digits)"
sha256() { if command -v sha256sum >/dev/null; then sha256sum; else shasum -a 256; fi | cut -d' ' -f1; }
ACTUAL=$(openssl pkey -pubin -in "$KEY" -outform DER 2>/dev/null | sha256) || die "not a public key: $KEY"
[ "$ACTUAL" = "$EXPECT" ] || die "the public key $KEY has the fingerprint $ACTUAL, expected $EXPECT"
openssl dgst -sha256 -verify "$KEY" -signature "$SIG" "$SUMS" >/dev/null 2>&1 \
  || die "BAD SIGNATURE: $SIG is not the owner's signature of $SUMS - do not use the files it lists"
echo "owner signature OK: $SUMS (release signing key, SPKI SHA-256 $ACTUAL)"
