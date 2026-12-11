# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
"""Exercise the same HTTP and Model Context Protocol interfaces as an installed client."""
import json
import time
from urllib.parse import urlencode
from urllib.request import build_opener, ProxyHandler, Request


class Client:
    def __init__(self, port):
        self.base = f"http://127.0.0.1:{port}"
        self.http = build_opener(ProxyHandler({}))
        self.key = None

    def bootstrap(self, host, password):
        host.cli("setup-admin", "admin", CONTEXTINDEX_ADMIN_PASSWORD=password)
        self.key = host.cli("api-keys", "create", "--name", "benchmark", "--user", "admin",
                            "--scope", "admin", "--expires-in-days", "1").strip()
        if not self.key.startswith("cix_") or any(c.isspace() for c in self.key):
            raise RuntimeError("CLI did not issue the benchmark administrator key")

    def request(self, path, body=None, method=None, headers=None):
        request = Request(self.base + path, json.dumps(body).encode() if body is not None else None,
                          headers={"Content-Type": "application/json", "X-Requested-With": "ContextIndex",
                                   **(headers if headers is not None else {"X-Api-Key": self.key})}, method=method)
        with self.http.open(request, timeout=600) as response:
            data = response.read().decode()
            if response.headers.get_content_type() == "text/event-stream":
                return [json.loads(s[5:]) for s in data.splitlines() if s.startswith("data:")]
            return json.loads(data) if data else None

    def index(self, project, source):
        self.request("/api/v1/manage/projects", dict(id=project, name=project, folders=[
            dict(name="corpus", path=str(source), kind="Mixed", gitMode="None")]))
        start = time.perf_counter()
        self.request(f"/api/v1/manage/projects/{project}/index", {})
        while time.perf_counter() - start < 7200:
            rows = self.request("/api/v1/indexing/status?projectId=" + project)["projects"]
            status = next(((r.get("lastRun") or {}).get("status") for r in rows if r["projectId"] == project), None)
            if status == "Succeeded":
                return round(time.perf_counter() - start, 3)
            if status in ("Failed", "Cancelled", "Interrupted"):
                raise RuntimeError("Indexing ended with " + status)
            time.sleep(0.5)
        raise TimeoutError("Indexing exceeded two hours")

    def search(self, project, query):
        start = time.perf_counter()
        results = self.request("/api/v1/search?" + urlencode(dict(q=query, mode="keyword", project=project)))
        elapsed = 1000 * (time.perf_counter() - start)
        if not results["results"]:
            raise ValueError("Search returned no evidence")
        return round(elapsed, 2)

    def mcp(self, project, query):
        secret = self.request("/api/v1/account/api-keys", {"name": "benchmark-read"})["secret"]
        start = time.perf_counter()
        reply = self.request("/mcp", dict(jsonrpc="2.0", id=1, method="tools/call", params=dict(
            name="search_knowledge", arguments=dict(query=query, projectIds=[project], mode="keyword", pageSize=3))),
            headers={"Authorization": "Bearer " + secret, "Accept": "application/json, text/event-stream"})
        elapsed = 1000 * (time.perf_counter() - start)
        result = (reply[-1] if isinstance(reply, list) else reply)["result"]
        if result.get("isError") or project.lower() not in json.dumps(result["content"]).lower():
            raise ValueError("MCP search returned no project evidence")
        return round(elapsed, 2)

    def coreml(self, available):
        admin = "/api/v1/admin"
        model = "multilingual-e5-small"
        self.request(admin + "/models/" + model + "/download?acceptLicense=true", {})
        deadline = time.monotonic() + 1200
        while time.monotonic() < deadline:
            state = next(m["state"] for m in self.request(admin + "/models") if m["id"] == model)
            if state.get("error"):
                raise RuntimeError("CoreML embedding model download failed")
            if state["installed"]:
                break
            time.sleep(3)
        else:
            raise TimeoutError("CoreML embedding model download timed out")
        self.request(admin + "/embedding-hardware/profiles/default", {"device": "gpu:coreml" if available else "cpu"}, "PUT")
        self.request(admin + "/embedding-profiles/default/test", {})
        profile = next(p for p in self.request(admin + "/embedding-hardware")["profiles"]
                       if p["profileId"] == "default")
        execution = profile.get("running") or {}
        if not execution.get("loaded"):
            raise RuntimeError("Unable to verify placement of the embedding test")
        backend = str(execution.get("backend") or "unknown").lower() if execution.get("onGpu") else "cpu"
        step = dict(device=execution.get("deviceName") if execution.get("onGpu") else "cpu", backend=backend)
        if not execution.get("onGpu") or backend != "coreml":
            step["status"] = "GPU not available: the embedding test did not execute on CoreML"
        return step

    def chat(self, model, device):
        admin = "/api/v1/admin/chat"
        overview = self.request(admin + "/models")
        def installed(view):
            return next((row.get("installed") for row in view["catalog"] if row["model"]["id"] == model), None)
        if not installed(overview):
            self.request(admin + "/downloads", {"catalogId": model, "licenseAccepted": True})
            deadline = time.monotonic() + 1200
            while time.monotonic() < deadline:
                time.sleep(3)
                if installed(self.request(admin + "/models")):
                    break
            else:
                raise TimeoutError("Model did not finish installing")
        reference = "local:" + model
        settings = overview["settings"]
        settings.update(enabled=True, activeModels=[reference], defaultModel=reference, threads=2,
                        maxOutputTokens=64, gpuAcceleration="off" if device == "cpu" else "auto")
        self.request(admin + "/settings", {"settings": settings}, "PUT")
        conversation = self.request("/api/v1/chat/conversations", dict(title="Benchmark", model=reference,
                                    scopeMode="all", projectSearch=False, webSearch=False, showReasoning=False))
        start = time.perf_counter()
        events = self.request("/api/v1/chat/conversations/" + conversation["conversation"]["id"] + "/messages",
                              {"question": "What is two plus two? Answer in one word.", "uiLanguage": "en"})
        elapsed = round(1000 * (time.perf_counter() - start), 2)
        if events[-1]["type"] != "done" or any(e["type"] == "error" for e in events) or not any(
                e["type"] == "token" and e.get("text", "").strip() for e in events):
            raise ValueError("Local chat did not produce a completed answer")
        return elapsed
