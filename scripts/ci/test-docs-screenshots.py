# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
"""Tests docs-screenshots-plan.py and docs-screenshots-merge.py (.github/workflows/docs-screenshots.yml) without a network.

Plan: against the real registry, valid inputs give the matrix and the ids, every invalid input is refused, no output names a branch.
Merge: against a small registry in a temporary folder, two fragments give one registry, one site metadata file and the changed images with
their manifest; an image that is no variant of its fragment's language and theme is left out.
Usage: python3 scripts/ci/test-docs-screenshots.py"""
import hashlib
import json
import os
import pathlib
import subprocess
import sys
import tempfile
import unittest

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parent.parent


def run(script, *args, cwd=ROOT, **variables):
    env = {key: value for key, value in os.environ.items() if not key.startswith("IN_")}
    return subprocess.run([sys.executable, str(HERE / script), *args], cwd=cwd, env={**env, **variables}, capture_output=True, text=True, encoding="utf-8")


def plan(**inputs):
    defaults = {"IN_LANGUAGES": "all", "IN_THEMES": "light,dark", "IN_IDS": "", "IN_EXCLUDE": "gpu,postgres", "IN_SELECTION": "outdated"}
    result = run("docs-screenshots-plan.py", **{**defaults, **inputs})
    return result.returncode, dict(line.split("=", 1) for line in result.stdout.splitlines()), result.stderr


class Plan(unittest.TestCase):
    def test_defaults(self):
        code, outputs, error = plan()
        self.assertEqual(code, 0, error)
        self.assertEqual(set(outputs), {"matrix", "ids", "selection", "seed", "count"})
        self.assertEqual(len(json.loads(outputs["matrix"])["include"]), 18)
        self.assertFalse([shot for shot in outputs["ids"].split(",") if shot.startswith(("chat/", "database-connections/"))])

    def test_selection(self):
        code, outputs, error = plan(IN_LANGUAGES="ar", IN_THEMES="dark", IN_IDS="search/", IN_SELECTION="full")
        self.assertEqual(code, 0, error)
        self.assertEqual(json.loads(outputs["matrix"]), {"include": [{"lang": "ar", "theme": "dark"}]})
        self.assertEqual(outputs["selection"], "full")
        self.assertTrue(all(shot.startswith("search/") for shot in outputs["ids"].split(",")))

    def test_invalid_inputs(self):
        for inputs in ({"IN_LANGUAGES": "xx"}, {"IN_LANGUAGES": ""}, {"IN_THEMES": "blue"}, {"IN_THEMES": ""}, {"IN_SELECTION": "all"},
                       {"IN_IDS": "no/such-shot"}, {"IN_IDS": "$(id)"}, {"IN_IDS": "../x"}, {"IN_IDS": "gpu"}, {"IN_EXCLUDE": "a;b"},
                       {"IN_IDS": "chat/"}):
            with self.subTest(inputs):
                code, outputs, _ = plan(**inputs)
                self.assertEqual((code, outputs), (1, {}))


class Merge(unittest.TestCase):
    FILES = {(lang, theme): f"img/docs/search/page.{lang}.{theme}.webp" for lang in ("en", "de") for theme in ("light", "dark")}

    def registry(self, status):
        lines = ",\n".join(f'      "{lang}.{theme}": {{ "file": "{file}", "status": "{status}" }}' for (lang, theme), file in self.FILES.items())
        return ('{\n  "languages": [{ "code": "en" }, { "code": "de" }],\n  "shots": [\n    { "id": "search/page", "variants": {\n'
                + lines + "\n    } }\n  ]\n}\n")

    def write(self, file, content):
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(content if isinstance(content, bytes) else content.encode("utf-8"))

    def fragment(self, root, lang, theme, images):
        folder = root / "fragments" / f"shots-{lang}-{theme}"
        self.write(folder / "fragment.json", json.dumps({"lang": lang, "theme": theme}))
        self.write(folder / "screenshots.registry.json", self.registry("valid"))
        self.write(folder / "screenshots.json", json.dumps({"search/page": {"en": {"dark": {"width": 9}}} | {lang: {theme: {"width": 2}}}}))
        for file, content in images.items():
            self.write(folder / "images" / file, content)

    def test_merge(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = pathlib.Path(temporary)
            self.write(root / "tools/media/screenshots/screenshots.registry.json", self.registry("outdated"))
            self.write(root / "docs-site/src/data/screenshots.json", json.dumps({"search/page": {"en": {"dark": {"width": 1}}}}))
            self.fragment(root, "en", "light", {self.FILES["en", "light"]: b"new en", self.FILES["de", "dark"]: b"another job's",
                                                "img/docs/search/unknown.en.light.webp": b"unknown"})
            self.fragment(root, "de", "light", {self.FILES["de", "light"]: b"new de"})
            self.fragment(root, "xx", "light", {})
            result = run("docs-screenshots-merge.py", "--fragments", "fragments", "--images", "images", cwd=root, GITHUB_RUN_ID="42", GITHUB_SHA="abc123")
            self.assertEqual(result.returncode, 0, result.stderr)

            variants = json.loads((root / "tools/media/screenshots/screenshots.registry.json").read_text(encoding="utf-8"))["shots"][0]["variants"]
            self.assertEqual({key: value["status"] for key, value in variants.items()},
                             {"en.light": "valid", "en.dark": "outdated", "de.light": "valid", "de.dark": "outdated"})
            metadata = json.loads((root / "docs-site/src/data/screenshots.json").read_text(encoding="utf-8"))
            self.assertEqual(metadata, {"search/page": {"en": {"dark": {"width": 1}, "light": {"width": 2}}, "de": {"light": {"width": 2}}}})

            images = root / "images"
            self.assertEqual(sorted(file.relative_to(images).as_posix() for file in images.rglob("*") if file.is_file()),
                             [self.FILES["de", "light"], self.FILES["en", "light"], "manifest.json"])
            entry = lambda key, content: [{"file": self.FILES[key], "sha256": hashlib.sha256(content).hexdigest(), "bytes": len(content)}]
            self.assertEqual(json.loads((images / "manifest.json").read_text(encoding="utf-8")),
                             {"run": "42", "commit": "abc123", "images": {"en": entry(("en", "light"), b"new en"), "de": entry(("de", "light"), b"new de")}})

    def test_no_fragments(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = pathlib.Path(temporary)
            self.write(root / "tools/media/screenshots/screenshots.registry.json", self.registry("outdated"))
            self.write(root / "docs-site/src/data/screenshots.json", "{}")
            (root / "fragments").mkdir()
            self.assertEqual(run("docs-screenshots-merge.py", "--fragments", "fragments", cwd=root).returncode, 1)


if __name__ == "__main__":
    unittest.main()
