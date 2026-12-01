#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
# End-to-end HTTP smoke test against a running ContextIndex instance (used by CI for Docker/Compose deployments).
# Prerequisite: an administrator exists (e.g. `contextindex setup-admin` with CONTEXTINDEX_ADMIN_PASSWORD).
# Usage: scripts/ci/smoke-api.sh <base-url> <admin-user> <admin-password> <source-folder-as-seen-by-the-server>
set -euo pipefail
BASE=${1:?base url}; USER_NAME=${2:?user}; PASSWORD=${3:?password}; SOURCE=${4:?source folder}
JAR=$(mktemp); trap 'rm -f "$JAR"' EXIT
fail() { echo "FAIL: $*" >&2; exit 1; }
sse() { local b; b=$(cat); if grep -q '^data: ' <<<"$b"; then sed -n 's/^data: //p' <<<"$b" | tail -1; else printf '%s' "$b"; fi; }
PY=python3; "$PY" -c "" 2>/dev/null || PY=python
json() { "$PY" -c "import json,sys; d=json.load(sys.stdin); print(eval(sys.argv[1], {'d': d}))" "$1"; }

echo "== health"; [ "$(curl -fsS "$BASE/health")" = "Healthy" ] || fail "health"

echo "== cookie login"
TOKEN=$(curl -fsS -c "$JAR" -b "$JAR" "$BASE/account/login" | grep -oE 'name="__RequestVerificationToken" (type="hidden" )?value="[^"]+"' | head -1 | sed -E 's/.*value="([^"]+)"/\1/')
[ -n "$TOKEN" ] || fail "no antiforgery token on login page"
LOC=$(curl -sS -o /dev/null -w '%{redirect_url}' -c "$JAR" -b "$JAR" -X POST "$BASE/account/login" \
  --data-urlencode "__RequestVerificationToken=$TOKEN" --data-urlencode "userName=$USER_NAME" --data-urlencode "password=$PASSWORD" --data-urlencode "returnUrl=/")
case "$LOC" in *error=*) fail "login rejected ($LOC)";; esac

H=(-H "X-Requested-With: ContextIndex" -H "Content-Type: application/json")
echo "== create project"
CODE=$(curl -sS -o /dev/null -w '%{http_code}' -b "$JAR" "${H[@]}" -X POST "$BASE/api/v1/manage/projects" \
  -d "{\"id\":\"${PROJECT_ID:-smoke}\",\"name\":\"Smoke\",\"folders\":[{\"name\":\"examples\",\"path\":\"$SOURCE\",\"kind\":\"Mixed\",\"gitMode\":\"None\"}]}")
[ "$CODE" = "201" ] || fail "create project returned $CODE"

echo "== index"
curl -fsS -b "$JAR" "${H[@]}" -X POST "$BASE/api/v1/manage/projects/${PROJECT_ID:-smoke}/index" -d '{}' >/dev/null
STATUS=""
for _ in $(seq 1 120); do
  STATUS=$(curl -fsS -b "$JAR" "$BASE/api/v1/indexing/status?projectId=${PROJECT_ID:-smoke}" | json "next((p.get('lastRun') or {}).get('status','') for p in d['projects'] if p['projectId']=='${PROJECT_ID:-smoke}')")
  case "$STATUS" in Succeeded|Failed|Cancelled|Interrupted) break;; esac
  sleep 1
done
echo "run status: $STATUS"; [ "$STATUS" = "Succeeded" ] || fail "indexing did not succeed"

echo "== keyword search (cookie)"
HITS=$(curl -fsS -b "$JAR" "$BASE/api/v1/search?q=orders&mode=keyword&project=${PROJECT_ID:-smoke}" | json "len(d['results'])")
echo "results: $HITS"; [ "$HITS" -gt 0 ] || fail "no search results"

echo "== api key"
SECRET=$(curl -fsS -b "$JAR" "${H[@]}" -X POST "$BASE/api/v1/account/api-keys" -d '{"name":"ci-smoke"}' | json "d['secret']")
[ -n "$SECRET" ] || fail "no api key secret"
CODE=$(curl -sS -o /dev/null -w '%{http_code}' -H "X-Api-Key: $SECRET" "$BASE/api/v1/search?q=orders&project=${PROJECT_ID:-smoke}")
[ "$CODE" = "200" ] || fail "api key search returned $CODE"
CODE=$(curl -sS -o /dev/null -w '%{http_code}' -H "Authorization: Bearer $SECRET" -H "Content-Type: application/json" -X POST "$BASE/api/v1/manage/projects" -d '{"id":"x","name":"x"}')
[ "$CODE" = "403" ] || fail "api key could call a management endpoint ($CODE)"

echo "== mcp tools/list + tools/call"
MCP=(-H "Authorization: Bearer $SECRET" -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream")
TOOLS=$(curl -fsS "${MCP[@]}" -X POST "$BASE/mcp" -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}' | sse | json "len(d['result']['tools'])")
echo "tools: $TOOLS"; [ "$TOOLS" -ge 9 ] || fail "expected at least 9 MCP tools"
ERR=$(curl -fsS "${MCP[@]}" -X POST "$BASE/mcp" -d '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"search_knowledge","arguments":{"query":"orders","pageSize":3}}}' | sse | json "d['result'].get('isError', False)")
[ "$ERR" = "False" ] || fail "search_knowledge returned an error"

echo "SMOKE OK"
