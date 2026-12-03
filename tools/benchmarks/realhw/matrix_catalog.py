# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""The embedding models of the product's catalog: from a running instance, else from the shipped catalog source.

Never a hard-coded list. The running instance (GET /api/v1/admin/models) is the authority; without one the reader below parses
src/ContextIndex.Infrastructure/Embeddings/ModelCatalog.cs (the catalog itself is C# source, the product ships no JSON for it).
test_matrix.py fails when the catalog adds a model or a field this reader cannot read.
"""
import re
from dataclasses import dataclass
from pathlib import Path

CATALOG_SOURCE = Path(__file__).resolve().parents[3] / "src" / "ContextIndex.Infrastructure" / "Embeddings" / "ModelCatalog.cs"


@dataclass(frozen=True)
class EmbeddingModel:
    id: str
    display_name: str
    dimensions: int
    precision: str  # fp32, fp16, int8, 4-bit (the first word of the catalog's variant)
    prefer_gpu: bool = False
    gpu_variant_id: str | None = None
    cpu_variant_id: str | None = None
    total_bytes: int = 0
    reference_chunks_per_second: float | None = None  # CPU, reference machine (24 logical processors)
    reference_gpu_chunks_per_second: float | None = None


def precision_of(variant):
    word = (variant or "").strip().split(" ", 1)[0].lower()
    return word or "unknown"


_CONSTANT = re.compile(r'public const string (\w+) = "([^"]*)";')
_START = re.compile(r"new CatalogModel\(")
_LIST_END = re.compile(r"^    \];", re.MULTILINE)
_TEXT = r'(?:"([^"]*)"|(\w+))'


def _resolve(match, constants, name):
    literal, constant = match.groups()
    if literal is not None:
        return literal
    if constant not in constants:
        raise ValueError(f"Catalog source: {name} refers to the unknown constant {constant}")
    return constants[constant]


def parse_source(text):
    """Parse ModelCatalog.cs. Strict: a model block the reader cannot read raises instead of being skipped."""
    constants = dict(_CONSTANT.findall(text))
    starts = [m.start() for m in _START.finditer(text)]
    if not starts:
        raise ValueError("Catalog source: no 'new CatalogModel(' found")
    end = _LIST_END.search(text, starts[-1])
    if not end:
        raise ValueError("Catalog source: end of the Models list not found")
    bounds = starts + [end.start()]
    models = []
    for begin, stop in zip(bounds, bounds[1:]):
        block = text[begin:stop]

        def need(pattern, what):
            found = re.search(pattern, block)
            if not found:
                raise ValueError(f"Catalog source: {what} missing in the model block starting {block[:80]!r}")
            return found

        def optional_id(name):
            found = re.search(name + r"\s*=\s*" + _TEXT, block)
            return _resolve(found, constants, name) if found else None

        model_id = _resolve(need(r"\bId:\s*" + _TEXT, "Id"), constants, "Id")
        sizes = [int(s.replace("_", "")) for s in re.findall(r"new ModelFile\([^;]*?,\s*([\d_]+)\)", block)]
        cps = re.search(r"ReferenceChunksPerSecond\s*=\s*([\d.]+)", block)
        gpu_cps = re.search(r"ReferenceGpuChunksPerSecond\s*=\s*([\d.]+)", block)
        models.append(EmbeddingModel(
            id=model_id,
            display_name=need(r'DisplayName:\s*"([^"]*)"', "DisplayName")[1],
            dimensions=int(need(r"Dimensions:\s*(\d+)", "Dimensions")[1]),
            precision=precision_of(need(r'Variant\s*=\s*"([^"]*)"', "Variant")[1]),
            prefer_gpu=bool(re.search(r"PreferGpu:\s*true", block)),
            gpu_variant_id=optional_id("GpuVariantId"),
            cpu_variant_id=optional_id("CpuVariantId"),
            total_bytes=sum(sizes),
            reference_chunks_per_second=float(cps[1]) if cps else None,
            reference_gpu_chunks_per_second=float(gpu_cps[1]) if gpu_cps else None))
    ids = [m.id for m in models]
    if len(set(ids)) != len(ids):
        raise ValueError("Catalog source: duplicate model ids " + ", ".join(ids))
    return models


def models_from_source(path=CATALOG_SOURCE):
    return parse_source(Path(path).read_text(encoding="utf-8"))


def models_from_api(payload):
    """The answer of GET /api/v1/admin/models (id, displayName, dimensions, variant, totalBytes, referenceChunksPerSecond)."""
    return [EmbeddingModel(id=item["id"], display_name=item.get("displayName") or item["id"],
                           dimensions=int(item.get("dimensions") or 0), precision=precision_of(item.get("variant")),
                           total_bytes=int(item.get("totalBytes") or 0),
                           reference_chunks_per_second=item.get("referenceChunksPerSecond") or None)
            for item in payload]


def load_models(api_payload=None, source=CATALOG_SOURCE):
    """(models, origin). The instance's list decides which models exist; the source adds what the API does not carry
    (GPU variants, the GPU reference speed) when it is at hand and names the same model."""
    shipped = {}
    if source is not None and Path(source).is_file():
        shipped = {m.id: m for m in models_from_source(source)}
    if api_payload is None:
        if not shipped:
            raise FileNotFoundError("No running instance and no catalog source: cannot list the embedding models")
        return list(shipped.values()), "source:" + Path(source).name
    models = []
    for model in models_from_api(api_payload):
        extra = shipped.get(model.id)
        if extra:
            model = EmbeddingModel(**{**model.__dict__, "prefer_gpu": extra.prefer_gpu, "gpu_variant_id": extra.gpu_variant_id,
                                      "cpu_variant_id": extra.cpu_variant_id,
                                      "reference_gpu_chunks_per_second": extra.reference_gpu_chunks_per_second,
                                      "reference_chunks_per_second": model.reference_chunks_per_second or extra.reference_chunks_per_second})
        models.append(model)
    return models, "api"
