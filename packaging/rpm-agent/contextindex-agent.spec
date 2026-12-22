# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# RPM package of the ContextIndex client agent (Fedora, RHEL and their rebuilds; x86_64 and aarch64). Built by
# scripts/release/package-agent-rpm.sh from the agent's release archive (scripts/release/build-agent-artifact.sh); nothing is compiled
# here. Macros the script defines:
#   ci_version  the RPM version (X.Y.Z, or X.Y.Z~pre for a pre-release: 0.9.0~beta.1 sorts before 0.9.0)
#   ci_stage    the extracted archive (contextindex-agent, README.md, LICENSE.md, THIRD-PARTY-NOTICES.md, VERSION)
#   ci_root     the repository (packaging/agent-linux: the user unit and the machine configuration)
# Layout: /usr/bin/contextindex-agent, the systemd user unit /usr/lib/systemd/user/contextindex-agent.service (enabled for every user on
# the first installation), the tray icon's autostart entry /etc/xdg/autostart/contextindex-agent-tray.desktop and the machine
# configuration /etc/contextindex-agent/agent.json (both %config(noreplace): upgrades keep the administrator's changes). The users' data (enrollment, device token, state and logs in their home folders) is never touched.

# A self-contained .NET single-file executable: no stripping, no debuginfo, no build-id links, no automatic dependencies (the bundled
# runtime would turn into wrong Provides); the real runtime dependencies are listed below.
%global debug_package %{nil}
%global __os_install_post %{nil}
%global _build_id_links none
AutoReqProv: no

Name:           contextindex-agent
Version:        %{ci_version}
Release:        1
Summary:        ContextIndex client agent: syncs folders to a ContextIndex server
License:        LicenseRef-CISAL-1.1
URL:            https://github.com/context-index/ContextIndex

# The .NET runtime (glibc, libstdc++, libgcc_s), globalization (ICU, loaded at run time) and TLS (OpenSSL, loaded at run time).
Requires:       glibc
Requires:       libgcc
Requires:       libstdc++
Requires:       libicu
Requires:       openssl-libs
Requires:       ca-certificates
# The scriptlets: systemctl, loginctl and awk.
Requires(post): systemd
Requires(post): gawk
Requires(preun): systemd
Requires(preun): gawk
Requires(postun): systemd

%description
The client agent runs for each signed-in user and syncs the folders the user
chooses into personal projects on a ContextIndex server, which indexes them for
search, the AI chat and MCP. Only the owner can search a personal project.
The package installs the self-contained executable, the systemd user unit
contextindex-agent.service (enabled for every user) and the machine
configuration in /etc/contextindex-agent. Each user connects the
computer once with "contextindex-agent enroll".

%prep

%build

%install
install -D -m 0755 %{ci_stage}/contextindex-agent %{buildroot}%{_bindir}/contextindex-agent
install -D -m 0644 %{ci_root}/packaging/agent-linux/contextindex-agent.service %{buildroot}%{_prefix}/lib/systemd/user/contextindex-agent.service
install -D -m 0644 %{ci_root}/packaging/agent-linux/agent.json %{buildroot}%{_sysconfdir}/contextindex-agent/agent.json
install -D -m 0644 %{ci_root}/packaging/agent-linux/contextindex-agent-tray.desktop %{buildroot}%{_sysconfdir}/xdg/autostart/contextindex-agent-tray.desktop
install -D -m 0644 %{ci_stage}/LICENSE.md %{buildroot}%{_datadir}/licenses/%{name}/LICENSE.md
install -D -m 0644 %{ci_stage}/THIRD-PARTY-NOTICES.md %{buildroot}%{_datadir}/licenses/%{name}/THIRD-PARTY-NOTICES.md
install -D -m 0644 %{ci_stage}/README.md %{buildroot}%{_docdir}/%{name}/README.md

%post
# First installation (also after a removal): enable the user unit for every user (it starts at each user's next sign-in) and start it
# for the users signed in now. Upgrade: an administrator's "systemctl --global disable" is kept. Never fails the transaction.
if [ "$1" -eq 1 ]; then
  systemctl --global enable contextindex-agent.service \
    || echo "contextindex-agent: the user unit was not enabled; enable it later with: sudo systemctl --global enable contextindex-agent.service" >&2
  if [ -d /run/systemd/system ]; then
    for user in $(loginctl list-users --no-legend 2>/dev/null | awk '$1 >= 1000 { print $2 }'); do
      systemctl --user -M "$user@" daemon-reload 2>/dev/null || :
      systemctl --user -M "$user@" start contextindex-agent.service 2>/dev/null || :
    done
  fi
fi
:

%preun
# Final removal only (not on upgrade): stop the running instances and disable the unit for every user.
if [ "$1" -eq 0 ]; then
  if [ -d /run/systemd/system ]; then
    for user in $(loginctl list-users --no-legend 2>/dev/null | awk '$1 >= 1000 { print $2 }'); do
      systemctl --user -M "$user@" stop contextindex-agent.service 2>/dev/null || :
    done
  fi
  systemctl --global disable contextindex-agent.service >/dev/null 2>&1 || :
fi
:

%postun
# Upgrade: restart the running instances on the new executable.
if [ "$1" -ge 1 ] && [ -d /run/systemd/system ]; then
  for user in $(loginctl list-users --no-legend 2>/dev/null | awk '$1 >= 1000 { print $2 }'); do
    systemctl --user -M "$user@" daemon-reload 2>/dev/null || :
    systemctl --user -M "$user@" try-restart contextindex-agent.service 2>/dev/null || :
  done
fi
:

%files
%defattr(-,root,root,-)
%{_bindir}/contextindex-agent
%{_prefix}/lib/systemd/user/contextindex-agent.service
%dir %{_sysconfdir}/contextindex-agent
%config(noreplace) %{_sysconfdir}/contextindex-agent/agent.json
%config(noreplace) %{_sysconfdir}/xdg/autostart/contextindex-agent-tray.desktop
%license %{_datadir}/licenses/%{name}/LICENSE.md
%license %{_datadir}/licenses/%{name}/THIRD-PARTY-NOTICES.md
%doc %{_docdir}/%{name}/README.md
