# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""Exports what Git does not contain: issues, pull requests, comments, discussions, releases with their asset list and the repository
settings, as JSON files (scripts/mirror/README.md). No dependencies.

Usage: python3 export-metadata.py <output-folder>
Environment: GITHUB_REPOSITORY (owner/name), EXPORT_TOKEN (read access to the repository), SETTINGS_TOKEN (optional: Administration
read; without it the protected settings are listed as unavailable in manifest.json), GITHUB_API_URL, GITHUB_GRAPHQL_URL.
Secret values are never returned by these endpoints; webhook addresses are reduced to scheme and host."""
import datetime
import json
import os
import pathlib
import re
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

API = os.environ.get("GITHUB_API_URL", "https://api.github.com").rstrip("/")
GRAPHQL = os.environ.get("GITHUB_GRAPHQL_URL", API + "/graphql")


class Unavailable(Exception):
    """The token may not read an endpoint, or the repository does not have the feature."""


def request(url, token, body=None):
    headers = {"Accept": "application/vnd.github+json", "X-GitHub-Api-Version": "2022-11-28", "User-Agent": "repository-mirror"}
    if token:
        headers["Authorization"] = "Bearer " + token
    data = None if body is None else json.dumps(body).encode()
    for attempt in range(4):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, data=data, headers=headers), timeout=60) as response:
                return json.load(response), response.headers.get("Link", "")
        except urllib.error.HTTPError as error:
            limited = error.code == 429 or (error.code == 403 and (error.headers.get("Retry-After")
                                                                  or error.headers.get("X-RateLimit-Remaining") == "0"))
            if limited and attempt < 3:
                wait = int(error.headers.get("Retry-After") or 0) or max(
                    1, int(error.headers.get("X-RateLimit-Reset") or 0) - int(time.time()))
                if wait <= 900:
                    time.sleep(wait)
                    continue
            if error.code in (403, 404, 410) and not limited:
                raise Unavailable(f"HTTP {error.code}") from None
            if error.code >= 500 and attempt < 3:
                time.sleep(2 ** attempt)
                continue
            raise RuntimeError(f"HTTP {error.code} for {urllib.parse.urlsplit(url).path}") from None
        except urllib.error.URLError as error:
            if attempt == 3:
                raise RuntimeError(f"cannot reach {urllib.parse.urlsplit(url).netloc}: {error.reason}") from None
            time.sleep(2 ** attempt)


def pages(path, token, key=None):
    """Every item of a paginated list (following the Link header). `key`: the list's property when the endpoint wraps it."""
    url = API + path + ("&" if "?" in path else "?") + "per_page=100"
    items = []
    while url:
        result, link = request(url, token)
        items.extend(result[key] if key else result)
        match = re.search(r'<([^>]+)>;\s*rel="next"', link)
        url = match.group(1) if match else None
        if url and not url.startswith(API + "/"):
            raise RuntimeError("a next page outside the API address")
    return items


def graphql(query, variables, token):
    result, _ = request(GRAPHQL, token, {"query": query, "variables": variables})
    if result.get("errors"):
        raise RuntimeError("GraphQL: " + "; ".join(error.get("message", "?") for error in result["errors"][:3]))
    return result["data"]


AUTHOR = "author { login }"
COMMENT = f"id databaseId {AUTHOR} body createdAt updatedAt isAnswer"
DISCUSSIONS = f"""query($owner: String!, $name: String!, $after: String) {{ repository(owner: $owner, name: $name) {{
  discussions(first: 25, after: $after) {{ pageInfo {{ hasNextPage endCursor }} nodes {{
    id number title body url createdAt updatedAt closed {AUTHOR} category {{ name }} labels(first: 50) {{ nodes {{ name }} }}
    comments(first: 50) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {COMMENT}
      replies(first: 50) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {COMMENT} }} }} }} }} }} }} }} }}"""
MORE_COMMENTS = f"""query($id: ID!, $after: String) {{ node(id: $id) {{ ... on Discussion {{
  comments(first: 50, after: $after) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {COMMENT}
    replies(first: 50) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {COMMENT} }} }} }} }} }} }} }}"""
MORE_REPLIES = f"""query($id: ID!, $after: String) {{ node(id: $id) {{ ... on DiscussionComment {{
  replies(first: 50, after: $after) {{ pageInfo {{ hasNextPage endCursor }} nodes {{ {COMMENT} }} }} }} }} }}"""


def rest_of(connection, query, node_id, field, token):
    """Appends the further pages of a nested GraphQL connection."""
    while connection["pageInfo"]["hasNextPage"]:
        more = graphql(query, {"id": node_id, "after": connection["pageInfo"]["endCursor"]}, token)["node"][field]
        connection["nodes"].extend(more["nodes"])
        connection["pageInfo"] = more["pageInfo"]


def discussions(owner, name, token):
    found, after = [], None
    while True:
        page = graphql(DISCUSSIONS, {"owner": owner, "name": name, "after": after}, token)["repository"]["discussions"]
        for discussion in page["nodes"]:
            comments = discussion["comments"]
            rest_of(comments, MORE_COMMENTS, discussion["id"], "comments", token)
            for comment in comments["nodes"]:
                rest_of(comment["replies"], MORE_REPLIES, comment["id"], "replies", token)
                comment["replies"] = comment["replies"]["nodes"]
            discussion["comments"] = comments["nodes"]
            found.append(discussion)
        if not page["pageInfo"]["hasNextPage"]:
            return found
        after = page["pageInfo"]["endCursor"]


def settings(base, token):
    """The settings, one entry each: a value, or {"unavailable": reason}."""
    def one(path):
        return lambda: request(API + base + path, token)[0]

    def many(path, key=None):
        return lambda: pages(base + path, token, key)

    def rulesets():
        return [request(API + f"{base}/rulesets/{item['id']}", token)[0] for item in pages(base + "/rulesets", token)]

    def protection():
        return {branch["name"]: request(API + f"{base}/branches/{urllib.parse.quote(branch['name'], safe='')}/protection", token)[0]
                for branch in pages(base + "/branches?protected=true", token)}

    def hooks():
        found = pages(base + "/hooks", token)
        for hook in found:
            address = urllib.parse.urlsplit(hook.get("config", {}).get("url", ""))
            if address.netloc:
                hook["config"]["url"] = f"{address.scheme}://{address.hostname}/…"
        return found

    readers = {
        "actions-permissions": one("/actions/permissions"),
        "actions-workflow-permissions": one("/actions/permissions/workflow"),
        "actions-variables": many("/actions/variables", "variables"),
        "actions-secret-names": many("/actions/secrets", "secrets"),
        "branch-protection": protection,
        "collaborators": many("/collaborators"),
        "environments": many("/environments", "environments"),
        "pages": one("/pages"),
        "rulesets": rulesets,
        "topics": one("/topics"),
        "webhooks": hooks,
    }
    result = {}
    for name, read in readers.items():
        try:
            result[name] = read()
        except Unavailable as reason:
            result[name] = {"unavailable": str(reason)}
    return result


def main():
    if len(sys.argv) != 2:
        raise SystemExit(__doc__)
    repository = os.environ.get("GITHUB_REPOSITORY", "")
    if not re.fullmatch(r"[\w.-]+/[\w.-]+", repository):
        raise SystemExit("GITHUB_REPOSITORY must be owner/name")
    token = os.environ.get("EXPORT_TOKEN", "")
    out = pathlib.Path(sys.argv[1])
    out.mkdir(parents=True, exist_ok=True)
    base = "/repos/" + repository
    counts, unavailable = {}, []

    def write(name, value):
        (out / f"{name}.json").write_text(json.dumps(value, indent=1, sort_keys=True, ensure_ascii=False) + "\n",
                                          encoding="utf-8", newline="\n")
        if isinstance(value, list):
            counts[name] = len(value)

    # The main content: any failure here fails the export, so a half export never replaces a complete one.
    info, _ = request(API + base, token)
    write("repository", info)
    write("issues", [item for item in pages(base + "/issues?state=all&sort=created&direction=asc", token) if "pull_request" not in item])
    write("issue-comments", pages(base + "/issues/comments?sort=created&direction=asc", token))
    pulls = pages(base + "/pulls?state=all&sort=created&direction=asc", token)
    write("pull-requests", pulls)
    write("pull-request-review-comments", pages(base + "/pulls/comments?sort=created&direction=asc", token))
    write("pull-request-reviews", [review for pull in pulls for review in pages(f"{base}/pulls/{pull['number']}/reviews", token)])
    write("commit-comments", pages(base + "/comments", token))
    write("labels", pages(base + "/labels", token))
    write("milestones", pages(base + "/milestones?state=all", token))
    releases = pages(base + "/releases", token)
    write("releases", releases)
    write("release-assets", [{"release": release["tag_name"], "name": asset["name"], "size": asset["size"],
                              "digest": asset.get("digest"), "url": asset["browser_download_url"], "updated_at": asset["updated_at"]}
                             for release in releases for asset in release.get("assets", [])])
    if info.get("has_discussions"):
        write("discussions", discussions(*repository.split("/"), token))
    else:
        write("discussions", [])

    values = settings(base, os.environ.get("SETTINGS_TOKEN") or token)
    for name, value in values.items():
        if isinstance(value, dict) and "unavailable" in value:
            unavailable.append(f"{name} ({value['unavailable']})")
    write("settings", values)
    write("manifest", {"repository": repository, "exported_at": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
                       "counts": dict(counts), "unavailable_settings": sorted(unavailable)})
    print("export: " + ", ".join(f"{name}={count}" for name, count in sorted(counts.items()))
          + f"; settings unavailable: {len(unavailable)} of {len(values)}")


if __name__ == "__main__":
    try:
        main()
    except (RuntimeError, Unavailable) as error:
        raise SystemExit(f"export failed: {error}")
