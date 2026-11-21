#!/usr/bin/env bash
# Pushes an already-built container image under one or more tags without rebuilding it, and proves that every tag points at the
# expected digest (the multi-arch index that was tested). Uses skopeo; the registry login comes from the Docker config
# (docker/login-action), never from the command line.
#
#   scripts/release/push-image.sh digest <source>
#       Prints the digest of the image index at <source> (oci-archive:<file> or docker://<image>@<digest> / :<tag>).
#   scripts/release/push-image.sh push <source> <image> <expected-digest> <tag>...
#       Copies <source> to <image>:<tag> for each tag (all platforms and attestation manifests, digests preserved) and fails
#       unless the source and every pushed tag have <expected-digest>.
set -euo pipefail
die() { echo "error: $*" >&2; exit 1; }
if [ -z "${REGISTRY_AUTH_FILE:-}" ] && [ -f "${DOCKER_CONFIG:-$HOME/.docker}/config.json" ]; then
  export REGISTRY_AUTH_FILE="${DOCKER_CONFIG:-$HOME/.docker}/config.json"
fi
TMP=$(mktemp -d); trap 'rm -rf "$TMP"' EXIT
digest_of() {
  skopeo inspect --raw --retry-times 3 "$1" > "$TMP/manifest" || die "cannot read the manifest of $1"
  skopeo manifest-digest "$TMP/manifest"
}
case "${1:-}" in
  digest)
    digest_of "${2:?source}"
    ;;
  push)
    SOURCE=${2:?source}; IMAGE=${3:?image}; EXPECTED=${4:?expected digest}; shift 4
    [ "$#" -gt 0 ] || die "no tag given"
    [[ "$EXPECTED" =~ ^sha256:[0-9a-f]{64}$ ]] || die "invalid digest '$EXPECTED'"
    [ "$(digest_of "$SOURCE")" = "$EXPECTED" ] || die "$SOURCE is not the tested image $EXPECTED"
    for tag in "$@"; do
      [[ "$tag" =~ ^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$ ]] || die "invalid image tag '$tag'"
      skopeo copy --all --preserve-digests --retry-times 3 "$SOURCE" "docker://$IMAGE:$tag"
      GOT=$(digest_of "docker://$IMAGE:$tag")
      [ "$GOT" = "$EXPECTED" ] || die "$IMAGE:$tag has $GOT, expected $EXPECTED"
      echo "$IMAGE:$tag -> $EXPECTED"
    done
    ;;
  *) die "usage: push-image.sh digest|push ..." ;;
esac
