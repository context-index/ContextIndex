<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 -->
# ContextIndex hardware benchmark

```sh
python -m pip install psutil==7.2.2
python benchmark/benchmark.py run --release . --corpus petclinic --output results/petclinic
```

```sh
python benchmark/benchmark.py run --image ghcr.io/context-index/contextindex:VERSION --output results/docker
```

**English.** Run the first commands from an extracted release with Git and Python 3.12+. Choose `petclinic`, `efcore` or `runtime` (the collections subset). The run downloads pinned public sources and the catalog’s Qwen3 1.7B Q8 GGUF (Apache 2.0), starts a temporary installation on loopback and checks indexing, keyword search, Model Context Protocol search and one generated answer. The chat timing includes the first load. Docker requires a local Linux engine and an explicit release version. Send both JSON files to the coordinator. Results default to private. For Kaggle, after #47, attach the Linux x64 archive and its SHA256SUMS.txt as input, select an NVIDIA GPU, enable Internet and run both cells in kaggle.ipynb. Download both files from the notebook output.

**العربية.** نفّذ الأوامر الأولى من مجلد الإصدار بعد فك الضغط، باستخدام Git وPython 3.12 أو أحدث. اختر `petclinic` أو `efcore` أو `runtime` (جزء المجموعات). ينزّل الاختبار مصادر عامة بإصدارات محددة ونموذج Qwen3 1.7B Q8 بصيغة GGUF وترخيص Apache 2.0، ثم يشغّل تثبيتًا مؤقتًا محليًا ويقيس الفهرسة والبحث بالكلمات والبحث عبر بروتوكول سياق النموذج وتوليد إجابة تشمل مدتها تحميل النموذج. يتطلب Docker محركًا محليًا على Linux ورقم إصدار محددًا. أرسل ملفّي JSON إلى المنسّق. النتائج خاصة افتراضيًا. بعد إنجاز التذكرة 47، أرفق أرشيف Linux x64 وملف SHA256SUMS.txt في Kaggle، واختر وحدة NVIDIA وفعّل الإنترنت وشغّل خليتَي الدفتر ثم نزّل ملفّي النتائج.

**Deutsch.** Führe die ersten Befehle im entpackten Release mit Git und Python ab 3.12 aus. Wähle `petclinic`, `efcore` oder `runtime` (Teilbereich Collections). Der Test lädt festgelegte öffentliche Quellstände und das GGUF-Modell Qwen3 1.7B Q8 (Apache 2.0). Er startet eine temporäre lokale Installation und misst Indexierung, Stichwortsuche, Suche über das Model Context Protocol und eine Antwort einschließlich des ersten Ladevorgangs. Docker benötigt eine lokale Linux-Engine und eine genaue Releaseversion. Schick beide JSON-Dateien an die Koordination. Ergebnisse sind standardmäßig privat. Nach Ticket 47 kannst du in Kaggle das Linux-x64-Archiv und SHA256SUMS.txt anhängen, eine NVIDIA-GPU wählen, Internet aktivieren und beide Notebookzellen ausführen. Lade beide Ergebnisdateien herunter.

**Ελληνικά.** Εκτελέστε τις πρώτες εντολές στον φάκελο της αποσυμπιεσμένης έκδοσης με Git και Python 3.12 ή νεότερη. Επιλέξτε `petclinic`, `efcore` ή `runtime` (υποσύνολο συλλογών). Η δοκιμή κατεβάζει συγκεκριμένες αναθεωρήσεις δημόσιου κώδικα και το μοντέλο GGUF Qwen3 1.7B Q8 (Apache 2.0). Σε προσωρινή τοπική εγκατάσταση μετρά την ευρετηρίαση, την αναζήτηση λέξεων, την αναζήτηση μέσω Model Context Protocol και μία απάντηση μαζί με την πρώτη φόρτωση. Το Docker απαιτεί τοπική μηχανή Linux και συγκεκριμένη έκδοση. Στείλτε και τα δύο αρχεία JSON στον συντονιστή. Οι μετρήσεις είναι ιδιωτικές από προεπιλογή. Μετά το αίτημα 47, προσθέστε στο Kaggle το αρχείο Linux x64 και το SHA256SUMS.txt, επιλέξτε GPU NVIDIA, ενεργοποιήστε το διαδίκτυο, εκτελέστε τα δύο κελιά και κατεβάστε τα δύο αρχεία αποτελεσμάτων.

**Español.** Ejecuta los primeros comandos desde la versión descomprimida con Git y Python 3.12 o posterior. Elige `petclinic`, `efcore` o `runtime` (subconjunto de colecciones). La prueba descarga revisiones públicas fijas y el modelo GGUF Qwen3 1.7B Q8 (Apache 2.0). En una instalación local temporal mide la indexación, la búsqueda por palabras, la búsqueda mediante Model Context Protocol y una respuesta con su primera carga. Docker requiere un motor Linux local y una versión concreta. Envía ambos JSON al coordinador. Los resultados son privados por defecto. Tras el ticket 47, adjunta el archivo de Linux x64 y SHA256SUMS.txt a Kaggle, elige una GPU NVIDIA, activa Internet, ejecuta las dos celdas y descarga ambos archivos de resultados.

**Français.** Lancez les premières commandes depuis la version décompressée avec Git et Python 3.12 ou ultérieur. Choisissez `petclinic`, `efcore` ou `runtime` (sous-ensemble des collections). Le test télécharge des révisions publiques précises et le modèle GGUF Qwen3 1.7B Q8 (Apache 2.0). Dans une installation locale temporaire, il mesure l’indexation, la recherche par mots-clés, la recherche via Model Context Protocol et une réponse, premier chargement compris. Docker nécessite un moteur Linux local et une version précise. Transmettez les deux JSON à la coordination. Les résultats sont privés par défaut. Après le ticket 47, joignez à Kaggle l’archive Linux x64 et SHA256SUMS.txt, choisissez un GPU NVIDIA, activez Internet, exécutez les deux cellules et téléchargez les deux fichiers de résultats.

**Italiano.** Esegui i primi comandi dalla versione estratta con Git e Python 3.12 o successivo. Scegli `petclinic`, `efcore` o `runtime` (sottoinsieme delle collezioni). Il test scarica revisioni pubbliche prestabilite e il modello GGUF Qwen3 1.7B Q8 (Apache 2.0). In un’installazione locale temporanea misura indicizzazione, ricerca per parole, ricerca tramite Model Context Protocol e una risposta incluso il primo caricamento. Docker richiede un motore Linux locale e una versione specifica. Invia entrambi i JSON al coordinatore. I risultati sono privati per impostazione predefinita. Dopo il ticket 47, allega a Kaggle l’archivio Linux x64 e SHA256SUMS.txt, seleziona una GPU NVIDIA, abilita Internet, esegui entrambe le celle e scarica i due file dei risultati.

**Português.** Execute os primeiros comandos na pasta da versão extraída com Git e Python 3.12 ou superior. Escolha `petclinic`, `efcore` ou `runtime` (subconjunto de coleções). O teste descarrega revisões públicas fixas e o modelo GGUF Qwen3 1.7B Q8 (Apache 2.0). Numa instalação local temporária, mede a indexação, a pesquisa por palavras, a pesquisa via Model Context Protocol e uma resposta, incluindo o primeiro carregamento. O Docker exige um motor Linux local e uma versão específica. Envie ambos os JSON à coordenação. Os resultados são privados por predefinição. Após o pedido 47, anexe ao Kaggle o arquivo Linux x64 e SHA256SUMS.txt, escolha uma GPU NVIDIA, ative a Internet, execute as duas células e descarregue os dois ficheiros de resultados.

**Türkçe.** İlk komutları arşivden çıkardığınız sürüm dizininde Git ve Python 3.12 veya üzeriyle çalıştırın. `petclinic`, `efcore` veya `runtime` (koleksiyonlar alt kümesi) seçin. Test, herkese açık kaynakların sabit sürümlerini ve GGUF biçimindeki Qwen3 1.7B Q8 modelini (Apache 2.0) indirir. Geçici bir yerel kurulumda dizinleme, anahtar sözcük araması, Model Context Protocol üzerinden arama ve ilk yüklemeyi içeren bir yanıtın sürelerini ölçer. Docker için yerel Linux motoru ve belirli bir sürüm gerekir. Her iki JSON dosyasını koordinatöre gönderin. Sonuçlar varsayılan olarak özeldir. 47 numaralı iş tamamlanınca Linux x64 arşivini ve SHA256SUMS.txt dosyasını Kaggle’a ekleyin, NVIDIA GPU seçin, interneti açın, iki hücreyi çalıştırın ve iki sonuç dosyasını indirin.


## Device matrix: `matrix --plan` (step 1 of the matrix card, English only for now)

```sh
python benchmark.py matrix --plan [--mode quick|standard|full] [--max-cell-minutes N] [--output matrix-out] [--stores sqlite] [--no-packs] [--verbose] [--json]
python benchmark.py matrix --plan --port 5184 --api-key cix_...   # take hardware detection and the model list from a running instance
python benchmark.py matrix --calm-check [--force]                 # only the calm-machine check
```

The matrix measures every available combination of devices and backends with every catalog embedding model on one pinned project. This
step is the dry run: it starts nothing, installs nothing and sends no usage statistics. It writes two files to `--output` and prints the plan.

- **`hardware.json`**: CPU (model, cores, AVX2, AVX-512), RAM, OS and kernel, every GPU (vendor, model, memory, driver, PCI id, Vulkan) and
  every NPU. A running instance (`--port`, `--api-key`: `/api/v1/admin/embedding-hardware`, `/api/v1/admin/npu`) is preferred; `nvidia-smi`,
  `lspci`, `/sys`, the Vulkan ICD directories (Linux) or the Vulkan registry list and PowerShell CIM (Windows) fill the gaps. Software renderers
  are ignored. GPU 1 is the discrete GPU with the most memory, then the others.
- **`matrix.json`**: every cell: scenario x backend x model x store, status `planned` or `skipped` with the reason. A skipped scenario or
  backend is one cell with model `*`; a model-specific skip (not NPU-capable, not offered on that GPU by the product) names the model.
- **Models** come from the product's catalog, never a hard-coded list: `/api/v1/admin/models` of the instance, else the reader of
  `src/ContextIndex.Infrastructure/Embeddings/ModelCatalog.cs` (the catalog is C# source). The test suite fails when the catalog adds a model
  or a field the reader cannot read.
- **Scenarios**, in this order: GPU 1 alone, CPU alone, NPU alone, GPU 2 alone, CPU + NPU, CPU + each GPU, each GPU + NPU, GPU 1 + GPU 2,
  all devices. **Backends**: NVIDIA CUDA (acceleration pack), Vulkan, DirectML (Windows); AMD Vulkan, DirectML; Intel OpenVINO, Vulkan,
  DirectML; NPU VitisAI (AMD, Windows 11 24H2) or OpenVINO (Intel); CPU always. Single-device scenarios compare every backend. A
  combination uses ONE backend per member, its default (table `DEFAULT_BACKENDS` in `matrix_plan.py`: NVIDIA CUDA on Linux and DirectML
  on Windows, AMD DirectML on Windows and Vulkan on Linux, Intel OpenVINO, NPU VitisAI or OpenVINO, CPU), with one exception: a
  combination with an NVIDIA GPU runs twice, with CUDA and with Vulkan for its NVIDIA members, the others on their default.
  `--all-combination-backends` brings back the full product of every member's backends.
- **Modes** (`--mode quick|standard|full`, `--quick` is an alias for `--mode quick`): `quick` is the default model on petclinic;
  `standard` (the default) is every catalog model on petclinic; `full` is every catalog model on the dotnet/runtime subset. The mode is
  recorded in the plan, the state file and every cell (`settings.mode`, group `indexing/device-matrix-<mode>`). All modes get an
  estimate as a range, low to high: the catalog CPU reference speed scaled by this machine's threads, times a speed factor per device class
  (`DEVICE_CLASS_FACTORS`: discrete GPU 3x to 10x, iGPU 1x to 4x, NPU 0.5x to 2x, CPU 1x; PLACEHOLDER assumptions), 1 warm-up + 3
  measured runs, a fresh installation per backend set, NPU compilation on first use. The measured cells of the state file calibrate it.
  `--max-cell-minutes N` skips every cell whose estimated duration (high end) exceeds N minutes ("estimated N+ min, over
  --max-cell-minutes"); it drops the slowest CPU and NPU cells of the large models.
- **Resuming**: the state file (`matrix-state.json`) is rewritten after every cell. A finished cell is skipped on the next start, a failed
  or interrupted one runs again, and a state of another machine or mode is refused.
- **Calm machine**: a run refuses to start when the CPU load over a 10 s window is above 10 %; `--force` starts anyway and records it. On a
  laptop the AC power state is recorded (a battery run is warned about, never blocked).

- **Result records**: `--write-cells` writes one JSON per cell to `<output>/cells` in the shape of the maintainers' result schema (id
  `<date>-matrix-...`, category `indexing`, group `indexing/device-matrix-<mode>`, hardware `bench-<fingerprint>`, device, dataset, model,
  precision, placement and `settings` with the backend, execution provider and storage engine per member). A dry run writes projections
  (`status: projected`, no numbers, "never ingest"); `ops-machine.json` is the machine entry for the ops `hardware.json`. The schema is in
  the private ops repository and is never copied here: `--ops-dir <ops repo>` (or `CONTEXTINDEX_OPS_DIR`) validates the cell files against
  it; without it validation is skipped with a note. Ingest into the ops store is a later step.
- **Storage and backend in every result**: `run` and every cell record state the database and vector store (`storage`: knowledge database,
  vector store, management database, versions, `basis`) and the execution backend (`backend`, `provider`, `devices` for combinations,
  `placement_verified`) as first-class fields; the ops schema requires them from 2026-12-03. `run` reads them from the instance
  (`GET /api/v1/admin/database`, `GET /api/v1/manage/projects/{id}/storage`, `basis: reported`); when the instance does not answer they are the
  install defaults (SQLite) marked `install-default`. The instance reports no versions: pass `--knowledge-version` and `--vector-version` for a
  PostgreSQL run. Matrix cells carry the storage the matrix configures (`basis: configured`) until the runner supplies the reading of the instance.

Tests: `python -m pytest tools/benchmarks/realhw` (simulated machines: no GPU, iGPU only, NVIDIA without Vulkan, the owner's PC, Intel iGPU
and NPU, AMD dGPU on Linux; recorded tool outputs, no hardware needed).

## Machine record and recording a run (machine registry, English only for now)

Every `run` writes `hardware.json` (the machine) next to `result.json`, and the result carries a `machine` object: a stable, privacy-safe
**fingerprint** and the components as detected that day. One detection (the product's own probe first, the OS tools for the gaps) feeds `run`, the matrix and the `machine`
command.

```sh
python benchmark.py machine [--output machine.json]      # print this machine's registry record (CPU, cores, threads, RAM, every GPU with VRAM and driver, NPU, OS, disks)
python benchmark.py run --release . --corpus petclinic --device nvidia --output results/petclinic-nvidia --record --ops-dir <ops repository>
python benchmark.py record results/petclinic-nvidia --ops-dir <ops repository> [--apply]   # later, or for a matrix folder written with --write-cells
```

- **The fingerprint** is `mf1-` and 32 hex characters, a SHA-256 over the hashed OS installation id (a dedicated machine only: Windows
  MachineGuid, macOS platform UUID, Linux machine-id; the id itself is never stored), the CPU model, cores and threads, the memory class (rounded up to 4 GB), the OS family and the
  GPU PCI ids. A shared runner (Kaggle, CI, any container) has no identity of its own, so every runner with the same hardware is one machine ("hardware class"). Driver and OS
  versions, VRAM readings, disks and the NPU are recorded but not part of it: a driver update keeps the machine, a new GPU makes a new one. No host name, user name, serial
  number or MAC address is read or written. `--label` defaults to what the environment says (Kaggle and CI set theirs).
- **`--record`** hands the folder to the private ops repository's `performance/db/perf.py record --apply`, which validates against the maintainers' schema, finds the machine by its
  fingerprint (or registers it: a dedicated machine is registered private, a Kaggle class is not), writes the local database and a D1 statement file and prints the wrangler
  command. Nothing is sent, no usage statistics; the coordinator runs the printed command. Without `--ops-dir` (Kaggle, other PCs) the harness only writes the folder; record it
  later on the coordinator's PC. The schema and the database stay in the private repository and are not copied here.
- **Kaggle**: the notebook above needs nothing new (standard library and psutil). It prints the machine name and fingerprint; download `result.json` and `hardware.json` into one
  folder and record that folder on the coordinator's PC.

Tests: `python -m pytest tools/benchmarks/realhw/test_machine.py` (simulated machines: stable and changing fingerprints, shared runners, no personal data in the record).

