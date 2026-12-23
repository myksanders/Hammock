#!/usr/bin/env python3
"""After a failed test run in CI: names the tests that were running when a test process died, and prints where it died.

    report-test-crash.py <progress folder> <crash folder>

The progress folder holds one log per test assembly (tests/Shared/TestProgress.cs, HAMMOCK_TEST_PROGRESS): a test that
started and never ended was running when its process stopped. The crash folder holds the .NET runtime's crash reports
(DOTNET_EnableCrashReport, written beside each dump): the crashing thread's frames are printed in full, and the other
threads' managed frames briefly, so the log alone says which test crashed and in what code. Prints nothing for a folder
that is empty or missing, as when tests simply failed.
"""

import glob
import json
import os
import sys


def unfinished(progress):
    for log in sorted(glob.glob(os.path.join(progress, "*.log"))):
        running = {}
        last = None
        with open(log, encoding="utf-8", errors="replace") as f:
            for line in f:
                parts = line.rstrip("\n").split(" ", 4)
                if len(parts) < 5:
                    continue
                time, what, thread, name = parts[0], parts[1], f"{parts[2]} {parts[3]}", parts[4]
                if what == "start":
                    running[name] = f"{time} {thread} {name}"
                    last = running[name]
                elif what == "end":
                    running.pop(name, None)
        if running:
            print(f"== {os.path.basename(log)}: started and never ended (running when the process stopped):")
            for entry in running.values():
                print(f"   {entry}")
        elif last is not None:
            print(f"== {os.path.basename(log)}: every test that started ended; the last to start was:")
            print(f"   {last}")


def frame(f):
    if f.get("method_name"):
        return f"{f['method_name']}  [{f.get('filename', '?')} +IL {f.get('il_offset', '?')}]"
    if f.get("native_module"):
        name = f.get("unmanaged_name") or ""
        return f"{f['native_module']}!{name}+{f.get('native_image_offset', '?')}"
    return f"<{'managed stub' if f.get('is_managed') == 'true' else 'native'} {f.get('native_address', '?')}>"


def reports(crashes):
    for path in sorted(glob.glob(os.path.join(crashes, "*.crashreport.json"))):
        try:
            with open(path, encoding="utf-8", errors="replace") as f:
                payload = json.load(f).get("payload", {})
        except (OSError, ValueError) as e:
            print(f"== {os.path.basename(path)}: unreadable ({e})")
            continue
        threads = payload.get("threads", [])
        print(f"== Crash report {os.path.basename(path)} ({payload.get('process_name', '?')}, {len(threads)} threads)")
        for t in threads:
            if t.get("crashed") == "true":
                exception = t.get("managed_exception_type")
                print(f"-- Crashing thread {t.get('native_thread_id')}" + (f", exception {exception}" if exception else "") + ":")
                for f in t.get("stack_frames", []):
                    print(f"   {frame(f)}")
        for t in threads:
            if t.get("crashed") != "true" and t.get("is_managed") == "true":
                managed = [f["method_name"] for f in t.get("stack_frames", []) if f.get("method_name")]
                if managed:
                    print(f"-- Thread {t.get('native_thread_id')}: " + " <- ".join(managed[:6]))


def main():
    if len(sys.argv) != 3:
        print(__doc__)
        return 2
    unfinished(sys.argv[1])
    reports(sys.argv[2])
    return 0


if __name__ == "__main__":
    sys.exit(main())
