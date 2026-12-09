#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# Tests the RPM package (scripts/release/package-rpm.sh) in a container with systemd: install (service registered, active, /health
# answers), upgrade to a newer package (service restarted), removal (service, unit and files gone; user and data kept), reinstall on
# the kept data. Needs Docker and a host where privileged containers can run systemd (GitHub's Ubuntu runners).
# Usage: scripts/release/test-rpm.sh <package.rpm> <newer-package.rpm> <base image, e.g. fedora:latest or almalinux:9>
set -euo pipefail
RPM=${1:?package}; NEWER=${2:?newer package}; IMAGE=${3:?base image}
NAME=contextindex-rpm-test-$$
PKGS=$(mktemp -d)
cp "$RPM" "$PKGS/old.rpm"; cp "$NEWER" "$PKGS/new.rpm"
NEWER_NVR=$(rpm -qp --qf '%{NAME}-%{VERSION}-%{RELEASE}' "$NEWER")
cleanup() {
  status=$?
  if [ "$status" -ne 0 ]; then
    echo "::group::service log ($IMAGE)"; docker exec "$NAME" journalctl -u contextindex --no-pager -n 200 || true; echo "::endgroup::"
  fi
  docker rm -f "$NAME" >/dev/null 2>&1 || true; rm -rf "$PKGS"
}
trap cleanup EXIT
x() { docker exec "$NAME" "$@"; }
step() { echo "== $IMAGE: $*"; }
healthy() {
  for _ in $(seq 60); do x curl -fsS http://127.0.0.1:5184/health && { echo; return 0; }; sleep 2; done
  echo "error: /health did not answer" >&2; return 1
}

docker build -t "$NAME" - <<EOF
FROM $IMAGE
RUN dnf install -y systemd findutils && dnf clean all
CMD ["/sbin/init"]
EOF
docker run -d --name "$NAME" --privileged --cgroupns=host -v /sys/fs/cgroup:/sys/fs/cgroup:rw --tmpfs /run --tmpfs /tmp \
  -v "$PKGS:/pkgs:ro" "$NAME" >/dev/null
for _ in $(seq 60); do state=$(x systemctl is-system-running 2>/dev/null || true); case "$state" in running|degraded) break ;; esac; sleep 1; done
x grep PRETTY_NAME /etc/os-release
# A test run never sends usage statistics (the drop-in applies to the unit the package creates).
x mkdir -p /etc/systemd/system/contextindex.service.d
x sh -c 'printf "[Service]\nEnvironment=ContextIndex__UsageStatistics__Endpoint=off\n" > /etc/systemd/system/contextindex.service.d/test.conf'

step "install"
x dnf install -y /pkgs/old.rpm
x contextindex --version
[ "$(x cat /opt/contextindex/install-source)" = rpm ]
x systemctl is-enabled contextindex
x systemctl is-active contextindex
healthy
step "libraries the package does not bring (informational; CUDA libraries come with the optional NVIDIA pack)"
x sh -c 'find /opt/contextindex -type f \( -name "*.so*" -o -perm -u+x \) -exec ldd {} \; 2>/dev/null | grep "not found" | sort -u' || true

step "upgrade to $NEWER_NVR"
before=$(x systemctl show -p MainPID --value contextindex)
x dnf upgrade -y /pkgs/new.rpm
x rpm -q contextindex | grep -qF "$NEWER_NVR" || { echo "error: $NEWER_NVR was not installed (version order?)" >&2; exit 1; }
x systemctl is-active contextindex
after=$(x systemctl show -p MainPID --value contextindex)
[ "$before" != "$after" ] || { echo "error: the service was not restarted by the upgrade (main PID $before)" >&2; exit 1; }
healthy

step "remove"
[ -n "$(x ls -A /var/lib/contextindex)" ]
x dnf remove -y contextindex
if x test -e /etc/systemd/system/contextindex.service; then echo "error: the unit is still installed" >&2; exit 1; fi
if x systemctl is-active contextindex; then echo "error: the service still runs" >&2; exit 1; fi
if x test -e /usr/bin/contextindex; then echo "error: /usr/bin/contextindex is still there" >&2; exit 1; fi
x sh -c 'if [ -e /opt/contextindex ]; then echo "left in /opt/contextindex:"; find /opt/contextindex; exit 1; fi'
x id contextindex
[ -n "$(x ls -A /var/lib/contextindex)" ]

step "reinstall on the kept data"
x dnf install -y /pkgs/new.rpm
x systemctl is-active contextindex
healthy
step "passed"
