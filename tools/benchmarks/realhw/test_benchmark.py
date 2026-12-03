# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
from argparse import Namespace
from contextlib import nullcontext
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import Mock, patch

from client import Client
from corpus import CORPORA
from benchmark import chat_placement, measure
from hardware import inventory, loaded_gpu
from host import Compose
from release import previous_tag
from test_matrix import FakeEnvironment


class BenchmarkTests(unittest.TestCase):
    def test_public_corpora_have_full_pins(self):
        for _, repo, pin, subset, term in CORPORA.values():
            self.assertRegex(pin, "^[0-9a-f]{40}$")
            self.assertFalse(Path(subset).is_absolute())
            self.assertTrue(term and repo)

    def test_shared_runner_is_distinct_from_local(self):
        probe = {"detectedGpus": [{"name": "Example GPU", "driverVersion": "1.0"}]}
        env = FakeEnvironment("Linux")
        shared = inventory(probe, "CI runner (shared)", False, env=env)
        dedicated = inventory(probe, "Local machine", False, env=env)
        self.assertEqual(shared, inventory(probe, "CI runner (shared)", False, env=env))
        self.assertNotEqual(shared["id"], dedicated["id"])
        self.assertEqual("1.0", shared["devices"][1]["driver"])

    def test_kaggle_gpu_name_without_vendor_prefix(self):
        t4 = dict(kind="gpu", name="NVIDIA Tesla T4", vendor_id=0x10DE)
        self.assertEqual(t4, loaded_gpu({"devices": [t4]}, "Tesla T4"))
        self.assertIsNone(loaded_gpu({"devices": [t4]}, "Other GPU"))

    def test_nvidia_fallback_writes_the_pair_unless_gpu_is_required(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            args = Namespace(corpus="petclinic", mirror=None, cached_model=None, release=root, previous=None,
                             image=None, device="nvidia", restore=False, label="Kaggle GPU", visibility="private",
                             require_gpu=False, output=root / "measurement")
            inventory = dict(id="test", devices=[dict(id="cpu", kind="cpu")])
            client = Mock()
            client.index.return_value = client.chat.return_value = client.mcp.return_value = client.search.return_value = 1
            probe = dict(nvidiaVulkanReason="NVIDIA_DRIVER_CAPABILITIES does not include graphics.")
            chat = dict(acceleration=dict(effective=True, backend="cpu", layersOffloaded=0))
            database = dict(provider="sqlite")
            project = dict(storage="sqlite", provider="sqlite")
            client.request.side_effect = [probe, {}, chat, database, project] * 2
            host = Mock(gpu_unavailable=None)
            host.running.side_effect = lambda: nullcontext()
            host.cli.return_value = "1.0.0"
            with (patch("benchmark.checkout", return_value=root), patch("benchmark.Archive", return_value=host),
                  patch("benchmark.Client", return_value=client), patch("benchmark.inventory", return_value=inventory)):
                measure(args, root)
                result = json.loads((args.output / "result.json").read_text())
                self.assertEqual(inventory, json.loads((args.output / "hardware.json").read_text()))
                self.assertFalse(result["settings"]["gpu_available"])
                self.assertIn("GPU not available", result["notes"])
                self.assertEqual("cpu", result["device"])
                self.assertEqual(("cpu", "llama.cpp CPU", True, "reported"),
                                 (result["backend"], result["provider"], result["placement_verified"], result["execution_basis"]))
                self.assertEqual(dict(knowledge="sqlite", vector="sqlite", management="sqlite", basis="reported"),
                                 {k: result["storage"][k] for k in ("knowledge", "vector", "management", "basis")})
                self.assertIsNone(result["storage"]["knowledge_version"])
                self.assertEqual("GPU not available: " + probe["nvidiaVulkanReason"], result["settings"]["steps"]["chat"]["status"])
                args.require_gpu = True
                args.output = root / "strict"
                with self.assertRaisesRegex(ValueError, "GPU not available"):
                    measure(args, root)
                self.assertFalse(args.output.exists())

    def test_nvidia_compose_requests_graphics_and_retries_without_a_missing_device(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            host = Compose("example:1", root, root, 5184, "test", root / "compose.yaml", nvidia=True)
            overlay = json.loads((root / "compose.nvidia.json").read_text())["services"]["contextindex"]
            self.assertEqual("compute,utility,graphics", overlay["environment"]["NVIDIA_DRIVER_CAPABILITIES"])
            devices = overlay["deploy"]["resources"]["reservations"]["devices"]
            self.assertEqual([dict(driver="nvidia", count="all", capabilities=["gpu"])], devices)
            unavailable = Mock(returncode=1, stderr="could not select device driver nvidia")
            with patch("host.subprocess.run", side_effect=[unavailable, Mock(), Mock()]) as run, patch("host.wait_ready"):
                with host.running():
                    self.assertIn("NVIDIA", host.gpu_unavailable)
            self.assertIn(str(root / "compose.nvidia.json"), run.call_args_list[0].args[0])
            self.assertNotIn(str(root / "compose.nvidia.json"), run.call_args_list[1].args[0])

    def test_coreml_fallback_measures_cpu_when_the_adapter_is_absent(self):
        client = Client(1)
        model = "multilingual-e5-small"
        execution = dict(loaded=True, onGpu=False, backend=None)
        profile = dict(profileId="default", running=execution)
        client.request = Mock(side_effect=[{}, [dict(id=model, state=dict(installed=True))], {}, {}, dict(profiles=[profile])])
        step = client.coreml(False)
        self.assertEqual("cpu", client.request.call_args_list[2].args[1]["device"])
        self.assertEqual(("cpu", "cpu"), (step["device"], step["backend"]))
        self.assertIn("GPU not available", step["status"])

    def test_actual_gpu_is_recorded_on_vendor_mismatch(self):
        gpu = dict(id="gpu-1", kind="gpu", vendor_id=0x1002, name="AMD")
        acceleration = dict(backend="vulkan", effective=True, layersOffloaded=8, deviceName="AMD")
        step = chat_placement("nvidia", acceleration, dict(devices=[gpu]), {})
        self.assertEqual("gpu-1", step["device"])
        self.assertIn("GPU not available", step["status"])
        gpu.update(vendor_id=0x10DE, name="Tesla T4")
        acceleration["deviceName"] = "Tesla T4"
        self.assertNotIn("status", chat_placement("nvidia", acceleration, dict(devices=[gpu]), {}))
        acceleration.update(backend="cpu", layersOffloaded=0, reasonDetail="Only the CPU backend is loaded")
        self.assertIn("Only the CPU backend is loaded", chat_placement("nvidia", acceleration, dict(devices=[gpu]), {})["status"])
        acceleration["effective"] = False
        with self.assertRaises(ValueError):
            chat_placement("nvidia", acceleration, dict(devices=[gpu]), {})

    def test_pack_fallback_reports_the_models_reason_not_the_vulkan_diagnosis(self):
        gpu = dict(id="gpu-1", kind="gpu", vendor_id=0x10DE, name="Tesla T4")
        probe = dict(nvidiaVulkanReason="NVIDIA_DRIVER_CAPABILITIES does not include graphics.")
        detail = "Tesla T4: 3.5 tokens/s on the GPU, 7.7 tokens/s on the CPU."
        acceleration = dict(effective=True, backend="cpu", layersOffloaded=0, deviceName="Tesla T4", reason="slower-than-cpu",
                            reasonDetail=detail, nativeLibrary="llama.cpp CUDA 12 (acceleration pack)",
                            nvidiaVulkanReason=probe["nvidiaVulkanReason"])
        self.assertEqual("GPU not available: " + detail, chat_placement("nvidia", acceleration, dict(devices=[gpu]), probe)["status"])
        # Without the pack the self-test verdict is still the reason; the Vulkan diagnosis only explains a GPU Vulkan never offered.
        acceleration["nativeLibrary"] = "llama.cpp Vulkan (CPU AVX2)"
        self.assertEqual("GPU not available: " + detail, chat_placement("nvidia", acceleration, dict(devices=[gpu]), probe)["status"])
        acceleration.update(reason="probe-failed", reasonDetail="vkCreateInstance failed", nativeLibrary="llama.cpp CPU (AVX2)")
        self.assertEqual("GPU not available: " + probe["nvidiaVulkanReason"],
                         chat_placement("nvidia", acceleration, dict(devices=[gpu]), probe)["status"])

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
