# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

from client import Client
from corpus import CORPORA
from hardware import inventory, loaded_gpu
from release import previous_tag


class BenchmarkTests(unittest.TestCase):
    def test_public_corpora_have_full_pins(self):
        for _, repo, pin, subset, term in CORPORA.values():
            self.assertRegex(pin, "^[0-9a-f]{40}$")
            self.assertFalse(Path(subset).is_absolute())
            self.assertTrue(term and repo)

    def test_shared_runner_is_distinct_from_local(self):
        probe = {"detectedGpus": [{"name": "Example GPU", "driverVersion": "1.0"}]}
        with patch("hardware.shutil.which", return_value=None):
            shared = inventory(probe, "CI runner (shared)", False)
            dedicated = inventory(probe, "Local machine", False)
            self.assertEqual(shared, inventory(probe, "CI runner (shared)", False))
        self.assertNotEqual(shared["id"], dedicated["id"])
        self.assertEqual("1.0", shared["devices"][1]["driver"])

    def test_kaggle_gpu_name_without_vendor_prefix(self):
        t4 = dict(kind="gpu", name="NVIDIA Tesla T4", vendor_id=0x10DE)
        self.assertEqual(t4, loaded_gpu({"devices": [t4]}, "Tesla T4"))
        self.assertIsNone(loaded_gpu({"devices": [t4]}, "Other GPU"))

    def test_previous_release_by_publication_time(self):
        releases = [{"tag_name": tag, "draft": False, "published_at": date} for tag, date in
                    [("v1.2.1", "2026-02-03"), ("v1.0.0", "2026-01-01"), ("v1.1.0", "2026-02-01")]]
        with patch("release.gh", return_value=json.dumps([releases])):
            self.assertEqual("v1.0.0", previous_tag("v1.1.0"))
            with self.assertRaises(ValueError):
                previous_tag("v1.0.0")

    def test_search_requires_hits(self):
        client = Client(1)
        client.request = Mock(return_value={"results": []})
        with self.assertRaises(ValueError):
            client.search("bench", "owner")

    def test_mcp_rejects_tool_error(self):
        client = Client(1)
        client.request = Mock(side_effect=[{"secret": "test"}, [{"result": {"isError": True}}]])
        with self.assertRaises(ValueError):
            client.mcp("bench", "owner")

    def test_failed_index_cannot_be_measured(self):
        client = Client(1)
        client.request = Mock(side_effect=[None, None, {"projects": [
            {"projectId": "bench", "lastRun": {"status": "Failed"}}]}])
        with self.assertRaises(RuntimeError):
            client.index("bench", Path(tempfile.gettempdir()))


if __name__ == "__main__":
    unittest.main()
