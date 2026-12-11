# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# RPM package of ContextIndex (Fedora, RHEL and their rebuilds; x86_64 and aarch64). Built by scripts/release/package-rpm.sh from a
# self-contained release archive (scripts/release/build-artifact.sh); nothing is compiled here. Macros the script defines:
#   ci_version  the RPM version (X.Y.Z, or X.Y.Z~pre for a pre-release: 0.9.0~beta.1 sorts before 0.9.0)
#   ci_stage    the extracted archive (web/, cli/, contrib/, benchmark/, VERSION, LICENSE.md ...)
# Layout: the archive contents unchanged in /opt/contextindex (a plain archive installation, see InstallationLayout), the marker
# /opt/contextindex/install-source ("rpm") next to VERSION, and the command /usr/bin/contextindex -> /opt/contextindex/cli/contextindex.
# The systemd service is created by "contextindex service install" (user contextindex, /etc/systemd/system/contextindex.service, data
# directory /var/lib/contextindex), not shipped as a file; the data directory and the user are never removed by the package.

# Self-contained .NET binaries: no stripping, no debuginfo, no build-id links, no automatic dependencies (the bundled native libraries
# would turn into wrong Provides and into Requires on optional libraries such as CUDA); the real runtime dependencies are listed below.
%global debug_package %{nil}
%global __os_install_post %{nil}
%global _build_id_links none
AutoReqProv: no

Name:           contextindex
Version:        %{ci_version}
Release:        1
Summary:        Self-hosted knowledge engine with web UI, HTTP API and MCP server
License:        LicenseRef-ContextIndex-SAL-1.1
URL:            https://github.com/context-index/ContextIndex

# The .NET runtime (glibc, libstdc++, libgcc_s), globalization (ICU, loaded at run time) and TLS (OpenSSL, loaded at run time).
Requires:       glibc
Requires:       libgcc
Requires:       libstdc++
Requires:       libicu
Requires:       openssl-libs
# GPU acceleration of the AI chat (Vulkan, loaded at run time); without it the chat runs on the CPU.
Recommends:     vulkan-loader
# The scriptlets: useradd, install, getent and systemctl.
Requires(post): shadow-utils
Requires(post): coreutils
Requires(post): systemd
Requires(preun): systemd
Requires(posttrans): systemd

%description
ContextIndex indexes source code and documents and serves them to people and AI
assistants: a web UI, an HTTP API and a Model Context Protocol (MCP) server.
The package installs the self-contained release into /opt/contextindex, the
command contextindex, and registers the web host as the systemd service
contextindex (user contextindex, data directory /var/lib/contextindex).

%prep

%build

%install
mkdir -p %{buildroot}/opt/contextindex %{buildroot}%{_bindir}
cp -a %{ci_stage}/. %{buildroot}/opt/contextindex/
echo rpm > %{buildroot}/opt/contextindex/install-source
# Standard modes (the published files are 0744): folders 0755, ELF files and scripts 0755, everything else 0644.
cd %{buildroot}/opt/contextindex
find . -type d -exec chmod 0755 {} +
find . -type f -exec chmod 0644 {} +
find . -type f -exec sh -c 'for f; do case "$(head -c 4 "$f" | od -An -c | tr -d " ")" in 177ELF|\#!*) chmod 0755 "$f" ;; esac; done' sh {} +
# web/ and cli/ are both self-contained and share most of the runtime: identical files become hard links (about 300 MB less on disk).
hardlink -c .
cd -
ln -s ../../opt/contextindex/cli/contextindex %{buildroot}%{_bindir}/contextindex

%post
# First installation: create the user, the data directory and the unit, enable and start the service. Never fails the transaction
# (no running systemd, for example in an image build, or a unit that already exists): the message says what to do instead.
if [ "$1" -eq 1 ]; then
  /opt/contextindex/cli/contextindex service install --web /opt/contextindex/web/ContextIndex.Web \
    || echo "contextindex: the service was not registered (see above); register it later with: sudo contextindex service install" >&2
else
  # Upgrade: restart the service once the transaction has replaced every file (posttrans).
  mkdir -p /var/lib/rpm-state/contextindex && touch /var/lib/rpm-state/contextindex/restart
fi
:

%posttrans
if [ -e /var/lib/rpm-state/contextindex/restart ]; then
  rm -f /var/lib/rpm-state/contextindex/restart
  systemctl try-restart contextindex.service || :
fi
:

%preun
# Final removal only (not on upgrade): stop, disable and remove the unit. The user and /var/lib/contextindex are kept.
if [ "$1" -eq 0 ]; then
  /opt/contextindex/cli/contextindex service uninstall \
    || echo "contextindex: the service could not be removed (see above); remove it with: systemctl disable --now contextindex" >&2
fi
:

%files
%defattr(-,root,root,-)
%dir /opt/contextindex
/opt/contextindex/web
/opt/contextindex/cli
/opt/contextindex/contrib
/opt/contextindex/benchmark
/opt/contextindex/VERSION
/opt/contextindex/install-source
%license /opt/contextindex/LICENSE.md
%license /opt/contextindex/THIRD-PARTY-NOTICES.md
%doc /opt/contextindex/README.md
%doc /opt/contextindex/CHANGELOG.md
%{_bindir}/contextindex
