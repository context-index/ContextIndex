---
title: "Εγκατάσταση σε Windows"
description: "Εγκαταστήστε το ContextIndex από το αρχείο έκδοσης σε Windows x64: λήψη, επαλήθευση, εκκίνηση, προσθήκη του CLI στο PATH, εκκίνηση κατά τη σύνδεση, εκτέλεση ως υπηρεσία, τείχος προστασίας, ρύθμιση παραμέτρων και προγράμματα οδήγησης GPU."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Αυτή η σελίδα περιγράφει την εγκατάσταση του αρχείου έκδοσης σε **Windows 10 ή 11 (x64 ή ARM64)** για προσωπική σας χρήση. Για διακομιστή ομάδας, διαβάστε την μαζί με τη σελίδα
[Λειτουργίες ανάπτυξης](../administration/deployment-modes).

## Απαιτήσεις {#requirements}

- Windows x64 ή Windows σε ARM (ARM64). Στα Windows σε ARM, χρησιμοποιήστε τα αρχεία `win-arm64` αντί για τα `win-x64` (αρχείο έκδοσης και MSI)· όλα
  τα βήματα είναι ίδια. Η τοπική Συνομιλία AI εκτελείται εκεί στη CPU ([Windows ARM64 και Mac με Intel](../getting-started/system-requirements#windows-arm64-and-intel-macs)).
- Δεν απαιτείται εγκατάσταση του .NET: το αρχείο περιέχει το περιβάλλον εκτέλεσης.
- Προαιρετικά: [Git for Windows](https://git-scm.com/download/win) στο `PATH`, για ευρετηρίαση με υποστήριξη Git (κλάδοι, commit, αλλαγές που δεν έχουν γίνει commit,
  Git ref, απομακρυσμένα κατοπτρικά αντίγραφα).
- Προαιρετικά: ενημερωμένο πρόγραμμα οδήγησης GPU για επιτάχυνση GPU της τοπικής Συνομιλίας AI (βλ. [Προγράμματα οδήγησης GPU](#gpu-drivers)).

## Πακέτο εγκατάστασης (προτείνεται για υπηρεσία) {#installer-package}

Το **MSI** εγκαθιστά το ContextIndex για ολόκληρο τον υπολογιστή και το εκτελεί ως υπηρεσία Windows. Είναι η σωστή επιλογή για έναν υπολογιστή που παρέχει το
ContextIndex συνεχώς. Τα βήματα 1 έως 5 παρακάτω περιγράφουν το συμπιεσμένο αρχείο, που παραμένει η επιλογή για χρήση με τον δικό σας λογαριασμό.

1. Κατεβάστε τα `contextindex-0.9.0-beta.4-win-x64.msi` και `SHA256SUMS.txt` από τη σελίδα GitHub Releases του έργου και συγκρίνετε το
   άθροισμα ελέγχου με τη γραμμή του στο `SHA256SUMS.txt` ([Επαλήθευση λήψης](./verify-download)):

   ```powershell
   (Get-FileHash .\contextindex-0.9.0-beta.4-win-x64.msi -Algorithm SHA256).Hash.ToLower()
   ```

2. Εγκαταστήστε το σε PowerShell **με δικαιώματα διαχειριστή** (ή κάντε διπλό κλικ στο αρχείο και εγκρίνετε το αίτημα διαχειριστή):

   ```powershell
   msiexec /i contextindex-0.9.0-beta.4-win-x64.msi
   ```

   Το πακέτο δεν είναι υπογεγραμμένο με Authenticode, γι' αυτό το SmartScreen μπορεί να εμφανίσει προειδοποίηση κατά το άνοιγμα ([SmartScreen](#smartscreen)).
3. Ανοίξτε ένα **νέο** τερματικό (το `PATH` άλλαξε) και ελέγξτε την υπηρεσία:

   ```powershell
   contextindex service status
   ```

4. Ανοίξτε το **http://127.0.0.1:5184** και ολοκληρώστε τη [ρύθμιση πρώτης εκτέλεσης](../getting-started/first-run-setup). Ζητά ένα εφάπαξ διακριτικό ρύθμισης,
   το οποίο η υπηρεσία γράφει στο αρχείο καταγραφής συμβάντων (δείτε παρακάτω).

| Τι | Πού |
|---|---|
| Το πρόγραμμα | `C:\Program Files\ContextIndex` (τα περιεχόμενα του συμπιεσμένου αρχείου) |
| Το CLI | Ο φάκελος `cli` προστίθεται στο `PATH` του συστήματος: το `contextindex` λειτουργεί σε κάθε νέο τερματικό |
| Η υπηρεσία | `ContextIndex`, εκκίνηση *Αυτόματη (καθυστερημένη εκκίνηση)*, λογαριασμός *LocalService*· ξεκινά στο τέλος της εγκατάστασης |
| Ο κατάλογος δεδομένων | `C:\ProgramData\ContextIndex`, όχι το `%LOCALAPPDATA%\ContextIndex` σας |
| Η καταγραφή και το διακριτικό ρύθμισης | Προβολή συμβάντων → *Αρχεία καταγραφής των Windows → Εφαρμογή*, πηγή `ContextIndex` (το διακριτικό βρίσκεται σε μια προειδοποίηση: `ContextIndex has no users yet. First-run setup token: …`) |

Η υπηρεσία συμπεριφέρεται όπως περιγράφεται στο [Εκτέλεση ως υπηρεσία Windows](#run-as-a-windows-service): δικός της κατάλογος δεδομένων, φάκελοι πηγής
που ο λογαριασμός της πρέπει να μπορεί να διαβάζει, και η συνομιλία AI στην CPU. Το πρόγραμμα εγκατάστασης αρνείται να εκτελεστεί αν υπάρχει ήδη μια υπηρεσία `ContextIndex` που
δεν εγκατέστησε το ίδιο (για παράδειγμα μια υπηρεσία που καταχωρίστηκε από συμπιεσμένο αρχείο): αφαιρέστε την πρώτα με `contextindex service uninstall`
σε τερματικό με δικαιώματα διαχειριστή. Ο κατάλογος δεδομένων διατηρείται.

**Αναβάθμιση:** εκτελέστε το MSI της νέας έκδοσης· αφαιρεί την παλιά έκδοση μαζί με την υπηρεσία της, εγκαθιστά τα νέα αρχεία και ξεκινά ξανά την
υπηρεσία. Το πρόγραμμα εγκατάστασης αρνείται μια παλαιότερη έκδοση. Η [Αναβάθμιση](./upgrading#installer-packages) περιγράφει τα βήματα και ο ενημερωτής
της εφαρμογής εμφανίζει μόνο την εντολή ([Ενημερώσεις](../administration/updates)).

**Αφαίρεση:** *Ρυθμίσεις → Εφαρμογές → Εγκατεστημένες εφαρμογές → ContextIndex → Απεγκατάσταση* ή σε τερματικό με δικαιώματα διαχειριστή:

```powershell
msiexec /x contextindex-0.9.0-beta.4-win-x64.msi
```

Αφαιρούνται το πρόγραμμα, η υπηρεσία και η καταχώριση στο `PATH`. Ο κατάλογος δεδομένων `C:\ProgramData\ContextIndex` διατηρείται· διαγράψτε τον
εσείς αν δεν τον χρειάζεστε πια ([Απεγκατάσταση](./uninstall)).

## 1. Λήψη και επαλήθευση {#1-download-and-verify}

Κατεβάστε τα `contextindex-<version>-win-x64.zip` και `SHA256SUMS.txt` από τη σελίδα GitHub Releases του έργου. Συγκρίνετε το άθροισμα ελέγχου στο
PowerShell:

```powershell
$expected = (Select-String -Path .\SHA256SUMS.txt -Pattern 'win-x64.zip').Line.Split(' ')[0]
$actual   = (Get-FileHash .\contextindex-<version>-win-x64.zip -Algorithm SHA256).Hash.ToLower()
$expected -eq $actual   # True
```

Συνιστάται: ελέγξτε την υπογραφή του `SHA256SUMS.txt` με το cosign και, προαιρετικά, την προέλευση του build με το GitHub CLI
(`gh attestation verify .\contextindex-<version>-win-x64.zip --repo context-index/ContextIndex`)· και οι δύο εντολές βρίσκονται στη σελίδα
[Επαλήθευση λήψης](./verify-download#signature).

## 2. Αποσυμπίεση {#2-extract}

Αποσυμπιέστε το αρχείο σε ξεχωριστό φάκελο, για παράδειγμα κάτω από το `%LOCALAPPDATA%\Programs`:

```powershell
$target = "$env:LOCALAPPDATA\Programs\ContextIndex"
New-Item -ItemType Directory -Force $target | Out-Null
Expand-Archive .\contextindex-<version>-win-x64.zip -DestinationPath $target
# result: %LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\web and \cli
```

Διατηρήστε έναν φάκελο ανά έκδοση: κατά την [αναβάθμιση](./upgrading), η νέα έκδοση αποσυμπιέζεται δίπλα στην παλιά και ποτέ πάνω στα αρχεία που εκτελούνται.
Δεν απαιτούνται δικαιώματα διαχειριστή όταν εγκαθιστάτε στο δικό σας προφίλ.

## 3. Εκκίνηση {#3-start}

Εκκινήστε τον web host:

```powershell
& "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
```

ή κάντε διπλό κλικ στο `web\ContextIndex.Web.exe` στην Εξερεύνηση αρχείων. Ένα παράθυρο κονσόλας εμφανίζει το αρχείο καταγραφής:

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: C:\Users\<you>\AppData\Local\ContextIndex; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
```

Ανοίξτε το **http://127.0.0.1:5184** και ολοκληρώστε την [αρχική ρύθμιση](../getting-started/first-run-setup). Το κλείσιμο του παραθύρου κονσόλας (ή το
<kbd>Ctrl</kbd>+<kbd>C</kbd>) σταματά το ContextIndex· οι εκτελέσεις ευρετηρίασης που βρίσκονται σε εξέλιξη επισημαίνονται ως <span class="ci-ui" data-key="ChatStatusInterrupted">Διακόπηκε</span> και στην επόμενη
εκκίνηση η ευρετηρίαση συνεχίζεται αυξητικά.

### SmartScreen {#smartscreen}

Τα δυαδικά αρχεία των Windows δεν φέρουν υπογραφή Authenticode. Όταν εκκινείτε το `ContextIndex.Web.exe` από ένα αρχείο που έχετε κατεβάσει για πρώτη φορά,
το Microsoft Defender SmartScreen ενδέχεται να εμφανίσει το μήνυμα *Τα Windows προστάτευσαν τον υπολογιστή σας*. Ελέγξτε πρώτα τη λήψη με το `SHA256SUMS.txt` και, στη συνέχεια, επιλέξτε
*Περισσότερες πληροφορίες* → *Εκτέλεση ούτως ή άλλως*. Εναλλακτικά, αφαιρέστε τη σήμανση λήψης από το αρχείο πριν το αποσυμπιέσετε:
`Unblock-File .\contextindex-<version>-win-x64.zip`. Για το Smart App Control και τις υπόλοιπες λεπτομέρειες:
[Επαλήθευση λήψης](./verify-download#windows-smartscreen).

## 4. Προσθήκη του CLI στο PATH {#4-put-the-cli-on-the-path}

Το εργαλείο γραμμής εντολών είναι το `cli\contextindex.exe`. Προσθέστε τον φάκελο στο `PATH` του χρήστη σας, ώστε το `contextindex` να λειτουργεί σε κάθε τερματικό και
οι πράκτορες προγραμματισμού να μπορούν να εκκινούν το `contextindex mcp`:

```powershell
$cli = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\cli"
[Environment]::SetEnvironmentVariable('Path', [Environment]::GetEnvironmentVariable('Path', 'User') + ";$cli", 'User')
# open a new terminal, then:
contextindex info
```

Η εντολή `contextindex info` εμφανίζει την έκδοση, τον κατάλογο δεδομένων, τη βάση δεδομένων και τα εγκατεστημένα μοντέλα ως JSON. Μετά από αναβάθμιση, αλλάξτε
την καταχώριση στο `PATH` ώστε να δείχνει στον νέο φάκελο (ή χρησιμοποιήστε την απόλυτη διαδρομή στη ρύθμιση παραμέτρων MCP). Η ίδια αλλαγή
από το παράθυρο ρυθμίσεων αντί για το PowerShell, καθώς και τι να κάνετε όταν το `contextindex` *δεν αναγνωρίζεται*: [Εγκατάσταση του CLI](../cli/install.md#windows).

## 5. Αυτόματη εκκίνηση κατά τη σύνδεση {#5-start-automatically-at-sign-in}

Το ContextIndex δεν διαθέτει εικονίδιο στην περιοχή ειδοποιήσεων ούτε ρύθμιση αυτόματης εκκίνησης. Χρησιμοποιήστε το Χρονοδιάγραμμα εργασιών για να εκκινείται όταν συνδέεστε:

```powershell
$exe = "$env:LOCALAPPDATA\Programs\ContextIndex\contextindex-<version>-win-x64\web\ContextIndex.Web.exe"
$action  = New-ScheduledTaskAction -Execute $exe -WorkingDirectory (Split-Path $exe)
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
$settings = New-ScheduledTaskSettingsSet -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName 'ContextIndex' -Action $action -Trigger $trigger -Settings $settings
```

- Το `-ExecutionTimeLimit 0` καταργεί το προεπιλεγμένο όριο των τριών ημερών, μετά το οποίο τα Windows θα σταματούσαν την εργασία.
- Η εργασία εκτελείται με τον λογαριασμό σας, στη συνεδρία σας: ο κατάλογος δεδομένων, η κλειδοθήκη και η GPU είναι τα ίδια όπως όταν την εκκινείτε
  χειροκίνητα. Κατά τη σύνδεση ανοίγει ένα παράθυρο κονσόλας· ελαχιστοποιήστε το.
- Σταματήστε την με `Stop-ScheduledTask ContextIndex` και αφαιρέστε την με `Unregister-ScheduledTask ContextIndex`.

## Εκτέλεση ως υπηρεσία Windows {#run-as-a-windows-service}

Ο web host εκτελείται εγγενώς ως υπηρεσία Windows: αναφέρει την κατάστασή του στη Διαχείριση ελέγχου υπηρεσιών, χρησιμοποιεί τον φάκελο του
`ContextIndex.Web.exe` ως ριζικό κατάλογο περιεχομένου και καταγράφει επίσης προειδοποιήσεις και σφάλματα στο αρχείο καταγραφής συμβάντων. Αποσυμπιέστε το αρχείο σε
φάκελο για ολόκληρο το σύστημα (για παράδειγμα `C:\Program Files\ContextIndex`) και, στη συνέχεια, σε PowerShell **με δικαιώματα διαχειριστή**:

```powershell
& "C:\Program Files\ContextIndex\contextindex-<version>-win-x64\cli\contextindex.exe" service install
contextindex service status
```

Η εντολή [`contextindex service install`](../cli/service.md) καταχωρίζει την υπηρεσία `ContextIndex` (εκκίνηση *Αυτόματη (καθυστερημένη έναρξη)*, λογαριασμός
*LocalService*, επανεκκίνηση μετά από αποτυχίες), της εκχωρεί τον κατάλογο δεδομένων `C:\ProgramData\ContextIndex`, καταχωρίζει την πηγή του αρχείου καταγραφής συμβάντων και
την εκκινεί. Λεπτομέρειες, επιλογές και ενημερώσεις: [Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md#windows-service).

| Σημείο | Αιτία |
|---|---|
| Η υπηρεσία έχει **δικό της κατάλογο δεδομένων** | Ο προεπιλεγμένος κατάλογος δεδομένων ανήκει στον λογαριασμό που εκτελεί τη διεργασία. Η υπηρεσία χρησιμοποιεί το `C:\ProgramData\ContextIndex`, αντί για το δικό σας `%LOCALAPPDATA%\ContextIndex`: η πρώτη εκκίνησή της αποτελεί νέα εγκατάσταση με δική της αρχική ρύθμιση. Για να εξυπηρετήσετε την υπάρχουσα εγκατάστασή σας, βλ. [Υπάρχουσα εγκατάσταση](../administration/running-as-a-service.md#existing-installation). |
| Διατηρήστε μόνιμα τον ίδιο λογαριασμό | Στα Windows, η κλειδοθήκη προστατεύεται με DPAPI για τον λογαριασμό που εκτελεί το ContextIndex. Ένας άλλος λογαριασμός δεν μπορεί να την αποκρυπτογραφήσει: οι χρήστες πρέπει να συνδεθούν ξανά και δεν είναι δυνατή η ανάγνωση των αποθηκευμένων κωδικών πρόσβασης βάσεων δεδομένων και της σύνδεσης PostgreSQL της βάσης δεδομένων διαχείρισης. |
| Εκτελείτε το CLI με τον κατάλογο δεδομένων της υπηρεσίας | `contextindex --data C:\ProgramData\ContextIndex …`. Οι εντολές που χρειάζονται αποθηκευμένα μυστικά απαιτούν την κλειδοθήκη του λογαριασμού της υπηρεσίας· χρησιμοποιήστε τη διεπαφή ιστού για αυτές. |
| Οι φάκελοι πηγών πρέπει να είναι αναγνώσιμοι από τον λογαριασμό της υπηρεσίας | Ο λογαριασμός *LocalService* δεν μπορεί να διαβάσει το προφίλ χρήστη σας και διαβάζει ανώνυμα τους κοινόχρηστους πόρους δικτύου. Παραχωρήστε πρόσβαση ανάγνωσης (`icacls C:\repos /grant "NT AUTHORITY\LocalService:(OI)(CI)RX"`) ή χρησιμοποιήστε το `--account NetworkService`. |
| Να αναμένετε ότι η Συνομιλία AI θα εκτελείται στη CPU | Οι υπηρεσίες εκτελούνται χωρίς συνεδρία επιφάνειας εργασίας· ο φορτωτής Vulkan του προγράμματος οδήγησης GPU συχνά δεν μπορεί να χρησιμοποιηθεί εκεί (*The Vulkan driver could not be initialized*). |
| Αρχεία καταγραφής | Προειδοποιήσεις και σφάλματα (συμπεριλαμβανομένου του token ρύθμισης μίας χρήσης) στην Προβολή συμβάντων: *Αρχεία καταγραφής των Windows → Εφαρμογή*, πηγή `ContextIndex`. |

Για προσωπική εγκατάσταση, η [προγραμματισμένη εργασία](#5-start-automatically-at-sign-in) είναι απλούστερη και διατηρεί τον κατάλογο δεδομένων σας και τη
GPU.

## Τείχος προστασίας και δίκτυο {#firewall-and-network}

Στην τοπική λειτουργία, το ContextIndex δέχεται συνδέσεις μόνο στο `127.0.0.1:5184`. Δεν είναι προσβάσιμο από άλλους υπολογιστές και τα Windows δεν ζητούν
κανόνα τείχους προστασίας.

**Άλλη θύρα.** Εκκινήστε το με `--urls`:

```powershell
.\ContextIndex.Web.exe --urls http://127.0.0.1:5185
```

ή ορίστε τη μεταβλητή περιβάλλοντος `ASPNETCORE_URLS`. Αν η θύρα χρησιμοποιείται ήδη, η εκκίνηση αποτυγχάνει με σφάλμα *address already in use* από
τον διακομιστή ιστού· επιλέξτε άλλη θύρα.

**Πρόσβαση από άλλους υπολογιστές.** Αυτό μετατρέπει μια προσωπική εγκατάσταση σε διακομιστή. Προτιμήστε μια κανονική εγκατάσταση για ομάδα (κεντρική λειτουργία πίσω από
αντίστροφο διακομιστή μεσολάβησης με HTTPS, βλ. [Λειτουργίες ανάπτυξης](../administration/deployment-modes)). Αν εξακολουθείτε να θέλετε να το δοκιμάσετε σε έμπιστο
δίκτυο:

1. Ενεργοποιήστε την αποδοχή συνδέσεων σε όλες τις διεπαφές: `--urls http://0.0.0.0:5184`.
2. Επιτρέψτε το όνομα host που χρησιμοποιούν οι υπόλοιποι: στην τοπική λειτουργία γίνονται αποδεκτά μόνο τα `localhost`, `127.0.0.1` και `[::1]`· κάθε άλλο όνομα host λαμβάνει
   *400 Bad Request*. Ορίστε το `AllowedHosts`, για παράδειγμα `$env:AllowedHosts = 'localhost;127.0.0.1;mypc.lan'`.
3. Επιτρέψτε τη θύρα στο τείχος προστασίας (ως διαχειριστής):
   `New-NetFirewallRule -DisplayName 'ContextIndex' -Direction Inbound -Protocol TCP -LocalPort 5184 -Action Allow -Profile Private`.
4. Η αρχική ρύθμιση απαιτεί το token ρύθμισης από την κονσόλα ή το αρχείο καταγραφής (από οποιονδήποτε υπολογιστή)· μια σύνδεση από άλλον υπολογιστή προσμετράται
   στο όριο κλειδώματος (5 λανθασμένοι κωδικοί πρόσβασης κλειδώνουν τον λογαριασμό για 15 λεπτά).

## Ρύθμιση παραμέτρων {#configuration}

Οι ρυθμίσεις που δεν υπάρχουν στη διεπαφή ιστού είναι κλειδιά διαμόρφωσης (βλ. την
[αναφορά διαμόρφωσης](../administration/configuration-reference)). Στα Windows, ορίστε τις ως **μεταβλητές περιβάλλοντος χρήστη**, με
`__` ως διαχωριστικό:

```powershell
[Environment]::SetEnvironmentVariable('ContextIndex__DataDirectory', 'C:\ContextIndex\data', 'User')
```

Οι μεταβλητές περιβάλλοντος διατηρούνται μετά τις αναβαθμίσεις και διαβάζονται από τον web host **και** από το CLI. Το `web\appsettings.json` λειτουργεί επίσης για τον web
host, αλλά αντικαθίσταται με κάθε νέα έκδοση και το CLI δεν το διαβάζει.

## Προγράμματα οδήγησης GPU {#gpu-drivers}

Η τοπική Συνομιλία AI χρησιμοποιεί GPU μέσω του **Vulkan**, το οποίο εγκαθιστά κάθε σύγχρονο πρόγραμμα οδήγησης GPU (`C:\Windows\System32\vulkan-1.dll`). Εγκαταστήστε
το τρέχον πρόγραμμα οδήγησης του κατασκευαστή της GPU σας (NVIDIA, AMD ή Intel)· δεν απαιτείται CUDA ή άλλο SDK. Η σελίδα **Τεχνητή νοημοσύνη → Τοπικά μοντέλα AI** δείχνει
αν χρησιμοποιείται η GPU και, αν όχι, για ποιον λόγο. Οι συνεδρίες Απομακρυσμένης επιφάνειας εργασίας και οι λογαριασμοί χωρίς πρόσβαση στη GPU χρησιμοποιούν τη CPU ως εναλλακτική. Βλ.
[Η GPU δεν χρησιμοποιείται](../troubleshooting/gpu-not-used).

Το αρχείο έκδοσης παράγει επίσης ενσωματώσεις σε GPU μέσω του **DirectML**, σε οποιαδήποτε GPU DirectX 12, με το DirectML των Windows (Windows 11). Στα
Windows 10, το DirectML του συστήματος είναι πολύ παλιό: η σελίδα **Τεχνητή νοημοσύνη → Μοντέλα & ενσωματώσεις → Υλικό** προσφέρει το πακέτο αναδιανομής DirectML της Microsoft (περίπου
193 MB που λαμβάνονται μία φορά από το nuget.org ή το κατοπτρικό σας αποθετήριο, περίπου 18 MB που διατηρούνται στον κατάλογο δεδομένων· εξερχόμενη σύνδεση HTTPS προς το `api.nuget.org`, ή ορίστε
το `ContextIndex__Embeddings__DirectMlFeed` σε `off`). Βλ. [DirectML στα Windows 10](../user-guide/models-and-embeddings#directml-on-windows-10).
Σε κάθε αποτυχία της GPU, χρησιμοποιείται η CPU ως εναλλακτική.

## Αρχεία και φάκελοι {#files-and-folders}

| Διαδρομή | Περιεχόμενο |
|---|---|
| `%LOCALAPPDATA%\Programs\ContextIndex\contextindex-<version>-win-x64\` | Το πρόγραμμα (εκεί όπου το αποσυμπιέσατε) |
| `%LOCALAPPDATA%\ContextIndex\` | Ο [κατάλογος δεδομένων](../administration/data-directory): βάσεις δεδομένων, κλειδοθήκη, μοντέλα, αντίγραφα ασφαλείας |

Το ContextIndex δεν γράφει καταχωρίσεις στο μητρώο ούτε οτιδήποτε στο `Program Files`. Βλ. [Απεγκατάσταση](./uninstall).

## Αντιμετώπιση προβλημάτων {#troubleshooting}

| Σύμπτωμα | Αιτία | Λύση |
|---|---|---|
| Το παράθυρο κονσόλας κλείνει αμέσως | Σφάλμα εκκίνησης· το μήνυμα εξαφανίζεται μαζί με το παράθυρο. | Εκκινήστε το από παράθυρο PowerShell για να διαβάσετε το σφάλμα. |
| *address already in use* | Ένα άλλο πρόγραμμα (ή ένα δεύτερο ContextIndex) χρησιμοποιεί τη θύρα 5184. | Σταματήστε την άλλη διεργασία ή χρησιμοποιήστε το `--urls` με άλλη θύρα. |
| Το πρόγραμμα περιήγησης εμφανίζει *400 Bad Request* | Η σελίδα ανοίχτηκε με όνομα host διαφορετικό από `localhost` ή `127.0.0.1` στην τοπική λειτουργία. | Χρησιμοποιήστε το `http://127.0.0.1:5184` ή ορίστε το `AllowedHosts`. |
| Το `contextindex` δεν αναγνωρίζεται | Ο φάκελος `cli` δεν βρίσκεται στο `PATH` ή το τερματικό ανοίχτηκε πριν από την αλλαγή. | Προσθέστε τον (βήμα 4) και ανοίξτε νέο τερματικό. |
| Μετά τη μετάβαση σε άλλον λογαριασμό, όλοι πρέπει να συνδεθούν ξανά και οι αποθηκευμένοι κωδικοί πρόσβασης του PostgreSQL δεν λειτουργούν | Η κλειδοθήκη είναι συνδεδεμένη με τον λογαριασμό Windows (DPAPI). | Διατηρήστε τον λογαριασμό ή εισαγάγετε ξανά τους κωδικούς πρόσβασης. Βλ. [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore#restore-on-another-machine). |

Περισσότερα: [Αντιμετώπιση προβλημάτων](../troubleshooting/).

## Σχετικές σελίδες {#related-pages}

- [Γρήγορη εκκίνηση](../getting-started/quick-start)
- [Αναβάθμιση](./upgrading), [Δημιουργία αντιγράφων ασφαλείας και επαναφορά](./backup-and-restore), [Απεγκατάσταση](./uninstall)
- [Ο κατάλογος δεδομένων](../administration/data-directory)
