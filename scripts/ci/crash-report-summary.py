# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Prints the crashed thread (and the other threads' top frames) of .NET crash reports (DOTNET_EnableCrashReport=1: <dump>.crashreport.json).

Each frame names its module, so a crash in native code (ONNX Runtime, llama.cpp, SQLite, a GPU driver) is named in the job log.
  crash-report-summary.py <report.json> [...]
"""
import json
import os
import sys


def frame_text(frame):
    module = os.path.basename(frame.get("filename") or "") or "?"
    name = frame.get("method_name") or frame.get("unmanaged_name") or frame.get("native_address") or "?"
    return f"{module}!{name}"


def thread_lines(thread, limit):
    frames = thread.get("stack_frames") or []
    lines = [frame_text(f) for f in frames[:limit]]
    if len(frames) > limit:
        lines.append(f"... {len(frames) - limit} more frame(s)")
    return lines


def main(paths):
    for path in paths:
        with open(path, encoding="utf-8") as handle:
            report = json.load(handle)
        payload = report.get("payload", report)
        threads = payload.get("threads") or []
        print(f"Crash report {os.path.basename(path)}: process {payload.get('process_name', '?')}, "
              f"signal {report.get('parameters', {}).get('signal', payload.get('signal', '?'))}, {len(threads)} thread(s)")
        crashed = [t for t in threads if t.get("crashed")]
        for thread in crashed:
            print(f"  Crashed thread {thread.get('native_thread_id', '?')} (managed: {thread.get('is_managed')}):")
            for line in thread_lines(thread, 60):
                print("    " + line)
        for thread in threads:
            if thread in crashed:
                continue
            top = thread_lines(thread, 4)
            if top:
                print(f"  Thread {thread.get('native_thread_id', '?')}: " + " <- ".join(top))


if __name__ == "__main__":
    main(sys.argv[1:])
