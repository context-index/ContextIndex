---
title: Εκτέλεση ως υπηρεσία
description: "Εκτελέστε τον web host του ContextIndex ως υπηρεσία Windows, υπηρεσία systemd ή πράκτορα launchd: η λειτουργία του web host υπό έναν διαχειριστή υπηρεσιών, ο κατάλογος δεδομένων μιας υπηρεσίας, η μονάδα systemd με τις ρυθμίσεις θωράκισης και πρόσβασης στη GPU, οι ενημερώσεις και η χρήση του CLI μαζί με μια υπηρεσία."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Ο web host εκτελείται εγγενώς ως **υπηρεσία Windows** και ως **υπηρεσία systemd**, ενώ το συμπιεσμένο αρχείο για macOS περιλαμβάνει ένα δείγμα **launchd**. Ο
διακομιστής εντοπίζει τον διαχειριστή υπηρεσιών που τον εκκίνησε. Όταν εκκινείται από κονσόλα, στο Docker, από το launchd ή από δοκιμές, συμπεριφέρεται ακριβώς όπως
πριν.

| Πλατφόρμα | Καταχώριση με | Δείγμα στο συμπιεσμένο αρχείο της έκδοσης |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) σε τερματικό με δικαιώματα διαχειριστή | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) ως root ή χειροκίνητα με το δείγμα μονάδας | `contrib/systemd/contextindex.service` |
| macOS (launchd) | χειροκίνητα με το δείγμα (χωρίς εντολή `service`) | `contrib/launchd/local.contextindex.plist` |
| Docker | το κοντέινερ είναι η υπηρεσία: [Docker](../installation/docker.md) | – |

## Υπό έναν διαχειριστή υπηρεσιών {#under-a-service-manager}

- **Υπηρεσία Windows** (όνομα υπηρεσίας `ContextIndex`): ο διακομιστής αναφέρει την εκκίνηση και τη διακοπή στη Διαχείριση ελέγχου υπηρεσιών. Ο ριζικός κατάλογος περιεχομένου του
  είναι ο φάκελος του `ContextIndex.Web.exe` (με το `appsettings.json` και τα στατικά αρχεία του), όχι ο κατάλογος εργασίας της υπηρεσίας
  `C:\Windows\System32`. Οι προειδοποιήσεις και τα σφάλματα καταγράφονται επίσης στο αρχείο καταγραφής συμβάντων (*Αρχεία καταγραφής των Windows → Εφαρμογή*, προέλευση `ContextIndex`, η οποία καταχωρίζεται από το
  `service install`), συμπεριλαμβανομένου του token ρύθμισης μίας χρήσης μιας νέας εγκατάστασης ([παρακάτω](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): ο διακομιστής αναφέρει ότι είναι έτοιμος μόλις αρχίσει να εξυπηρετεί αιτήματα, οπότε τα `systemctl start` και `systemctl enable --now`
  περιμένουν μέχρι τότε, και αναφέρει `STOPPING` κατά τον τερματισμό του. Το αρχείο καταγραφής του αποστέλλεται στο journal με τις σωστές προτεραιότητες
  (το `journalctl -u contextindex -p warning` εμφανίζει μόνο προειδοποιήσεις και σφάλματα).
- **Η διακοπή** (`sc.exe stop`, `systemctl stop`, τερματισμός του συστήματος) γίνεται ομαλά: οι ενεργές εκτελέσεις ευρετηρίασης ολοκληρώνονται με κατάσταση *Διακόπηκε* και οι εκτελέσεις σε ουρά
  παραμένουν στην ουρά για την επόμενη εκκίνηση, εντός του χρονικού ορίου τερματισμού των 30 δευτερολέπτων του διακομιστή (το `TimeoutStopSec=45` στη μονάδα αφήνει αρκετό χρόνο
  γι' αυτό). Κατά τον τερματισμό των Windows, μια υπηρεσία ενδέχεται να τερματιστεί νωρίτερα· οι εκτελέσεις που παρέμεναν ενεργές επισημαίνονται με κατάσταση *Διακόπηκε* στην επόμενη εκκίνηση.
- **Μια επανεκκίνηση που ζητείται από τη ρύθμιση πρώτης εκτέλεσης** (αφού επιλέξετε τη βάση δεδομένων) τερματίζει τη διεργασία με κωδικό εξόδου `75` και ο διαχειριστής
  υπηρεσιών την εκκινεί ξανά: στα Windows μέσω των ενεργειών αποκατάστασης με *ενέργειες αποτυχίας για αποτυχίες που δεν οφείλονται σε κατάρρευση*
  (`sc.exe failureflag ContextIndex 1`), ενώ στο systemd μέσω του `Restart=on-failure`. Το `service install` και το δείγμα μονάδας ορίζουν και τις δύο ρυθμίσεις. Μια
  υπηρεσία που έχει ρυθμιστεί χωρίς αυτές παραμένει σταματημένη μετά από αυτό το βήμα: εκκινήστε την ξανά.

## Το token ρύθμισης μιας νέας υπηρεσίας {#the-setup-token-of-a-new-service}

Μια νέα εγκατάσταση ζητά ένα **Token ρύθμισης** μίας χρήσης στη σελίδα ρύθμισής της, ακόμη και σε πρόγραμμα περιήγησης στο ίδιο μηχάνημα
([Ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup#the-setup-token)). Μια υπηρεσία δεν διαθέτει κονσόλα την οποία μπορείτε να δείτε, οπότε διαβάστε το token
από το αρχείο καταγραφής της:

| Διαχειριστής υπηρεσιών | Πού βρίσκεται το token |
|---|---|
| Υπηρεσία Windows | Προβολή συμβάντων → *Αρχεία καταγραφής των Windows → Εφαρμογή*, προέλευση `ContextIndex` (μια προειδοποίηση: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | το αρχείο καταγραφής που ορίζεται στο plist (`StandardOutPath` / `StandardErrorPath`) |
| Docker | `docker logs <container>` ή `docker compose logs contextindex` |

Το token ισχύει για 30 λεπτά. Για νέο token, επιλέξτε <span class="ci-ui" data-key="SetupTokenRequest">Αίτηση νέου token</span> στη σελίδα ρύθμισης (εμφανίζεται στο
αρχείο καταγραφής) ή εκδώστε ένα στον διακομιστή **ως λογαριασμός της υπηρεσίας**, με τον κατάλογο δεδομένων της υπηρεσίας, ώστε να αφορά τη σωστή
εγκατάσταση:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

Στα Windows, εκτελέστε το `contextindex setup-token --new` με το `ContextIndex__DataDirectory` ορισμένο στον κατάλογο δεδομένων της υπηρεσίας, ως
λογαριασμός που έχει δικαίωμα ανάγνωσής του. Εναλλακτικά, δημιουργήστε τον διαχειριστή χωρίς πρόγραμμα περιήγησης: `contextindex setup-admin <user>` (εμφανίζει τους
κωδικούς ανάκτησης του διαχειριστή μία φορά). Λεπτομέρειες: [Ανάκτηση κωδικού πρόσβασης → Το token ρύθμισης](./password-recovery#the-setup-token).

## Κατάλογος δεδομένων μιας υπηρεσίας {#data-directory-of-a-service}

Χωρίς ρύθμιση, ο [κατάλογος δεδομένων](./data-directory.md) είναι ένας φάκελος του **λογαριασμού** με τον οποίο εκτελείται η διεργασία:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) ή `~/Library/Application Support/ContextIndex` (macOS).
Μια υπηρεσία εκτελείται με άλλον λογαριασμό (Windows: *LocalService*· Linux: ο χρήστης συστήματος `contextindex`), οπότε η προεπιλεγμένη θέση της θα ήταν ένας διαφορετικός
φάκελος (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, ο προσωπικός κατάλογος του χρήστη συστήματος) με μια **νέα, κενή
εγκατάσταση**: χωρίς τα έργα, τους χρήστες και τις ρυθμίσεις που δημιουργήσατε διαδραστικά. Επομένως:

- Το `service install`, το δείγμα systemd και το δείγμα launchd ορίζουν πάντα ρητά τον κατάλογο δεδομένων (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` στα Windows, `/var/lib/contextindex` στο Linux (το `--data <dir>` επιλέγει άλλον).
- Το `service install` αναφέρει αν αυτός ο κατάλογος περιέχει ήδη μια εγκατάσταση και, όταν δεν περιέχει ενώ ο προεπιλεγμένος
  κατάλογος δεδομένων του λογαριασμού σας περιέχει, αναφέρει ότι η υπηρεσία **δεν** θα χρησιμοποιήσει την εγκατάστασή σας.
- Μια υπηρεσία που εκτελείται χωρίς ρυθμισμένο κατάλογο δεδομένων καταγράφει μια προειδοποίηση σε κάθε εκκίνηση (στο αρχείο καταγραφής συμβάντων ή στο journal). Αναφέρει τον κατάλογο
  που χρησιμοποιεί και αν δημιουργήθηκε εκεί μια νέα, κενή εγκατάσταση.

### Υπάρχουσα εγκατάσταση {#existing-installation}

Για να συνεχίσετε να εξυπηρετείτε την εγκατάσταση που δημιουργήσατε διαδραστικά, είτε εκτελέστε την υπηρεσία με τον δικό σας λογαριασμό και τον κατάλογο δεδομένων σας
είτε μετακινήστε την εγκατάσταση στον κατάλογο δεδομένων της υπηρεσίας.

**Ο δικός σας λογαριασμός:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, με δικαιώματα διαχειριστή), έπειτα ορίστε τον
  λογαριασμό σας στην καρτέλα *Σύνδεση* της υπηρεσίας στο `services.msc` (αυτό παραχωρεί επίσης το δικαίωμα *Σύνδεση ως υπηρεσία*) και εκκινήστε την. Μην
  την εκκινήσετε νωρίτερα: η κλειδοθήκη αυτού του φακέλου μπορεί να διαβαστεί μόνο από τον λογαριασμό σας.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. Η μονάδα διατηρεί αυτόν τον
  φάκελο εγγράψιμο παρά το `ProtectHome=read-only`.
- **macOS:** ο πράκτορας launchd εκτελείται ούτως ή άλλως με τον λογαριασμό σας ([παρακάτω](#macos-launchd)).

**Μετακίνηση της εγκατάστασης:** σταματήστε τον διαδραστικό διακομιστή και αντιγράψτε ολόκληρο τον κατάλογο δεδομένων στον αντίστοιχο κατάλογο της υπηρεσίας. Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

Στα Windows, η κλειδοθήκη (`keys\`) κρυπτογραφείται με DPAPI για τον λογαριασμό που τη δημιούργησε, οπότε μετά την αντιγραφή της σε άλλον λογαριασμό οι χρήστες
συνδέονται ξανά και οι αποθηκευμένοι κωδικοί πρόσβασης των συνδέσεων βάσεων δεδομένων πρέπει να εισαχθούν ξανά. Με ένα πιστοποιητικό Data Protection
(`ContextIndex__DataProtection__CertificatePath`), η κλειδοθήκη μετακινείται μαζί με τον φάκελο σε κάθε πλατφόρμα.

### Το CLI μαζί με μια υπηρεσία {#the-cli-next-to-a-service}

Οι εντολές CLI για μια εγκατάσταση υπηρεσίας χρειάζονται τον κατάλογο δεδομένων της: `contextindex --data <service data directory> …`. Στο Linux, εκτελέστε τις
ως χρήστης της υπηρεσίας, ώστε τα νέα αρχεία να ανήκουν σε αυτόν:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info
```

Στα Windows, η κλειδοθήκη ανήκει στον λογαριασμό της υπηρεσίας· χρησιμοποιήστε τη διεπαφή ιστού για οτιδήποτε περιλαμβάνει αποθηκευμένα μυστικά. Δείτε την
[Αναφορά CLI](../cli/index.md#the-data-directory).

## Υπηρεσία Windows {#windows-service}

Σε τερματικό **με δικαιώματα διαχειριστή** (*Εκτέλεση ως διαχειριστής*· χωρίς αυτά, η εντολή σταματά και το αναφέρει), αφού αποσυμπιέσετε το αρχείο της έκδοσης σε έναν
φάκελο σε επίπεδο συστήματος (ο λογαριασμός της υπηρεσίας δεν μπορεί να διαβάσει φακέλους μέσα σε προφίλ χρηστών):

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status       # state, start type, account, executable, data directory, Event Log source (exit code 0 = running)
contextindex service uninstall    # stops it (gracefully) and removes it; the data directory is kept
```

Το `service install` χρησιμοποιεί το `web\ContextIndex.Web.exe` δίπλα στον φάκελο `cli\` (`--web <path>` για άλλη διαδρομή) και:

1. δημιουργεί τον κατάλογο δεδομένων (`--data`, προεπιλογή `C:\ProgramData\ContextIndex`) με πρόσβαση μόνο για το SYSTEM, την ομάδα Administrators και τον
   λογαριασμό της υπηρεσίας (ένας υπάρχων κατάλογος διατηρεί τα δικαιώματά του και προστίθεται ο λογαριασμός της υπηρεσίας)·
2. καταχωρίζει την υπηρεσία με το `sc.exe create`: εκκίνηση *Αυτόματα (Καθυστερημένη έναρξη)*, λογαριασμός `NT AUTHORITY\LocalService` (`--account
   NetworkService` ή `LocalSystem`· λογαριασμός χρήστη μπορεί να οριστεί αργότερα στο `services.msc`, στην καρτέλα *Σύνδεση*) και ενέργειες αποκατάστασης: επανεκκίνηση μετά από
   5 δευτερόλεπτα, 30 δευτερόλεπτα και έπειτα κάθε 60 δευτερόλεπτα (`sc.exe failure ContextIndex reset= 86400 actions= restart/5000/restart/30000/restart/60000`,
   `sc.exe failureflag ContextIndex 1`)·
3. ορίζει το περιβάλλον της υπηρεσίας `ContextIndex__DataDirectory=<data directory>` (την τιμή μητρώου `Environment` της υπηρεσίας)·
4. καταχωρίζει την προέλευση `ContextIndex` στο αρχείο καταγραφής συμβάντων και εκκινεί την υπηρεσία.

Περισσότερες ρυθμίσεις προστίθενται στην ίδια τιμή `Environment` (ένα `NAME=value` ανά γραμμή, για παράδειγμα `ASPNETCORE_URLS=http://127.0.0.1:5200`) ή
στο `web\appsettings.json`.

- **Κοινόχρηστοι πόροι δικτύου.** Το *LocalService* διαβάζει το δίκτυο ανώνυμα· οι φάκελοι πηγών σε κοινόχρηστο πόρο δικτύου χρειάζονται `--account NetworkService`
  (τον λογαριασμό του υπολογιστή) ή έναν λογαριασμό χρήστη.
- **Τοπικοί φάκελοι πηγών** που δεν είναι αναγνώσιμοι από όλους τους χρήστες χρειάζονται δικαίωμα ανάγνωσης για τον λογαριασμό της υπηρεσίας:
  `icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`.
- **Ενημέρωση:** αποσυμπιέστε τη νέα έκδοση στον δικό της φάκελο και έπειτα

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Αποσυμπιέστε κάθε έκδοση στον δικό της φάκελο και ορίστε το `/opt/contextindex/current` ώστε να δείχνει στην έκδοση που χρησιμοποιείται. Έπειτα, ως root:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

Το `service install` δημιουργεί τον χρήστη συστήματος `contextindex` όταν δεν υπάρχει (`--user` για άλλον· `useradd --system`, χωρίς κέλυφος
σύνδεσης), τον προσθέτει στην ομάδα `render` (πρόσβαση στη GPU, δείτε παρακάτω· `video` σε συστήματα χωρίς `render`), δημιουργεί τον κατάλογο δεδομένων
(`--data`, προεπιλογή `/var/lib/contextindex`, δικαιώματα `0700`), γράφει το `/etc/systemd/system/contextindex.service` από το δείγμα μονάδας με
τις διαδρομές αυτής της εγκατάστασης και εκτελεί τα `systemctl daemon-reload` και `systemctl enable --now contextindex.service`. Χωρίς root, γράφει
τη μονάδα στον τρέχοντα φάκελο και εμφανίζει αυτές τις εντολές για εκτέλεση με `sudo`. Δώστε το `--web` με τον σύνδεσμο `current` όπως παραπάνω: χωρίς αυτό, η
μονάδα δείχνει στον φάκελο της συγκεκριμένης έκδοσης από τον οποίο εκτελείται το CLI.

**Ενημέρωση:** αποσυμπιέστε τη νέα έκδοση, αλλάξτε τον σύνδεσμο, `sudo systemctl restart contextindex`.

### Η μονάδα {#the-unit}

Το `contrib/systemd/contextindex.service` μπορεί επίσης να εγκατασταθεί χειροκίνητα· τα σχόλιά του παραθέτουν τις εντολές. Οι κύριες ρυθμίσεις του:

| Ρύθμιση | Σκοπός |
|---|---|
| `Type=notify` | Η διεργασία φιλοξενίας αναφέρει την ετοιμότητα και τον τερματισμό λειτουργίας. |
| `User=contextindex`, `Group=contextindex` | Αποκλειστικός χρήστης συστήματος χωρίς κέλυφος σύνδεσης. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | Η διεργασία του web host της έκδοσης που χρησιμοποιείται. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Ορίζεται πάντα ρητά (δείτε [παραπάνω](#data-directory-of-a-service)). |
| `StateDirectory=contextindex`, `StateDirectoryMode=0700` | Το systemd δημιουργεί τον κατάλογο δεδομένων για τον χρήστη της υπηρεσίας. |
| `CacheDirectory=contextindex`, `Environment=XDG_CACHE_HOME=/var/cache/contextindex` | Κρυφές μνήμες εγγενών βιβλιοθηκών, για παράδειγμα η κρυφή μνήμη shader του Vulkan για τη Συνομιλία AI. |
| `Restart=on-failure`, `RestartSec=5` | Επανεκκίνηση μετά από κατάρρευση και μετά την επανεκκίνηση που ζητά η ρύθμιση πρώτης εκτέλεσης. |
| `TimeoutStopSec=45` | Περιθώριο για τον ομαλό τερματισμό λειτουργίας διάρκειας 30 δευτερολέπτων. |

**Θωράκιση:** `NoNewPrivileges`, `ProtectSystem=strict` με `ReadWritePaths=` τον κατάλογο δεδομένων, `ProtectHome=read-only`,
`PrivateTmp`, `UMask=0077`, χωρίς capabilities (`CapabilityBoundingSet=`), `ProtectKernelTunables`, `ProtectKernelModules`,
`ProtectKernelLogs`, `ProtectControlGroups`, `ProtectHostname`, `RestrictNamespaces`, `RestrictRealtime`, `RestrictSUIDSGID`,
`LockPersonality` και `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6 AF_NETLINK`. Το `systemd-analyze security contextindex` τη βαθμολογεί με
3.8, *OK*.

Οι πρόσθετες ρυθμίσεις τοποθετούνται σε γραμμές `Environment=`· τα απόρρητα στοιχεία, όπως μια συμβολοσειρά σύνδεσης PostgreSQL, πρέπει να τοποθετούνται σε ένα `EnvironmentFile=` που
μπορεί να διαβάσει μόνο ο root (η μονάδα περιλαμβάνει το `EnvironmentFile=-/etc/contextindex/contextindex.env` σε σχόλιο). Μετά από μια αλλαγή:
`sudo systemctl daemon-reload && sudo systemctl restart contextindex`.

- Οι **Φάκελοι πηγών** πρέπει να είναι αναγνώσιμοι από τον χρήστη της υπηρεσίας: `/srv/...` με κατάλληλα δικαιώματα ή παραχωρήστε του πρόσβαση
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Οι προσωπικοί κατάλογοι παραμένουν μόνο για ανάγνωση για αυτόν τον χρήστη και είναι συχνά ιδιωτικοί (δικαιώματα `0750`).
- **Θύρα και λειτουργία:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (δείτε
  [Λειτουργίες ανάπτυξης](./deployment-modes.mdx)).
- **PostgreSQL στο ίδιο σύστημα:** προσθέστε το `After=postgresql.service` στην ενότητα `[Unit]`.

### Πρόσβαση στη GPU {#gpu-access}

Η Συνομιλία AI εκτελεί τοπικά μοντέλα σε GPU μέσω Vulkan ([Η GPU δεν χρησιμοποιείται](../troubleshooting/gpu-not-used.mdx)). Η μονάδα
σκόπιμα **δεν** χρησιμοποιεί τα `PrivateDevices=`, `ProtectClock=` (οι παλαιότερες εκδόσεις του systemd το υλοποιούν με λίστα επιτρεπόμενων συσκευών) ή
`DevicePolicy=`, τα οποία θα απέκρυπταν τα `/dev/dri` και `/dev/nvidia*`, ούτε το `MemoryDenyWriteExecute=` (ο μεταγλωττιστής JIT του .NET απαιτεί να είναι απενεργοποιημένο).

- Ο χρήστης της υπηρεσίας πρέπει να ανήκει στην ομάδα στην οποία ανήκουν οι κόμβοι απόδοσης: συνήθως `render`, σε παλαιότερα συστήματα `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex` ή `SupplementaryGroups=render` στη μονάδα, εάν υπάρχει η ομάδα). Το `service install` το κάνει αυτό.
- Το ιδιόκτητο πρόγραμμα οδήγησης της NVIDIA χρησιμοποιεί τα `/dev/nvidia*`, τα οποία είναι συνήθως προσβάσιμα σε κάθε χρήστη.
- Εάν παρ' όλα αυτά περιορίσετε τις συσκευές (`DevicePolicy=closed`), επιτρέψτε ρητά την πρόσβαση στη GPU:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Το `contrib/launchd/local.contextindex.plist` είναι ένας **πράκτορας εκκίνησης**: εκτελείται με τον λογαριασμό χρήστη σας όσο είστε συνδεδεμένοι, χρησιμοποιεί τον κατάλογο δεδομένων σας
(που ορίζεται ρητά στο αρχείο) και μπορεί να διαβάσει τα αποθετήριά σας. Αντικαταστήστε το `YOUR-USER` μέσα σε αυτό (το launchd δεν επεκτείνει ούτε το `~` ούτε μεταβλητές),
και έπειτα:

```bash
cp local.contextindex.plist ~/Library/LaunchAgents/
launchctl bootstrap gui/$(id -u) ~/Library/LaunchAgents/local.contextindex.plist
launchctl print gui/$(id -u)/local.contextindex          # the state
launchctl bootout gui/$(id -u)/local.contextindex        # stop and unload
```

Το launchd τον επανεκκινεί μετά από κατάρρευση ή έξοδο με μη μηδενικό κωδικό (`KeepAlive` με `SuccessfulExit=false`) και τον σταματά με `SIGTERM` (ομαλά,
εντός του `ExitTimeOut`, 45 δευτερόλεπτα). Το αρχείο καταγραφής είναι το `~/Library/Logs/contextindex.log`. Το παράδειγμα προϋποθέτει ότι το συμπιεσμένο αρχείο βρίσκεται στον κατάλογο
`/opt/contextindex/current`· αλλάξτε τις διαδρομές εάν το αποσυμπιέσατε αλλού.

Ένας δαίμονας που λειτουργεί σε επίπεδο συστήματος (`/Library/LaunchDaemons`, ξεκινά χωρίς σύνδεση χρήστη) χρειάζεται επίσης ένα κλειδί `UserName` και έναν κατάλογο δεδομένων που ανήκει σε αυτόν τον
χρήστη· ισχύουν οι παραπάνω [κανόνες για τον κατάλογο δεδομένων](#data-directory-of-a-service). Δεν υπάρχει εντολή `service` για το launchd.

## Σχετικές σελίδες {#related-pages}

- [contextindex service](../cli/service.md): η εντολή, οι επιλογές της, η έξοδος και οι κωδικοί εξόδου.
- [Ο κατάλογος δεδομένων](./data-directory.md) και [Λειτουργίες ανάπτυξης](./deployment-modes.mdx).
- Εγκατάσταση σε [Windows](../installation/windows.md), [Linux](../installation/linux.md) και [macOS](../installation/macos.md).
- [Αναβάθμιση](../installation/upgrading.md).
