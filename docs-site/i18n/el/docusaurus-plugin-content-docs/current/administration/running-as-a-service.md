---
title: Εκτέλεση ως υπηρεσία
description: "Εκτέλεσε τον web host του ContextIndex ως υπηρεσία Windows, υπηρεσία systemd ή δαίμονα launchd: η λειτουργία του web host υπό έναν διαχειριστή υπηρεσιών, ο κατάλογος δεδομένων μιας υπηρεσίας, η μονάδα systemd με τις ρυθμίσεις θωράκισης και πρόσβασης στη GPU, οι ενημερώσεις και η χρήση του CLI μαζί με μια υπηρεσία."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Ο web host εκτελείται εγγενώς ως **υπηρεσία Windows**, ως **υπηρεσία systemd** και ως **δαίμονας launchd** (macOS). Ο διακομιστής εντοπίζει
τις υπηρεσίες Windows και το systemd· όταν εκκινείται από κονσόλα, στο Docker, από το launchd ή από δοκιμές, διατηρεί τη συμπεριφορά κονσόλας, η οποία είναι επίσης
αυτό που χρειάζεται το launchd (παρακάτω).

| Πλατφόρμα | Καταχώριση με | Δείγμα στο συμπιεσμένο αρχείο της έκδοσης |
|---|---|---|
| Windows | [`contextindex service install`](../cli/service.md) σε τερματικό με δικαιώματα διαχειριστή | – |
| Linux (systemd) | [`contextindex service install`](../cli/service.md) ως root ή χειροκίνητα με το δείγμα μονάδας | `contrib/systemd/contextindex.service` |
| macOS (launchd) | [`contextindex service install`](../cli/service.md) ως root (`sudo`) ή χειροκίνητα με το δείγμα | `contrib/launchd/local.contextindex.plist` |
| Docker | το κοντέινερ είναι η υπηρεσία: [Docker](../installation/docker.md) | – |

## Υπό έναν διαχειριστή υπηρεσιών {#under-a-service-manager}

- **Υπηρεσία Windows** (όνομα υπηρεσίας `ContextIndex`): ο διακομιστής αναφέρει την εκκίνηση και τη διακοπή στη Διαχείριση ελέγχου υπηρεσιών. Ο ριζικός κατάλογος περιεχομένου του
  είναι ο φάκελος του `ContextIndex.Web.exe` (με το `appsettings.json` και τα στατικά αρχεία του), όχι ο κατάλογος εργασίας της υπηρεσίας
  `C:\Windows\System32`. Οι προειδοποιήσεις και τα σφάλματα καταγράφονται επίσης στο αρχείο καταγραφής συμβάντων (*Αρχεία καταγραφής των Windows → Εφαρμογή*, προέλευση `ContextIndex`, η οποία καταχωρίζεται από το
  `service install`), συμπεριλαμβανομένου του token ρύθμισης μίας χρήσης μιας νέας εγκατάστασης ([παρακάτω](#the-setup-token-of-a-new-service)).
- **systemd** (`Type=notify`): ο διακομιστής αναφέρει ότι είναι έτοιμος μόλις αρχίσει να εξυπηρετεί αιτήματα, οπότε τα `systemctl start` και `systemctl enable --now`
  περιμένουν μέχρι τότε, και αναφέρει `STOPPING` κατά τον τερματισμό του. Το αρχείο καταγραφής του αποστέλλεται στο journal με τις σωστές προτεραιότητες
  (το `journalctl -u contextindex -p warning` εμφανίζει μόνο προειδοποιήσεις και σφάλματα).
- **launchd**: ο διακομιστής διατηρεί τον κύκλο ζωής κονσόλας. Το launchd τον σταματά με `SIGTERM` (ομαλά, εντός του `ExitTimeOut`, 45 δευτερόλεπτα), η
  έξοδός του καταγράφεται στο αρχείο καταγραφής της λίστας ιδιοτήτων και η επανεκκίνηση που ζητά η ρύθμιση πρώτης εκτέλεσης γίνεται μέσα στη διεργασία.
- **Η διακοπή** (`sc.exe stop`, `systemctl stop`, `launchctl bootout`, τερματισμός του συστήματος) γίνεται ομαλά: οι ενεργές εκτελέσεις ευρετηρίασης ολοκληρώνονται με κατάσταση *Διακόπηκε* και οι εκτελέσεις σε ουρά
  παραμένουν στην ουρά για την επόμενη εκκίνηση, εντός του χρονικού ορίου τερματισμού των 30 δευτερολέπτων του διακομιστή (το `TimeoutStopSec=45` στη μονάδα αφήνει αρκετό χρόνο
  γι' αυτό). Κατά τον τερματισμό των Windows, μια υπηρεσία ενδέχεται να τερματιστεί νωρίτερα· οι εκτελέσεις που παρέμεναν ενεργές επισημαίνονται με κατάσταση *Διακόπηκε* στην επόμενη εκκίνηση.
- **Μια επανεκκίνηση που ζητείται από τη ρύθμιση πρώτης εκτέλεσης** (αφού επιλέξεις τη βάση δεδομένων) τερματίζει τη διεργασία με κωδικό εξόδου `75` και ο διαχειριστής
  υπηρεσιών την εκκινεί ξανά: στα Windows μέσω των ενεργειών αποκατάστασης με *ενέργειες αποτυχίας για αποτυχίες που δεν οφείλονται σε κατάρρευση*
  (`sc.exe failureflag ContextIndex 1`), ενώ στο systemd μέσω του `Restart=on-failure`. Το `service install` και το δείγμα μονάδας ορίζουν και τις δύο ρυθμίσεις. Μια
  υπηρεσία που έχει ρυθμιστεί χωρίς αυτές παραμένει σταματημένη μετά από αυτό το βήμα: εκκίνησέ την ξανά.

## Το token ρύθμισης μιας νέας υπηρεσίας {#the-setup-token-of-a-new-service}

Μια νέα εγκατάσταση ζητά ένα **Token ρύθμισης** μίας χρήσης στη σελίδα ρύθμισής της, ακόμη και σε πρόγραμμα περιήγησης στο ίδιο μηχάνημα
([Ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup#the-setup-token)). Μια υπηρεσία δεν διαθέτει κονσόλα την οποία μπορείς να δεις, οπότε διάβασε το token
από το αρχείο καταγραφής της:

| Διαχειριστής υπηρεσιών | Πού βρίσκεται το token |
|---|---|
| Υπηρεσία Windows | Προβολή συμβάντων → *Αρχεία καταγραφής των Windows → Εφαρμογή*, προέλευση `ContextIndex` (μια προειδοποίηση: `ContextIndex has no users yet. First-run setup token: …`) |
| systemd | `journalctl -u contextindex` |
| launchd | `sudo tail -f /Library/Logs/ContextIndex/contextindex.log` (το αρχείο που ορίζει η λίστα ιδιοτήτων στο `StandardOutPath`) |
| Docker | `docker logs <container>` ή `docker compose logs contextindex` |

Το token ισχύει για 30 λεπτά. Για νέο token, επίλεξε <span class="ci-ui" data-key="SetupTokenRequest">Αίτηση νέου token</span> στη σελίδα ρύθμισης (εμφανίζεται στο
αρχείο καταγραφής) ή έκδωσε ένα στον διακομιστή **ως λογαριασμός της υπηρεσίας**, με τον κατάλογο δεδομένων της υπηρεσίας, ώστε να αφορά τη σωστή
εγκατάσταση:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data "/Library/Application Support/ContextIndex"   # macOS
docker compose exec contextindex contextindex setup-token --new                                                  # Docker
```

Στα Windows, εκτέλεσε το `contextindex setup-token --new` με το `ContextIndex__DataDirectory` ορισμένο στον κατάλογο δεδομένων της υπηρεσίας, ως
λογαριασμός που έχει δικαίωμα ανάγνωσής του. Εναλλακτικά, δημιούργησε τον διαχειριστή χωρίς πρόγραμμα περιήγησης: `contextindex setup-admin <user>` (εμφανίζει τους
κωδικούς ανάκτησης του διαχειριστή μία φορά). Λεπτομέρειες: [Ανάκτηση κωδικού πρόσβασης → Το token ρύθμισης](./password-recovery#the-setup-token).

## Κατάλογος δεδομένων μιας υπηρεσίας {#data-directory-of-a-service}

Χωρίς ρύθμιση, ο [κατάλογος δεδομένων](./data-directory.md) είναι ένας φάκελος του **λογαριασμού** με τον οποίο εκτελείται η διεργασία:
`%LOCALAPPDATA%\ContextIndex` (Windows), `~/.local/share/contextindex` (Linux) ή `~/Library/Application Support/ContextIndex` (macOS).
Μια υπηρεσία εκτελείται με άλλον λογαριασμό (Windows: *LocalService*· Linux: ο χρήστης συστήματος `contextindex`· macOS: ο χρήστης συστήματος `_contextindex`), οπότε η προεπιλεγμένη θέση της θα ήταν ένας διαφορετικός
φάκελος (`C:\Windows\ServiceProfiles\LocalService\AppData\Local\ContextIndex`, ο προσωπικός κατάλογος του χρήστη συστήματος) με μια **νέα, κενή
εγκατάσταση**: χωρίς τα έργα, τους χρήστες και τις ρυθμίσεις που δημιούργησες διαδραστικά. Επομένως:

- Το `service install`, το δείγμα systemd και το δείγμα launchd ορίζουν πάντα ρητά τον κατάλογο δεδομένων (`ContextIndex__DataDirectory`):
  `%ProgramData%\ContextIndex` στα Windows, `/var/lib/contextindex` στο Linux, `/Library/Application Support/ContextIndex` στο macOS
  (το `--data <dir>` επιλέγει άλλον).
- Το `service install` αναφέρει αν αυτός ο κατάλογος περιέχει ήδη μια εγκατάσταση και, όταν δεν περιέχει ενώ ο προεπιλεγμένος
  κατάλογος δεδομένων του λογαριασμού σου περιέχει, αναφέρει ότι η υπηρεσία **δεν** θα χρησιμοποιήσει την εγκατάστασή σου.
- Μια υπηρεσία που εκτελείται χωρίς ρυθμισμένο κατάλογο δεδομένων καταγράφει μια προειδοποίηση σε κάθε εκκίνηση (στο αρχείο καταγραφής συμβάντων ή στο journal). Αναφέρει τον κατάλογο
  που χρησιμοποιεί και αν δημιουργήθηκε εκεί μια νέα, κενή εγκατάσταση.

### Υπάρχουσα εγκατάσταση {#existing-installation}

Για να συνεχίσεις να εξυπηρετείς την εγκατάσταση που δημιούργησες διαδραστικά, είτε εκτέλεσε την υπηρεσία με τον δικό σου λογαριασμό και τον κατάλογο δεδομένων σου
είτε μετακίνησε την εγκατάσταση στον κατάλογο δεδομένων της υπηρεσίας.

**Ο δικός σου λογαριασμός:**

- **Windows:** `contextindex service install --data "$env:LOCALAPPDATA\ContextIndex" --no-start` (PowerShell, με δικαιώματα διαχειριστή), έπειτα όρισε τον
  λογαριασμό σου στην καρτέλα *Σύνδεση* της υπηρεσίας στο `services.msc` (αυτό παραχωρεί επίσης το δικαίωμα *Σύνδεση ως υπηρεσία*) και εκκίνησέ την. Μην
  την εκκινήσεις νωρίτερα: η κλειδοθήκη αυτού του φακέλου μπορεί να διαβαστεί μόνο από τον λογαριασμό σου.
- **Linux:** `sudo contextindex service install --user <you> --data /home/<you>/.local/share/contextindex --web …`. Η μονάδα διατηρεί αυτόν τον
  φάκελο εγγράψιμο παρά το `ProtectHome=read-only`.
- **macOS:** `sudo contextindex service install --user <you> --data "/Users/<you>/Library/Application Support/ContextIndex" --web …`·
  ο δαίμονας εκτελείται τότε με τον λογαριασμό σου, ακόμη και χωρίς σύνδεση. Εναλλακτικά, χρησιμοποίησε έναν πράκτορα εκκίνησης, ο οποίος εκτελείται με τον
  λογαριασμό σου όσο είσαι συνδεδεμένος ([παρακάτω](#launch-agent)).

**Μετακίνηση της εγκατάστασης:** σταμάτησε τον διαδραστικό διακομιστή και αντίγραψε ολόκληρο τον κατάλογο δεδομένων στον αντίστοιχο κατάλογο της υπηρεσίας. Linux:

```bash
sudo cp -a ~/.local/share/contextindex/. /var/lib/contextindex/ && sudo chown -R contextindex: /var/lib/contextindex
```

macOS:

```bash
sudo cp -a ~/Library/Application\ Support/ContextIndex/. "/Library/Application Support/ContextIndex/" && sudo chown -R _contextindex:_contextindex "/Library/Application Support/ContextIndex"
```

Στα Windows, η κλειδοθήκη (`keys\`) κρυπτογραφείται με DPAPI για τον λογαριασμό που τη δημιούργησε, οπότε μετά την αντιγραφή της σε άλλον λογαριασμό οι χρήστες
συνδέονται ξανά και οι αποθηκευμένοι κωδικοί πρόσβασης των συνδέσεων βάσεων δεδομένων πρέπει να εισαχθούν ξανά. Με ένα πιστοποιητικό Data Protection
(`ContextIndex__DataProtection__CertificatePath`), η κλειδοθήκη μετακινείται μαζί με τον φάκελο σε κάθε πλατφόρμα.

### Το CLI μαζί με μια υπηρεσία {#the-cli-next-to-a-service}

Οι εντολές CLI για μια εγκατάσταση υπηρεσίας χρειάζονται τον κατάλογο δεδομένων της: `contextindex --data <service data directory> …`. Στο Linux και στο macOS,
εκτέλεσέ τις ως χρήστης της υπηρεσίας, ώστε τα νέα αρχεία να ανήκουν σε αυτόν:

```bash
sudo -u contextindex /opt/contextindex/current/cli/contextindex --data /var/lib/contextindex info                                # Linux
sudo -u _contextindex /opt/contextindex/current/cli/contextindex --data "/Library/Application Support/ContextIndex" info      # macOS
```

Στα Windows, η κλειδοθήκη ανήκει στον λογαριασμό της υπηρεσίας· χρησιμοποίησε τη διεπαφή ιστού για οτιδήποτε περιλαμβάνει αποθηκευμένα μυστικά. Δες την
[Αναφορά CLI](../cli/index.md#the-data-directory).

## Υπηρεσία Windows {#windows-service}

Σε τερματικό **με δικαιώματα διαχειριστή** (*Εκτέλεση ως διαχειριστής*· χωρίς αυτά, η εντολή σταματά και το αναφέρει), αφού αποσυμπιέσεις το αρχείο της έκδοσης σε έναν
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
- **Ενημέρωση:** αποσυμπίεσε τη νέα έκδοση στον δικό της φάκελο και έπειτα

  ```powershell
  sc.exe stop ContextIndex
  sc.exe config ContextIndex binPath= "\"C:\Program Files\ContextIndex\contextindex-1.2.4-win-x64\web\ContextIndex.Web.exe\""
  sc.exe start ContextIndex
  ```

## Linux (systemd) {#linux-systemd}

Αποσυμπίεσε κάθε έκδοση στον δικό της φάκελο και όρισε το `/opt/contextindex/current` ώστε να δείχνει στην έκδοση που χρησιμοποιείται. Έπειτα, ως root:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-linux-x64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                 # or: systemctl status contextindex
journalctl -u contextindex -f               # the log, with the one-time setup token of a new installation
sudo -u contextindex /opt/contextindex/current/cli/contextindex setup-token --new --data /var/lib/contextindex   # a new setup token
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

Το `service install` δημιουργεί τον χρήστη συστήματος `contextindex` όταν δεν υπάρχει (`--user` για άλλον· `useradd --system`, χωρίς κέλυφος
σύνδεσης), τον προσθέτει στην ομάδα `render` (πρόσβαση στη GPU, δες παρακάτω· `video` σε συστήματα χωρίς `render`), δημιουργεί τον κατάλογο δεδομένων
(`--data`, προεπιλογή `/var/lib/contextindex`, δικαιώματα `0700`), γράφει το `/etc/systemd/system/contextindex.service` από το δείγμα μονάδας με
τις διαδρομές αυτής της εγκατάστασης και εκτελεί τα `systemctl daemon-reload` και `systemctl enable --now contextindex.service`. Χωρίς root, γράφει
τη μονάδα στον τρέχοντα φάκελο και εμφανίζει αυτές τις εντολές για εκτέλεση με `sudo`. Δώσε το `--web` με τον σύνδεσμο `current` όπως παραπάνω: χωρίς αυτό, η
μονάδα δείχνει στον φάκελο της συγκεκριμένης έκδοσης από τον οποίο εκτελείται το CLI.

**Ενημέρωση:** αποσυμπίεσε τη νέα έκδοση, άλλαξε τον σύνδεσμο, `sudo systemctl restart contextindex`.

### Η μονάδα {#the-unit}

Το `contrib/systemd/contextindex.service` μπορεί επίσης να εγκατασταθεί χειροκίνητα· τα σχόλιά του παραθέτουν τις εντολές. Οι κύριες ρυθμίσεις του:

| Ρύθμιση | Σκοπός |
|---|---|
| `Type=notify` | Η διεργασία φιλοξενίας αναφέρει την ετοιμότητα και τον τερματισμό λειτουργίας. |
| `User=contextindex`, `Group=contextindex` | Αποκλειστικός χρήστης συστήματος χωρίς κέλυφος σύνδεσης. |
| `WorkingDirectory=/opt/contextindex/current/web`, `ExecStart=/opt/contextindex/current/web/ContextIndex.Web` | Η διεργασία του web host της έκδοσης που χρησιμοποιείται. |
| `Environment=ContextIndex__DataDirectory=/var/lib/contextindex` | Ορίζεται πάντα ρητά (δες [παραπάνω](#data-directory-of-a-service)). |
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

- Οι **Φάκελοι πηγών** πρέπει να είναι αναγνώσιμοι από τον χρήστη της υπηρεσίας: `/srv/...` με κατάλληλα δικαιώματα ή παραχώρησέ του πρόσβαση
  (`setfacl -R -m u:contextindex:rX /srv/repos`). Οι προσωπικοί κατάλογοι παραμένουν μόνο για ανάγνωση για αυτόν τον χρήστη και είναι συχνά ιδιωτικοί (δικαιώματα `0750`).
- **Θύρα και λειτουργία:** `Environment=ASPNETCORE_URLS=http://127.0.0.1:5200`, `Environment=ContextIndex__DeploymentMode=Central`, … (δες
  [Λειτουργίες ανάπτυξης](./deployment-modes.mdx)).
- **PostgreSQL στο ίδιο σύστημα:** πρόσθεσε το `After=postgresql.service` στην ενότητα `[Unit]`.

### Πρόσβαση στη GPU {#gpu-access}

Η Συνομιλία AI εκτελεί τοπικά μοντέλα σε GPU μέσω Vulkan ([Η GPU δεν χρησιμοποιείται](../troubleshooting/gpu-not-used.mdx)). Η μονάδα
σκόπιμα **δεν** χρησιμοποιεί τα `PrivateDevices=`, `ProtectClock=` (οι παλαιότερες εκδόσεις του systemd το υλοποιούν με λίστα επιτρεπόμενων συσκευών) ή
`DevicePolicy=`, τα οποία θα απέκρυπταν τα `/dev/dri` και `/dev/nvidia*`, ούτε το `MemoryDenyWriteExecute=` (ο μεταγλωττιστής JIT του .NET απαιτεί να είναι απενεργοποιημένο).

- Ο χρήστης της υπηρεσίας πρέπει να ανήκει στην ομάδα στην οποία ανήκουν οι κόμβοι απόδοσης: συνήθως `render`, σε παλαιότερα συστήματα `video` (`ls -l /dev/dri`;
  `sudo usermod -aG render contextindex` ή `SupplementaryGroups=render` στη μονάδα, εάν υπάρχει η ομάδα). Το `service install` το κάνει αυτό.
- Το ιδιόκτητο πρόγραμμα οδήγησης της NVIDIA χρησιμοποιεί τα `/dev/nvidia*`, τα οποία είναι συνήθως προσβάσιμα σε κάθε χρήστη.
- Εάν παρ' όλα αυτά περιορίσεις τις συσκευές (`DevicePolicy=closed`), επίτρεψε ρητά την πρόσβαση στη GPU:

  ```ini
  DeviceAllow=char-drm rw
  DeviceAllow=/dev/nvidiactl rw
  DeviceAllow=/dev/nvidia0 rw
  DeviceAllow=/dev/nvidia-uvm rw
  ```

## macOS (launchd) {#macos-launchd}

Αποσυμπίεσε κάθε έκδοση στον δικό της φάκελο και όρισε το `/opt/contextindex/current` ώστε να δείχνει στην έκδοση που χρησιμοποιείται. Έπειτα:

```bash
sudo ln -sfn /opt/contextindex/contextindex-1.2.3-osx-arm64 /opt/contextindex/current
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status                                   # or: launchctl print system/local.contextindex
sudo tail -f /Library/Logs/ContextIndex/contextindex.log      # the log, with the one-time setup token of a new installation
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

Το `service install` απαιτεί δικαιώματα root (χωρίς αυτά, η εντολή σταματά και το αναφέρει). Δημιουργεί τον κρυφό χρήστη συστήματος `_contextindex` με το `dscl` όταν
δεν υπάρχει (`--user` για άλλον· μια ομάδα με το ίδιο όνομα, χωρίς κέλυφος σύνδεσης, χωρίς κωδικό πρόσβασης), δημιουργεί τον κατάλογο δεδομένων (`--data`,
προεπιλογή `/Library/Application Support/ContextIndex`, δικαιώματα `0700`) και το αρχείο καταγραφής `/Library/Logs/ContextIndex/contextindex.log`
(αναγνώσιμο μόνο από τον χρήστη της υπηρεσίας, σε φάκελο που ανήκει στον root), γράφει το `/Library/LaunchDaemons/local.contextindex.plist` από το
δείγμα με τις διαδρομές αυτής της εγκατάστασης και εκτελεί τα `launchctl enable` και `launchctl bootstrap system …`. Ο δαίμονας εκκινείται μαζί με τον υπολογιστή,
χωρίς σύνδεση χρήστη. Δώσε το `--web` με τον σύνδεσμο `current` όπως παραπάνω: χωρίς αυτό, η λίστα ιδιοτήτων δείχνει στον φάκελο της συγκεκριμένης έκδοσης από τον
οποίο εκτελείται το CLI.

**Ενημέρωση:** αποσυμπίεσε τη νέα έκδοση, άλλαξε τον σύνδεσμο, `sudo launchctl kickstart -k system/local.contextindex`.

### Η λίστα ιδιοτήτων {#the-property-list}

Το `contrib/launchd/local.contextindex.plist` μπορεί επίσης να εγκατασταθεί χειροκίνητα· τα σχόλιά του παραθέτουν τις εντολές (ο χρήστης πρέπει να υπάρχει). Τα κύρια
κλειδιά του:

| Κλειδί | Σκοπός |
|---|---|
| `Label` `local.contextindex` | Το όνομα του δαίμονα για το `launchctl` (το `--name` το αλλάζει σε `local.<name>`). |
| `ProgramArguments`, `WorkingDirectory` | Ο web host της έκδοσης που χρησιμοποιείται (`/opt/contextindex/current/web`). |
| `UserName`, `GroupName` `_contextindex` | Ένας κρυφός χρήστης συστήματος χωρίς κέλυφος σύνδεσης. |
| `EnvironmentVariables`: `ContextIndex__DataDirectory` | Ορίζεται πάντα ρητά (δες [παραπάνω](#data-directory-of-a-service)). |
| `EnvironmentVariables`: `PATH` | Το `PATH` του ίδιου του launchd δεν περιέχει τους φακέλους του Homebrew· αυτό εδώ βρίσκει το Git που εγκαταστάθηκε με το Homebrew. |
| `Umask` `63` (`0077`) | Τα νέα αρχεία είναι αναγνώσιμα μόνο από τον χρήστη της υπηρεσίας. |
| `RunAtLoad`, `KeepAlive` με `SuccessfulExit` `false` | Εκκίνηση μαζί με τον υπολογιστή και επανεκκίνηση μετά από κατάρρευση ή έξοδο με μη μηδενικό κωδικό (και με κωδικό εξόδου `75` μετά από ενημέρωση μέσα από την εφαρμογή), όχι μετά από κανονική διακοπή. |
| `ExitTimeOut` `45` | Περιθώριο για τον ομαλό τερματισμό λειτουργίας διάρκειας 30 δευτερολέπτων. |
| `StandardOutPath`, `StandardErrorPath` | Το αρχείο καταγραφής. |

Οι πρόσθετες ρυθμίσεις τοποθετούνται στο `EnvironmentVariables` (για παράδειγμα `ASPNETCORE_URLS`). Μετά από μια αλλαγή:
`sudo launchctl bootout system/local.contextindex` και έπειτα `sudo launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`.

- Οι **Φάκελοι πηγών** πρέπει να είναι αναγνώσιμοι από τον χρήστη της υπηρεσίας (για παράδειγμα `sudo chmod -R +a "_contextindex allow read,list,search,readattr,file_inherit,directory_inherit" /path/to/repos`).
  Το macOS προστατεύει επίσης την Επιφάνεια εργασίας, τα Έγγραφα, τις Λήψεις, το iCloud Drive και τους εξωτερικούς τόμους: ένας δαίμονας δεν μπορεί να τους διαβάσει χωρίς
  *Πλήρη πρόσβαση στον δίσκο* για το `ContextIndex.Web` (*Ρυθμίσεις συστήματος → Απόρρητο και ασφάλεια*). Διατήρησε τα αποθετήρια που ευρετηριάζει ο δαίμονας σε άλλη
  θέση, για παράδειγμα κάτω από το `/Users/Shared` ή το `/opt`.
- **GPU:** η Συνομιλία AI χρησιμοποιεί Metal σε Apple Silicon· δεν απαιτείται συμμετοχή σε κάποια ομάδα.

### Πράκτορας εκκίνησης {#launch-agent}

Για να εκτελείς το ContextIndex ως **ο δικός σου** χρήστης όσο είσαι συνδεδεμένος (ο κατάλογος δεδομένων σου, τα αποθετήριά σου, χωρίς ξεχωριστό χρήστη), δημιούργησε
αντί γι' αυτό έναν πράκτορα εκκίνησης: [Εκκίνηση κατά τη σύνδεση (launchd)](../installation/macos.md#4-start-at-login-launchd). Η `contextindex service` διαχειρίζεται
μόνο τον δαίμονα.

## Αντί για υπηρεσία: το εικονίδιο ειδοποιήσεων (Windows) {#tray-icon}

Μια υπηρεσία των Windows δεν μπορεί να εμφανίσει εικονίδιο: εκτελείται σε συνεδρία χωρίς επιφάνεια εργασίας. Σε υπολογιστή στον οποίο εργάζεται κάποιος, το [`contextindex tray`](../cli/reference.mdx#tray) είναι η εναλλακτική: ο κεντρικός υπολογιστής ιστού εκτελείται ως κανονική διεργασία του συνδεδεμένου χρήστη, ξεκινά στη σύνδεση και σταματά και ξεκινά από το εικονίδιό του στην περιοχή ειδοποιήσεων ([πώς στήνεται](../installation/windows.md#5-start-automatically-at-sign-in)). Εκτελείται μόνο όσο είσαι συνδεδεμένος και χρησιμοποιεί τον δικό σου κατάλογο δεδομένων. Για διακομιστή χωρίς συνεδρία επιφάνειας εργασίας, εγκατάστησε την υπηρεσία.

## Σχετικές σελίδες {#related-pages}

- [contextindex service](../cli/service.md): η εντολή, οι επιλογές της, η έξοδος και οι κωδικοί εξόδου.
- [Ο κατάλογος δεδομένων](./data-directory.md) και [Λειτουργίες ανάπτυξης](./deployment-modes.mdx).
- Εγκατάσταση σε [Windows](../installation/windows.md), [Linux](../installation/linux.md) και [macOS](../installation/macos.md).
- [Αναβάθμιση](../installation/upgrading.md).
