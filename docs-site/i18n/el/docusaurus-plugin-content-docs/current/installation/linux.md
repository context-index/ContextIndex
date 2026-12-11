---
title: "Εγκατάσταση σε Linux"
description: "Εγκαταστήστε το ContextIndex από το αρχείο έκδοσης σε Linux x64 ή ARM64: πακέτα, λήψη και επαλήθευση, υπηρεσία systemd με δικό της χρήστη, αντίστροφος διακομιστής μεσολάβησης, προγράμματα οδήγησης GPU και κατάλογος δεδομένων."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Αυτή η σελίδα περιγράφει την εγκατάσταση του αρχείου έκδοσης σε **Linux x64 ή ARM64**: αρχικά για προσωπική σας χρήση και στη συνέχεια ως **υπηρεσία systemd** για διακομιστή.
Οι εντολές χρησιμοποιούν ονόματα πακέτων των Debian και Ubuntu· άλλες διανομές διαθέτουν τα ίδια πακέτα με παρόμοια ονόματα.

## Απαιτήσεις {#requirements}

| Πακέτο | Απαιτείται για | Εγκατάσταση |
|---|---|---|
| ICU | .NET (πάντα) | Υπάρχει σχεδόν σε κάθε διανομή (`libicu*`) |
| `libgomp1` | Την τοπική συνομιλία AI (περιβάλλον εκτέλεσης OpenMP του llama.cpp) | `sudo apt install libgomp1` |
| `git` | Ευρετηρίαση με υποστήριξη Git (προαιρετικό, συνιστάται) | `sudo apt install git` |
| `libvulkan1` και πρόγραμμα οδήγησης GPU | Επιτάχυνση GPU της τοπικής συνομιλίας AI, **μόνο σε x64** (προαιρετικά) | `sudo apt install libvulkan1 mesa-vulkan-drivers` (AMD, Intel) ή το πρόγραμμα οδήγησης NVIDIA |

Τα αρχεία έκδοσης έχουν δημιουργηθεί για διανομές που βασίζονται στη glibc. Η Alpine και άλλες διανομές που βασίζονται στη musl δεν υποστηρίζονται από τα αρχεία
έκδοσης (σε αυτές χρησιμοποιήστε την [εικόνα Docker](./docker)). Σε ARM64 η τοπική συνομιλία AI εκτελείται μόνο στη CPU.

```bash
sudo apt update
sudo apt install libgomp1 git
```

## Πακέτο εγκατάστασης (προτείνεται για υπηρεσία) {#installer-package}

Τα πακέτα **deb** (Debian, Ubuntu) και **rpm** (Fedora, RHEL και συμβατές διανομές) εγκαθιστούν το ContextIndex ως υπηρεσία systemd με ένα βήμα.
Είναι η σωστή επιλογή για ένα μηχάνημα που παρέχει το ContextIndex συνεχώς. Τα βήματα 1 έως 3 παρακάτω περιγράφουν το συμπιεσμένο αρχείο.

| Πακέτο | Διανομές | Αρχιτεκτονικές |
|---|---|---|
| `contextindex-0.9.0-beta.4-linux-x64.deb`, `contextindex-0.9.0-beta.4-linux-arm64.deb` | Debian 12 και Ubuntu (δοκιμασμένες) και συμβατές | x86-64, ARM64 |
| `contextindex-0.9.0-beta.4-linux-x64.rpm`, `contextindex-0.9.0-beta.4-linux-arm64.rpm` | Fedora και AlmaLinux 9 (δοκιμασμένες), RHEL 9 και συμβατές | x86-64, ARM64 |

Τα πακέτα απαιτούν systemd και δηλώνουν τις βιβλιοθήκες τους ως εξαρτήσεις (τις εγκαθιστά ο διαχειριστής πακέτων)· οι βιβλιοθήκες GPU απλώς
συνιστώνται. **Περιορισμός:** στο `linux-arm64`, η τοπική συνομιλία AI απαιτεί glibc 2.38 (οι βιβλιοθήκες llama.cpp)· με παλαιότερη glibc, όπως στο
Debian 12 ή στο RHEL 9 και τα παράγωγά του, μόνο τα τοπικά μοντέλα συνομιλίας δεν φορτώνονται και όλα τα υπόλοιπα λειτουργούν.

1. Κατεβάστε το πακέτο για τη διανομή και την αρχιτεκτονική σας και το `SHA256SUMS.txt` από τη σελίδα GitHub Releases του έργου και ελέγξτε
   το αρχείο ([Επαλήθευση λήψης](./verify-download)):

   ```bash
   sha256sum -c SHA256SUMS.txt --ignore-missing
   ```

2. Εγκαταστήστε το με τον διαχειριστή πακέτων. Debian και Ubuntu:

   ```bash
   sudo apt install ./contextindex-0.9.0-beta.4-linux-x64.deb      # linux-arm64.deb on ARM64
   ```

   Fedora, RHEL και συμβατές διανομές:

   ```bash
   sudo dnf install ./contextindex-0.9.0-beta.4-linux-x64.rpm      # linux-arm64.rpm on ARM64
   ```

3. Ελέγξτε την υπηρεσία και διαβάστε από το journal το εφάπαξ διακριτικό ρύθμισης μιας νέας εγκατάστασης:

   ```bash
   contextindex service status
   sudo journalctl -u contextindex -f
   ```

4. Ανοίξτε το **http://127.0.0.1:5184** και ολοκληρώστε τη [ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup).

| Τι | Πού |
|---|---|
| Το πρόγραμμα | `/opt/contextindex` (τα περιεχόμενα του συμπιεσμένου αρχείου) |
| Το CLI | `/usr/bin/contextindex` |
| Η υπηρεσία | `contextindex.service`, που εκτελείται από τον χρήστη συστήματος `contextindex`, δημιουργείται και ξεκινά από το `contextindex service install`· ξεκινά με την εκκίνηση του συστήματος |
| Ο κατάλογος δεδομένων | `/var/lib/contextindex` (λειτουργία `0700`), όχι `~/.local/share/contextindex` |
| Η καταγραφή και το διακριτικό ρύθμισης | `journalctl -u contextindex` |

Χωρίς systemd σε λειτουργία (για παράδειγμα κατά τη δημιουργία μιας εικόνας κοντέινερ), το πακέτο εγκαθιστά μόνο τα αρχεία και εμφανίζει πώς θα ξεκινήσετε τον
web host ή πώς θα εκτελέσετε αργότερα `sudo contextindex service install`. Η μονάδα, η θωράκισή της και η πρόσβαση στη GPU είναι ίδιες με όσες περιγράφονται στο
[Εγκατάσταση ως διακομιστής](#3-install-as-a-server-systemd-system-service) και στο
[Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md#linux-systemd).

**Αναβάθμιση:** εγκαταστήστε το πακέτο της νέας έκδοσης με την ίδια εντολή· τα αρχεία αντικαθίστανται και η υπηρεσία επανεκκινείται (μια υπηρεσία
που έχετε σταματήσει ή απενεργοποιήσει παραμένει έτσι σε Debian και Ubuntu). Η [Αναβάθμιση](./upgrading#installer-packages) περιγράφει τα βήματα.

**Αφαίρεση:**

```bash
sudo apt remove contextindex      # Debian, Ubuntu
sudo dnf remove contextindex      # Fedora, RHEL and compatible
```

Η υπηρεσία και το πρόγραμμα σταματούν και αφαιρούνται. Ο χρήστης συστήματος `contextindex` και ο κατάλογος δεδομένων `/var/lib/contextindex`
διατηρούνται πάντα, ακόμη και με `apt purge`: διαγράψτε τους εσείς αν δεν τους χρειάζεστε πια ([Απεγκατάσταση](./uninstall)).

## 1. Λήψη και επαλήθευση {#1-download-and-verify}

Κάντε λήψη του `contextindex-<version>-linux-x64.tar.gz` (ή `linux-arm64`) και του `SHA256SUMS.txt` από τη σελίδα GitHub Releases του έργου και στη συνέχεια:

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-<version>-linux-x64.tar.gz: OK
gh attestation verify contextindex-<version>-linux-x64.tar.gz --repo context-index/ContextIndex   # optional: build provenance
```

Συνιστάται: ελέγξτε την υπογραφή του `SHA256SUMS.txt` με το cosign ([Επαλήθευση λήψης](./verify-download#signature)).

## 2. Εγκατάσταση για προσωπική σας χρήση {#2-install-for-your-own-use}

```bash
mkdir -p ~/.local/opt
tar -xzf contextindex-<version>-linux-x64.tar.gz -C ~/.local/opt
~/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
```

Το αρχείο καταγραφής εμφανίζει τον κατάλογο δεδομένων και τη διεύθυνση:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /home/<you>/.local/share/contextindex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Ανοίξτε το **http://127.0.0.1:5184** και ολοκληρώστε την [αρχική ρύθμιση](../getting-started/first-run-setup). Ο συνδυασμός <kbd>Ctrl</kbd>+<kbd>C</kbd>
διακόπτει το ContextIndex.

Προσθέστε το CLI στο `PATH` σας, για τους πράκτορες προγραμματισμού και το τερματικό:

```bash
ln -sf ~/.local/opt/contextindex-<version>-linux-x64/cli/contextindex ~/.local/bin/contextindex
contextindex info
```

Όταν το `~/.local/bin` δεν βρίσκεται στο `PATH`, για σύνδεσμο για όλους τους λογαριασμούς και για το σφάλμα *command not found*, δείτε
[Εγκατάσταση του CLI](../cli/install.md#linux).

### Εκκίνηση κατά τη σύνδεση (υπηρεσία χρήστη systemd) {#start-at-sign-in-systemd-user-service}

```ini title="~/.config/systemd/user/contextindex.service"
[Unit]
Description=ContextIndex (personal)

[Service]
ExecStart=%h/.local/opt/contextindex-<version>-linux-x64/web/ContextIndex.Web
WorkingDirectory=%h/.local/opt/contextindex-<version>-linux-x64/web
Restart=on-failure
TimeoutStopSec=30

[Install]
WantedBy=default.target
```

```bash
systemctl --user daemon-reload
systemctl --user enable --now contextindex
journalctl --user -u contextindex -f        # the log
```

Η υπηρεσία χρήστη εκτελείται με τον λογαριασμό σας και τον κατάλογο δεδομένων σας (`~/.local/share/contextindex`) και σταματά όταν αποσυνδέεστε, εκτός αν
έχει ενεργοποιηθεί η παραμονή της σε λειτουργία μετά την αποσύνδεση (`loginctl enable-linger $USER`).

## 3. Εγκατάσταση ως διακομιστής (υπηρεσία συστήματος systemd) {#3-install-as-a-server-systemd-system-service}

Ο web host ενσωματώνεται με το systemd (`Type=notify`: αναφέρει την ετοιμότητα και τον τερματισμό λειτουργίας και καταγράφει συμβάντα στο journal με προτεραιότητες).
Η εντολή [`contextindex service install`](../cli/service.md) ρυθμίζει την υπηρεσία από την ενδεικτική μονάδα του αρχείου έκδοσης με ενισχυμένη ασφάλεια
(`contrib/systemd/contextindex.service`). Αυτή η διάταξη διατηρεί χωριστά το πρόγραμμα, τα δεδομένα και τη διαμόρφωση:

| Διαδρομή | Περιεχόμενο |
|---|---|
| `/opt/contextindex/contextindex-<version>-linux-x64/` | Το πρόγραμμα, ένας φάκελος ανά έκδοση |
| `/opt/contextindex/current` | Συμβολικός σύνδεσμος προς την έκδοση που χρησιμοποιείται |
| `/var/lib/contextindex/` | Ο κατάλογος δεδομένων, με ιδιοκτήτη τον χρήστη της υπηρεσίας (δικαιώματα `0700`) |
| `/etc/systemd/system/contextindex.service` | Η μονάδα |
| `/etc/contextindex/contextindex.env` | Προαιρετικά: ρυθμίσεις με απόρρητα στοιχεία (μεταβλητές περιβάλλοντος), αναγνώσιμες μόνο από τον root |

```bash
# the program
sudo mkdir -p /opt/contextindex
sudo tar -xzf contextindex-<version>-linux-x64.tar.gz -C /opt/contextindex
sudo ln -sfn /opt/contextindex/contextindex-<version>-linux-x64 /opt/contextindex/current

# the service: user, GPU group, data directory, unit, enable and start
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo journalctl -u contextindex -f
```

Η εντολή `service install` δημιουργεί τον χρήστη συστήματος `contextindex` (χωρίς κέλυφος σύνδεσης), τον προσθέτει στην ομάδα `render` για τη GPU, δημιουργεί το
`/var/lib/contextindex`, γράφει τη μονάδα με αυτές τις διαδρομές και εκτελεί την εντολή `systemctl enable --now`. Χωρίς `sudo`, γράφει τη μονάδα στον
τρέχοντα φάκελο και εμφανίζει τις εντολές που πρέπει να εκτελέσετε. Η μονάδα ορίζει ρητά τον κατάλογο δεδομένων
(`Environment=ContextIndex__DataDirectory=/var/lib/contextindex`), επανεκκινεί τον web host μετά από αποτυχία και ενισχύει την ασφάλειά του
(`ProtectSystem=strict`, `ProtectHome=read-only`, χωρίς capabilities, …) χωρίς να αποκρύπτει τη GPU. Όλες οι πληροφορίες για τη μονάδα, την ενίσχυση της ασφάλειάς της,
την πρόσβαση στη GPU και τις ενημερώσεις: [Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md#linux-systemd).

:::warning[Η υπηρεσία έχει δικό της κατάλογο δεδομένων]

Η υπηρεσία χρησιμοποιεί το `/var/lib/contextindex`, όχι το `~/.local/share/contextindex` του λογαριασμού σας: η πρώτη εκκίνησή της αποτελεί **νέα
εγκατάσταση** με δική της αρχική ρύθμιση. Για να εξυπηρετεί η υπηρεσία μια εγκατάσταση που έχετε ήδη δημιουργήσει, ανατρέξτε στην ενότητα
[Υπάρχουσα εγκατάσταση](../administration/running-as-a-service.md#existing-installation).

:::

Οι πρόσθετες ρυθμίσεις εισάγονται στη μονάδα ως γραμμές `Environment=` (`sudo systemctl edit contextindex`), ενώ τα απόρρητα στοιχεία εισάγονται σε αρχείο περιβάλλοντος
που μπορεί να διαβάσει μόνο ο root:

```bash
sudo install -d -m 0700 /etc/contextindex
sudo install -m 0600 /dev/null /etc/contextindex/contextindex.env
sudoedit /etc/contextindex/contextindex.env      # NAME=value lines, for example the PostgreSQL connection string
sudo systemctl edit contextindex                 # add: [Service] EnvironmentFile=/etc/contextindex/contextindex.env
sudo systemctl restart contextindex
```

Η υπηρεσία δέχεται συνδέσεις στο `127.0.0.1:5184`· από άλλον υπολογιστή, χρησιμοποιήστε σήραγγα SSH (`ssh -L 5184:127.0.0.1:5184 server`) και
το `http://127.0.0.1:5184` στο πρόγραμμα περιήγησής σας. Το token ρύθμισης για την αρχική ρύθμιση βρίσκεται στο journal
(`sudo journalctl -u contextindex | grep 'setup token'`)· για νέο token:
`sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex`. Εναλλακτικά,
δημιουργήστε τον διαχειριστή χωρίς πρόγραμμα περιήγησης:

```bash
sudo -u contextindex env CONTEXTINDEX_ADMIN_PASSWORD='<password>' \
  /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex setup-admin admin
```

:::warning[Εκτελέστε το CLI ως χρήστης της υπηρεσίας]

Το CLI πρέπει να χρησιμοποιεί τον ίδιο κατάλογο δεδομένων, την ίδια βάση δεδομένων και την ίδια κλειδοθήκη με την υπηρεσία. Διαβάζει **μόνο μεταβλητές
περιβάλλοντος** (και το `--data`), όχι το `appsettings.json` ούτε τη μονάδα. Εκτελέστε το ως χρήστης της υπηρεσίας με τον κατάλογο δεδομένων της υπηρεσίας (και
τις μεταβλητές του `contextindex.env`, αν χρησιμοποιείτε τέτοιο αρχείο), για παράδειγμα
`sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info`.

:::

### Προστασία της κλειδοθήκης {#protect-the-key-ring}

Στο Linux η κλειδοθήκη στο `<data>/keys` (κρυπτογραφεί τους αποθηκευμένους κωδικούς πρόσβασης βάσεων δεδομένων, τη σύνδεση PostgreSQL του `database.json`, τα κλειδιά OAuth
και τα cookie σύνδεσης) αποθηκεύεται **χωρίς κρυπτογράφηση**, εκτός αν δώσετε στο ContextIndex ένα πιστοποιητικό. Το ContextIndex ορίζει τα δικαιώματα
του καταλόγου δεδομένων και του `keys/` σε `0700`. Σε διακομιστή, προσθέστε ένα πιστοποιητικό PFX:

```bash
ContextIndex__DataProtection__CertificatePath=/etc/contextindex/dataprotection.pfx
ContextIndex__DataProtection__CertificatePassword=<password>
```

Φυλάξτε το πιστοποιητικό μαζί με τα αντίγραφα ασφαλείας σας: χωρίς αυτό, δεν είναι δυνατή η ανάγνωση μιας κλειδοθήκης που έχει επαναφερθεί.

### Διακομιστής ομάδας: Κεντρική λειτουργία πίσω από αντίστροφο διακομιστή μεσολάβησης {#a-team-server-central-mode-behind-a-reverse-proxy}

Για μια ομάδα, το ContextIndex εκτελείται σε **κεντρική λειτουργία** πίσω από αντίστροφο διακομιστή μεσολάβησης που τερματίζει τις συνδέσεις HTTPS. Προσθέστε στο `contextindex.env` (ή ως
γραμμές `Environment=` της μονάδας):

```bash
ContextIndex__DeploymentMode=Central
ContextIndex__PublicBaseUrl=https://contextindex.example.org
ContextIndex__AllowedSourceRoots__0=/srv/sources
ContextIndex__TrustedProxies__0=127.0.0.1
ContextIndex__AllowInsecureHttp=true          # only because the proxy talks plain HTTP to ContextIndex on the same machine
AllowedHosts=contextindex.example.org
ASPNETCORE_URLS=http://127.0.0.1:5184
```

- Η **κεντρική λειτουργία** ευρετηριάζει μόνο φακέλους κάτω από το `AllowedSourceRoots` και απορρίπτει κάθε τοπική διαδρομή μέχρι να ρυθμιστούν οι ριζικοί φάκελοι. Τοποθετήστε τα
  αποθετήρια εκεί, με δυνατότητα ανάγνωσης από τον χρήστη `contextindex`.
- Ο **διακομιστής μεσολάβησης** πρέπει να προωθεί τις συνδέσεις WebSocket (η διεπαφή ιστού διατηρεί μια ενεργή σύνδεση). Παράδειγμα nginx:

```nginx
server {
    listen 443 ssl;
    server_name contextindex.example.org;
    # ssl_certificate ... ; ssl_certificate_key ... ;

    location / {
        proxy_pass http://127.0.0.1:5184;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 300s;
    }
}
```

Στη συνέχεια επιλέξτε το PostgreSQL ([PostgreSQL με pgvector](./postgresql)), ρυθμίστε την ενιαία σύνδεση και τα δικαιώματα των έργων. Οι λεπτομέρειες της
κεντρικής λειτουργίας βρίσκονται στις ενότητες [Λειτουργίες ανάπτυξης](../administration/deployment-modes) και [Ενίσχυση ασφάλειας](../administration/security-hardening).

## Αποθετήρια Git άλλων χρηστών {#git-repositories-of-other-users}

Το Git αρνείται να λειτουργήσει σε αποθετήριο που ανήκει σε άλλον χρήστη του λειτουργικού συστήματος (*dubious ownership*). Όταν ο χρήστης της υπηρεσίας ευρετηριάζει
αποθετήρια που δεν του ανήκουν, η ευρετηρίαση με υποστήριξη Git δεν λειτουργεί για αυτά: ένας φάκελος δέντρου εργασίας διαβάζεται τότε ως απλά αρχεία (χωρίς κλάδο,
χωρίς commit, χωρίς ενδείξεις αλλαγών που δεν έχουν καταχωριστεί σε commit), ενώ η ευρετηρίαση φακέλου με τη λειτουργία Git <span class="ci-ui" data-key="GitModeRef">Κλάδος / ετικέτα / commit</span> αποτυγχάνει. Είτε
ορίστε τον χρήστη της υπηρεσίας ως ιδιοκτήτη των αποθετηρίων (ή αφήστε τον να τα κλωνοποιήσει) είτε, **μόνο για έμπιστα αποθετήρια**, ορίστε
`CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true` για την υπηρεσία (ο έλεγχος ιδιοκτησίας του Git απενεργοποιείται τότε για το ContextIndex).

## Επιτάχυνση GPU {#gpu-acceleration}

Το NVIDIA Container Toolkit χρησιμοποιεί από προεπιλογή τις δυνατότητες `compute,utility`. Έτσι, το `nvidia-smi` μπορεί να εντοπίσει την GPU ακόμη και αν λείπουν ο οδηγός Vulkan της NVIDIA και το αρχείο περιγραφής του (ICD). Η τοπική συνομιλία και οι ενσωματώσεις μέσω WebGPU χρειάζονται αυτόν τον οδηγό. Κατά τη δημιουργία του κοντέινερ, προσθέστε τις επιλογές `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics` στην εντολή `docker run`. Στο Kaggle ή σε συστοιχία Kubernetes με προκαθορισμένες δυνατότητες οδηγού, χρησιμοποιήστε το πακέτο επιτάχυνσης NVIDIA (CUDA), εφόσον διατίθεται.

Σε **Linux x64**, η τοπική συνομιλία AI μπορεί να χρησιμοποιεί GPU των NVIDIA, AMD και Intel μέσω Vulkan:

```bash
sudo apt install libvulkan1 mesa-vulkan-drivers vulkan-tools   # AMD and Intel (Mesa)
# NVIDIA: install the proprietary driver of your distribution (it includes its Vulkan driver), plus libvulkan1
vulkaninfo --summary                                            # lists the devices Vulkan sees
```

Απαιτείται GPU με υποστήριξη Vulkan 1.2 ή νεότερης έκδοσης· δεν χρησιμοποιούνται μηχανισμοί απόδοσης μέσω λογισμικού όπως το llvmpipe. Μια υπηρεσία συστήματος χρειάζεται πρόσβαση στους
κόμβους συσκευής της GPU: ο χρήστης της υπηρεσίας πρέπει να ανήκει στην ομάδα που τους κατέχει, συνήθως `render` (παλαιότερα συστήματα: `video`)· η εντολή `service install` τον προσθέτει.
Η μονάδα δεν χρησιμοποιεί τις ρυθμίσεις που θα απέκρυπταν τη GPU (`PrivateDevices=`, `ProtectClock=`, `DevicePolicy=`), δείτε την ενότητα
[Πρόσβαση στη GPU](../administration/running-as-a-service.md#gpu-access). Σε ARM64 η
συνομιλία εκτελείται στη CPU. Δείτε την ενότητα [Η GPU δεν χρησιμοποιείται](../troubleshooting/gpu-not-used).

## Αρχεία και φάκελοι {#files-and-folders}

| Διαδρομή | Περιεχόμενο |
|---|---|
| Εκεί όπου αποσυμπιέσατε το αρχείο έκδοσης | Το πρόγραμμα |
| `~/.local/share/contextindex` (ή `$XDG_DATA_HOME/contextindex`, ή `ContextIndex__DataDirectory`) | Ο [κατάλογος δεδομένων](../administration/data-directory) |
| Το journal (`journalctl`) ή το τερματικό σας | Το αρχείο καταγραφής: το ContextIndex γράφει τις καταγραφές μόνο στην κονσόλα |

## Αντιμετώπιση προβλημάτων {#troubleshooting}

| Σύμπτωμα | Αιτία | Λύση |
|---|---|---|
| `Couldn't find a valid ICU package installed on the system.` | Λείπει το ICU. | Εγκαταστήστε το πακέτο ICU της διανομής σας (`libicu*`). |
| Η Συνομιλία AI δεν μπορεί να φορτώσει μοντέλο: *the native llama.cpp runtime could not be loaded on this platform* | Λείπει το `libgomp1`. | `sudo apt install libgomp1`, επανεκκινήστε το ContextIndex. |
| *address already in use* | Η θύρα 5184 είναι κατειλημμένη. | Διακόψτε την άλλη διεργασία ή ορίστε `ASPNETCORE_URLS=http://127.0.0.1:<port>`. |
| Ο χρήστης της υπηρεσίας δεν μπορεί να διαβάσει έναν φάκελο πηγών | Δικαιώματα αρχείων. | Παραχωρήστε στον χρήστη `contextindex` πρόσβαση ανάγνωσης (και εκτέλεσης στους φακέλους) ή προσθέστε τον στην ομάδα που τους κατέχει. |
| Η λειτουργία παρακολούθησης δεν αντιδρά σε αλλαγές σε μεγάλα αποθετήρια | Έχουν εξαντληθεί τα όρια inotify του πυρήνα. Η σελίδα του έργου εμφανίζει προειδοποίηση, οι διαχειριστές λαμβάνουν την ειδοποίηση `indexing.watch_failed` και το μήνυμα αναφέρει τα `fs.inotify.max_user_watches` και `fs.inotify.max_user_instances`. | Αυξήστε τα δύο όρια (`sysctl`, δείτε την ενότητα [Η λειτουργία παρακολούθησης σταμάτησε](../troubleshooting/indexing-problems#watch-failed)) ή χρησιμοποιήστε τη λειτουργία *Διάστημα*. |
| Η υπηρεσία ξεκινά με κενή εγκατάσταση | Χρησιμοποιεί τον δικό της κατάλογο δεδομένων, `/var/lib/contextindex`, όχι εκείνον του λογαριασμού σας. | Δείτε την ενότητα [Υπάρχουσα εγκατάσταση](../administration/running-as-a-service.md#existing-installation). |
| Όλοι πρέπει να συνδεθούν ξανά μετά από επαναφορά ή μετακίνηση | Η κλειδοθήκη λείπει ή έχει αντικατασταθεί. | Επαναφέρετε το `keys/` μαζί με τις βάσεις δεδομένων (και το πιστοποιητικό, αν χρησιμοποιείτε). |

Περισσότερα: [Αντιμετώπιση προβλημάτων](../troubleshooting/).

## Σχετικές σελίδες {#related-pages}

- [Docker και Docker Compose](./docker)
- [Αναβάθμιση](./upgrading), [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore), [Απεγκατάσταση](./uninstall)
- [Λειτουργίες ανάπτυξης](../administration/deployment-modes)
