// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.InteropServices;
using ContextIndex.Agent.Cli;

using var stop = new CancellationTokenSource();
// Ctrl+C, SIGINT and SIGTERM (systemd, launchd, the Task Scheduler's end) stop `run` cleanly.
using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, context => { context.Cancel = true; stop.Cancel(); });
using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => { context.Cancel = true; stop.Cancel(); });
return await AgentApplication.RunAsync(args, cancellationToken: stop.Token);
