# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import importlib.util
import os
from pathlib import Path
from unittest.mock import Mock
from urllib.error import URLError

import pytest

from storage import EXECUTION_BACKENDS, chat_backend, engine, instance_storage


def client_answering(*answers):
    client = Mock()
    client.request.side_effect = list(answers)
    return client


def test_engine_names_of_the_instance():
    assert [engine(v) for v in ("sqlite", "SQLite", "shared-sqlite", "postgresql", "PostgreSql", "shared-postgresql", "postgres")] == \
        ["sqlite"] * 3 + ["postgresql"] * 4
    assert engine("mysql") is None and engine(None) is None and engine("") is None


def test_sqlite_instance_is_reported():
    client = client_answering(dict(provider="sqlite", source="default"), dict(storage="sqlite", provider="sqlite", layout="dedicated"))
    storage = instance_storage(client, "bench-1")
    assert (storage["knowledge"], storage["vector"], storage["management"], storage["basis"]) == ("sqlite", "sqlite", "sqlite", "reported")
    assert storage["knowledge_version"] is None and storage["vector_version"] is None
    assert client.request.call_args_list[1].args[0] == "/api/v1/manage/projects/bench-1/storage"


def test_postgresql_instance_uses_pgvector_and_keeps_the_operator_versions():
    client = client_answering(dict(provider="postgresql"), dict(storage="shared-postgresql", provider="postgresql"))
    storage = instance_storage(client, "bench-1", "18.6", "0.8.7")
    assert (storage["knowledge"], storage["vector"], storage["management"]) == ("postgresql", "pgvector", "postgresql")
    assert (storage["knowledge_version"], storage["vector_version"]) == ("18.6", "0.8.7")


def test_management_and_knowledge_may_differ():
    storage = instance_storage(client_answering(dict(provider="postgresql"), dict(storage="sqlite")), "p")
    assert (storage["knowledge"], storage["management"], storage["vector"]) == ("sqlite", "postgresql", "sqlite")


@pytest.mark.parametrize("failure", [URLError("refused"), KeyError("x"), ValueError("bad json"), TypeError("none")])
def test_an_instance_that_does_not_answer_gets_the_marked_install_default(failure):
    storage = instance_storage(client_answering(failure), "p")
    assert (storage["knowledge"], storage["vector"], storage["management"], storage["basis"]) == ("sqlite", "sqlite", "sqlite", "install-default")
    assert "not verified" in storage["evidence"]


def test_an_answer_that_is_not_understood_is_not_reported():
    storage = instance_storage(client_answering(dict(provider="mysql"), dict(storage="sqlite")), "p")
    assert storage["basis"] == "install-default" and "not understood" in storage["evidence"]
    assert instance_storage(client_answering(None), "p")["basis"] == "install-default"


def test_chat_backend_names_the_provider():
    assert chat_backend(dict(backend="cpu")) == ("cpu", "llama.cpp CPU")
    assert chat_backend(dict(backend="Vulkan")) == ("vulkan", "llama.cpp Vulkan")
    assert chat_backend(dict(backend="Metal")) == ("metal", "llama.cpp Metal")
    with pytest.raises(ValueError):
        chat_backend(dict(backend="Quantum"))


@pytest.mark.skipif(not os.getenv("CONTEXTINDEX_OPS_DIR"), reason="the private ops repository is not at hand (CONTEXTINDEX_OPS_DIR)")
def test_a_benchmark_result_of_the_new_shape_matches_the_real_ops_schema():
    from matrix_results import validate_records
    storage = instance_storage(client_answering(dict(provider="sqlite"), dict(storage="sqlite")), "bench-1")
    backend, provider = chat_backend(dict(backend="Vulkan"))
    record = dict(id="2026-12-03-bench-fixture", date="2026-12-03T10:00:00+00:00", category="indexing", title="Release indexing",
                  group="indexing/real-hardware", build={"configuration": "Release"}, hardware="bench-fixture", device="cpu",
                  model="qwen3-1.7b-q8", precision="Q8_0", storage=storage, backend=backend, provider=provider, placement_verified=True,
                  execution_basis="reported", metrics={"index_s": 1.0}, status="measured", visibility="private",
                  source={"doc": "tools/benchmarks/realhw/benchmark.py"})
    errors, _ = validate_records([record], os.getenv("CONTEXTINDEX_OPS_DIR"))
    assert errors == [], errors
    errors, _ = validate_records([{k: v for k, v in record.items() if k != "storage"}], os.getenv("CONTEXTINDEX_OPS_DIR"))
    assert any("storage" in e for e in errors)


def test_every_execution_backend_is_in_the_ops_enum_of_the_task():
    assert {"cpu", "cuda", "vulkan", "directml", "coreml", "openvino", "vitisai", "webgpu"} <= set(EXECUTION_BACKENDS)


def test_the_release_archive_ships_every_module_benchmark_needs(tmp_path):
    """Applies the copy rule of scripts/release/build-artifact.sh (every realhw *.py except test_*) and imports benchmark.py from the copy."""
    import re
    import shutil
    import subprocess
    import sys
    tool = Path(__file__).resolve().parent
    script = (tool.parents[2] / "scripts" / "release" / "build-artifact.sh").read_text(encoding="utf-8")
    assert re.search(r'for module in "\$ROOT"/tools/benchmarks/realhw/\*\.py; do\s+case "\$\(basename "\$module"\)" in test_\*\) ;;', script),         "the module copy rule of build-artifact.sh changed: update this test with it"
    stage = tmp_path / "benchmark"
    stage.mkdir()
    for module in tool.glob("*.py"):
        if not module.name.startswith("test_"):
            shutil.copy(module, stage)
    assert {"benchmark.py", "storage.py", "matrix.py", "matrix_results.py", "client.py"} <= {p.name for p in stage.iterdir()}
    code = "import benchmark, matrix, matrix_results, matrix_plan, matrix_discovery, matrix_calm, matrix_state, matrix_catalog; print('ok')"
    run = subprocess.run([sys.executable, "-c", f"import sys; sys.path.insert(0, {str(stage)!r}); {code}"],
                         capture_output=True, text=True, cwd=tmp_path, timeout=60)
    assert run.stdout.strip() == "ok", run.stderr
