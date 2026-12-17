#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Tests a client agent package (scripts/release/package-agent-deb.sh or package-agent-rpm.sh) in a container with systemd and a signed-in
# user (lingering, so the user's systemd manager runs):
#   install   the executable runs (--version, status, list: the bundled SQLite library loads), no shared library is missing, the user
#             unit is installed and enabled for every user (and runs for the user once the agent has "run --background"), the machine
#             configuration is a conffile every user's agent reads
#   upgrade   an administrator's "systemctl --global disable" and the machine configuration are kept
#   removal   executable and unit gone, the unit no longer enabled, every user's data kept (and the machine configuration: deb keeps the
#             conffile, rpm saves it as agent.json.rpmsave)
#   reinstall the unit is enabled again; deb: purge deletes the machine configuration, never the users' data
# Needs Docker and a host where privileged containers can run systemd (GitHub's Ubuntu runners).
# Usage: scripts/release/test-agent-linux.sh <package.deb|package.rpm> <newer package> <base image, e.g. debian:12 or fedora:latest>
set -euo pipefail
PACKAGE=${1:?package}; NEWER=${2:?newer package}; IMAGE=${3:?base image}
case "$PACKAGE" in *.deb) KIND=deb ;; *.rpm) KIND=rpm ;; *) echo "error: $PACKAGE is neither .deb nor .rpm" >&2; exit 1 ;; esac
NAME=contextindex-agent-test-$$
UNIT=contextindex-agent.service
PKGS=$(mktemp -d)
cp "$PACKAGE" "$PKGS/old.$KIND"; cp "$NEWER" "$PKGS/new.$KIND"
cleanup() {
  status=$?
  if [ "$status" -ne 0 ]; then
    echo "::group::journal ($IMAGE)"; docker exec "$NAME" journalctl --no-pager -n 200 || true; echo "::endgroup::"
  fi
  docker rm -f "$NAME" >/dev/null 2>&1 || true; rm -rf "$PKGS"
}
trap cleanup EXIT
x() { docker exec "$NAME" "$@"; }
alice() { docker exec -u alice -e HOME=/home/alice -e XDG_RUNTIME_DIR=/run/user/1100 "$NAME" "$@"; }
# alice's user manager, asked as alice over its own socket ($XDG_RUNTIME_DIR/systemd/private). Not "systemctl --user -M alice@":
# that goes through systemd-run and a PAM session, which Fedora's PAM stack refuses in a container ("Transport endpoint is not connected").
user_unit_active() { alice systemctl --user is-active "$@" $UNIT; }
step() { echo "== $IMAGE: $*"; }
fail() { echo "error ($IMAGE): $*" >&2; exit 1; }
installed_version() {
  if [ "$KIND" = deb ]; then x dpkg-query -W -f='${Version}' contextindex-agent; else x rpm -q --qf '%{VERSION}-%{RELEASE}' contextindex-agent; fi
}
enabled() { [ "$(x systemctl --global is-enabled "$UNIT" 2>/dev/null || true)" = enabled ]; }
case "$KIND" in
  deb) install_old="apt-get install -y /pkgs/old.deb"; upgrade="apt-get install -y /pkgs/new.deb"; remove="apt-get remove -y contextindex-agent"
       reinstall="apt-get install -y /pkgs/new.deb"
       setup="apt-get update -qq && DEBIAN_FRONTEND=noninteractive apt-get install -y -qq systemd systemd-sysv dbus procps >/dev/null && apt-get clean" ;;
  rpm) install_old="dnf install -y /pkgs/old.rpm"; upgrade="dnf upgrade -y /pkgs/new.rpm"; remove="dnf remove -y contextindex-agent"
       reinstall="dnf install -y /pkgs/new.rpm"
       # RHEL-family images ship /etc/shadow with mode 0000 (root reads it through CAP_DAC_OVERRIDE). Newer Ubuntu hosts (the arm64
       # runner) confine unix_chkpwd with an AppArmor profile that denies that capability even in a privileged container, so PAM
       # fails to start the user manager (user@.service, status 224/PAM). 0400 lets root read it without the capability.
       setup="dnf install -y -q systemd dbus procps-ng findutils shadow-utils glibc-common >/dev/null && dnf clean all && chmod 0400 /etc/shadow" ;;
esac

docker build -q -t "$NAME" - <<EOF
FROM $IMAGE
RUN $setup
RUN useradd --create-home --uid 1100 alice
CMD ["/sbin/init"]
EOF
docker run -d --name "$NAME" --privileged --cgroupns=host -v /sys/fs/cgroup:/sys/fs/cgroup:rw --tmpfs /run --tmpfs /tmp \
  -v "$PKGS:/pkgs:ro" "$NAME" >/dev/null
for _ in $(seq 60); do state=$(x systemctl is-system-running 2>/dev/null || true); case "$state" in running|degraded) break ;; esac; sleep 1; done
x grep PRETTY_NAME /etc/os-release
# alice is "signed in": lingering starts her systemd user manager, as a desktop or SSH session would.
# Some base images (AlmaLinux) ship systemd-logind masked or not started in a container.
x systemctl unmask systemd-logind.service >/dev/null 2>&1 || true
x systemctl start systemd-logind.service || true
LOGIND=1
PAM_REFUSED=0 # 1: the package scripts cannot reach a user manager here (see "the user unit runs for the signed-in user")
if ! x loginctl enable-linger alice; then
  LOGIND=0
  x journalctl -u systemd-logind --no-pager -n 30 || true
  # Without logind the user manager is started directly; the package scripts then find no signed-in user (they only enable the unit).
  echo "::notice::$IMAGE: systemd-logind is not available in this container; alice's user manager is started without it"
  x sh -c 'mkdir -p /var/lib/systemd/linger && touch /var/lib/systemd/linger/alice && systemctl start user@1100.service'
fi
for _ in $(seq 30); do x systemctl is-active -q user@1100.service && break; sleep 1; done
x systemctl is-active user@1100.service

step "install"
x sh -c "$install_old"
version=$(x contextindex-agent --version); echo "$version"
case "$version" in "contextindex-agent "*) ;; *) fail "unexpected version line: $version" ;; esac
[ "$(x readlink -f /usr/bin/contextindex-agent)" = /usr/bin/contextindex-agent ] || fail "/usr/bin/contextindex-agent is not the executable"
missing=$(x sh -c 'ldd /usr/bin/contextindex-agent | grep "not found" || true')
[ -z "$missing" ] || fail "shared libraries missing: $missing"
x test -f /usr/lib/systemd/user/$UNIT
x grep -qx 'ExecStart=/usr/bin/contextindex-agent run --background' /usr/lib/systemd/user/$UNIT
enabled || fail "the user unit is not enabled for every user"
x test -f /etc/contextindex-agent/agent.json
x grep -qx 'Exec=/usr/bin/contextindex-agent tray' /etc/xdg/autostart/contextindex-agent-tray.desktop
# Without a desktop the tray says so and exits with 1.
set +e; alice contextindex-agent tray; tray_code=$?; set -e
[ "$tray_code" -eq 1 ] || fail "tray without a desktop exited with $tray_code"
# Not enrolled: status says so and exits with 1; list opens the state database (the bundled SQLite library is extracted and loads).
set +e; status_json=$(alice contextindex-agent status --json); status_code=$?; set -e
echo "status: $status_json (exit code $status_code)"
[ "$status_code" -eq 1 ] && echo "$status_json" | grep -q '"enrolled": *false' || fail "status of a computer that is not enrolled"
alice contextindex-agent list
# The machine configuration (fleet tools write it as root) is read by every user's agent; the shipped file has comments only.
x contextindex-agent configure --scope machine --server https://fleet.example.org
alice contextindex-agent configure --json | tee "$PKGS/configure.json" >/dev/null
grep -q '"https://fleet.example.org"' "$PKGS/configure.json" || fail "the user's agent does not read the machine configuration"
grep -A1 '"server"' "$PKGS/configure.json" | head -3
# Every user's data: the user configuration and the state directory.
alice contextindex-agent configure --scope user --device-name alice-laptop >/dev/null
alice sh -c 'mkdir -p ~/.local/state/contextindex-agent && echo kept > ~/.local/state/contextindex-agent/ci-sentinel'
if [ "$LOGIND" = 1 ] && x sh -c '/usr/bin/contextindex-agent run --help 2>&1 | grep -q -- --background'; then
  step "the user unit runs for the signed-in user"
  for _ in $(seq 30); do user_unit_active -q && break; sleep 1; done
  # The package starts the unit for signed-in users with "systemctl --user -M <user>@", which needs a PAM session. Fedora's PAM stack
  # refuses it in this container (journal: "Failed to set up PAM session"; Debian and Ubuntu allow it, and so does a real system).
  # Then the unit is only enabled here: start it as alice to check that the unit and "run --background" work.
  if ! user_unit_active -q && x sh -c 'journalctl --no-pager -q | grep -q "Failed to set up PAM session"'; then
    PAM_REFUSED=1
    echo "::notice::$IMAGE: the package could not reach alice's user manager (PAM refused in the container); starting the unit as alice"
    alice systemctl --user start $UNIT
    for _ in $(seq 30); do user_unit_active -q && break; sleep 1; done
  fi
  user_unit_active
else
  echo "::notice::$IMAGE: 'run --background' (P2-01 autostart) is not in this build; the unit is installed and enabled but not started here"
fi

step "upgrade (an administrator's global disable and the machine configuration are kept)"
x systemctl --global disable $UNIT
before=$(installed_version)
x sh -c "$upgrade"
after=$(installed_version)
echo "package version $before -> $after"
[ "$before" != "$after" ] || fail "the upgrade did not install the newer package (version order?)"
if enabled; then fail "the upgrade enabled the unit again after the administrator disabled it"; fi
x grep -q fleet.example.org /etc/contextindex-agent/agent.json || fail "the upgrade replaced the machine configuration"
x systemctl --global enable $UNIT

step "remove (every user's data kept)"
x sh -c "$remove"
if x test -e /usr/bin/contextindex-agent; then fail "/usr/bin/contextindex-agent is still installed"; fi
if x test -e /usr/lib/systemd/user/$UNIT; then fail "the user unit is still installed"; fi
if x test -e /etc/systemd/user/default.target.wants/$UNIT; then fail "the unit is still enabled for every user"; fi
if user_unit_active -q; then
  # The package stops the running instances with "systemctl --user -M <user>@" as well; checked on the images that allow it.
  [ "$PAM_REFUSED" = 1 ] || fail "the agent still runs for alice"
  echo "::notice::$IMAGE: the package could not stop alice's instance (PAM refused in the container); stopped as alice"
  alice systemctl --user stop $UNIT
fi
alice test -f /home/alice/.config/contextindex-agent/agent.json
[ "$(alice cat /home/alice/.local/state/contextindex-agent/ci-sentinel)" = kept ] || fail "the user's state was touched"
case "$KIND" in
  deb) x grep -q fleet.example.org /etc/contextindex-agent/agent.json || fail "remove deleted the machine configuration (only purge may)" ;;
  rpm) x grep -q fleet.example.org /etc/contextindex-agent/agent.json.rpmsave || fail "the changed machine configuration was not saved as agent.json.rpmsave" ;;
esac

step "reinstall (the unit is enabled again)"
x sh -c "$reinstall"
enabled || fail "the reinstalled unit is not enabled for every user"
x contextindex-agent --version
if [ "$KIND" = deb ]; then
  step "purge (machine configuration deleted, every user's data kept)"
  x apt-get purge -y contextindex-agent
  if x test -e /etc/contextindex-agent; then fail "purge left /etc/contextindex-agent"; fi
  if x test -e /var/lib/contextindex-agent; then fail "purge left /var/lib/contextindex-agent"; fi
  [ "$(alice cat /home/alice/.local/state/contextindex-agent/ci-sentinel)" = kept ] || fail "purge touched the user's state"
  alice test -f /home/alice/.config/contextindex-agent/agent.json
fi
step "passed"
