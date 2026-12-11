# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
"""Self-test of export-metadata.py against a local stand-in for the GitHub API (no network).
Usage: python3 scripts/mirror/test-export.py [output-folder]"""
import http.server
import json
import os
import pathlib
import subprocess
import sys
import tempfile
import threading
import urllib.parse

here = pathlib.Path(__file__).resolve().parent
failing = set()


def comment(number, replies=()):
    return {"id": f"C{number}", "databaseId": number, "author": {"login": "someone"}, "body": f"comment {number}", "createdAt": "x",
            "updatedAt": "x", "isAnswer": False,
            **({"replies": {"pageInfo": {"hasNextPage": False, "endCursor": None}, "nodes": list(replies)}} if replies is not None else {})}


class Api(http.server.BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def reply(self, value, status=200, link=None):
        body = json.dumps(value).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        if link:
            self.send_header("Link", link)
        self.end_headers()
        self.wfile.write(body)

    def do_POST(self):
        query = json.loads(self.rfile.read(int(self.headers["Content-Length"])))["query"]
        if "node(id:" in query:  # the second page of the comments
            return self.reply({"data": {"node": {"comments": {"pageInfo": {"hasNextPage": False, "endCursor": None}, "nodes": [comment(2)]}}}})
        self.reply({"data": {"repository": {"discussions": {"pageInfo": {"hasNextPage": False, "endCursor": None}, "nodes": [
            {"id": "D1", "number": 5, "title": "talk", "comments": {"pageInfo": {"hasNextPage": True, "endCursor": "a"},
                                                                   "nodes": [comment(1, [comment(3, None)])]}}]}}}})

    def do_GET(self):
        url = urllib.parse.urlsplit(self.path)
        query = urllib.parse.parse_qs(url.query)
        path = url.path.removeprefix("/repos/owner/name")
        if path in failing:
            return self.reply({"message": "no"}, 500 if path == "/pulls" else 404)
        if path in ("/actions/secrets", "/hooks") and self.headers.get("Authorization") != "Bearer settings-token":
            return self.reply({"message": "no"}, 403)
        if path == "":
            return self.reply({"full_name": "owner/name", "has_discussions": True})
        if path == "/issues":
            if "page" not in query:
                return self.reply([{"number": 1}, {"number": 2, "pull_request": {}}],
                                  link=f'<http://127.0.0.1:{self.server.server_port}{url.path}?page=2>; rel="next"')
            return self.reply([{"number": 3}])
        answers = {
            "/pulls": [{"number": 2}],
            "/pulls/2/reviews": [{"id": 9}],
            "/releases": [{"tag_name": "v1", "assets": [{"name": "a.zip", "size": 3, "browser_download_url": "u", "updated_at": "x"}]}],
            "/hooks": [{"id": 1, "config": {"url": "https://user:pw@hooks.example/path/token?key=value"}}],
            "/actions/secrets": {"secrets": [{"name": "SOME_SECRET"}]},
            "/actions/variables": {"variables": []},
            "/environments": {"environments": []},
            "/rulesets": [{"id": 4}],
            "/rulesets/4": {"id": 4, "rules": []},
            "/branches": [{"name": "main"}],
            "/branches/main/protection": {"enforce_admins": {"enabled": True}},
        }
        self.reply(answers.get(path, []))


def export(folder, settings_token="settings-token"):
    environment = {**os.environ, "GITHUB_REPOSITORY": "owner/name", "EXPORT_TOKEN": "read-token", "SETTINGS_TOKEN": settings_token,
                   "GITHUB_API_URL": f"http://127.0.0.1:{server.server_port}",
                   "GITHUB_GRAPHQL_URL": f"http://127.0.0.1:{server.server_port}/graphql", "NO_PROXY": "127.0.0.1"}
    return subprocess.run([sys.executable, str(here / "export-metadata.py"), str(folder)], env=environment, capture_output=True, text=True)


def load(folder, name):
    return json.loads((pathlib.Path(folder) / f"{name}.json").read_text(encoding="utf-8"))


def check(condition, what):
    if not condition:
        raise SystemExit("FAIL: " + what)


server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), Api)
threading.Thread(target=server.serve_forever, daemon=True).start()
with tempfile.TemporaryDirectory() as temp:
    out = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(temp) / "export"
    result = export(out)
    check(result.returncode == 0, "the export failed: " + result.stderr)
    check([item["number"] for item in load(out, "issues")] == [1, 3], "issues: both pages, without pull requests")
    check(load(out, "pull-request-reviews") == [{"id": 9}], "reviews")
    check(load(out, "release-assets")[0]["name"] == "a.zip", "asset list")
    talk = load(out, "discussions")[0]
    check([item["databaseId"] for item in talk["comments"]] == [1, 2] and talk["comments"][0]["replies"][0]["databaseId"] == 3,
          "discussion comments (two pages) and replies")
    settings = load(out, "settings")
    check(settings["webhooks"][0]["config"]["url"] == "https://hooks.example/…", "webhook address reduced to scheme and host")
    check(settings["rulesets"][0]["id"] == 4 and "main" in settings["branch-protection"], "rulesets and branch protection")
    check(load(out, "manifest")["counts"]["issues"] == 2, "manifest counts")
    check("read-token" not in result.stdout + result.stderr, "a token in the output")

    result = export(pathlib.Path(temp) / "no-settings", settings_token="")
    check(result.returncode == 0, "the export without a settings token failed: " + result.stderr)
    manifest = load(pathlib.Path(temp) / "no-settings", "manifest")
    check(len(manifest["unavailable_settings"]) == 2, "unreadable settings are listed: " + str(manifest["unavailable_settings"]))

    failing.add("/issues")
    check(export(pathlib.Path(temp) / "broken").returncode != 0, "a missing issue list must fail the export")
server.shutdown()
print("export test OK")
