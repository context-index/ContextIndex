# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Builds a side-by-side HTML gallery of documentation screenshots from several image roots (review of marker placement).
# Usage: python marker-gallery.py <out.html> <label>=<root> [<label>=<root> ...] [--names a/b.en.light,c/d.ar.dark]
# Each root holds <name>.<lang>.<theme>.webp files (docs-site/static/img/docs, or static/img/docs of a --site sample); without
# --names, every image of the first root is shown. Image paths are written relative to the HTML file. Never commit the output.
import html
import os
import sys


def main(argv):
    if len(argv) < 3:
        sys.exit("usage: marker-gallery.py <out.html> <label>=<root> ... [--names n1,n2]")
    out = os.path.abspath(argv[1])
    names = None
    columns = []
    args = argv[2:]
    while args:
        arg = args.pop(0)
        if arg == "--names":
            names = [n.strip() for n in args.pop(0).split(",") if n.strip()]
        else:
            label, root = arg.split("=", 1)
            columns.append((label, os.path.abspath(root)))
    if names is None:
        first = columns[0][1]
        names = sorted(os.path.relpath(os.path.join(d, f), first).replace(os.sep, "/")[:-5]
                       for d, _, files in os.walk(first) for f in files if f.endswith(".webp"))
    base = os.path.dirname(out)
    rows = []
    for name in names:
        cells = []
        for label, root in columns:
            path = os.path.join(root, name + ".webp")
            if os.path.exists(path):
                rel = os.path.relpath(path, base).replace(os.sep, "/")
                cells.append(f'<figure><figcaption>{html.escape(label)}</figcaption>'
                             f'<a href="{rel}"><img src="{rel}" loading="lazy" alt=""></a></figure>')
            else:
                cells.append(f'<figure><figcaption>{html.escape(label)}</figcaption><p class="missing">missing</p></figure>')
        rows.append(f'<section><h2>{html.escape(name)}</h2><div class="cols" style="--n:{len(columns)}">{"".join(cells)}</div></section>')
    page = """<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>Screenshot comparison</title><style>
:root{--bg:#f4f5f7;--fg:#151a22;--muted:#5b6472;--card:#fff;--line:#d9dde3}
@media (prefers-color-scheme:dark){:root{--bg:#0f1216;--fg:#e8ebef;--muted:#9aa3ae;--card:#171b21;--line:#2a3039}}
body{margin:0;padding:24px 16px;background:var(--bg);color:var(--fg);font:15px/1.5 system-ui,sans-serif}
h1{font-size:22px;margin:0 0 4px}h2{font-size:15px;margin:0 0 8px;font-family:ui-monospace,monospace}
section{background:var(--card);border:1px solid var(--line);border-radius:12px;padding:16px;margin:20px 0}
.cols{display:grid;grid-template-columns:repeat(var(--n),minmax(0,1fr));gap:12px}figure{margin:0}
figcaption{font-weight:600;font-size:13px;margin-bottom:6px}.missing{color:var(--muted)}
img{width:100%;height:auto;display:block;border-radius:8px;border:1px solid var(--line)}
@media (max-width:900px){.cols{grid-template-columns:1fr}}
</style></head><body><h1>Screenshot comparison</h1><p>Click an image for full size.</p>
""" + "\n".join(rows) + "\n</body></html>\n"
    with open(out, "w", encoding="utf-8") as f:
        f.write(page)
    print(f"{len(names)} rows written to {out}")


if __name__ == "__main__":
    main(sys.argv)
