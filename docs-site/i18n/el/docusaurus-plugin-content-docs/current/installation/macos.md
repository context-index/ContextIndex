---
title: "Εγκατάσταση σε macOS"
description: "Εγκατάσταση του ContextIndex από το συμπιεσμένο αρχείο έκδοσης σε Mac με Apple Silicon: λήψη, επαλήθευση, Gatekeeper και καραντίνα, εκκίνηση κατά τη σύνδεση με το launchd και κατάλογος δεδομένων."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Αυτή η σελίδα περιγράφει την εγκατάσταση από το συμπιεσμένο αρχείο έκδοσης σε **Mac με Apple Silicon** (M1 ή νεότερο). Δεν υπάρχει συμπιεσμένο αρχείο για Mac με Intel· σε αυτά μπορείτε
να κάνετε build από τον πηγαίο κώδικα (`dotnet publish -r osx-x64`, δεν έχει δοκιμαστεί).

## Απαιτήσεις {#requirements}

- macOS σε Apple Silicon (`osx-arm64`).
- Δεν απαιτείται εγκατάσταση του .NET: το συμπιεσμένο αρχείο περιέχει το περιβάλλον εκτέλεσης.
- Προαιρετικά: Git για ευρετηρίαση με υποστήριξη Git. Το macOS προσφέρει την εγκατάσταση των Command Line Tools την πρώτη φορά που εκτελείτε το `git`
  (`xcode-select --install`), ή μπορείτε να χρησιμοποιήσετε το Homebrew (`brew install git`).

Η τοπική Συνομιλία AI εκτελείται στη CPU στο macOS (η CPU του Apple Silicon είναι γρήγορη· το ContextIndex αναθέτει υπολογισμούς σε GPU μόνο μέσω Vulkan, όχι μέσω Metal). Δείτε τις
[Απαιτήσεις συστήματος](../getting-started/system-requirements#gpu-optional). Τα μοντέλα ενσωματώσεων μπορούν να χρησιμοποιούν το CoreML σε Apple Silicon
(*Apple GPU / Neural Engine*) όταν ένας διαχειριστής το επιλέξει στην ενότητα
[Μοντέλα & ενσωματώσεις → Υλικό](../user-guide/models-and-embeddings#hardware)· αυτό δεν έχει επαληθευτεί ακόμη σε πραγματικό υλικό και, σε περίπτωση
αποτυχίας, η εκτέλεση επιστρέφει στη CPU.

## 1. Λήψη και επαλήθευση {#1-download-and-verify}

Κατεβάστε τα `contextindex-<version>-osx-arm64.tar.gz` και `SHA256SUMS.txt` από τη σελίδα GitHub Releases του έργου και, στη συνέχεια:

```bash
grep '  contextindex-<version>-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-<version>-osx-arm64.tar.gz: OK
```

Συνιστάται: ελέγξτε την υπογραφή του `SHA256SUMS.txt` με το cosign ([Επαλήθευση λήψης](./verify-download#signature)).

## 2. Αποσυμπίεση {#2-extract}

```bash
mkdir -p ~/Applications/ContextIndex
tar -xzf contextindex-<version>-osx-arm64.tar.gz -C ~/Applications/ContextIndex
```

### Gatekeeper και καραντίνα {#gatekeeper-and-quarantine}

Τα δυαδικά αρχεία φέρουν υπογραφή ad-hoc, αλλά **δεν έχουν επικυρωθεί από την Apple**. Τα αρχεία που λαμβάνονται μέσω προγράμματος περιήγησης φέρουν το χαρακτηριστικό καραντίνας και το Gatekeeper
αρνείται να τα εκτελέσει (*Το «ContextIndex.Web» δεν μπορεί να ανοίξει επειδή δεν είναι δυνατή η επαλήθευση του προγραμματιστή*, ή αποτυγχάνει η φόρτωση των εγγενών
βιβλιοθηκών). Αφού ελέγξετε τη λήψη με το `SHA256SUMS.txt`, αφαιρέστε το χαρακτηριστικό από ολόκληρο τον φάκελο:

```bash
xattr -dr com.apple.quarantine ~/Applications/ContextIndex/contextindex-<version>-osx-arm64
```

Αφαιρέστε το από τον φάκελο, όχι μόνο από το εκτελέσιμο: οι εγγενείς βιβλιοθήκες (περιβάλλον εκτέλεσης ONNX, llama.cpp) φορτώνονται επίσης από αυτόν.
Τα συμπιεσμένα αρχεία που λαμβάνονται με `curl` ή `gh release download` δεν φέρουν χαρακτηριστικό καραντίνας.

## 3. Εκκίνηση {#3-start}

```bash
~/Applications/ContextIndex/contextindex-<version>-osx-arm64/web/ContextIndex.Web
```

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: /Users/<you>/Library/Application Support/ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Ανοίξτε το **http://127.0.0.1:5184** και ολοκληρώστε την [αρχική ρύθμιση](../getting-started/first-run-setup). Πατώντας <kbd>Ctrl</kbd>+<kbd>C</kbd>
στο τερματικό, σταματάτε το ContextIndex.

Προσθέστε το CLI στο `PATH` σας για το τερματικό και τους πράκτορες προγραμματισμού σας:

```bash
mkdir -p ~/.local/bin
ln -sf ~/Applications/ContextIndex/contextindex-<version>-osx-arm64/cli/contextindex ~/.local/bin/contextindex
# add ~/.local/bin to PATH in ~/.zshrc if it is not there: export PATH="$HOME/.local/bin:$PATH"
contextindex info
```

Περισσότερες πληροφορίες, μεταξύ άλλων για εφαρμογές που εκκινούνται από το Dock και για το σφάλμα *command not found*:
[Εγκατάσταση του CLI](../cli/install.md#macos).

## 4. Εκκίνηση κατά τη σύνδεση (launchd) {#4-start-at-login-launchd}

Το ContextIndex δεν διαθέτει στοιχείο στη γραμμή μενού ούτε δικό του στοιχείο σύνδεσης. Ένας πράκτορας εκκίνησης το εκκινεί όταν συνδέεστε και το επανεκκινεί αν σταματήσει.
(Το παράδειγμα του συμπιεσμένου αρχείου, το `contrib/launchd/local.contextindex.plist`, είναι ένας δαίμονας σε επίπεδο συστήματος, που περιγράφεται στη σελίδα
[Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md#macos-launchd).) Για τον φάκελο αυτής της σελίδας, δημιουργήστε τον πράκτορα
ως εξής:

```xml title="~/Library/LaunchAgents/org.contextindex.web.plist"
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key><string>org.contextindex.web</string>
  <key>ProgramArguments</key>
  <array>
    <string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web/ContextIndex.Web</string>
  </array>
  <key>WorkingDirectory</key><string>/Users/YOU/Applications/ContextIndex/contextindex-VERSION-osx-arm64/web</string>
  <key>RunAtLoad</key><true/>
  <key>KeepAlive</key><dict><key>SuccessfulExit</key><false/></dict>
  <key>StandardOutPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
  <key>StandardErrorPath</key><string>/Users/YOU/Library/Logs/ContextIndex.log</string>
</dict>
</plist>
```

Αντικαταστήστε τα `YOU` και `VERSION` και, στη συνέχεια:

```bash
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/org.contextindex.web.plist
launchctl kickstart -k gui/$(id -u)/org.contextindex.web     # restart
launchctl bootout gui/$(id -u)/org.contextindex.web          # stop and unload
tail -f ~/Library/Logs/ContextIndex.log                       # the log
```

Ο πράκτορας εκτελείται με τον δικό σας λογαριασμό, επομένως χρησιμοποιεί τον κατάλογο δεδομένων σας και μπορεί να διαβάζει τα αποθετήριά σας. Το launchd τον σταματά με `SIGTERM` και η εφαρμογή
τερματίζεται ομαλά (οι εκτελέσεις ευρετηρίασης που βρίσκονται σε εξέλιξη τερματίζονται με κατάσταση *Διακόπηκε*)· προσθέστε το `<key>ExitTimeOut</key><integer>45</integer>` για να της δώσετε
ολόκληρα τα 30 δευτερόλεπτα. Για να εκκινείται το ContextIndex μαζί με τον υπολογιστή, χωρίς σύνδεση χρήστη και ως ξεχωριστός χρήστης συστήματος, εγκαταστήστε το
ως δαίμονα launchd: `sudo contextindex service install` ([Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md#macos-launchd)).

Το launchd εκκινεί προγράμματα με ένα ελάχιστο `PATH`. Αν το Git εγκαταστάθηκε με το Homebrew, προσθέστε μια καταχώριση `EnvironmentVariables` με
`PATH` = `/opt/homebrew/bin:/usr/bin:/bin` στο plist, διαφορετικά η ευρετηρίαση με υποστήριξη Git αντιμετωπίζει τα αποθετήρια ως απλούς φακέλους. Τα κλειδιά ρυθμίσεων τοποθετούνται
στο ίδιο λεξικό `EnvironmentVariables`, για παράδειγμα το `ContextIndex__DataDirectory`.

## Φάκελοι και δικαιώματα {#folders-and-permissions}

| Διαδρομή | Περιεχόμενο |
|---|---|
| `~/Applications/ContextIndex/contextindex-<version>-osx-arm64/` | Το πρόγραμμα |
| `~/Library/Application Support/ContextIndex/` | Ο [κατάλογος δεδομένων](../administration/data-directory) |

Το macOS προστατεύει ορισμένους φακέλους (Επιφάνεια εργασίας, Έγγραφα, Λήψεις, iCloud Drive, εξωτερικούς τόμους). Όταν το ContextIndex ευρετηριάζει πηγές σε αυτούς,
το macOS ενδέχεται να ζητήσει άδεια πρόσβασης για το τερματικό (ή, στην περίπτωση πράκτορα εκκίνησης, για το ContextIndex) την πρώτη φορά· χωρίς πρόσβαση, ο φάκελος δεν μπορεί να διαβαστεί
και η εκτέλεση ευρετηρίασης το αναφέρει. Τα αποθετήρια σε άλλον φάκελο, όπως ο `~/src`, δεν επηρεάζονται.

Στο macOS, η κλειδοθήκη στον κατάλογο δεδομένων αποθηκεύεται χωρίς κρυπτογράφηση, εκτός αν έχει ρυθμιστεί πιστοποιητικό
(`ContextIndex__DataProtection__CertificatePath`)· το ContextIndex περιορίζει την πρόσβαση στον κατάλογο δεδομένων στον χρήστη σας (`0700`).

## Αντιμετώπιση προβλημάτων {#troubleshooting}

| Σύμπτωμα | Αιτία | Λύση |
|---|---|---|
| *δεν μπορεί να ανοίξει επειδή δεν είναι δυνατή η επαλήθευση του προγραμματιστή*, ή *library load disallowed by system policy* | Χαρακτηριστικό καραντίνας | `xattr -dr com.apple.quarantine <folder>` ([παραπάνω](#gatekeeper-and-quarantine)) |
| *address already in use* | Η θύρα 5184 είναι κατειλημμένη. | Σταματήστε την άλλη διεργασία ή εκκινήστε με `--urls http://127.0.0.1:5185`. |
| Ένας φάκελος στα Έγγραφα ή στην Επιφάνεια εργασίας δεν ευρετηριάζεται | Προστασία απορρήτου του macOS | Επιτρέψτε την πρόσβαση από τις Ρυθμίσεις συστήματος → Απόρρητο και ασφάλεια → Αρχεία και φάκελοι (ή Πλήρης πρόσβαση στον δίσκο), ή μετακινήστε τις πηγές. |
| Η τοπική Συνομιλία AI είναι πιο αργή από ό,τι σε PC με GPU | Δεν υπάρχει επιτάχυνση GPU στο macOS | Αναμενόμενη συμπεριφορά· επιλέξτε μικρότερο μοντέλο. |

Περισσότερα: [Αντιμετώπιση προβλημάτων](../troubleshooting/).

## Σχετικές σελίδες {#related-pages}

- [Γρήγορη εκκίνηση](../getting-started/quick-start)
- [Αναβάθμιση](./upgrading), [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore), [Απεγκατάσταση](./uninstall)
