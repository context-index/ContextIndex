#!/usr/bin/env bash
# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
# Opens (or comments on) the mirror alert issue of this repository. The issue is public once the repository is: it carries counts and
# the run link only. Ref names and commit ids are in the private mirror (branch mirror-export, folder alerts/).
#   alert.sh <state> <summary-file>       environment: GH_TOKEN, GITHUB_REPOSITORY, RUN_URL
set -euo pipefail
state=${1:-error}
summary=${2:-}
title="Backup mirror alert"
body=$(mktemp); trap 'rm -f "$body"' EXIT
{
  echo "The backup mirror run ended with state \`$state\`."
  echo
  echo '```'
  if [ -n "$summary" ] && [ -f "$summary" ]; then cat "$summary"; else echo "(no summary: see the run)"; fi
  echo '```'
  echo
  echo "Run: ${RUN_URL:-unknown}"
  echo
  echo "Follow the runbook of the maintainers (repository mirrors). Close this issue once the cause is understood."
} > "$body"
number=$(gh issue list --repo "$GITHUB_REPOSITORY" --state open --search "\"$title\" in:title" --json number,title,author \
  --jq "[.[] | select(.title == \"$title\" and (.author.login | test(\"github-actions\")))][0].number // empty")
if [ -n "$number" ]; then
  gh issue comment "$number" --repo "$GITHUB_REPOSITORY" --body-file "$body"
else
  gh issue create --repo "$GITHUB_REPOSITORY" --title "$title" --body-file "$body"
fi
