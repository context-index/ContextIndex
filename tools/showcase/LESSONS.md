<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-CISAL-1.1 -->
# Documentation screenshots: lessons and the pilot gate

Read this before you capture, regenerate, confirm or publish a screenshot. Between 2026-12-13 and 2026-12-20 the same kinds of mistakes
were made several times: a batch ran, failed or showed something wrong, and was started again before the cause was known. This file
exists so that no mistake is made twice.

- Every mistake gets an entry here, **in the same commit as its fix**. No entry, no second run.
- *Source* names a commit of this repository or a worker report. The reports (`shots-finish`, `shots-pc2b`, ...) are the maintainer's working notes and
  are not in this repository.
- **Open** means that nothing prevents the problem yet. A fix "on" a branch is missing on `main` until that branch is merged: check before
  you rely on it.

## The pilot gate

A batch is any run of more than 10 pictures. No batch starts without a clean pilot of the same commit, on the same computer.

1. **Prepare.** Go through *Machine and RAM rules*. Read the lessons of the pages you are going to capture.
2. **Pilot: 1 page × 1 language × light and dark.** Take the page that your change touches most. The results go to a folder of their own; the
   published images and the registry stay as they are:

   ```bash
   media regenerate --id <area>/<shot> --lang <code> --work <work> --cache <cache> --output-dir <dir> --tag pilot --keep-captures
   ```

3. **Look at both pictures yourself**, at full size (`scripts/webp-to-png.py` when your viewer cannot open WebP):
   - **Colours:** the light picture has nothing dark in it and the dark one nothing light; no focus ring or hover colour that does not belong there.
   - **Texts:** the right language everywhere, full sentences, no error message, no empty table, no "not found".
   - **Layout:** nothing cut off at the edge, nothing overlapping, every number beside its element.
   - **Fonts:** no empty boxes, no fallback font; Greek and Arabic letters look like the rest of the page.
   - **Right to left** (Arabic): word order inside values ("25 of 25", "1.2 GB"), paths, the side of the numbers.
   - **Privacy and hardware:** nothing from *Privacy and identifiers*; the intended graphics card is the one *in use*, not only listed.
4. **Check automatically:**

   ```bash
   # each must find nothing
   grep -nE "skipped:|refused|FAILED|Unhandled exception" <log>
   node tools/showcase/scripts/check-identifiers.mjs --captures <work> --match <area>/<shot>
   dotnet run --project tools/showcase -c Release -- --scenario docs --check-markers --work <work>
   ```

   Set `CONTEXTINDEX_PRIVATE_TERMS` for the second one (see *Privacy and identifiers*).
5. **A problem?** Find the cause, fix it, write the entry here in the same commit, and run the pilot again from step 2.
6. **Clean? Run ONE batch of ONE language.** Repeat step 4 for it and open a sample of 6 pictures: light and dark, a long page, a dialog or
   detail, a page with a table, and every hardware page that is in the batch.
7. **Only then the rest,** one language and one theme at a time. Arabic comes first and Greek second, because they break most often; open 6 pictures of
   each before the others start. Run `media validate` after every batch.

**After a failure:**

- Never start a failed batch again before the cause is written down. "Run it again and see" repeated the same failures in every case we have a log of,
  except after a known outage (E7).
- A failure that comes back once is deterministic. Stop and read the code.
- Retry only what failed (`--retry-failed`), never the whole batch.
- Two failed pilots in a row: stop and report. Do not try a third variant of the same idea.

**The pilot report** is part of every screenshot report. A report without it is wrong:

```text
Pilot: <commit>, <computer>, <area>/<shot>, <language>, light + dark
Opened: <both files>   Colours / texts / layout / fonts / RTL / privacy / hardware: ok | <problem>
Checks: log <n> hits, identifiers <n> errors <n> to look at, markers ok | <problem>
Minutes and RAM peak: <n> min, <n> %
Verdict: clean, batch started | fixed (<commit>, lesson <id>), pilot repeated
```

## Pictures of a pull request (owner decision 2026-12-20)

Every pull request that changes any page, component, string or style opens a screenshot pull request with the same name, and the GitHub-hosted runner generates the affected pictures **at once**, from this file: the pilot gate first, the identifier scan on every picture, one language batch and then the rest. New pages are generated the same way. Pictures of shared components (side navigation, top bar) are regenerated last and captured on their own. Pictures that need a graphics card cannot come from a runner: they are taken on the maintainer's PC. A new mistake is added to *Never again* in the commit that fixes it.

## Never again

### A. What the picture shows

| Id | Problem | Cause | Fix | Early check | Source |
|---|---|---|---|---|---|
| A1 | Spanish `notifications/tab-types` was refused, and with it the whole language | The column headers did not wrap: the table was 864 px wide in a box of 846 px | Headers wrap; browser test for es, fr, el, pt and it | Run `ResponsiveTableTests` when a table changes; pilot in Spanish | `d5d334109` |
| A2 | "No free place" for a number in Greek, Spanish, French or Turkish | The translation is longer than the English text and fills the place beside the element | Mark the whole tab row or field instead of one tab; keep rows on one line (`FitRowAsync`) | `--check-markers` in Greek | `0a2b68a7c`, `e78fa7a4f`, `ca1a71e14`, `407441143`, `fc10e52fe` |
| A3 | Arabic: the words of "25 of 25" and of the video memory line were in the wrong order | `rtl.css` makes every `.ci-mono` element left-to-right, also when it holds a translated sentence | Class `ci-mono-text` and `BidiText.Ltr`, on `maintainer/shots-beta7-final` | Open the Arabic picture of every page with monospace values | `0b3362f17` |
| A4 | Arabic: three more places have the fault of A3 (`SearchPage`, `ModelsPage`, `ClientAgentsPage`), and sizes in running text read "GB 1.2" | As A3; `Ui.Bytes` does not isolate its direction | **Open** | As A3 | `shots-arabic-gpu` |
| A5 | Arabic: the slash of a path stood at the wrong end | Right-to-left text moves a leading slash | The question names the path without the leading slash | Open the Arabic chat pictures | `8676c1d11` |
| A6 | Chat answers in Arabic and Greek were partly English or garbled | The small model was too weak, and an English instruction pulled it into English | Another model, questions per language, answer rules with the `{language}` placeholder | Read the Arabic and Greek answers first | `a0ed67c44` |
| A7 | Chat: a marked element was "scrolled out of view" (`chat/documentation`), or the second source was missing (German) | Real answers differ in length from run to run | The window grows until the second source is visible; `chat/documentation` passed with one retry | The log line names the marker | `14042977a`, `shots-pc1-gpu` |
| A8 | A capture waited for an element that never came (embedding catalog, Hugging Face: 20 shots failed in each language) | The page restores the tab opened last when the address has no `?tab=` | The address names the tab | Never open a page with tabs without `?tab=` | `8b1c06d77` |
| A9 | `projects/wizard-browse` timed out on every run and took two more shots with it | The selector matched two dialogs; `.First` was the closed one, which stays in the page | Selector with the parent's test id, on `maintainer/shots-beta7-final` | A new capture runs once, as a pilot, before its definition is committed; this one had never run | `wizard-investigation`, `fb89487be` |
| A10 | `indexing/now` missed the running state | A fast computer finished the rebuild before the last variant was taken | The rebuild is held until every variant is captured | Open all variants of a "live" page | `ca1a71e14`, `ba79361a2` |
| A11 | Banners and notification counts appeared in some languages only | The generating computer's own CPU, memory and disk raised alerts | `QuietResourceAlerts`; the settings page shows the real defaults | Compare the bell in two languages | `f60c7ef2f`, `f3cdad1c9` |
| A12 | The Logs page showed an empty table | With many warnings the capture fell through to the errors, of which there were none | The warning list is cut instead | Open the picture: an empty table is never intended | `a46d85071` |
| A13 | The plugin store showed plugins and prices that do not exist | The stand-in catalog differed from the release catalog | The stand-in lists the released plugins | Compare stand-ins with the product before a release | `23d960edc` |
| A14 | A focus outline on a card that nobody focused | The navigation leaves the focus on the heading | The focus is removed before the capture | Look for outlines in the pilot | `5bac867ca` |
| A15 | The dark theme's focus ring and borders were too weak | The colours of the dark stand-in are kept by hand in `DocsDarkModePlugin.cs` | Corrected, with a contrast test | Compare the stand-in with the plugin when its colours change | `2f69f4d10` |
| A16 | The text of a page gave another reason than its picture (`ai-models/card-pinned`) | The text was written without looking at the picture | Text corrected in 9 languages, on `maintainer/shots-beta7-final` | Read the paragraph beside the picture | `0b3362f17` |
| A17 | 19 pictures are cut or squeezed (`notifications/log`, `notifications/tab-log`, `explorer/entity-tab-impact`) | WebP ends at 16,383 px | **Open:** capture a shorter part | Height above 8,000 CSS px in the log | `shots-merge-docs` |
| A18 | `projects/wizard-browse` has a cream frame and grey corners | Probably the row behind the dialog | **Open** | Look at the corners of every dialog | `shots-merge-docs` |
| A19 | `chat/answer` in Portuguese, dark: a source label is cut off at the edge | Not examined | **Open** | Look at the right edge | `shots-pc2` |
| A20 | The PostgreSQL pages show a failed TLS check and an unusual port | The test server has no TLS and does not mark pgvector as trusted | **Open:** use a server with TLS and a trusted pgvector | Open `database-connections/checks` | `shots-pc2b` |
| A21 | `search/attachment`, `search/attachment-link` and `search/document-load-more` were skipped in every language | The work folder held no suitable document or image | Index the example projects again | "index the example projects again" in the log | log `batch12-remaining` |
| A22 | The client agent pages failed in every language | A development version carries `+<commit>`, which no package file name may hold | The stand-in packages use the version without it | Pilot on a development build | `7d3da961b` |
| A23 | `chat/background` was refused ("region answering: not found"), and `chat/picker-busy` and `chat/unseen`, which follow in the same block, were lost with it | A race: the block needs the long answer to be still running when the conversation list is captured. That was 5 to 7 seconds after its start in 17 earlier runs and 9 seconds in this one (the queue hint came 4 seconds after the question instead of 1 to 2), about as long as the answer takes on a fast graphics card. Quiet form: the first answer has ended, so the picture is accepted with one marker instead of two | **Open:** hold the first answer until the three pictures are taken (as in A10); the edit makes the chat pictures outdated. Until then `--retry-failed` repeats only these three | In the log, "captured chat/background" comes at most 7 seconds after "blocker sent" and has "2 marks" | `shots-hardware-group` |
| A24 | `chat/documentation` shows an English answer in every language | The capture asks its question in English (`DocsWorkspace.cs`), unlike the other chat pictures, which use `LocalizedChatQuestions` | **Open:** ask in the language of the picture; it makes the chat pictures outdated | Read the answer of this picture in Greek or Arabic | `shots-hardware-group` |
| A25 | `troubleshooting/checks-ready`: an empty box covers the last line of the provisioning test, in every language | The bar with the save buttons, which sticks to the bottom of the window, lies over the end of the list (seen in the picture, not checked in the code) | **Open:** hide the bar or make the window higher in this capture; the published pictures had the fault already | Look at the bottom edge of a detail picture | `shots-hardware-group` |
| A26 | `chat/documentation`: the bar at the top or the input box lay over the answer, in 8 of 18 pictures, over marker 1 or the marked links; the capture did not refuse them | As A7: a long answer is taller than the visible part of the chat, and only a marker that is hidden completely is refused | Those pictures were taken again until the answer fitted (up to 6 tries); in the two Greek ones the bar still shows, but it covers nothing marked. **Open:** let the window grow as for `chat/answer` (it makes the chat pictures outdated) | The height of the picture in `docs-site/src/data/screenshots.json`: up to 577 was clean, from 581 on look at the picture | `shots-hardware-group` |

No report names a wrong or missing Greek or Arabic letter in a published picture. The generator waits for `document.fonts.ready`; keep the fonts
check in the pilot all the same.

### B. Registry and publishing

| Id | Problem | Cause | Fix | Early check | Source |
|---|---|---|---|---|---|
| B1 | Every variant became `outdated` although nothing looked different | Shared code changed (`ci.js`, side navigation); package versions were suspected, but are not in the fingerprint | Compare a sample, then `media confirm` | `media affected` before the change is merged | `media-bind`, `agent-p1-integration` |
| B2 | One edit in the capture code made hundreds or thousands of variants outdated | `DocsShots.cs` counts for all, `DocsScenario.cs` for 39 screenshots, a line outside a capture call for its whole file (`DocsWorkspace.cs`: 1,908 variants) | Edit inside the capture call; put new code into a new file | `media affected` before and after the edit | `shots-userguard`, `wizard-investigation` |
| B3 | A wrong picture was marked `valid` | `valid` says that the sources have not changed. It does not say that the picture is right | Open the picture | The pilot and the sample of 6 | `shots-pc1-gpu` |
| B4 | The old, wrong picture stayed after a new capture | A nearly equal picture is `preserved` (at most 0.05 % of the pixels differ). A masked id is that small: three PCI addresses were 0.011 % | Put a **valid** 1×1 WebP in its place first | The log says "preserved" for a picture you wanted to replace | `shots-finish` |
| B5 | All 40 variants failed in composition | The placeholder of B4 could not be decoded as a picture | A valid WebP, then `--compose-only`: the captures were good | "The source image cannot be decoded" in the log | `shots-finish`, log `hw-en` |
| B6 | A broken or old picture was accepted as new | The capture was missing, and the composer used the mark positions or the capture of an earlier run | The composer refuses it; old captures are deleted first | The log has a "captured" line for every picture | `e26b18533`, `d5d334109` |
| B7 | A changed page stayed `valid` (`notifications/types`) | Its content comes from backend data, which the fingerprint does not contain | Regenerate it by `--id` | Ask which pages list the thing you added | `beta4-integration` |
| B8 | A screenshot was planned in a step that never captures it | A capture method had no step rule in `MediaConfig.cs` | Rule and test `Every_capture_method_of_a_step_is_planned_in_that_step` | That test | `ff67f8f39` |
| B9 | Two computers had captured the same languages, and the merge by language could not keep both | `merge-shots.mjs` works per language | Merge line by line, per variant | Agree on languages and steps per computer before the start; without `--id` the tool also runs the setup step | `shots-merge-docs`, `shots-pc2` |
| B10 | Merged pictures became outdated again, 52 and then 4,482 | Both computers started from a commit older than the fix and than `main` | Merge `main` first, then capture | `git log <start>..origin/main -- src tools/showcase` is empty | `shots-merge-docs` |
| B11 | "marks differ from the site metadata" | `media scan` had not run after the capture code changed | `media scan` | `media validate` after each batch | `shots-setup`, `shots-pc2b` |
| B12 | The registry described capture code that was not committed | The fix and the registry were handed over separately | Commit both together | `git status` is clean before a bundle is made | `shots-pc2d` |
| B13 | Most pages of a cut version show "being prepared" | A version keeps only pictures that are `valid` at that moment | Finish the regeneration before the cut | `media status` before a version is cut | `docs-cut-beta7` |
| B14 | The complete set does not fit the site: about 1,630 MB, the limit is 950 MB | Every picture was copied into the site | Pictures in a repository of their own, on `maintainer/docs-images-url` | Add up the sizes before planning a release | `shots-merge-docs`, `docs-images-url` |
| B15 | After a merge the registry had thousands of conflicts, or `catalog build` failed | Generated files were merged by hand | Take the registry of `main`, then `media scan`, `media catalog build`, `media sync --base origin/main` | `media validate` and `media catalog validate` | `beta6-integration` |

### C. Privacy

| Id | Problem | Cause | Fix | Early check | Source |
|---|---|---|---|---|---|
| C1 | `plugins/acceleration` shows the real hardware id of the graphics card, in 18 pictures | The page prints the device id, and nothing masked it | `ShownPaths.cs` shows its digits as zeros in every capture; the 18 pictures were taken again | `check-identifiers.mjs --captures` | `shots-finish`; `c2966210d`, `f9c06bd9e` |
| C2 | No scan reported C1; it was found by eye | The text scan and the OCR scan have no pattern for ids. The page prints `uuid:` and 32 digits **without dashes**, so a usual UUID pattern misses it too | `check-identifiers.mjs` knows both forms | Its test | logs `staging-scan`, `privacy.mjs` |
| C3 | The page text of three more pages holds the same id, but the English pictures do not show it (`ai-models/tab-settings`, `embeddings/hardware`, `embeddings/tab-acceleration`) | The text is in a closed section or below the faded edge | Do not retake them for that: all 54 pictures were checked, none shows it. New captures are masked (C1) | Open the picture before you act on a finding | `check-identifiers.mjs`, 2026-12-20 |
| C4 | `settings/tab-indexing-search` shows the PCI addresses of the graphics cards | The page prints the device key; the scan reported it only as "look", and the OCR missed the small type | `hidePciAddresses: true` in the capture call: every address is shown as `pci:0000:00:00.0`. The scan reports an unmasked one as an error. The 18 pictures were taken again after the owner had approved the pilot | `check-identifiers.mjs --captures` | as C3; `shots-pci-mask` |
| C5 | Captures were refused because of the word "worker" | The Windows user name of the second computer is an ordinary word, and the guard looked for it anywhere | It counts only beside `\`, `/`, `@` or `~`, on `maintainer/shots-userguard` | Use an account whose name is not a word | `b9e1dc751` |
| C6 | 16 of 6,228 pictures were reported for "an e-mail address" | False alarms: in 13 pictures the OCR read the `01` of the file name `concurrent-burgers-01.png` as an at sign and a letter; the other 3 show no address | None needed | Open the picture before you retake it | log `staging-scan` |
| C7 | The list of private names held only two project names | Nobody had added the names of the second computer | Extended | Read the list before the scan: every computer and user that made pictures | `docs-images-url` |
| C8 | A real path was in an `aria-label` | `ShownPaths` replaces texts, field values, placeholders and tooltips, not other attributes | **Open**; not visible in a picture, but in an HTML snapshot | Never publish a snapshot without its own scan | `docs-html-snapshots` |
| C9 | `plugins/acceleration` shows `uuid:00000000…` of the integrated graphics card, which contains its PCI bus number | `ShownPaths.cs` leaves this form on purpose, so that two cards keep two ids | `hidePciAddresses: true` in the capture call, as in C4: both cards now show `uuid:` and 32 zeros (owner decision 2026-12-20). The 18 pictures were taken again | `check-identifiers.mjs --captures` reports it as a hardware id | `shots-uuid-mask`, `shots-pci-mask` |

### D. Hardware

| Id | Problem | Cause | Fix | Early check | Source |
|---|---|---|---|---|---|
| D1 | Pictures showed the weaker graphics card of the second computer | The list of hardware pages was incomplete: 20 more screenshots show processor, graphics card or speed | Retaken on the main computer; list extended by `gpu-group.patch` (not applied yet) | Search the page texts for the names of the second computer's hardware | `shots-finish` |
| D2 | 27 `valid` pictures named the integrated graphics card as the one in use | With more than about 7 GB of free RAM the small model really ran there | `DocsSystemMemory.cs` makes it independent of free memory, on `maintainer/shots-beta7-final` | Open `ai-models/gpu-panel` after the **first** batch, not at the end | `bd9714d9f`, `shots-pc1-gpu` |
| D3 | One missing notice (`ai-models/card-pinned`) stopped the models step and 17 other shots | The exception was not caught, and the notice appears only with little free RAM | As D2 | "Unhandled exception" in the log | `bd9714d9f` |
| D4 | A model ran on the processor instead of the graphics card | Three generators loaded models at the same time | `GpuLease`: one at a time | Never two capture runs on one computer | `f60c7ef2f` |
| D5 | On GitHub's runners the plugin, update and licence pages were lost too | `plugins/acceleration` waits for a graphics card, and the rest of its area is never reached | Left out there; **open:** make the wait conditional | Pilot on the runner | `shots-actions` |
| D6 | Driver versions and schedule texts differ within one set | The pictures were taken on different days and at different times | Take a hardware group in one go | Compare the first and the last picture | `shots-pc1-gpu`, `shots-gpu-fix` |

### E. The run itself

| Id | Problem | Cause | Fix | Early check | Source |
|---|---|---|---|---|---|
| E1 | All 40 variants failed within 72 seconds | The running media tool tried to build itself, and its own file was locked | Build first, then `--no-build`, in the same turn of the lock | "The file is locked by" in the log | `shots-finish`, log `sample-en-light` |
| E2 | The same 20 shots failed in nine languages, 180 failures | The batch went through all languages before anybody read the first log | The pilot gate | Read the log after the first language | `5249186ef`, `8b1c06d77` |
| E3 | 24 wizard shots, 18 models shots and 52 hardware shots were repeated and failed in the same way | A rerun without a cause (A9, D3, E7) | *After a failure* above | Same error twice: stop | `shots-pc2`, log `shots-local` |
| E4 | The computer reached 94 % memory, and a later run was stopped at 90.4 % | Too much in one run, beside other work | One language and one theme per batch | *Machine and RAM rules* | `screenshots-regen` |
| E5 | Chromium crashed, and every later shot was skipped | Not proven; 18 variants were open at once | Smaller batches; those shots passed later | "Page crashed" or "Target crashed" in the log | log `batch5b` |
| E6 | Runs never started, for hours | The memory limit was below what the computer uses when idle, or it was measured while other jobs ran | Measure inside the lock; set the limit from the idle value | Write down the idle value first | `screenshots-regen`, `shots-arabic-gpu` |
| E7 | The admin step crashed and 52 variants failed | The PostgreSQL test server was down; it had ended with the session that started it | Start it detached from the session | `pg_isready` before each batch | `shots-pc1-gpu` |
| E8 | The disk was full, 0.2 GB free | Temporary files and package caches on the system drive | Work folder and TEMP on the other drive | `--min-free-gb`, and look at both drives | `screenshots-es-overflow` |
| E9 | One refused capture failed a whole language | The generator ended with an error for all | It fails alone, exit code 4 | The exit code and the list of failures | `d5d334109` |
| E10 | A run used a tool that was built before the fix | The binary was not rebuilt | Build after every change of the generator | Compare the time of the binary with the commit | `screenshots-es-overflow` |
| E11 | The cause of A9 was looked for in the wrong line | The log holds only the first line of an error, and the line numbers in the reports were guesses | Read the code of the capture and its selector | Write "guess" beside a guess | `wizard-investigation` |
| E12 | A worker was stopped while its driver went on | The driver runs detached, and nobody had written that down | The next worker looked for it first | Look for a running driver and the lock before you start one | `shots-pc2c` |
| E13 | The first answer timed out on a runner; empty `.git` folders and one connection were lost | 300 seconds are too short without a graphics card; zip files drop empty folders | Working installation prepared first, a tar file, a retry for the download | Pilot with one language and one theme | `shots-actions` |
| E14 | The generator ended once with 0xC0000409 | Unknown; it did not come back | None | Keep the log and the Windows event if it returns | `shots-pc2b`, `shots-pc2d` |
| E15 | `usage-statistics/page` and `usage-statistics/status` said that the stored statistics were changed ("broken at hour 1") instead of "intact" | `CONTEXTINDEX_SHOWCASE_EPHEMERAL_KEYS=1` was copied from an older script. Every step then has new keys and cannot check the statistics of the step before it; it shows only when an hour ended between the two | Set the variable only on a runner without DPAPI. After unsetting it, run the models step first: the old installation still has the lost keys. The 4 pictures were taken again | "chain key cannot be decrypted" in the log; open `usage-statistics/status` | `shots-hardware-group` |

## Privacy and identifiers

**Must never appear in a published picture, its file name or its metadata:**

- hardware ids: `uuid:` with 32 digits, `GPU-…`, `luid:`, serial numbers, MAC addresses, PCI addresses (`pci:0000:…`, owner decision 2026-12-20)
- names of computers and users; names of private projects and customers
- real paths (home folder, work folder, checkout), addresses of the local network
- licence keys, API keys, tokens, passwords, connection strings with a password
- e-mail addresses outside `example.org`, `example.com` and `example.test`

**Allowed:** the loopback address, the stand-ins `10.0.0.5` and `10.0.0.17`, random ids of the demo installation (it is deleted after the run), the
shortened demo keys, and the licensor's name on the licence page.

**How the capture code masks them:**

| What | Where | How |
|---|---|---|
| Data folder, clones, model cache, checkout | `Docs/ShownPaths.cs` | shown as `E:\ContextIndex\data`, `E:\src` and `/_` |
| Ports and role names of one run | `ShownPaths.ShowAs` | shown in their usual form |
| User name, home folder, work folder, checkout, computer name | `DocsScenario.cs` (list), `DocsShots.AssertClean` | the capture is **refused** |
| Computer name on Diagnostics | `AdminHideMachineNameAsync` in `DocsPartC.Administration.cs` | replaced by the instance name |
| Drives and their sizes | `Docs/DocsResourceProbe.cs` | an example computer |
| Hardware ids (`uuid:`, `GPU-…`, `nvidia:…`, `MIG-…`) | `Docs/ShownPaths.cs`, every capture | zeros in the same form: `uuid:` and 32 zeros |
| PCI addresses of the graphics devices, and a `uuid:` that holds only the PCI bus number | `HidePciAddressesAsync` in `DocsPartC.cs`, for a page or detail capture with `hidePciAddresses: true` | shown as `pci:0000:00:00.0`, or `uuid:` and 32 zeros |

Mask in the capture code, never in the product. `ShownPaths.cs` and `DocsShots.cs` belong to the capture engine: a change there makes all pictures outdated
(B2), so mask a single page inside its own capture.

**Checks:**

1. `node tools/showcase/scripts/check-identifiers.mjs`: the capture code. Run it when you change a capture definition.
2. `node tools/showcase/scripts/check-identifiers.mjs --captures <work>`: the page texts of a run. An `error` must be explained or fixed, a
   `look` needs one opened picture.
3. Before publishing also the OCR scan of the finished pictures (`scripts/docs-images/scan-images.mjs --ocr`, on `maintainer/docs-images-url`).

`CONTEXTINDEX_PRIVATE_TERMS` names a file with the private names, one per line, for check 1 and 2. It never belongs in a repository. Serial numbers and
licence keys have no pattern that a script could know: for them only your eyes help.

## Hardware rules

- A page that shows the processor, graphics card, memory, speed or an estimate "on this machine" is captured on the **main computer** only, never on
  the second computer or on a GitHub runner.
- The list of these pages is the `GPU` group in `scripts/ci/docs-screenshots-plan.py` (on `maintainer/docs-screenshots-actions`). A new page that
  shows hardware is added to it in the same commit.
- Being in the list of detected cards is not enough. Read which card is **in use**.
- One capture run at a time per computer. Chat models need the `GpuLease`; every other page is drawn in software (`--render-mode software`).
- Take a hardware group in one go, on one day, with one driver version.

## Registry and confirm rules

- `media regenerate` for pictures that change. `media confirm` only when the change **cannot** be seen and a fresh sample proves it. Never to
  save time, and never for `missing` or `failed` variants.
- Before a confirm: at least one new capture per changed component, compared with the published picture, and a `--dry-run`. Write in the commit
  which pictures were compared, and which languages and themes were not.
- Confirm only variants that were `valid` before the change (use `--id`, `--lang`, `--theme` and `--parts`). Otherwise old mistakes become "valid" too.
- Outdated after a mere change of the capture code, with a sample that looks the same: the pictures are current. Do not plan a regeneration.
- Everything else that is `outdated`, `missing` or `failed` gets captured. Do not leave a group out, and do not ask whether you may.
- `--compose-only` when only the frame, the numbers or the composition failed and the raw captures still exist (they are deleted after a finished
  variant, unless `--keep-captures` is given). A new capture when the page, its data, the language or the theme is wrong.
- `media sync` does not know `--assume-neutral`; `media affected` does.
- Never `--force-all` without an explicit order of the owner.
- Registry, site metadata and pictures are published together. A published tag is never moved.

## Machine and RAM rules

Before every batch, in this order:

1. No other capture run, driver or leftover server of an earlier worker is running.
2. `git status` is clean, `main` is merged, and the generator was built **after** the last change. Then `--no-build`.
3. Take the build lock, and measure memory **inside** it: start below 80 % RAM, stop at 90 %.
4. 15 GB free on the drive of the work folder, 10 GB on the system drive. TEMP is not on the system drive.
5. The PostgreSQL test server answers (`pg_isready`) if the batch contains the setup or admin step.

During and after:

- One language and one theme per batch, one batch at a time, the lock given back between batches.
- Start servers and long drivers detached from your session, write their process ids into the progress file, and stop them at the end.
- One line per batch in the progress file: exit code, minutes, RAM peak, regenerated, preserved, failed.
- Commit pictures and registry after every language.
- An interrupted run continues with `--resume`, not from the beginning.
