---
title: "Docker και Docker Compose"
description: "Εκτελέστε το ContextIndex σε κοντέινερ: η εικόνα, τα αρχεία Compose για SQLite και PostgreSQL με pgvector, κάθε μεταβλητή .env, ο αποκλειστικός ρόλος PostgreSQL, θύρες, τόμοι, πηγές, μοντέλα, αντίγραφα ασφαλείας και προβλήματα."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

## Όλη η στοίβα με ένα αρχείο εκκίνησης {#the-full-stack}

Ένα αρχείο εκκίνησης εκτελεί τα πάντα, χωρίς να επεξεργαστείτε κανένα αρχείο:

| Μέρος | Τι παίρνετε |
|---|---|
| ContextIndex | Η δημοσιευμένη εικόνα της έκδοσης, ενισχυμένη (ριζικό σύστημα αρχείων μόνο για ανάγνωση, χωρίς capabilities), μόνο στο **http://127.0.0.1:5184**. |
| PostgreSQL με pgvector | Ένα δικό του κοντέινερ, με τυχαίους κωδικούς πρόσβασης στο `.env`· κάθε νέο έργο αποκτά δική του βάση δεδομένων. |
| Οι φάκελοί σας | Στην πρώτη εκκίνηση ένα παράθυρο επιλογής φακέλου (Windows) ή μια ερώτηση (Linux, macOS): *Ποιος φάκελος περιέχει τα έργα σας;* Ο φάκελος προσαρτάται **μόνο για ανάγνωση**· εκτελέστε ξανά το αρχείο εκκίνησης για να προσθέσετε άλλον. |
| GPU | Με κάρτα NVIDIA που λειτουργεί στο Docker, η εικόνα `<version>-gpu-nvidia` με τα ίδια δεδομένα· αλλιώς η CPU. |

Εκτελέστε το `start-contextindex.ps1` (Windows) ή το `start-contextindex.sh` (Linux, macOS) από το `contextindex-<version>-docker.zip` της
έκδοσης: δείτε [Ο ευκολότερος τρόπος](#start-file).

Η εικόνα κοντέινερ εκτελεί τον web host (διεπαφή, API, απομακρυσμένο MCP, ευρετηρίαση στο παρασκήνιο) και περιλαμβάνει το CLI. Το αποθετήριο διαθέτει πέντε
αρχεία Compose:

| Αρχείο | Χρήση |
|---|---|
| `compose.release.yaml` | Μια **δημοσιευμένη** εικόνα με συγκεκριμένη έκδοση, SQLite και ενισχυμένη ασφάλεια (ριζικό σύστημα αρχείων μόνο για ανάγνωση, χωρίς δυνατότητες Linux). Για καθημερινή χρήση. |
| `compose.release.postgres.yaml` | Αρχείο επικάλυψης για το `compose.release.yaml`: PostgreSQL με pgvector και αποκλειστικό ρόλο εφαρμογής. |
| `compose.release.gpu.yaml` | Επικάλυψη για το `compose.release.yaml`: η εικόνα GPU NVIDIA `<version>-gpu-nvidia` με τους **ίδιους** τόμους δεδομένων και μοντέλων. Το αρχείο εκκίνησης την προσθέτει μόνο του. |
| `compose.yaml` | Η εικόνα **που δημιουργείται (build) από τον πηγαίο κώδικα** (`docker/Dockerfile`), SQLite. Για ανάπτυξη και δοκιμές. |
| `compose.postgres.yaml` | Αρχείο επικάλυψης για το `compose.yaml`: PostgreSQL με pgvector. |

Τα αρχεία επικάλυψης PostgreSQL προσαρτούν το script αρχικοποίησης `docker/postgres/initdb/10-contextindex.sh` από το αποθετήριο: διατηρήστε τον φάκελο `docker/`
δίπλα στα αρχεία Compose.
Το αρχείο `contextindex-<version>-docker.zip` της έκδοσης περιέχει αυτά τα αρχεία στη σωστή θέση, μαζί με τα
[αρχεία εκκίνησης](#start-file)· λειτουργεί επίσης ένας κλώνος του αποθετηρίου στην ετικέτα της έκδοσης.

## Ο ευκολότερος τρόπος: ένα αρχείο εκκίνησης (PostgreSQL) {#start-file}

Χρειάζεστε Docker: Docker Desktop στα Windows και στο macOS ή Docker Engine με το πρόσθετο Compose 2.17 ή νεότερο στο Linux.
Κατεβάστε το `contextindex-<version>-docker.zip` από την έκδοση, αποσυμπιέστε το και εκτελέστε το αρχείο εκκίνησης στον φάκελο που προκύπτει.

Windows (PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File .\start-contextindex.ps1
```

Linux και macOS:

```bash
sh start-contextindex.sh
```

Το αρχείο εκκίνησης:

1. γράφει το `.env` με την έκδοση της λήψης και τυχαίους κωδικούς βάσης δεδομένων, αναγνώσιμο μόνο από τον χρήστη σας· δεν τους εμφανίζει ποτέ·
2. ρωτά ποιος φάκελος περιέχει τα έργα σας: στα Windows ανοίγει ένα παράθυρο επιλογής φακέλου (*Ποιος φάκελος περιέχει τα έργα σας;*·
   το Άκυρο το παραλείπει), σε Linux και macOS πληκτρολογείτε τη διαδρομή (κενό το παραλείπει). Προσαρτά τον φάκελο **μόνο για ανάγνωση**
   στο `/sources/<όνομα>`. Απορρίπτει έναν ολόκληρο δίσκο, φακέλους του λειτουργικού συστήματος και φάκελο που περιέχει τον φάκελο
   εκκίνησης (με το `.env`), και ρωτά πριν μοιραστεί ολόκληρο τον φάκελο χρήστη σας·
3. χρησιμοποιεί τη GPU όταν μια κάρτα NVIDIA λειτουργεί στο Docker (αποφασίζει ένα σύντομο δοκιμαστικό κοντέινερ): την εικόνα
   `<version>-gpu-nvidia` με το `compose.release.gpu.yaml` και τους ίδιους τόμους δεδομένων· αλλιώς, ή αν αυτή η εκκίνηση αποτύχει, την
   CPU. Το `CONTEXTINDEX_GPU=off` μένει στην CPU·
4. κατεβάζει τις εικόνες και εκκινεί το ContextIndex με PostgreSQL (`compose.release.yaml` με `compose.release.postgres.yaml`)·
5. περιμένει μέχρι να απαντήσει το ContextIndex, ανοίγει το **http://127.0.0.1:5184** και εμφανίζει τις εντολές για το
   [token ρύθμισης](../getting-started/first-run-setup#the-setup-token) και για τη διακοπή.

Μπορείτε να το εκτελέσετε ξανά οποτεδήποτε: διατηρεί το `.env` και τα δεδομένα σας. Οι κωδικοί στο `.env` ανοίγουν τη βάση
δεδομένων σας: χωρίς αυτό το αρχείο, το αρχείο εκκίνησης σταματά αντί να δημιουργήσει νέους. Αν η θύρα 5184 χρησιμοποιείται,
ορίστε το `CONTEXTINDEX_PORT` στο `.env` και εκτελέστε το ξανά. Για αναβάθμιση, αντιγράψτε το `.env` στον φάκελο της νέας λήψης
και ακολουθήστε την [Αναβάθμιση](./upgrading#docker).

Το PostgreSQL φιλοξενεί τη βάση δεδομένων διαχείρισης του ContextIndex και, σε εγκατάσταση που έγινε με το αρχείο
εκκίνησης, τις βάσεις δεδομένων των έργων σας: κάθε νέο έργο αποκτά τη δική του βάση δεδομένων, χωρίς κανένα επιπλέον βήμα. Στην
πρώτη εκκίνηση ο ενσωματωμένος διακομιστής αποθηκεύεται στη σελίδα **Διαχείριση → Συνδέσεις βάσεων δεδομένων** (ο ρόλος
`contextindex` δημιουργεί τις βάσεις δεδομένων· ο `contextindex_runtime`, που δεν μπορεί να δημιουργήσει καμία, διαβάζει και γράφει
σε αυτές) και γίνεται η προεπιλογή για τα νέα έργα. Αλλάξτε το εκεί όποτε θέλετε: μια μεταγενέστερη εκκίνηση δεν αντικαθιστά την
επιλογή σας και τα υπάρχοντα έργα μένουν όπου είναι. Ένας φάκελος του οποίου το `.env` γράψατε εσείς δεν αλλάζει· δείτε
[Βάσεις δεδομένων έργων στο PostgreSQL](#project-databases-on-postgresql).

**Οι φάκελοί σας.** Κάθε επόμενη εκκίνηση ρωτά αν θέλετε να προσθέσετε άλλον φάκελο (Enter: όχι)· με νέο φάκελο το κοντέινερ του
ContextIndex δημιουργείται ξανά και οι τόμοι δεδομένων παραμένουν. Χωρίς κονσόλα (μια προγραμματισμένη εργασία, `-NonInteractive`) δεν
ρωτά τίποτα· το `CONTEXTINDEX_ADD_FOLDER=<διαδρομή>` προσθέτει φάκελο από σενάριο. Οι φάκελοι αναφέρονται στο `host-folders.txt`, ένας ανά
γραμμή (διαγράψτε μια γραμμή και εκτελέστε ξανά το αρχείο εκκίνησης για να αφαιρέσετε έναν)· από αυτό το αρχείο εκκίνησης γράφει το
`compose.host-folders.yaml`.

Στο ContextIndex, το <span class="ci-ui" data-key="FolderBrowse">Αναζήτηση</span> δίπλα σε κάθε πεδίο φακέλου (προσθήκη έργου, πηγές ενός έργου) ανοίγει το <span class="ci-ui" data-key="FolderBrowseTitle">Επιλογή φακέλου</span>: τους φακέλους που μοιραστήκατε, με τις διαδρομές τους στον υπολογιστή σας (`C:\Users\me\source\shop`), μόνο ονόματα φακέλων. Μια διαδρομή του υπολογιστή σας που επικολλάτε μεταφράζεται στη διαδρομή της στο κοντέινερ (`/sources/source/shop`). Για φάκελο που δεν μοιράστηκες εμφανίζεται <span class="ci-msg" data-key="SourcePathHostFolderNotShared">Το D:\docs είναι φάκελος του υπολογιστή σας που το ContextIndex στο Docker δεν μπορεί να δει. Εκτελέστε ξανά το αρχείο εκκίνησης (start-contextindex) και προσθέστε αυτόν τον φάκελο ή έναν φάκελο πιο πάνω, ή προσαρτήστε τον στο αρχείο Compose· έπειτα επιλέξτε τον ξανά.</span>
Οι φάκελοι των Windows που προσαρτώνται στο Docker δεν αναφέρουν αλλαγές αρχείων, γι' αυτό τα έργα σε λειτουργία *Παρακολούθηση* τους
ελέγχουν κάθε λεπτό.

:::warning
Το `contextindex backup` δεν περιλαμβάνει τα έργα που είναι αποθηκευμένα στην PostgreSQL: κρατήστε αντίγραφο ασφαλείας τους με `pg_dump` ([Αντίγραφα ασφαλείας και επαναφορά](./backup-and-restore#docker)).
:::

:::info[Λιγότεροι επεξεργαστές ή καμία κάρτα γραφικών στο Docker στα Windows]

Το ContextIndex στο Docker βλέπει τους επεξεργαστές, τη μνήμη και την κάρτα γραφικών της εικονικής μηχανής Linux του Docker, όχι αυτά
του υπολογιστή. Αν δείχνει λιγότερους επεξεργαστές από όσους έχει ο υπολογιστής ή καμία κάρτα γραφικών, το όριο πιθανότατα προέρχεται
από το Docker:
- **Επεξεργαστές και μνήμη** (Docker Desktop με WSL 2, η προεπιλογή): ορίστε τα στο `%UserProfile%\.wslconfig`, ενότητα `[wsl2]`,
  κλειδιά `processors=` και `memory=`, έπειτα εκτελέστε `wsl --shutdown` και ξεκινήστε ξανά το Docker Desktop. Χωρίς αυτό το αρχείο το
  WSL 2 παίρνει όλους τους λογικούς επεξεργαστές και τη μισή μνήμη. Με το backend Hyper-V: Docker Desktop,
  **Settings → Resources → Advanced**.
- **Κάρτα γραφικών:** το αρχείο εκκίνησης χρησιμοποιεί μόνο του μια κάρτα NVIDIA όταν λειτουργεί στο Docker (ένα σύγχρονο πρόγραμμα
  οδήγησης NVIDIA, Docker Desktop με WSL 2). Το Docker Desktop περνά στα κοντέινερ μόνο κάρτες NVIDIA· με κάρτα γραφικών AMD ή Intel το
  κοντέινερ μένει στην CPU.
- **Ή εκτελέστε το ContextIndex απευθείας στα Windows**, όπου βλέπει κάθε επεξεργαστή και την κάρτα γραφικών: το αρχείο που ξεκινά κατά τη
  σύνδεση ([προγραμματισμένη εργασία](./windows#5-start-automatically-at-sign-in)) κρατά τη GPU για τη συνομιλία AI· το MSI εγκαθιστά
  μια υπηρεσία των Windows, η οποία συχνά εκτελεί τη συνομιλία AI στην CPU ([Εκτέλεση ως υπηρεσία των Windows](./windows#run-as-a-windows-service)).

:::

## Γρήγορη εκκίνηση {#quick-start}

Για να δοκιμάσετε το ContextIndex, αρκεί ένα μόνο `docker run`. Κατεβάστε την εικόνα της τρέχουσας έκδοσης (`linux/amd64` και `linux/arm64`):

```bash
docker pull ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Εκκινήστε την με έναν επώνυμο τόμο για τα δεδομένα και έναν από τους φακέλους σας, μόνο για ανάγνωση, κάτω από το `/sources`:

```bash
docker run -d --name contextindex --restart unless-stopped \
  -p 127.0.0.1:5184:8080 \
  -v contextindex-data:/data \
  -v /home/me/src/shop:/sources/shop:ro \
  ghcr.io/context-index/contextindex:0.9.0-beta.4
```

Στο PowerShell, τερματίστε τις γραμμές με ανάποδο τόνο (`` ` ``) αντί για `\` και δώστε τον φάκελο του κεντρικού υπολογιστή (host) ως `C:\src\shop`.

Διαβάστε το token ρύθμισης μίας χρήσης από το αρχείο καταγραφής, ανοίξτε το **http://127.0.0.1:5184** και εισαγάγετέ το στη ρύθμιση πρώτης εκτέλεσης:

```bash
docker logs contextindex     # ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)
```

Το token ισχύει για 30 λεπτά· το `docker exec contextindex contextindex setup-token --new` εκδίδει νέο (δείτε [Το token ρύθμισης](../getting-started/first-run-setup#the-setup-token)). Στο ContextIndex καταχωρίστε τον φάκελο με τη διαδρομή του στο κοντέινερ (`/sources/shop`). Το `docker ps` εμφανίζει το κοντέινερ ως `healthy` μόλις αρχίσει να απαντά.

Για καθημερινή χρήση, χρησιμοποιήστε το [`compose.release.yaml`](#sqlite-composereleaseyaml): διατηρεί την έκδοση στο `.env`, αποθηκεύει τα μοντέλα σε δικό τους τόμο και ενισχύει την ασφάλεια του κοντέινερ (ριζικό σύστημα αρχείων μόνο για ανάγνωση, χωρίς δυνατότητες Linux). Το Compose δημιουργεί δικούς του τόμους, επομένως ξεκινά μια νέα εγκατάσταση· αφαιρέστε πρώτα το κοντέινερ της γρήγορης εκκίνησης (`docker rm -f contextindex`), επειδή και τα δύο χρησιμοποιούν τη θύρα 5184.

## Η εικόνα {#the-image}

| Ιδιότητα | Τιμή |
|---|---|
| Όνομα | `ghcr.io/context-index/contextindex`, ετικέτες `X.Y.Z` (και `X.Y` και `latest` για την πιο πρόσφατη σταθερή έκδοση· τα αρχεία Compose δεν χρησιμοποιούν ποτέ το `latest`), `X.Y.Z-beta.N` για μια προέκδοση, για παράδειγμα `0.9.0-beta.4` |
| Πλατφόρμες | `linux/amd64`, `linux/arm64` |
| GPU NVIDIA | `X.Y.Z-gpu-nvidia` (`linux/amd64`): η ίδια εικόνα για κάρτες NVIDIA, υπογεγραμμένη και πιστοποιημένη όπως οι άλλες· το [αρχείο εκκίνησης](#start-file) την επιλέγει μόνο του |
| Βάση | `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04), σταθερά καθορισμένη μέσω digest |
| Χρήστης | ο χρήστης `app` χωρίς δικαιώματα root (UID 1654) |
| Θύρα | `8080` στο κοντέινερ (`ASPNETCORE_URLS=http://+:8080`) |
| Δεδομένα | ο τόμος `/data` (`ContextIndex__DataDirectory=/data`) |
| Λειτουργία | `ContextIndex__DeploymentMode=Local` |
| Πακέτα | `git`, `curl` (έλεγχος υγείας), `libgomp1` (τοπική συνομιλία AI), `libvulkan1` και `mesa-vulkan-drivers` (Vulkan για GPU) |
| Έλεγχος υγείας | `curl -fsS http://localhost:8080/api/v1/health` κάθε 30 s (τα αρχεία Compose ελέγχουν το `/health`) |
| CLI | `contextindex` (`/usr/local/bin/contextindex`), με τον ίδιο κατάλογο δεδομένων |

Στο προεπιλεγμένο κοντέινερ οι ενσωματώσεις και η τοπική συνομιλία εκτελούνται στη CPU. Για φυσική GPU AMD ή Intel επίλεξε το προφίλ `gpu-vulkan`. Για NVIDIA χρησιμοποίησε το `gpu-nvidia` με το NVIDIA Container Toolkit και ένα Vulkan ICD.

Το NVIDIA Container Toolkit χρησιμοποιεί από προεπιλογή τις δυνατότητες `compute,utility`. Έτσι, το `nvidia-smi` μπορεί να εντοπίσει την GPU ακόμη και αν λείπουν ο οδηγός Vulkan της NVIDIA και το αρχείο περιγραφής του (ICD). Η τοπική συνομιλία και οι ενσωματώσεις μέσω WebGPU χρειάζονται αυτόν τον οδηγό. Κατά τη δημιουργία του κοντέινερ, προσθέστε τις επιλογές `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` στην εντολή `docker run`. Στο Kaggle ή σε συστοιχία Kubernetes με προκαθορισμένες δυνατότητες οδηγού, χρησιμοποιήστε το πακέτο επιτάχυνσης NVIDIA (CUDA), εφόσον διατίθεται.

Με το [αρχείο εκκίνησης](#start-file) δεν χρειάζεται τίποτα από αυτά: εντοπίζει μια κάρτα NVIDIA που λειτουργεί στο Docker και προσθέτει
το `compose.release.gpu.yaml` (εικόνα `<version>-gpu-nvidia`, όλες οι GPU, το πρόγραμμα οδήγησης Vulkan). Διατηρεί τους τόμους δεδομένων
και μοντέλων του `compose.release.yaml`, οπότε η εναλλαγή μεταξύ CPU και GPU τα κρατά όλα (το `compose.gpu.yaml` μεταγλωττίζει από τον
πηγαίο κώδικα και έχει δικούς του τόμους).

Επαληθεύστε μια δημοσιευμένη εικόνα πριν τη χρησιμοποιήσετε (προαιρετικά):

```bash
gh attestation verify oci://ghcr.io/context-index/contextindex:<version> --repo context-index/ContextIndex
cosign verify ghcr.io/context-index/contextindex@sha256:<digest> \
  --certificate-identity-regexp '^https://github.com/context-index/ContextIndex/' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

## SQLite: `compose.release.yaml` {#sqlite-composereleaseyaml}

### 1. Το αρχείο `.env` {#1-the-env-file}

Δημιουργήστε το `.env` δίπλα στα αρχεία Compose. Μην το συμπεριλάβετε ποτέ σε commit.

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
# CONTEXTINDEX_PORT=5184
```

### 2. Προσαρτήστε τις πηγές σας {#2-mount-your-sources}

Επεξεργαστείτε το `volumes` της υπηρεσίας `contextindex` και προσαρτήστε κάθε φάκελο που θέλετε να ευρετηριάσετε **μόνο για ανάγνωση** κάτω από το `/sources`:

```yaml
    volumes:
      - contextindex-data:/data
      - contextindex-models:/data/models
      - /home/me/src/shop:/sources/shop:ro
      - /home/me/docs:/sources/docs:ro
```

Στη συνέχεια, στο ContextIndex καταχωρίστε τις **διαδρομές του κοντέινερ** (`/sources/shop`), όχι τις διαδρομές του συστήματος.

### 3. Εκκίνηση {#3-start}

```bash
docker compose -f compose.release.yaml up -d
docker compose -f compose.release.yaml logs contextindex        # the one-time setup token
```

Ανοίξτε το **http://127.0.0.1:5184**. Τα αιτήματα φτάνουν στο κοντέινερ μέσω της αντιστοίχισης θυρών του Docker, επομένως δεν θεωρούνται ποτέ τοπικά: η
ρύθμιση πρώτης εκτέλεσης ζητά το token ρύθμισης, όπως κάθε ρύθμιση πρώτης εκτέλεσης. Αντιγράψτε το από το μήνυμα σε πλαίσιο ή από τη γραμμή του αρχείου καταγραφής
`ContextIndex has no users yet. First-run setup token: XXXXX-XXXXX-XXXXX-XXXXX (valid until …)`. Ισχύει για 30 λεπτά· για νέο
token: <span class="ci-ui" data-key="SetupTokenRequest">Αίτηση νέου token</span> στη σελίδα ρύθμισης ή
`docker compose -f compose.release.yaml exec contextindex contextindex setup-token --new` (το προηγούμενο token παύει να λειτουργεί). Δείτε την ενότητα
[Το token ρύθμισης](../getting-started/first-run-setup#the-setup-token).

Ή δημιουργήστε τον διαχειριστή μέσα στο κοντέινερ, χωρίς το πρόγραμμα περιήγησης:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex setup-admin admin
```

### 4. Λήψη του μοντέλου ενσωματώσεων {#4-download-the-embedding-model}

Στη διεπαφή (Τεχνητή νοημοσύνη → Μοντέλα & ενσωματώσεις) ή:

```bash
docker compose -f compose.release.yaml exec contextindex contextindex models download
```

Τα μοντέλα αποθηκεύονται στον δικό τους τόμο, `contextindex-models`, ώστε να διατηρούνται μετά από μηδενισμό του τόμου δεδομένων και μετά από αναβαθμίσεις.

### Τι ρυθμίζει το αρχείο έκδοσης {#what-the-release-file-sets}

| Ρύθμιση | Τιμή | Αιτιολόγηση |
|---|---|---|
| `ports` | `127.0.0.1:${CONTEXTINDEX_PORT:-5184}:8080` | Δημοσιεύεται μόνο στη διεπαφή loopback του συστήματος. |
| `volumes` | `contextindex-data:/data`, `contextindex-models:/data/models` | Τα δεδομένα και τα μοντέλα διατηρούνται. |
| `read_only: true`, `tmpfs: /tmp` | | Το ριζικό σύστημα αρχείων είναι μόνο για ανάγνωση· οι εγγραφές γίνονται στα `/data` και `/tmp`. |
| `security_opt: no-new-privileges:true`, `cap_drop: ALL` | | Χωρίς κλιμάκωση προνομίων, χωρίς δυνατότητες Linux. |
| `restart: unless-stopped`, `stop_grace_period: 30s` | | Επανεκκίνηση μετά από κατάρρευση ή επανεκκίνηση του συστήματος· 30 s για ομαλό τερματισμό. |
| Έλεγχος υγείας | `/health`, διάστημα 30 s, περίοδος εκκίνησης 60 s | |

:::danger[Θύρες: μην τις δημοσιεύετε ποτέ κατά λάθος σε όλες τις διεπαφές]

Μέσα στο κοντέινερ ο διακομιστής ακούει σε κάθε διεπαφή του κοντέινερ (απαραίτητο για τη δημοσίευση θυρών). Το τι εκθέτει το **σύστημα**
καθορίζεται από την αντιστοίχιση θυρών: το `docker run -p 8080:8080 …` δημοσιεύει το ContextIndex σε **κάθε** διεπαφή του συστήματος και
οι κανόνες τείχους προστασίας του ίδιου του Docker παρακάμπτουν τα τείχη προστασίας του συστήματος, όπως το `ufw`. Δεσμεύετε πάντα τη θύρα στη διεπαφή loopback (`-p 127.0.0.1:5184:8080`), όπως κάνουν τα αρχεία
Compose, και τοποθετήστε μπροστά έναν αντίστροφο διακομιστή μεσολάβησης με HTTPS για ομαδική χρήση.

:::

## PostgreSQL: `compose.release.postgres.yaml` {#postgresql-composereleasepostgresyaml}

Το αρχείο επικάλυψης προσθέτει μια υπηρεσία `postgres` (την επίσημη εικόνα `pgvector/pgvector`, έκδοση `0.8.7-pg17`, σταθερά καθορισμένη μέσω digest) και ρυθμίζει
τη βάση δεδομένων διαχείρισης του ContextIndex ώστε να τη χρησιμοποιεί.

### Το αρχείο `.env` {#the-env-file}

```bash title=".env"
CONTEXTINDEX_IMAGE=ghcr.io/context-index/contextindex
CONTEXTINDEX_VERSION=<version>
CONTEXTINDEX_DB_PASSWORD=<random password of the application role>
CONTEXTINDEX_DB_SUPERUSER_PASSWORD=<a different random password of the superuser postgres>
```

Δημιουργήστε τους κωδικούς πρόσβασης, για παράδειγμα με το `openssl rand -hex 24`. Απαιτούνται και οι δύο: το Compose αρνείται να ξεκινήσει χωρίς αυτούς
(`Set CONTEXTINDEX_DB_PASSWORD in .env`, `Set CONTEXTINDEX_DB_SUPERUSER_PASSWORD in .env`).

| Μεταβλητή | Προεπιλογή | Σημασία |
|---|---|---|
| `CONTEXTINDEX_IMAGE` | – (απαιτείται) | Όνομα εικόνας, για παράδειγμα `ghcr.io/context-index/contextindex` |
| `CONTEXTINDEX_VERSION` | – (απαιτείται) | Μια συγκεκριμένη έκδοση, ποτέ `latest` |
| `CONTEXTINDEX_PORT` | `5184` | Η θύρα στη διεπαφή loopback του συστήματος |
| `CONTEXTINDEX_DB_PASSWORD` | – (απαιτείται) | Κωδικός πρόσβασης του **ρόλου εφαρμογής** με τον οποίο συνδέεται το ContextIndex |
| `CONTEXTINDEX_DB_SUPERUSER_PASSWORD` | – (απαιτείται) | Κωδικός πρόσβασης του υπερχρήστη `postgres`, μόνο για διαχείριση (`psql`, `pg_dump`)· το ContextIndex δεν τον χρησιμοποιεί ποτέ |
| `CONTEXTINDEX_DB_USER` | `contextindex` | Όνομα του ρόλου εφαρμογής |
| `CONTEXTINDEX_DB_RUNTIME_USER`, `CONTEXTINDEX_DB_RUNTIME_PASSWORD` | `contextindex_runtime`, χωρίς κωδικό (τον δημιουργεί το [αρχείο εκκίνησης](#start-file)) | Ένας προαιρετικός ρόλος εκτέλεσης χωρίς CREATEDB, που δημιουργείται όταν οριστεί ο κωδικός (δείτε παρακάτω) |
| `CONTEXTINDEX_PROJECTS_ON_POSTGRES` | `false` (το [αρχείο εκκίνησης](#start-file) γράφει `true`) | `true`: στην πρώτη εκκίνηση ο ενσωματωμένος διακομιστής γίνεται η προεπιλεγμένη βάση δεδομένων των νέων έργων |

### Εκκίνηση {#start}

```bash
F="-f compose.release.yaml -f compose.release.postgres.yaml"
docker compose $F up -d
docker compose $F logs contextindex          # the setup token
```

Το ContextIndex περιμένει μέχρι το PostgreSQL να είναι σε υγιή κατάσταση. Η ρύθμιση πρώτης εκτέλεσης εμφανίζει το βήμα της βάσης δεδομένων μόνο για ανάγνωση:
<span class="ci-msg">Η βάση δεδομένων ορίζεται από τη διαμόρφωση (appsettings ή μεταβλητές περιβάλλοντος): PostgreSQL + pgvector.</span>
(δείτε τη [Ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup#when-the-database-is-set-by-configuration)).

### Τι δημιουργεί το script αρχικοποίησης {#what-the-init-script-creates}

Το `docker/postgres/initdb/10-contextindex.sh` εκτελείται **μία φορά**, ως υπερχρήστης, όταν το PostgreSQL αρχικοποιεί έναν **κενό** τόμο:

1. τον ρόλο εφαρμογής `contextindex` (ή `CONTEXTINDEX_DB_USER`): `LOGIN CREATEDB`, **χωρίς** δικαιώματα υπερχρήστη, χωρίς `CREATEROLE`, χωρίς
   αναπαραγωγή, χωρίς `BYPASSRLS`, με `CONTEXTINDEX_DB_PASSWORD`·
2. το pgvector στο `template1`, ώστε να το διαθέτει κάθε βάση δεδομένων έργου που δημιουργείται αργότερα·
3. τη βάση δεδομένων διαχείρισης `contextindex`, με ιδιοκτήτη τον ρόλο εφαρμογής και με pgvector·
4. με το `CONTEXTINDEX_DB_RUNTIME_PASSWORD`: έναν ρόλο εκτέλεσης (`contextindex_runtime` ή `CONTEXTINDEX_DB_RUNTIME_USER`), μόνο με `LOGIN`.

Το script αρνείται να εκτελεστεί όταν ο ρόλος εφαρμογής είναι ίδιος με τον υπερχρήστη, όταν οι δύο κωδικοί πρόσβασης είναι ίδιοι ή όταν ένα όνομα δεν αποτελείται
από `a-z`, `0-9` και `_` (έως 63 χαρακτήρες, χωρίς να ξεκινά με ψηφίο). Οι κωδικοί πρόσβασης μπορούν επίσης να δοθούν ως αρχεία
(`CONTEXTINDEX_DB_PASSWORD_FILE`, Docker secrets). Η μεταγενέστερη αλλαγή των μεταβλητών δεν αλλάζει τίποτα: το script δεν εκτελείται ποτέ ξανά σε
υπάρχοντα τόμο.

:::info[Τόμοι που δημιουργήθηκαν πριν από τον αποκλειστικό ρόλο]

Οι τόμοι που δημιουργήθηκαν με παλαιότερα αρχεία Compose δεν διαθέτουν ρόλο εφαρμογής: σε αυτούς το ContextIndex συνδέεται ως υπερχρήστης `contextindex`.
Συνεχίζουν να λειτουργούν. Για να τους μεταφέρετε σε ξεχωριστό ρόλο εφαρμογής, ακολουθήστε τις οδηγίες της ενότητας
[Αναβάθμιση → PostgreSQL σε Docker: μετάβαση σε αποκλειστικό ρόλο εφαρμογής](./upgrading#postgresql-in-docker-switch-to-a-dedicated-application-role).

:::

### Βάσεις δεδομένων έργων στο PostgreSQL {#project-databases-on-postgresql}

Σε νέα εγκατάσταση που έγινε με το [αρχείο εκκίνησης](#start-file) αυτό έχει ήδη γίνει.

Το αρχείο επικάλυψης ρυθμίζει μόνο τη βάση δεδομένων **διαχείρισης**. Τα νέα έργα αποκτούν βάσεις δεδομένων SQLite στο `/data` μέχρι να αποθηκεύσετε τον διακομιστή PostgreSQL
στη σελίδα **Διαχείριση → Συνδέσεις βάσεων δεδομένων**:

| Πεδίο | Τιμή |
|---|---|
| <span class="ci-ui" data-key="HostOrIp">Όνομα host ή διεύθυνση IP</span> | `postgres` (το όνομα της υπηρεσίας στο δίκτυο Compose) |
| <span class="ci-ui" data-key="Port">Θύρα</span> | `5432` |
| <span class="ci-ui" data-key="ProvisioningUser">Χρήστης παροχής</span> | `contextindex` (ο ρόλος εφαρμογής) |
| <span class="ci-ui" data-key="Password">Κωδικός πρόσβασης</span> | `CONTEXTINDEX_DB_PASSWORD` |
| <span class="ci-ui" data-key="RuntimeUser">Χρήστης εκτέλεσης (συνιστάται)</span> | `contextindex_runtime` αν τον δημιουργήσατε, διαφορετικά κενό |
| <span class="ci-ui" data-key="TlsMode">Λειτουργία SSL/TLS</span> | <span class="ci-ui" data-key="TlsDisable">Απενεργοποίηση (χωρίς κρυπτογράφηση)</span>: η κίνηση παραμένει μέσα στο δίκτυο Compose |
| <span class="ci-ui" data-key="MaintenanceDatabase">Βάση δεδομένων συντήρησης</span> | `postgres` |

Επιλέξτε <span class="ci-ui" data-key="ObsTestConnection">Δοκιμή σύνδεσης</span>: κάθε έλεγχος θα πρέπει να εμφανίζει <span class="ci-ui" data-key="CheckVerified">Επαληθεύτηκε</span> (το TLS εμφανίζει
<span class="ci-ui" data-key="CheckUnknown">Άγνωστο – δεν δοκιμάστηκε</span> όταν το TLS είναι απενεργοποιημένο). Στη συνέχεια, επιλέξτε το PostgreSQL ως προεπιλογή για νέα έργα στην ίδια
σελίδα. Δείτε τις σελίδες [PostgreSQL με pgvector](./postgresql) και [Οι έλεγχοι σύνδεσης PostgreSQL αποτυγχάνουν](../troubleshooting/postgresql-connection).

Η θύρα PostgreSQL δεν δημοσιεύεται στο σύστημα. Διαχειριστείτε τον διακομιστή μέσω του κοντέινερ:

```bash
docker compose $F exec postgres psql -U postgres -d contextindex
```

## Από τον πηγαίο κώδικα: `compose.yaml` {#from-source-composeyaml}

```bash
docker compose up --build -d                                              # SQLite
docker compose -f compose.yaml -f compose.postgres.yaml up --build -d     # PostgreSQL (the same .env variables for the database)
docker compose logs contextindex                                          # the setup token
```

Το `compose.yaml` δημιουργεί (build) την εικόνα `contextindex:local` από το `docker/Dockerfile` και τη δημοσιεύει στο `127.0.0.1:5184`. Δεν διαθέτει
επιλογές ενίσχυσης ασφάλειας ούτε ξεχωριστό τόμο μοντέλων· χρησιμοποιήστε το για ανάπτυξη και δοκιμές.

## Πηγές και Git {#sources-and-git}

- Προσαρτήστε τις πηγές **μόνο για ανάγνωση** (`:ro`) και καταχωρίστε τις διαδρομές του κοντέινερ (`/sources/...`).
- Το Git απορρίπτει αποθετήρια των οποίων τα αρχεία ανήκουν σε διαφορετικό χρήστη από τον χρήστη του κοντέινερ (UID 1654), με το μήνυμα «dubious ownership». Σε αυτή την περίπτωση, ένας
  φάκελος δέντρου εργασίας διαβάζεται ως απλά αρχεία (χωρίς κλάδους, commit ή σημάνσεις αλλαγών που δεν έχουν συμπεριληφθεί σε commit). Είτε εκτελέστε το κοντέινερ με το
  UID του ιδιοκτήτη (`user: "1000:1000"` στην υπηρεσία) είτε, **μόνο για έμπιστα αποθετήρια**, προσθέστε
  το `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES: "true"` στο `environment` της υπηρεσίας. Η εικόνα δεν το ορίζει.
- Η λειτουργία παρακολούθησης χρειάζεται συμβάντα συστήματος αρχείων από τον κεντρικό υπολογιστή. Οι φάκελοι ενός δίσκου των Windows
  που προσαρτώνται στο Docker Desktop δεν τα παραδίδουν, γι' αυτό οι φάκελοι που προσαρτά το [αρχείο εκκίνησης](#start-file) στα Windows
  ελέγχονται κάθε λεπτό στη λειτουργία *Παρακολούθηση*. Για φακέλους που προσαρτάτε μόνοι σας στα Windows, και στο macOS αν οι αλλαγές δεν
  εντοπίζονται, χρησιμοποιήστε τη λειτουργία *Διάστημα*.

## Διαμόρφωση {#configuration}

Τα κλειδιά διαμόρφωσης είναι μεταβλητές περιβάλλοντος της υπηρεσίας `contextindex`, με το `__` ως διαχωριστικό:

```yaml
    environment:
      ContextIndex__DeploymentMode: Local
      ContextIndex__Chat__Allowed: "false"          # example: remove the AI chat
```

Το CLI μέσα στο κοντέινερ (`docker compose exec contextindex contextindex …`) βλέπει τις ίδιες μεταβλητές. Για ονόματα host διαφορετικά από
`localhost` και `127.0.0.1` στην τοπική λειτουργία, ορίστε το `AllowedHosts`. Ένας διακομιστής ομάδας εκτελείται στην κεντρική λειτουργία πίσω από αντίστροφο διακομιστή μεσολάβησης: ανατρέξτε στις
[Λειτουργίες ανάπτυξης](../administration/deployment-modes).

### Κατάλογος προσθέτων {#plugin-catalog}

Στην επίσημη εικόνα (`DOTNET_RUNNING_IN_CONTAINER=true`) η διεύθυνση του υπογεγραμμένου καταλόγου προσθέτων προέρχεται μόνο από τις ρυθμίσεις διαμόρφωσης: ορίστε το `ContextIndex__Plugins__Catalog__Url` (https). Οι διαχειριστές δεν μπορούν εκεί να ορίσουν ή να αλλάξουν τη διεύθυνση από το περιβάλλον χρήστη, το API ή το CLI (`409`, κωδικός προβλήματος `plugin-catalog-locked`)· η ενεργοποίηση και απενεργοποίηση του καταλόγου παραμένει επιτρεπτή, εκτός αν την ορίζει και το `ContextIndex__Plugins__Catalog__Enabled`. Τοπικές διευθύνσεις http για ανάπτυξη δεν γίνονται ποτέ δεκτές στο κοντέινερ. Δείτε [Πρόσθετα](../administration/plugins#plugin-catalog-by-configuration).

```yaml
    environment:
      ContextIndex__Plugins__Catalog__Url: https://plugins.example.org/index.json
      ContextIndex__Plugins__Catalog__Enabled: "true"
```

## Αναβαθμίσεις, αντίγραφα ασφαλείας και ενημερώσεις {#upgrades-backups-and-updates}

- **Αναβάθμιση:** ορίστε το `CONTEXTINDEX_VERSION` στη νέα έκδοση, `pull`, `up -d`. Κατά την εκκίνηση δημιουργείται αντίγραφο ασφαλείας του SQLite και γίνεται αναβάθμισή του·
  το PostgreSQL χρειάζεται πρώτα `pg_dump` και `contextindex migrate --confirm-backup`. Ανατρέξτε στην [Αναβάθμιση](./upgrading#docker).
- **Αντίγραφο ασφαλείας:** το `docker compose -f compose.release.yaml exec contextindex contextindex backup` γράφει ένα επαληθευμένο αντίγραφο ασφαλείας στο
  `/data/backups`· αντιγράψτε το έξω από το κοντέινερ με το `docker compose -f compose.release.yaml cp contextindex:/data/backups ./backups`. Ανατρέξτε στη
  [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore#docker).
- Η σελίδα **Διαχείριση → Ενημερώσεις** εμφανίζει νέες εκδόσεις, αλλά δεν μπορεί να τις κατεβάσει μέσα σε κοντέινερ (ανιχνεύει το κοντέινερ)· η ενημέρωση
  πραγματοποιείται πάντα από εσάς με τις παραπάνω εντολές. Το ContextIndex δεν έχει πρόσβαση στο socket του Docker.

## Αντιμετώπιση προβλημάτων {#troubleshooting}

| Σύμπτωμα | Αιτία | Λύση |
|---|---|---|
| `Set CONTEXTINDEX_IMAGE in .env (e.g. ghcr.io/<owner>/contextindex)` ή `Set CONTEXTINDEX_VERSION in .env to an explicit release version` | Η μεταβλητή λείπει από το `.env`. | Προσθέστε τη· το αρχείο πρέπει να βρίσκεται δίπλα στα αρχεία Compose (ή χρησιμοποιήστε το `--env-file`). |
| <span class="ci-msg" data-key="SetupTokenInvalid">Το token ρύθμισης δεν είναι έγκυρο.</span> | Το token αντικαταστάθηκε από νεότερο ή πληκτρολογήθηκε λανθασμένα. | Αντιγράψτε το νεότερο token από το αρχείο καταγραφής ή εκδώστε ένα: `docker compose $F exec contextindex contextindex setup-token --new`. |
| <span class="ci-msg" data-key="SetupTokenExpired">Το token ρύθμισης έληξε. Ζητήστε νέο και εισαγάγετέ το.</span> | Έχουν περάσει περισσότερα από 30 λεπτά από την έκδοση του token. | Επιλέξτε <span class="ci-ui" data-key="SetupTokenRequest">Αίτηση νέου token</span> στη σελίδα ρύθμισης και αντιγράψτε το από το αρχείο καταγραφής. |
| Η δοκιμή σύνδεσης της ρύθμισης αποτυγχάνει με `localhost` ή `127.0.0.1` ως host | Μέσα στο κοντέινερ, το `localhost` είναι το ίδιο το κοντέινερ του ContextIndex, όχι το PostgreSQL. | PostgreSQL στο ίδιο έργο Compose: εισαγάγετε το όνομα υπηρεσίας του, `postgres`. PostgreSQL στον κεντρικό υπολογιστή: εισαγάγετε `host.docker.internal`· σε Linux προσθέστε επίσης `extra_hosts: ["host.docker.internal:host-gateway"]` στην υπηρεσία `contextindex` (`docker run`: `--add-host=host.docker.internal:host-gateway`). ContextIndex εγκατεστημένο απευθείας στον υπολογιστή (msi, pkg, deb, rpm, συμπιεσμένο αρχείο): το `localhost` είναι σωστό. Δείτε [Ρύθμιση πρώτης εκτέλεσης → Ποιος host;](../getting-started/first-run-setup#which-host-docker-and-localhost). |
| `contextindex init: CONTEXTINDEX_DB_PASSWORD must differ from the superuser password` στο αρχείο καταγραφής του `postgres` | Οι δύο κωδικοί πρόσβασης είναι ίδιοι. | Επιλέξτε δύο διαφορετικούς κωδικούς πρόσβασης, αφαιρέστε τον τόμο (`docker volume rm <project>_contextindex-postgres`, μόνο αν είναι νέος και κενός) και ξεκινήστε ξανά. |
| Το ContextIndex περιμένει επ’ αόριστον το `postgres` | Το script αρχικοποίησης απέτυχε, οπότε ο έλεγχος υγείας δεν ολοκληρώνεται ποτέ επιτυχώς. | `docker compose $F logs postgres`· διορθώστε τις μεταβλητές· μια αποτυχημένη αρχικοποίηση αφήνει έναν ημιτελή τόμο, αφαιρέστε τον. |
| Η αλλαγή του `CONTEXTINDEX_DB_PASSWORD` αποκλείει την πρόσβαση του ContextIndex | Ο κωδικός πρόσβασης του ρόλου ορίστηκε μία φορά κατά την αρχικοποίηση. | Αλλάξτε τον και στο PostgreSQL: `ALTER ROLE contextindex PASSWORD '…'` (ως `postgres`) και, στη συνέχεια, κάντε επανεκκίνηση. |
| Ένας προσαρτημένος φάκελος δεν ευρετηριάζεται | Δεν έχει προσαρτηθεί, η διαδρομή στο κοντέινερ είναι λανθασμένη ή δεν υπάρχει δικαίωμα ανάγνωσης για το UID 1654. | Ελέγξτε το `volumes`, καταχωρίστε το `/sources/...`, ελέγξτε τα δικαιώματα. |
| <span class="ci-msg" data-key="SourcePathHostFolderNotShared">Το D:\docs είναι φάκελος του υπολογιστή σας που το ContextIndex στο Docker δεν μπορεί να δει. Εκτελέστε ξανά το αρχείο εκκίνησης (start-contextindex) και προσθέστε αυτόν τον φάκελο ή έναν φάκελο πιο πάνω, ή προσαρτήστε τον στο αρχείο Compose· έπειτα επιλέξτε τον ξανά.</span> | Ο φάκελος του υπολογιστή σας δεν είναι προσαρτημένος στο κοντέινερ. | Εκτελέστε ξανά το [αρχείο εκκίνησης](#start-file) και προσθέστε τον (ή έναν φάκελο πιο πάνω), ή προσαρτήστε τον στο αρχείο Compose. |
| `Not added: … holds this folder with the database passwords (.env)` ή `… is a whole drive` | Το αρχείο εκκίνησης απορρίπτει δίσκο, φάκελο του λειτουργικού συστήματος και φάκελο που περιέχει τον φάκελο εκκίνησης. | Επιλέξτε τον φάκελο που περιέχει τα έργα σας. |
| Λείπουν οι πληροφορίες Git για ένα αποθετήριο | Έλεγχος ιδιοκτησίας από το Git. | Δείτε την ενότητα [Πηγές και Git](#sources-and-git). |
| *400 Bad Request* | Άνοιγμα με άλλο όνομα host σε τοπική λειτουργία. | Χρησιμοποιήστε το `http://127.0.0.1:5184` ή ορίστε το `AllowedHosts`. |

Περισσότερα: [Αντιμετώπιση προβλημάτων](../troubleshooting/).

## Σχετικές σελίδες {#related-pages}

- [Ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup)
- [PostgreSQL με pgvector](./postgresql)
- [Αναβάθμιση](./upgrading), [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore), [Απεγκατάσταση](./uninstall)
