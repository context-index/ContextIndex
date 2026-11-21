#!/usr/bin/env bash
# The body of a GitHub release, and the image digest recorded in it.
#
#   scripts/release/release-body.sh body <notes-file> <image> <image-tag> <digest> <repository> [promoted-from-tag]
#       Prints the release notes (CHANGELOG section, highlights first), then - for a promotion - where the build comes from, then
#       the container image (tag and digest) and how to verify the assets.
#   scripts/release/release-body.sh digest <image> < body
#       Prints the digest of <image> recorded in a release body ("<image>@sha256:<64 hex>"); fails unless there is exactly one.
#       The promotion reads the digest of the tested beta image this way instead of trusting a tag that could have moved.
set -euo pipefail
die() { echo "error: $*" >&2; exit 1; }
case "${1:-}" in
  body)
    NOTES=${2:?notes file}; IMAGE=${3:?image}; IMAGE_TAG=${4:?image tag}; DIGEST=${5:?digest}; REPOSITORY=${6:?repository}
    FROM=${7:-}
    [[ "$DIGEST" =~ ^sha256:[0-9a-f]{64}$ ]] || die "invalid digest '$DIGEST'"
    cat "$NOTES"
    echo
    if [ -n "$FROM" ]; then
      echo "## Build"
      echo
      echo "This release is [$FROM](https://github.com/$REPOSITORY/releases/tag/$FROM), promoted without rebuilding: the same commit,"
      echo "the same archives (renamed to this version, byte-identical) and the same container image digest. The programs therefore"
      echo "report the version ${FROM#v}."
      echo
    fi
    echo "## Container image"
    echo
    echo '```'
    echo "$IMAGE:$IMAGE_TAG"
    echo "$IMAGE@$DIGEST"
    echo '```'
    echo
    echo "Verify: \`sha256sum -c SHA256SUMS\`, \`gh attestation verify <file> --repo $REPOSITORY\`,"
    echo "\`cosign verify $IMAGE@$DIGEST --certificate-identity-regexp '^https://github.com/$REPOSITORY/' --certificate-oidc-issuer https://token.actions.githubusercontent.com\`."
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
