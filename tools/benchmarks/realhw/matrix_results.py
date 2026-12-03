# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""One matrix cell as a performance result record, in the shape of the maintainers' result schema.

The schema (performance/results/result.schema.json and SCHEMA.md) lives in the private ops repository and is never copied here. The
records are built to match it; with --ops-dir (or CONTEXTINDEX_OPS_DIR) they are validated against the real schema, otherwise
validation is skipped with a note. Ingest into the ops store is a later step.
"""
import hashlib
import importlib.util
import json
import os
import re
from pathlib import Path

from corpus import CORPORA

# The storage backend, the execution backend, the provider, the devices and the placement check are first-class fields of the schema
# (storage, backend, provider, devices, placement_verified); `settings` repeats the per-device maps for readers of the old shape.
PROVIDERS = {"cpu": "CPUExecutionProvider", "cuda": "CUDAExecutionProvider", "directml": "DmlExecutionProvider",
             "openvino": "OpenVINOExecutionProvider", "vitisai": "VitisAIExecutionProvider", "vulkan": "WebGPU (Vulkan)"}
STORE_NAMES = {"sqlite": "SQLite", "pgvector": "PostgreSQL + pgvector"}
# A cell's store is the vector store: sqlite is the built-in index of a SQLite project, pgvector needs the PostgreSQL knowledge database.
KNOWLEDGE_OF = {"sqlite": "sqlite", "pgvector": "postgresql"}
CORPUS_DATASETS = {name: values[0] for name, values in CORPORA.items()}  # corpus -> dataset id in datasets.json


def slug(text):
    return re.sub(r"[^a-z0-9]+", "-", text.lower()).strip("-")


def machine_id(hardware):
    return "bench-" + hardware.fingerprint.removeprefix("hw-")


def record_id(cell, date):
    """<test date>-<slug>: the schema allows lowercase a-z, 0-9 and hyphens. A short hash keeps ids unique after slugging."""
    digest = hashlib.sha256(cell.id.encode()).hexdigest()[:6]
    return f"{date[:10]}-matrix-{slug(cell.id)[:90]}-{digest}"


def precision_of(model):
    return {"4-bit": "4bit"}.get(model.precision, model.precision) if model else None


def ops_machine(hardware):
    """The machine entry for performance/hardware.json (ids, kind, os, ram, devices) built from the discovery; for the later ingest."""
    devices = [dict(id="cpu", kind="cpu", name=hardware.cpu["model"], short="CPU", cores=hardware.cpu["cores"], threads=hardware.cpu["threads"],
                    features=[f for f, on in (("AVX2", hardware.cpu["avx2"]), ("AVX-512", hardware.cpu["avx512"])) if on])]
    for gpu in hardware.gpus:
        devices.append({k: v for k, v in dict(id=gpu.id, kind="gpu", name=gpu.name, vendor=gpu.vendor, integrated=gpu.integrated,
                                              vram_gb=round(gpu.vram_bytes / 1024**3, 1) if gpu.vram_bytes else None,
                                              pci_id=gpu.pci_id, driver=gpu.driver, apis=dict(vulkan=gpu.vulkan)).items() if v is not None})
    for npu in hardware.npus:
        devices.append({k: v for k, v in dict(id=npu.id, kind="npu", name=npu.name, vendor=npu.vendor, provider=npu.provider,
                                              driver=npu.driver).items() if v})
    os_info = hardware.os
    return dict(id=machine_id(hardware), name=f"Benchmark machine · {hardware.cpu['model']}", kind="laptop" if hardware.laptop else "desktop",
                os=f"{os_info['system']} {os_info['release']} ({os_info['version']})", ram_gb=hardware.ram_gb, devices=devices,
                software=dict(architecture=hardware.cpu["architecture"], container=hardware.container, kernel=os_info["kernel"]))


def summarize_runs(wall_seconds, chunks):
    """Metrics of the measured runs (warm-up excluded): median and range of the wall time and of the embedding throughput."""
    ordered = sorted(wall_seconds)
    median = ordered[len(ordered) // 2] if len(ordered) % 2 else (ordered[len(ordered) // 2 - 1] + ordered[len(ordered) // 2]) / 2
    return {"runs_count": len(ordered), "wall_s_median": median, "wall_s_min": ordered[0], "wall_s_max": ordered[-1],
            "chunks_per_s_median": round(chunks / median, 3), "chunks_per_s_min": round(chunks / ordered[-1], 3),
            "chunks_per_s_max": round(chunks / ordered[0], 3)}


def cell_backend(cell):
    """(backend, provider, devices) of a cell for the first-class fields. One backend on every device is that backend; different backends
    are `mixed` (the per-device map stays in settings.backends). A cell without a placement (skipped) ran nothing: backend none."""
    backends = list(dict.fromkeys(cell.placement.values()))
    if not backends:
        return "none", None, None
    providers = " + ".join(dict.fromkeys(PROVIDERS.get(b, b) for b in cell.placement.values()))
    return (backends[0] if len(backends) == 1 else "mixed"), providers, (list(cell.devices) if len(cell.devices) > 1 else None)


def cell_storage(cell, reported=None):
    """The `storage` object of a cell. `reported` (the runner's reading of the instance, see storage.instance_storage) wins; otherwise
    the storage the matrix configures for the cell: the cell's store as vector store, its knowledge engine, and the same engine for the
    management database (marked `configured`: set up by the runner, not read back). Versions are null: the instance does not report them."""
    if reported:
        return dict(reported)
    knowledge = KNOWLEDGE_OF.get(cell.store)
    if knowledge is None:  # a skipped cell names no store ("*"): nothing ran; the install default is stated as such
        return dict(knowledge="none", knowledge_version=None, vector="none", vector_version=None, management="sqlite",
                    basis="install-default", evidence="the cell was skipped: no store ran")
    return dict(knowledge=knowledge, knowledge_version=None, vector=cell.store, vector_version=None, management=knowledge, basis="configured",
                evidence=f"the matrix configures the instance for store {cell.store}; the management database is assumed to use the same engine")


def cell_result(cell, plan, date, outcome=None, build=None, calm=None, visibility="private"):
    """The result record of one cell. outcome is the runner's answer for a measured cell:
    dict(metrics=..., placement="text of what really ran", verified=True|False, run_wall_s=[...], raw=[paths]).
    Without an outcome (a dry run) the record is a projection with no numbers, marked as not measured."""
    hardware, model = plan.hardware, next((m for m in plan.models if m.id == cell.model), None)
    settings = dict(matrix_cell=cell.id, mode=plan.mode, scenario=cell.scenario, devices=list(cell.devices),
                    backends={d: b for d, b in cell.placement.items()},
                    providers={d: PROVIDERS.get(b, b) for d, b in cell.placement.items()},
                    storage_engine=STORE_NAMES.get(cell.store, cell.store), vector_store=cell.store, install=cell.install,
                    corpus=plan.corpus, warmup_runs=plan.warmup_runs, measured_runs=plan.measured_runs,
                    calm_forced=bool(calm and calm.get("forced")), ac_power=(calm or {}).get("ac_power"))
    backend, provider, devices = cell_backend(cell)
    record = dict(visibility=visibility, id=record_id(cell, date), date=date, category="indexing",
                  title=f"Device matrix: embedding on {plan.corpus}", group=f"indexing/device-matrix-{plan.mode}",
                  variant=f"{cell.scenario} {cell.backend_label}", build=dict(build or {}),
                  hardware=machine_id(hardware), device=cell.devices[0] if len(cell.devices) == 1 else None,
                  dataset=CORPUS_DATASETS.get(plan.corpus), model=model.id if model else None, precision=precision_of(model),
                  storage=cell_storage(cell, (outcome or {}).get("storage")), backend=backend, provider=provider,
                  placement_verified=False, settings=settings, metrics={}, source=dict(doc="tools/benchmarks/realhw/matrix.py"))
    if devices:
        record["devices"] = devices
    if outcome is None:
        record.update(status="projected", outcome="planned (dry run), not measured: never ingest" if cell.status == "planned"
                      else f"skipped: {cell.reason}", placement=None,
                      notes="Written by matrix --plan. No number in this record was measured.")
        return record
    verified = bool(outcome.get("verified"))
    record.update(status="measured", metrics=dict(outcome.get("metrics", {})), placement=outcome.get("placement"),
                  outcome="passed" if verified else "placement not verified: not comparable")
    if outcome.get("raw"):
        record["source"]["raw"] = list(outcome["raw"])
    settings["placement_verified"] = verified
    record["placement_verified"] = verified
    return record


# ---------- validation against the private schema ----------

def ops_performance_dir(ops_dir):
    """--ops-dir may name the ops repository or its performance folder."""
    base = Path(ops_dir)
    for candidate in (base / "performance", base):
        if (candidate / "results" / "result.schema.json").is_file():
            return candidate
    return None


def load_validator(performance_dir):
    """Validator of the ops repository (tools/perflib.py, the code its own validate.py uses), else the jsonschema package."""
    perflib = performance_dir / "tools" / "perflib.py"
    schema = json.loads((performance_dir / "results" / "result.schema.json").read_text(encoding="utf-8"))
    if perflib.is_file():
        spec = importlib.util.spec_from_file_location("ops_perflib", perflib)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)

        def validate(record):
            errors = list(module.schema_errors(record, schema))
            if not errors and hasattr(module, "new_record_errors"):
                errors += module.new_record_errors(record)  # records from 2026-12-03 must state storage, backend and placement_verified
            if not errors:
                for key in record.get("metrics", {}):
                    if module.metric_unit(key)[0] is None:
                        errors.append(f"metric '{key}' names no unit (SCHEMA.md)")
                    base, part = module.split_range(key)
                    if part and base + ("_max" if part == "min" else "_min") not in record["metrics"]:
                        errors.append(f"range metric '{key}' without its pair")
                if not record.get("metrics") and not record.get("outcome"):
                    errors.append("no metrics and no outcome")
            return errors
        return validate
    try:
        import jsonschema
    except ImportError:
        return None
    return lambda record: [e.message for e in jsonschema.Draft202012Validator(schema).iter_errors(record)]


def reference_warnings(record, performance_dir):
    """Ids the ops store does not know yet (the ingest has to add them): hardware, dataset and model."""
    warnings = []
    for key, file, listing in (("hardware", "hardware.json", "machines"), ("dataset", "datasets.json", None), ("model", "models.json", None)):
        value = record.get(key)
        path = performance_dir / file
        if not value or not path.is_file():
            continue
        data = json.loads(path.read_text(encoding="utf-8"))
        items = data.get(listing) if listing else next((v for v in data.values() if isinstance(v, list)), [])
        if value not in {item["id"] for item in items or []}:
            warnings.append(f"{key} '{value}' is not in {file}")
    return warnings


def validate_records(records, ops_dir=None):
    """(errors, notes). Without an ops directory validation is skipped with a note; unknown references are notes, not errors."""
    ops_dir = ops_dir or os.getenv("CONTEXTINDEX_OPS_DIR")
    if not ops_dir:
        return [], ["result validation skipped: no --ops-dir / CONTEXTINDEX_OPS_DIR (the schema is in the private ops repository)"]
    performance = ops_performance_dir(ops_dir)
    if performance is None:
        return [f"{ops_dir}: no performance/results/result.schema.json found"], []
    validate = load_validator(performance)
    if validate is None:
        return [], ["result validation skipped: the ops repository has no tools/perflib.py and the jsonschema package is not installed"]
    errors, notes = [], []
    for record in records:
        errors += [f"{record['id']}: {e}" for e in validate(record)]
    seen = set()
    for record in records:
        for warning in reference_warnings(record, performance):
            if warning not in seen:
                seen.add(warning)
                notes.append(f"to add at ingest: {warning}")
    notes.insert(0, f"{len(records)} records validated against {performance / 'results' / 'result.schema.json'}")
    return errors, notes


def write_cells(plan, directory, date, ops_dir=None, outcomes=None):
    """Write one JSON file per cell and validate them. Returns (paths, errors, notes)."""
    directory = Path(directory)
    directory.mkdir(parents=True, exist_ok=True)
    records = [cell_result(cell, plan, date, (outcomes or {}).get(cell.id)) for cell in plan.cells]
    paths = []
    for cell, record in zip(plan.cells, records):
        path = directory / (record["id"] + ".json")
        path.write_text(json.dumps(record, indent=2) + "\n", encoding="utf-8")
        paths.append(path)
    errors, notes = validate_records(records, ops_dir)
    return paths, errors, notes
