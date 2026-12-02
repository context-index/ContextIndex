# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""The storage backend and the execution backend of a measurement, in the shape of the maintainers' result schema.

Every result states which database and vector store it ran against (`storage`) and which backend executed the model work
(`backend`, `provider`), so numbers are never compared across engines by accident. The values come from the running instance:

* management database: GET /api/v1/admin/database (its `provider`);
* knowledge database of the benchmark project: GET /api/v1/manage/projects/{id}/storage (`provider`, `storage`);
* vector store: follows the knowledge store (the built-in in-process index on SQLite, pgvector on PostgreSQL); the benchmark installs
  no vector plugin;
* versions: the instance does not report them, so they are null unless the operator passes them.

When the instance does not answer, the values are the install defaults (an archive or image install uses SQLite) and `basis` says
`install-default`, never `reported`.
"""

EXECUTION_BACKENDS = ("cpu", "cuda", "vulkan", "directml", "coreml", "openvino", "vitisai", "webgpu", "metal")
KNOWLEDGE = ("sqlite", "postgresql")
VECTOR_OF = {"sqlite": "sqlite", "postgresql": "pgvector"}


def engine(value):
    """sqlite or postgresql from the instance's text ('sqlite', 'PostgreSql', 'shared-postgresql', 'postgres'); None when not understood."""
    text = str(value or "").lower()
    if "postgre" in text:
        return "postgresql"
    if "sqlite" in text:
        return "sqlite"
    return None


def instance_storage(client, project, knowledge_version=None, vector_version=None):
    """The `storage` object of a result, read from the instance; install defaults (marked) when it does not answer."""
    problem = None
    try:
        management = engine(client.request("/api/v1/admin/database").get("provider"))
        status = client.request(f"/api/v1/manage/projects/{project}/storage")
        knowledge = engine(status.get("storage") or status.get("provider"))
        if not management or not knowledge:
            problem = f"answer not understood (management {management}, knowledge {knowledge})"
    except (OSError, AttributeError, KeyError, TypeError, ValueError) as error:
        problem = f"the instance did not answer ({type(error).__name__})"
    if problem:
        return dict(knowledge="sqlite", knowledge_version=knowledge_version, vector="sqlite", vector_version=vector_version,
                    management="sqlite", basis="install-default",
                    evidence=f"install default (SQLite for archive and image installs), not verified: {problem}")
    return dict(knowledge=knowledge, knowledge_version=knowledge_version, vector=VECTOR_OF[knowledge], vector_version=vector_version,
                management=management, basis="reported",
                evidence="GET /api/v1/admin/database (management) and GET /api/v1/manage/projects/{id}/storage (knowledge); "
                         "vector store follows the knowledge store (no vector plugin installed); versions are not reported by the instance")


def chat_backend(step):
    """(backend, provider) of the chat model of a verified placement step (benchmark.chat_placement)."""
    backend = str(step["backend"]).lower()
    if backend not in EXECUTION_BACKENDS:
        raise ValueError(f"Unsupported execution backend {step['backend']!r}")
    return backend, "llama.cpp " + ("CPU" if backend == "cpu" else str(step["backend"]))
