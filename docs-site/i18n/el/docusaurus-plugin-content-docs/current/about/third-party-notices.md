---
title: "Γνωστοποιήσεις τρίτων"
description: "Στοιχεία τρίτων που διανέμονται μαζί με το ContextIndex, με τις άδειές τους."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Οι βιβλιοθήκες, τα εγγενή περιβάλλοντα εκτέλεσης, οι γραμματοσειρές και τα εικονίδια που διανέμονται μαζί με το ContextIndex, καθώς και τα μοντέλα που μπορεί να κατεβάσει ένας διαχειριστής, με τις
άδειές τους. Ο επίσημος κατάλογος βρίσκεται στο
[`THIRD-PARTY-NOTICES.md`](https://github.com/context-index/ContextIndex/blob/main/THIRD-PARTY-NOTICES.md) στο αποθετήριο· περιλαμβάνεται
επίσης στο αρχείο κάθε έκδοσης. Αυτή η σελίδα εμφανίζει το ίδιο περιεχόμενο για την παρούσα έκδοση.

Το ContextIndex είναι λογισμικό διαθέσιμου πηγαίου κώδικα βάσει της ContextIndex Source Available License (CISAL) 1.1 (`LICENSE.md`). Χρησιμοποιεί τα ακόλουθα στοιχεία τρίτων:

> This product contains ContextIndex Engine, copyright © 2026 Husam Ebish, used under the ContextIndex Engine Source Available License 1.0.

| Στοιχείο | Άδεια | Χρήση |
|---|---|---|
| .NET, ASP.NET Core, EF Core, Microsoft.Data.Sqlite, System.Numerics.Tensors | MIT | περιβάλλον εκτέλεσης, ιστός, μόνιμη αποθήκευση |
| Npgsql, Npgsql.EntityFrameworkCore.PostgreSQL, Pgvector | PostgreSQL / MIT | πάροχος PostgreSQL |
| Dapper | Apache-2.0 | πρόσβαση σε δεδομένα |
| ModelContextProtocol (C# SDK) | Apache-2.0 (άδεια πακέτου· οι συνεισφορές των οποίων η άδεια δεν έχει αλλάξει ακόμη παραμένουν υπό την MIT) | διακομιστής MCP |
| Scalar.AspNetCore | MIT | διαδραστική τεκμηρίωση API |
| OpenIddict (AspNetCore, EntityFrameworkCore) | Apache-2.0 | διακομιστής εξουσιοδότησης OAuth 2.1 για απομακρυσμένους πελάτες MCP, μοντέλο δεδομένων ταυτότητας |
| Markdig | BSD-2-Clause | συντακτική ανάλυση Markdown |
| ZXing.Net 0.16.11 (Michael Jahn, https://github.com/micjahn/ZXing.Net) | Apache-2.0 | κωδικοί QR των συνδέσμων δωρεάς στη σελίδα *Υποστήριξη του ContextIndex*, με τοπική κωδικοποίηση |
| Otp.NET 1.4.1 (Kyle Spearrin, https://github.com/kspearrin/Otp.NET) | MIT | κωδικοί μίας χρήσης βάσει χρόνου (RFC 6238) των εφαρμογών ελέγχου ταυτότητας, με τοπικό υπολογισμό |
| YamlDotNet | MIT | μεταδεδομένα αρχής αρχείου |
| ContextIndex Engine 0.1.0-preview.2: ContextIndex.Engine, ContextIndex.Engine.Analyzers.Pdf, ContextIndex.Engine.Abstractions (Copyright © 2026 Husam Ebish, https://github.com/context-index/ContextIndex-Engine) | ContextIndex Engine Source Available License 1.0 (`LICENSES/LicenseRef-ContextIndex-Engine-1.0.md`) | κείμενο συνημμένων PDF, διαβάζεται σε ξεχωριστή διεργασία με όρια; αποκωδικοποίηση κειμένου των αρχείων που ευρετηριάζονται (κωδικοποίηση, δυαδικά και παραγόμενα αρχεία) |
| AngleSharp | MIT | συντακτική ανάλυση HTML/SVG |
| Microsoft.CodeAnalysis (Roslyn) | MIT | ανάλυση C# |
| Microsoft.SqlServer.TransactSql.ScriptDom | MIT | συντακτική ανάλυση T-SQL |
| TreeSitter.DotNet 1.3.0 (Copyright 2025 Marius Greuel, https://github.com/mariusgreuel/tree-sitter-dotnet-bindings): συνδέσεις .NET και το εγγενές περιβάλλον εκτέλεσης Tree-sitter 0.26.3 (https://github.com/tree-sitter/tree-sitter, Copyright (c) 2018 Max Brunsfeld), με build για κάθε πλατφόρμα | MIT | συντακτικά δέντρα για TypeScript, JavaScript, σενάρια Vue και Svelte, Python, Java, Go, Rust, PHP, Ruby, C, C++, Scala, σενάρια κελύφους, Haskell και Julia (docs/ANALYZERS.md, «Tree-sitter»)· διανέμονται μόνο το περιβάλλον εκτέλεσης της πλατφόρμας προορισμού και οι παρακάτω γραμματικές, ενώ οι υπόλοιπες γραμματικές του πακέτου δεν διανέμονται |
| Γραμματικές Tree-sitter όπως παράγονται από το build του TreeSitter.DotNet 1.3.0: tree-sitter-typescript (TypeScript και TSX, commit 75b3874· Copyright (c) 2017 Max Brunsfeld), tree-sitter-javascript (58404d8· Copyright (c) 2014 Max Brunsfeld), tree-sitter-python (26855ea· Copyright (c) 2016 Max Brunsfeld), tree-sitter-java (e10607b· Copyright (c) 2017 Ayman Nadeem), tree-sitter-go (2346a3a· Copyright (c) 2014 Max Brunsfeld), tree-sitter-rust (261b202· Copyright (c) 2017 Maxim Sokolov), tree-sitter-php (7d07b41· Copyright (c) 2017 Josh Vera, GitHub), tree-sitter-ruby (89bd7a8· Copyright (c) 2016 Rob Rix), tree-sitter-c (ae19b67· Copyright (c) 2014 Max Brunsfeld), tree-sitter-cpp (12bd6f7· Copyright (c) 2014 Max Brunsfeld), tree-sitter-scala (97aead1· Copyright (c) 2018 Max Brunsfeld και GitHub), tree-sitter-bash (a06c2e4· Copyright (c) 2017 Max Brunsfeld), tree-sitter-haskell (0975ef7· Copyright (c) 2014 Max Brunsfeld), tree-sitter-julia (e0f9dcd· Copyright (c) 2018 Max Brunsfeld, GitHub), όλες από το https://github.com/tree-sitter (στα commit που ορίζει το TreeSitter.DotNet 1.3.0) | MIT | πίνακες συντακτικής ανάλυσης αυτών των γλωσσών (εγγενείς βιβλιοθήκες `tree-sitter-*`· οι υπόλοιπες γραμματικές του πακέτου δεν διανέμονται) |
| Microsoft.ML.OnnxRuntime | MIT | τοπική εξαγωγή συμπερασμάτων για ενσωματώσεις |
| Microsoft.ML.OnnxRuntime.Gpu.Linux (το αρχείο έκδοσης για Linux x64, η εικόνα κοντέινερ για `linux/amd64` και οι κατασκευές σε Linux x64, εκτός αν γίνουν με `-p:ContextIndexOnnxGpuCore=false`) | MIT | ο πυρήνας του ONNX Runtime και η βιβλιοθήκη γέφυρας παρόχων της έκδοσης με υποστήριξη CUDA, ώστε ο πάροχος CUDA του πρόσθετου επιτάχυνσης NVIDIA να μπορεί να ζευγαρωθεί με αυτά· οι πάροχοι CUDA και TensorRT του πακέτου δεν διανέμονται (το πρόσθετο κατεβάζει τον δικό του πάροχο) |
| Microsoft.ML.OnnxRuntime.DirectML (τα αρχεία εκδόσεων για Windows και τα build στα Windows, εκτός αν έγιναν με `-p:ContextIndexDirectML=false`) | MIT | εξαγωγή συμπερασμάτων για ενσωματώσεις μέσω GPU· χρησιμοποιεί το `DirectML.dll` που διανέμεται μαζί με τα Windows. Το αναδιανεμόμενο πακέτο DirectML (`Microsoft.AI.DirectML`, Microsoft Software License Terms) ανακτάται κατά το restore, αλλά εξαιρείται από την έξοδο και δεν διανέμεται· στα Windows 10 ένας διαχειριστής μπορεί να το κατεβάσει από το nuget.org κατά τον χρόνο εκτέλεσης, αφού αποδεχτεί την άδειά του (η οποία εμφανίζεται από το πακέτο), οπότε το `DirectML.dll` και η άδεια διατηρούνται στον κατάλογο δεδομένων. |
| PDFsharp / MigraDoc 6.2.x | MIT | αναφορές PDF (οι εκδόσεις 6.5 και μεταγενέστερες διατίθενται υπό την AGPL-3.0 ή εμπορική άδεια· μην αναβαθμίσεις χωρίς απόφαση για την άδεια χρήσης) |
| OpenTelemetry .NET | Apache-2.0 | τηλεμετρία (προαιρετική) |
| MailKit 5.0.0 και η εξάρτησή του MimeKit.Core 5.0.0 (Jeffrey Stedfast, https://github.com/jstedfast/MailKit· από την έκδοση 5.0 χωρίς BouncyCastle) | MIT | ειδοποιήσεις μέσω ηλεκτρονικού ταχυδρομείου με SMTP (STARTTLS / TLS) |
| Γραμματοσειρές Noto Sans (ενσωματωμένες στις αναφορές) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL.txt`) | απόδοση PDF (λατινικά, ελληνικά, κυριλλικά) |
| Noto Sans Arabic Regular 2.013 (στατικό TTF με υποδείξεις απόδοσης από το notofonts, ενσωματωμένο στις αναφορές) | SIL Open Font License 1.1 (`src/ContextIndex.Modules.Reports/Fonts/OFL-NotoSansArabic.txt`) | απόδοση αραβικού κειμένου σε PDF |
| Inter, JetBrains Mono (υποσύνολα μεταβλητών γραμματοσειρών ιστού latin, latin-ext και greek), Space Grotesk (latin, latin-ext· μεταβλητό πάχος 300–700· Copyright 2020 The Space Grotesk Project Authors, https://github.com/floriankarsten/space-grotesk), όπως διανέμονται από το Google Fonts | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-*.txt`) | γραμματοσειρές της διεπαφής ιστού με αυτοφιλοξενία (`src/ContextIndex.Web/wwwroot/fonts`)· η Space Grotesk SemiBold χρησιμοποιείται για το λεκτικό σήμα της επωνυμίας (`docs/brand`) και τις επικεφαλίδες προβολής |
| Noto Sans Arabic (υποσύνολο μεταβλητής γραμματοσειράς ιστού arabic, Google Fonts v33, `noto-sans-arabic.woff2`· SHA-256 `ce85091f020920b65762b387b194ef59457ea5b25b760f2dcc35240a94bb8669`), Copyright 2022 The Noto Project Authors | SIL Open Font License 1.1 (`src/ContextIndex.Web/wwwroot/fonts/OFL-NotoSansArabic.txt`) | αραβική γλώσσα διεπαφής, με αυτοφιλοξενία (`src/ContextIndex.Web/wwwroot/fonts`) |
| flag-icons 7.6.0 (lipis/flag-icons, https://github.com/lipis/flag-icons· πακέτο npm `flag-icons`): εννέα σημαίες 4:3 που αντιγράφηκαν χωρίς τροποποίηση από το `flags/4x3/` (`us`, `ch`, `sy`, `tr`, `fr`, `es`, `it`, `pt`, `gr`)· το `sy.svg` είναι η τρέχουσα σημαία της Συρίας (πράσινο-λευκό-μαύρο με τρία κόκκινα αστέρια, υιοθετήθηκε το 2025). SHA-256: us `e7be4240cf57987926673708f09233be1ab6bdf35acc7b86bd32a263f197a2a7`, ch `ac676cd39d7032988598ef2dd73f6bebcd767738e3e469705d6a437835ac485c`, sy `04c5e853ade8f2e5585a3c42e9c1a1a80248125acf6a44afa85e9bbf36cd96c5`, tr `256a1d6afbedb9f731566982331a1cd1ad14aba211b8a61d338855879505e74f`, fr `a526851c372e3372b1596be71af355ea72b1650bbc4c06e6e2c226900d3de6cc`, es `f9cfaff858e95f830733ade9591037b5322dfb5827a53b70956a3d190bb49b9a`, it `9fa88118818d9b64838f578e2babcca3d0630aed21b5c33b34aff7ac5ce506bc`, pt `a7a2cf0b44aaaaf4f3bdc0ee0fa308ec7085bdfedd3f72da1473d43fd2a569fb`, gr `a184070f7678b06777be8ac38cb05ba41829591a6dac9b64b2b72db66aec82f5` | MIT (`src/ContextIndex.Web/wwwroot/lib/flag-icons/LICENSE.txt`) | σημαίες του επιλογέα γλώσσας, με αυτοφιλοξενία στο `src/ContextIndex.Web/wwwroot/lib/flag-icons` (χωρίς CDN· τα Windows δεν αποδίδουν emoji σημαιών) |
| Cytoscape.js 3.34.4 (`dist/cytoscape.esm.min.mjs` του πακέτου npm, χωρίς τροποποίηση, ως `cytoscape.esm.min.js`· SHA-256 `0d7e373a706f0f01d6fb7a6ccf04988c01307cee1c2f9bcc7b068e9f6b431e3f`) | MIT (`src/ContextIndex.Web/wwwroot/lib/cytoscape/LICENSE.txt`) | καμβάς γράφου του Εξερευνητή αρχιτεκτονικής & γράφων, με αυτοφιλοξενία στο `src/ContextIndex.Web/wwwroot/lib/cytoscape` (χωρίς CDN) |
| LLamaSharp 0.30.0 (SciSharp) | MIT | τοπική εξαγωγή συμπερασμάτων για συνομιλία (`src/ContextIndex.Infrastructure.LlamaCpp`), φορτώνεται μόνο όταν η Συνομιλία AI παράγει απαντήσεις με τοπικό μοντέλο |
| LLamaSharp.Backend.Cpu 0.30.0: εγγενείς βιβλιοθήκες llama.cpp και ggml (ggml-org), με build από το έργο LLamaSharp | MIT | εξαγωγή συμπερασμάτων μέσω CPU (παραλλαγές AVX-512/AVX2/AVX/no-AVX σε x64, ARM64, Metal σε Apple Silicon)· αντιγράφονται μόνο τα αρχεία του περιβάλλοντος εκτέλεσης προορισμού |
| LLamaSharp.Backend.Vulkan.Windows 0.30.0 και LLamaSharp.Backend.Vulkan.Linux 0.30.0: εγγενείς βιβλιοθήκες llama.cpp και ggml με το υποσύστημα Vulkan του ggml (ggml-org· τα ενσωματωμένα προγράμματα σκίασης SPIR-V αποτελούν μέρος του ggml), με build από το έργο LLamaSharp | MIT | εξαγωγή συμπερασμάτων μέσω GPU σε win-x64 και linux-x64 μέσω του φορτωτή Vulkan του προγράμματος οδήγησης GPU (δεν διανέμεται: τα `vulkan-1.dll` / `libvulkan.so.1` παρέχονται με το πρόγραμμα οδήγησης)· αντιγράφονται μόνο τα αρχεία του περιβάλλοντος εκτέλεσης προορισμού, δεν περιλαμβάνονται στην εικόνα του κοντέινερ |
| CommunityToolkit.HighPerformance, System.Linq.Async, Microsoft.Extensions.AI.Abstractions (εξαρτήσεις του LLamaSharp) | MIT | περιβάλλον εκτέλεσης συνομιλίας |
| libgomp1 (περιβάλλον εκτέλεσης GCC OpenMP, πακέτο Ubuntu εγκατεστημένο στην εικόνα του κοντέινερ· βάση `mcr.microsoft.com/dotnet/aspnet:11.0`, Ubuntu 26.04) | GPL-3.0 με την GCC Runtime Library Exception | απαιτείται από τις βιβλιοθήκες llama.cpp για Linux· δεν περιλαμβάνεται στα αρχεία της εφαρμογής (πακέτο συστήματος) |
| Επισήμανση σύνταξης των απαντήσεων συνομιλίας (`src/ContextIndex.Web/Components/Shared/CodeHighlighter.cs`) | κώδικας του ContextIndex (CISAL 1.1) | δεν χρησιμοποιείται εργαλείο επισήμανσης σύνταξης τρίτου |

**Μοντέλα ενσωματώσεων (δεν διανέμονται, λαμβάνονται κατ' απαίτηση από διαχειριστή, με προκαθορισμένες αναθεωρήσεις και επαλήθευση μέσω SHA-256):**

| Μοντέλο (αναγνωριστικό καταλόγου) | Αποθετήριο προέλευσης @ αναθεώρηση | Άδεια |
|---|---|---|
| `multilingual-e5-small`, `multilingual-e5-small-fp16` | `Xenova/multilingual-e5-small` @ `761b726dd34fb83930e26aab4e9ac3899aa1fa78` (μετατροπή σε ONNX του `intfloat/multilingual-e5-small`· `onnx/model_quantized.onnx` int8, `onnx/model_fp16.onnx` για το προαιρετικό μοντέλο GPU) | MIT |
| `embeddinggemma-300m` | `onnx-community/embeddinggemma-300m-ONNX` @ `5090578d9565bb06545b4552f76e6bc2c93e4a66` (του `google/embeddinggemma-300m`) | [Όροι χρήσης του Gemma](https://ai.google.dev/gemma/terms) και [Πολιτική απαγορευμένης χρήσης του Gemma](https://ai.google.dev/gemma/prohibited_use_policy) – εμφανίζονται στη διεπαφή· η λήψη απαιτεί ρητή αποδοχή (καταγράφεται στο αρχείο ελέγχου) |
| `qwen3-embedding-0.6b` | `onnx-community/Qwen3-Embedding-0.6B-ONNX` @ `c25a394dd583836952667c12f008335071b3f43d` (του `Qwen/Qwen3-Embedding-0.6B`) | Apache-2.0 |
| `bge-m3` | `BAAI/bge-m3` @ `5617a9f61b028005a4858fdac845db406aefb181` | MIT |
| `snowflake-arctic-embed-l-v2.0` | `Snowflake/snowflake-arctic-embed-l-v2.0` @ `ac6544c8a46e00af67e330e85a9028c66b8cfd9a` | Apache-2.0 |

**Μοντέλα συνομιλίας (δεν διανέμονται, λαμβάνονται κατ' απαίτηση από διαχειριστή μετά την αποδοχή της άδειας (καταγράφεται στο αρχείο ελέγχου), με προκαθορισμένες αναθεωρήσεις και επαλήθευση μέσω SHA-256· το ContextIndex δεν εκτελεί τίποτε από αυτά τα αποθετήρια):**

| Μοντέλο (αναγνωριστικό καταλόγου) | Αποθετήριο προέλευσης @ αναθεώρηση, αρχείο | Άδεια |
|---|---|---|
| `qwen3-4b-q4km` | `Qwen/Qwen3-4B-GGUF` @ `bc640142c66e1fdd12af0bd68f40445458f3869b`, `Qwen3-4B-Q4_K_M.gguf` (2.497.280.256 byte) | Apache-2.0 |
| `qwen3-8b-q4km` | `Qwen/Qwen3-8B-GGUF` @ `7c41481f57cb95916b40956ab2f0b139b296d974`, `Qwen3-8B-Q4_K_M.gguf` (5.027.783.488 byte· SHA-256 `d98cdcbd03e17ce47681435b5150e34c1417f50b5c0019dd560e4882c5745785`) | Apache-2.0 |
| `qwen3-1.7b-q8` | `Qwen/Qwen3-1.7B-GGUF` @ `90862c4b9d2787eaed51d12237eafdfe7c5f6077`, `Qwen3-1.7B-Q8_0.gguf` (1.834.426.016 byte· SHA-256 `061b54daade076b5d3362dac252678d17da8c68f07560be70818cace6590cb1a`) | Apache-2.0 |
| `gemma-3-4b-it-q4km` | `ggml-org/gemma-3-4b-it-GGUF` @ `d0976223747697cb51e056d85c532013931fe52e`, `gemma-3-4b-it-Q4_K_M.gguf` (2.489.757.856 byte· μετατροπή του `google/gemma-3-4b-it`) | [Όροι χρήσης του Gemma](https://ai.google.dev/gemma/terms) και [Πολιτική απαγορευμένης χρήσης του Gemma](https://ai.google.dev/gemma/prohibited_use_policy) |
| `phi-4-mini-instruct-q4km` | `unsloth/Phi-4-mini-instruct-GGUF` @ `78eb92a46fc37e6b524df991ed9aca9bc6aa7b80`, `Phi-4-mini-instruct-Q4_K_M.gguf` (2.491.874.272 byte· κβάντιση του `microsoft/Phi-4-mini-instruct`) | MIT |
| `granite-4.0-micro-q4km` | `ibm-granite/granite-4.0-micro-GGUF` @ `55cded3dcb8ab9f0fdd5373f4e960ffb7fda1c61`, `granite-4.0-micro-Q4_K_M.gguf` (2.099.502.528 byte) | Apache-2.0 |
| `granite-3.3-2b-instruct-q4km` | `ibm-granite/granite-3.3-2b-instruct-GGUF` @ `7cdf86ccd1f1bb3491c9b7017b033f2e51367397`, `granite-3.3-2b-instruct-Q4_K_M.gguf` (1.545.303.328 byte) | Apache-2.0 |
| `qwen2.5-0.5b-instruct-q4km` | `Qwen/Qwen2.5-0.5B-Instruct-GGUF` @ `9217f5db79a29953eb74d5343926648285ec7e67`, `qwen2.5-0.5b-instruct-q4_k_m.gguf` (491.400.032 byte) | Apache-2.0 |
| `qwen3-vl-2b-instruct-q4km` | `Qwen/Qwen3-VL-2B-Instruct-GGUF` @ `52d6c8ffea26cc873ac5ad116f8631268d7eb503`, `Qwen3VL-2B-Instruct-Q4_K_M.gguf` (1.107.409.952 byte· SHA-256 `089d75c52f4b7ffc56ba998ffc50aae89fcafc755f9e7208aacca281dca6c2ae`) + `mmproj-Qwen3VL-2B-Instruct-Q8_0.gguf` (445.053.216 byte· SHA-256 `f9a68fabba69c3b81e153367b2c7521030b0fa8bb0de400c9599c8e6725f9c82`) | Apache-2.0 |
| `qwen3-vl-8b-instruct-q4km` | `Qwen/Qwen3-VL-8B-Instruct-GGUF` @ `f982a07559d4a2f6c8744d840bf6fccab30eea96`, `Qwen3VL-8B-Instruct-Q4_K_M.gguf` (5.027.784.800 byte· SHA-256 `67d1659bfe71b89d50b45a4ad1a9e5b997e5bb16ce5da66a6a6167abd569e9e2`) + `mmproj-Qwen3VL-8B-Instruct-Q8_0.gguf` (752.289.728 byte· SHA-256 `c6ba85508d82f42590e6eb77d5340369ab6fecf107a7561d809523d8aa5f3bfd`) | Apache-2.0 |
