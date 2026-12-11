---
title: "contextindex service"
description: "Καταχωρίστε τον web host ως υπηρεσία Windows, υπηρεσία systemd ή δαίμονα launchd, αφαιρέστε την και εμφανίστε την κατάστασή της: επιλογές, ενέργειες κάθε βήματος, έξοδος, σημειώσεις για τον κατάλογο δεδομένων και κωδικοί εξόδου."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Η εντολή `contextindex service` καταχωρίζει τον **web host** ενός αρχείου διανομής έκδοσης ως υπηρεσία του λειτουργικού συστήματος, την αφαιρεί και εμφανίζει την
κατάστασή της. Λειτουργεί με **υπηρεσίες Windows**, το **systemd** (Linux) και το **launchd** (macOS).

```text
contextindex service install [--web <path>] [--data <dir>] [--name <name>] [--account LocalService|NetworkService|LocalSystem]
                             [--user <user>] [--no-start]
contextindex service uninstall [--name <name>]
contextindex service status [--name <name>]
```

Σε αντίθεση με τις άλλες εντολές, η `service` δεν ανοίγει καμία βάση δεδομένων και δεν χρειάζεται δικό της κατάλογο δεδομένων. Εκτελεί τα εργαλεία του λειτουργικού συστήματος
(`sc.exe`, το μητρώο, `useradd`, `systemctl`, `dscl`, `launchctl`). Οι ενέργειες της υπηρεσίας κατά την εκτέλεσή της και οι κανόνες του καταλόγου δεδομένων στους οποίους βασίζονται οι
προεπιλογές περιγράφονται στη σελίδα [Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md).

## Επιλογές {#options}

| Επιλογή | Αποτέλεσμα | Προεπιλογή |
|---|---|---|
| `--web <path>` | Το εκτελέσιμο του web host που εκκινεί η υπηρεσία. | `web/ContextIndex.Web[.exe]` δίπλα στον φάκελο `cli/` του αρχείου διανομής έκδοσης στο οποίο ανήκει αυτό το CLI |
| `--data <dir>` | Ο κατάλογος δεδομένων της υπηρεσίας, ο οποίος ορίζεται ρητά στο περιβάλλον της υπηρεσίας (`ContextIndex__DataDirectory`). | Windows `%ProgramData%\ContextIndex` (`C:\ProgramData\ContextIndex`), Linux `/var/lib/contextindex`, macOS `/Library/Application Support/ContextIndex` |
| `--name <name>` | Το όνομα της υπηρεσίας. Η μονάδα systemd έχει το ίδιο όνομα με πεζά γράμματα, η ετικέτα launchd είναι το `local.` ακολουθούμενο από το όνομα με πεζά γράμματα. | `ContextIndex` (μονάδα `contextindex.service`, ετικέτα `local.contextindex`) |
| `--account <account>` | Windows: ο λογαριασμός της υπηρεσίας, `LocalService`, `NetworkService` ή `LocalSystem`. | `LocalService` |
| `--user <user>` | Linux και macOS: ο αποκλειστικός χρήστης συστήματος (δημιουργείται αν δεν υπάρχει). | Linux `contextindex`, macOS `_contextindex` |
| `--no-start` | Καταχώριση (και ενεργοποίηση) της υπηρεσίας χωρίς εκκίνησή της, για παράδειγμα για να αλλάξετε πρώτα τον λογαριασμό της. | γίνεται εκκίνηση της υπηρεσίας |

Η `--data` είναι η καθολική επιλογή κάθε εντολής· για την `service install` προσδιορίζει τον κατάλογο δεδομένων **της υπηρεσίας**, όχι εκείνον στον οποίο εκτελεί εργασίες αυτή η κλήση
του CLI. Κάθε άλλη επιλογή αποτελεί σφάλμα (δείτε [Ορίσματα και επιλογές](./index.md#arguments-and-options)). Η `contextindex service`
χωρίς `install`, `uninstall` ή `status` εμφανίζει τις παραπάνω οδηγίες χρήσης και τερματίζεται με κωδικό εξόδου `2`.

## Windows {#windows}

Εκτελέστε την σε τερματικό **με αυξημένα δικαιώματα** (*Εκτέλεση ως διαχειριστής*). Χωρίς δικαιώματα διαχειριστή, οι `install` και `uninstall` σταματούν με το μήνυμα
<span class="ci-msg">error: Installing a Windows service requires administrator rights. Run this command in an elevated terminal (Run as
administrator).</span> (ή <span class="ci-msg">Removing a Windows service …</span>). Αποσυμπιέστε το αρχείο διανομής έκδοσης σε έναν φάκελο προσβάσιμο σε επίπεδο
συστήματος, όπως ο `C:\Program Files\ContextIndex`: ο λογαριασμός της υπηρεσίας συνήθως δεν μπορεί να διαβάσει φακέλους μέσα σε προφίλ χρήστη και η εντολή
εμφανίζει προειδοποίηση όταν ο web host βρίσκεται κάτω από το `C:\Users\`.

```powershell
& "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\cli\contextindex.exe" service install
contextindex service status
contextindex service uninstall
```

### install {#windows-install}

1. **Ο κατάλογος δεδομένων** (`--data`, προεπιλογή `C:\ProgramData\ContextIndex`) δημιουργείται με πρόσβαση μόνο για το SYSTEM, την ομάδα Administrators και τον
   λογαριασμό της υπηρεσίας. Ένας υπάρχων κατάλογος διατηρεί τα δικαιώματά του και προστίθεται ο λογαριασμός της υπηρεσίας. Ένας κατάλογος δεδομένων μέσα σε προφίλ
   χρήστη παραμένει αμετάβλητος: η εντολή αναφέρει ότι η υπηρεσία πρέπει να εκτελείται με τον λογαριασμό αυτού του χρήστη (`services.msc`, καρτέλα *Σύνδεση*) πριν από την εκκίνησή της.
2. **Η υπηρεσία** καταχωρίζεται με την `sc.exe create`: τύπος εκκίνησης *Αυτόματα (καθυστερημένη έναρξη)*, λογαριασμός `NT AUTHORITY\LocalService`
   (ή εκείνος της `--account`) και **ενέργειες αποκατάστασης**: επανεκκίνηση μετά από 5 δευτερόλεπτα, 30 δευτερόλεπτα και στη συνέχεια κάθε 60 δευτερόλεπτα, επαναφορά του
   μετρητή αποτυχιών μετά από μία ημέρα, ακόμη και σε περίπτωση κωδικού εξόδου σφάλματος (`sc.exe failure … reset= 86400 actions= restart/5000/restart/30000/restart/60000`
   και `sc.exe failureflag … 1`).
3. **Στο περιβάλλον** της υπηρεσίας προστίθεται το `ContextIndex__DataDirectory=<data directory>` (η τιμή μητρώου `Environment` της
   υπηρεσίας).
4. **Η προέλευση του αρχείου καταγραφής συμβάντων** `ContextIndex` (αρχείο καταγραφής *Εφαρμογή*) καταχωρίζεται, ώστε οι προειδοποιήσεις και τα σφάλματα να εμφανίζονται στην Προβολή συμβάντων.
5. **Γίνεται εκκίνηση της υπηρεσίας**, εκτός αν έχει δοθεί η `--no-start`.

```text
Installed the Windows service 'ContextIndex': C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe
  account NT AUTHORITY\LocalService, start automatic (delayed), restarts after failures, data directory C:\ProgramData\ContextIndex
  logs: Event Viewer > Windows Logs > Application, source ContextIndex (warnings and errors)
Started. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Υπάρχει ήδη υπηρεσία με το ίδιο όνομα: <span class="ci-msg">error: A service named 'ContextIndex' already exists. Remove it first:
contextindex service uninstall</span>. Μια υπηρεσία που καταχωρίστηκε αλλά δεν ξεκίνησε εμφανίζει το μήνυμα
<span class="ci-msg">error: the service was installed but did not start: …</span> και τη συμβουλή να ελέγξετε το αρχείο καταγραφής *Εφαρμογή* (προελεύσεις
`ContextIndex` και `.NET Runtime`) και να την εκκινήσετε με την `sc.exe start ContextIndex`.

### uninstall {#windows-uninstall}

Διακόπτει την υπηρεσία (ομαλά: οι εκτελούμενες εκτελέσεις ευρετηρίασης τερματίζονται με κατάσταση *Διακόπηκε*), τη διαγράφει με την `sc.exe delete` και αφαιρεί την προέλευση του αρχείου καταγραφής
συμβάντων, εφόσον δεν τη χρησιμοποιεί άλλη υπηρεσία ContextIndex. Τα συμβάντα που έχουν ήδη καταγραφεί παραμένουν στο αρχείο καταγραφής *Εφαρμογή* και **ο κατάλογος δεδομένων
διατηρείται**: <span class="ci-msg">The data directory C:\ProgramData\ContextIndex was kept; delete it yourself if it is no longer needed.</span>

### status {#windows-status}

```text
Service 'ContextIndex': Running
  start:          automatic (delayed)
  account:        NT AUTHORITY\LocalService
  executable:     "C:\Program Files\ContextIndex\contextindex-1.2.3-win-x64\web\ContextIndex.Web.exe"
  data directory: C:\ProgramData\ContextIndex
  Event Log:      source ContextIndex (Application)
```

Η `status` δεν χρειάζεται αυξημένα δικαιώματα. Μια υπηρεσία που καταχωρίστηκε χωρίς τη μεταβλητή εμφανίζει `data directory: not configured (the service account's
default)`.

## Linux (systemd) {#linux}

Ως **root**, η εντολή εγκαθιστά και εκκινεί την υπηρεσία. Χωρίς δικαιώματα root, γράφει το αρχείο μονάδας στον τρέχοντα φάκελο και εμφανίζει τις
εντολές που πρέπει να εκτελέσετε με `sudo`:

```text
Wrote /home/ada/contextindex.service. Installing a systemd service needs root; run:
  sudo useradd --system --user-group --home-dir /var/lib/contextindex --no-create-home --shell /usr/sbin/nologin contextindex
  sudo usermod --append --groups render contextindex
  sudo install -d -m 0700 -o contextindex -g contextindex /var/lib/contextindex
  sudo install -m 0644 /home/ada/contextindex.service /etc/systemd/system/contextindex.service
  sudo systemctl daemon-reload
  sudo systemctl enable --now contextindex.service
Then: systemctl status contextindex.service; journalctl -u contextindex.service -f (the log shows the one-time setup token of a new installation).
```

Δώστε την `--web` με μια σταθερή διαδρομή, για παράδειγμα τον σύνδεσμο `current` της [προτεινόμενης διάταξης](../administration/running-as-a-service.md#linux-systemd):
χωρίς αυτήν, η μονάδα παραπέμπει στον φάκελο της συγκεκριμένης έκδοσης από τον οποίο εκτελείται το CLI και μια ενημέρωση θα απαιτούσε νέα μονάδα.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#linux-install}

1. **Ο χρήστης της υπηρεσίας** `contextindex` (ή εκείνος της `--user`) δημιουργείται αν δεν υπάρχει: ένας χρήστης συστήματος με δική του ομάδα, χωρίς κέλυφος σύνδεσης
   και με τον κατάλογο δεδομένων ως προσωπικό κατάλογο (`useradd --system`).
2. **Πρόσβαση στη GPU:** ο χρήστης προστίθεται στην ομάδα `render` (σε συστήματα όπου δεν υπάρχει: `video`), στην οποία ανήκουν οι κόμβοι απόδοσης της GPU που
   χρησιμοποιεί το υποσύστημα Vulkan της Συνομιλίας AI.
3. **Ο κατάλογος δεδομένων** (`--data`, προεπιλογή `/var/lib/contextindex`) δημιουργείται με δικαιώματα `0700` για τον χρήστη της υπηρεσίας. Οι γονικοί φάκελοι
   ενός καταλόγου δεδομένων μέσα στον προσωπικό κατάλογο υπάρχοντος χρήστη δημιουργούνται για αυτόν τον χρήστη.
4. **Η μονάδα** `/etc/systemd/system/contextindex.service` γράφεται με βάση το δείγμα μονάδας του αρχείου διανομής έκδοσης
   (`contrib/systemd/contextindex.service`), με τον web host, τον χρήστη, την ομάδα και τον κατάλογο δεδομένων αυτής της εγκατάστασης. Για κατάλογο δεδομένων
   διαφορετικό από τον `/var/lib/contextindex`, το `ReadWritePaths=` της μονάδας τον προσδιορίζει, ώστε να παραμένει εγγράψιμος παρά το `ProtectHome=read-only`.
5. `systemctl daemon-reload` και `systemctl enable --now contextindex.service` (με `--no-start`: μόνο `enable`). Κάθε εντολή
   εμφανίζεται με ένα `+` στην αρχή.

```text
Installed and started contextindex.service as user 'contextindex' with the data directory /var/lib/contextindex.
Log: journalctl -u contextindex.service -f. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Η εντολή σταματά όταν το systemd δεν εκτελείται (<span class="ci-msg">error: systemd is not running on this machine. Run the web host
directly or under your init system (docs/DEPLOYMENT.md).</span>), όταν η μονάδα υπάρχει ήδη (<span class="ci-msg">error:
/etc/systemd/system/contextindex.service already exists. Remove the service first: contextindex service uninstall</span>) και όταν αποτυγχάνει ένα
βήμα `systemctl` (αναφέρει το βήμα και τον κωδικό εξόδου του και προτείνει τις `systemctl status` και `journalctl -xeu`). Εμφανίζει προειδοποίηση όταν ο
web host βρίσκεται κάτω από το `/home` ή το `/root`, όπου ο χρήστης της υπηρεσίας ενδέχεται να μην μπορεί να τον διαβάσει.

### uninstall {#linux-uninstall}

Ως root: `systemctl disable --now contextindex.service`, `rm -f /etc/systemd/system/contextindex.service` και
`systemctl daemon-reload`. **Ο χρήστης της υπηρεσίας και ο κατάλογος
δεδομένων διατηρούνται** (αφαιρέστε τους με `userdel` και `rm -r` όταν δεν τους χρειάζεστε πλέον). Χωρίς δικαιώματα root, εμφανίζει τις εντολές για
`sudo`.

### status {#linux-status}

```text
Service contextindex.service: active (running)
  enabled:        enabled
  unit file:      /etc/systemd/system/contextindex.service
  user:           contextindex
  main process:   48213 (last exit status 0, restarts 0)
  data directory: /var/lib/contextindex
  log:            journalctl -u contextindex.service
```

Η `status` δεν χρειάζεται δικαιώματα root.

## macOS (launchd) {#macos}

Η εντολή απαιτεί δικαιώματα **root**: εκτελέστε την με `sudo`. Χωρίς δικαιώματα root, οι `install` και `uninstall` σταματούν με
<span class="ci-msg">error: Installing a launchd daemon needs root. Run: sudo contextindex service install (with the same options).</span>
(ή <span class="ci-msg">Removing a launchd daemon needs root. …</span>) και δεν γράφουν τίποτα. Αποσυμπιέστε το αρχείο διανομής έκδοσης κάτω από το
`/opt/contextindex` και δώστε την `--web` με τον σύνδεσμο `current` της [προτεινόμενης διάταξης](../administration/running-as-a-service.md#macos-launchd):
ο χρήστης της υπηρεσίας δεν μπορεί να διαβάσει φακέλους μέσα στον προσωπικό σας φάκελο και η εντολή εμφανίζει προειδοποίηση όταν ο web host βρίσκεται κάτω από το `/Users`.

```bash
sudo /opt/contextindex/current/cli/contextindex service install --web /opt/contextindex/current/web/ContextIndex.Web
contextindex service status
sudo /opt/contextindex/current/cli/contextindex service uninstall
```

### install {#macos-install}

1. **Ο χρήστης της υπηρεσίας** `_contextindex` (ή εκείνος της `--user`) δημιουργείται με το `dscl` αν δεν υπάρχει: ένας κρυφός χρήστης συστήματος με ομάδα
   του ίδιου ονόματος και του ίδιου αναγνωριστικού (το μεγαλύτερο ελεύθερο αναγνωριστικό κάτω από το 500), χωρίς κέλυφος σύνδεσης (`/usr/bin/false`), χωρίς
   κωδικό πρόσβασης και με τον κατάλογο δεδομένων ως προσωπικό κατάλογο.
2. **Ο κατάλογος δεδομένων** (`--data`, προεπιλογή `/Library/Application Support/ContextIndex`) δημιουργείται με δικαιώματα `0700` για τον χρήστη της υπηρεσίας. Οι
   γονικοί φάκελοι ενός καταλόγου δεδομένων μέσα στον προσωπικό κατάλογο υπάρχοντος χρήστη δημιουργούνται για αυτόν τον χρήστη.
3. **Το αρχείο καταγραφής** `/Library/Logs/ContextIndex/contextindex.log` δημιουργείται μόνο για τον χρήστη της υπηρεσίας (δικαιώματα `0600`) σε φάκελο που ανήκει
   στον root. Λαμβάνει την έξοδο κονσόλας του διακομιστή, συμπεριλαμβανομένου του token ρύθμισης μίας χρήσης μιας νέας εγκατάστασης.
4. **Ο δαίμονας** `/Library/LaunchDaemons/local.contextindex.plist` γράφεται με βάση το δείγμα του αρχείου διανομής έκδοσης
   (`contrib/launchd/local.contextindex.plist`), με τον web host, τον χρήστη, την ομάδα, τον κατάλογο δεδομένων και το αρχείο καταγραφής αυτής της εγκατάστασης.
5. `launchctl enable system/local.contextindex` και `launchctl bootstrap system /Library/LaunchDaemons/local.contextindex.plist`, το οποίο
   τον εκκινεί (με `--no-start`: μόνο `enable`· ο δαίμονας εκκινείται τότε στην επόμενη εκκίνηση του συστήματος). Κάθε εντολή εμφανίζεται με ένα `+` στην αρχή.

```text
Installed and started the launchd daemon local.contextindex as user '_contextindex' with the data directory /Library/Application Support/ContextIndex.
Log: sudo tail -f /Library/Logs/ContextIndex/contextindex.log. Open http://127.0.0.1:5184 (default address) to complete the first-run setup of a new installation.
```

Η εντολή σταματά όταν η λίστα ιδιοτήτων υπάρχει ήδη (<span class="ci-msg">error: /Library/LaunchDaemons/local.contextindex.plist
already exists. Remove the service first: contextindex service uninstall</span>) και όταν αποτυγχάνει ένα βήμα (αναφέρει το βήμα και τον κωδικό
εξόδου του και προτείνει την `launchctl print system/local.contextindex` και το αρχείο καταγραφής).

### uninstall {#macos-uninstall}

`launchctl bootout system/local.contextindex` (σταματά τον δαίμονα ομαλά και περιμένει τον τερματισμό του) και
`rm -f /Library/LaunchDaemons/local.contextindex.plist`. **Ο χρήστης της υπηρεσίας, ο κατάλογος δεδομένων και το αρχείο καταγραφής διατηρούνται** (αφαιρέστε τα με
`dscl . -delete /Users/_contextindex`, `dscl . -delete /Groups/_contextindex` και `rm -r` όταν δεν τα χρειάζεστε πλέον).

### status {#macos-status}

```text
Service local.contextindex: running
  property list:  /Library/LaunchDaemons/local.contextindex.plist
  user:           _contextindex
  executable:     /opt/contextindex/current/web/ContextIndex.Web
  main process:   48213 (last exit code (never exited))
  data directory: /Library/Application Support/ContextIndex
  log:            /Library/Logs/ContextIndex/contextindex.log
```

Η `status` δεν χρειάζεται δικαιώματα root. Ένας δαίμονας που είναι εγκατεστημένος αλλά δεν έχει φορτωθεί (μετά από `--no-start`) εμφανίζει `not loaded`.

## Ποια εγκατάσταση εξυπηρετεί η υπηρεσία {#which-installation}

Η υπηρεσία δεν χρησιμοποιεί ποτέ τον κατάλογο δεδομένων του **δικού σας** λογαριασμού χρήστη. Η `install` αναφέρει τι θα βρει η υπηρεσία στον κατάλογο δεδομένων της:

- <span class="ci-msg">The data directory … already contains a ContextIndex installation; the service serves it.</span> Στα Windows
  προσθέτει ότι η κλειδοθήκη αυτού του φακέλου είναι κρυπτογραφημένη με DPAPI για τον λογαριασμό που τη δημιούργησε: αν αυτός δεν είναι ο λογαριασμός της υπηρεσίας,
  οι χρήστες συνδέονται ξανά και οι αποθηκευμένοι κωδικοί πρόσβασης των συνδέσεων βάσεων δεδομένων πρέπει να καταχωριστούν ξανά.
- <span class="ci-msg">The service uses the data directory …. It contains no installation yet: the first start creates a new one with
  its own first-run setup.</span> Όταν ο δικός σας λογαριασμός έχει εγκατάσταση στον προεπιλεγμένο κατάλογο δεδομένων του, η επόμενη γραμμή το αναφέρει:
  <span class="ci-msg">Your user account's installation in … is NOT used by the service.</span>

Για να εξυπηρετείται η εγκατάσταση που δημιουργήσατε διαδραστικά, εκτελέστε την υπηρεσία με τον δικό σας λογαριασμό και τον δικό σας κατάλογο δεδομένων ή μετακινήστε την
εγκατάσταση: [Υπάρχουσα εγκατάσταση](../administration/running-as-a-service.md#existing-installation).

## Κωδικοί εξόδου {#exit-codes}

| Κωδικός | `install`, `uninstall` | `status` |
|---|---|---|
| `0` | Ολοκληρώθηκε (επίσης: δεν υπάρχει τίποτα προς αφαίρεση) | Η υπηρεσία εκτελείται (systemd: `active`· launchd: `running`) |
| `2` | Μια γραμμή `error:` αναφέρει την αιτία: δεν υπάρχουν δικαιώματα διαχειριστή ή root (macOS), η υπηρεσία υπάρχει, ο web host δεν βρέθηκε, το systemd δεν εκτελείται, ένα βήμα απέτυχε | Δεν ήταν δυνατή η ανάγνωση της κατάστασης |
| `3` | – | Εγκατεστημένη, αλλά δεν εκτελείται |
| `4` | – | Δεν έχει εγκατασταθεί |

Οι κωδικοί της `status` ακολουθούν την `systemctl status` και τη σύμβαση LSB, ώστε τα σενάρια εντολών να μπορούν να τους ελέγχουν απευθείας.

## Σχετικές σελίδες {#related-pages}

- [Εκτέλεση ως υπηρεσία](../administration/running-as-a-service.md): η ενοποίηση με τον διαχειριστή υπηρεσιών, οι κανόνες του καταλόγου δεδομένων, η
  μονάδα systemd και η ενίσχυση της ασφάλειάς της, η πρόσβαση στη GPU και ο δαίμονας launchd.
- [Ο κατάλογος δεδομένων](../administration/data-directory.md).
- Εγκατάσταση σε [Windows](../installation/windows.md), [Linux](../installation/linux.md) και [macOS](../installation/macos.md).
- [Αναφορά CLI](./index.md).
