"""Removes the GPU self-test results of one app build from the shared chat-model cache, so the next load runs the self-test
again (the "first load" the tutorial shows). Usage: python reset-selftest.py <cache/chat-models> <commit sha>"""
import json, sys
from pathlib import Path
f = Path(sys.argv[1]) / ".gpu-selftest.json"
d = json.loads(f.read_text(encoding="utf-8"))
keep = {k: v for k, v in d.items() if sys.argv[2] not in k}
f.write_text(json.dumps(keep, indent=2), encoding="utf-8")
print(f"removed {len(d) - len(keep)} entries, kept {len(keep)}")
