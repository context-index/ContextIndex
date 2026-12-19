---
title: "Πακέτα του πράκτορα πελάτη για macOS και Linux"
description: "Εγκαταστήστε τον πράκτορα πελάτη με το πακέτο macOS ή με τα πακέτα Debian και RPM, εκτελέστε τον στο παρασκήνιο για κάθε χρήστη και διαθέστε τον μέσω MDM (Jamf Pro, Intune) ή εργαλείου διαχείρισης στόλου υπολογιστών (Ansible)."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Εκτός από τα συμπιεσμένα αρχεία που περιγράφονται στο [Πράκτορας πελάτη](./client-agent), κάθε έκδοση περιλαμβάνει πακέτα
εγκατάστασης του πράκτορα πελάτη για macOS και Linux. Εγκαθιστούν τον πράκτορα για κάθε χρήστη του υπολογιστή, τον εκκινούν στο
παρασκήνιο στη συνεδρία κάθε χρήστη και διαβάζουν μια **διαμόρφωση υπολογιστή** που ορίζει το τμήμα IT μία φορά για όλους τους χρήστες.
Κάθε χρήστης εξακολουθεί να συνδέει τον υπολογιστή με τον δικό του λογαριασμό· τίποτα από όσα εγκαθιστά ένα πακέτο δεν μπορεί να
διαβάσει τους φακέλους άλλου χρήστη.

| Πλατφόρμα | Πακέτο | Εγκαθιστά |
|---|---|---|
| macOS (Apple silicon· Intel: `osx-x64`) | `contextindex-agent-<version>-osx-arm64.pkg`, `…-osx-x64.pkg` | `/usr/local/contextindex-agent/`, την εντολή `/usr/local/bin/contextindex-agent`, το LaunchAgent `/Library/LaunchAgents/local.contextindex.agent.plist` |
| Debian, Ubuntu (x64, ARM64) | `contextindex-agent-<version>-linux-x64.deb`, `…-linux-arm64.deb` | `/usr/bin/contextindex-agent`, τη μονάδα χρήστη systemd `contextindex-agent.service`, `/etc/contextindex-agent/agent.json` |
| Fedora, RHEL, AlmaLinux, Rocky Linux (x64, ARM64) | `contextindex-agent-<version>-linux-x64.rpm`, `…-linux-arm64.rpm` | τα ίδια με το πακέτο Debian |

Ελέγξτε πρώτα τη λήψη με το `SHA256SUMS.txt` της έκδοσης ([Επαλήθευση λήψης](./verify-download)). Η εγκατάσταση των πακέτων απαιτεί
δικαιώματα διαχειριστή· ο ίδιος ο πράκτορας εκτελείται πάντα ως ο συνδεδεμένος χρήστης, ποτέ ως root.

## macOS {#macos}

Σε Mac με Intel, χρησιμοποιήστε το `contextindex-agent-<version>-osx-x64.pkg`· όλα τα υπόλοιπα είναι ίδια.

```bash
sudo installer -pkg contextindex-agent-<version>-osx-arm64.pkg -target /
contextindex-agent --version
```

Το πακέτο δεν είναι υπογεγραμμένο με Apple Developer ID και το εκτελέσιμο αρχείο είναι υπογεγραμμένο ad hoc. Το `sudo installer`, ένα
MDM και οι λήψεις με `curl` το εγκαθιστούν χωρίς ερώτηση. Ένα πακέτο που κατεβάσατε με πρόγραμμα περιήγησης και ανοίγετε στο Finder
αποκλείεται από το Gatekeeper την πρώτη φορά: ανοίξτε το με δεξί κλικ > **Άνοιγμα** ή αφαιρέστε πρώτα τη σήμανση καραντίνας με
`xattr -d com.apple.quarantine contextindex-agent-<version>-osx-arm64.pkg` ([macOS Gatekeeper](./verify-download#macos-gatekeeper)).

Μετά την εγκατάσταση ο πράκτορας εκτελείται στη συνεδρία κάθε χρήστη (ξεκινά κατά τη σύνδεση και αμέσως για τους χρήστες που είναι
συνδεδεμένοι κατά την εγκατάσταση). Μέχρι ένας χρήστης να συνδέσει τον υπολογιστή, ο πράκτορας περιμένει την εγγραφή. Στη συνέχεια
κάθε χρήστης εκτελεί μία φορά:

```bash
contextindex-agent enroll https://contextindex.example.org     # ζητά τον κωδικό εγγραφής από τον πίνακα ελέγχου
contextindex-agent add ~/src/my-app
```

**Αρχείο ρυθμίσεων δίπλα στο πακέτο.** Όταν ένα αρχείο με όνομα `contextindex-agent.json` βρίσκεται στον ίδιο φάκελο με το πακέτο, η
εγκατάσταση μεταφέρει τις ρυθμίσεις του στη διαμόρφωση υπολογιστή. Χρησιμοποιεί τη μορφή του `agent.json` (δείτε
[Ρυθμίσεις](#settings))· ένα προαιρετικό `enrollmentCode` συνδέει τον υπολογιστή για τον χρήστη που είναι συνδεδεμένος στην οθόνη κατά
την εγκατάσταση και δεν γράφεται ποτέ σε αρχείο. Ένας κωδικός λειτουργεί μία φορά και μόνο για τον λογαριασμό για τον οποίο
δημιουργήθηκε, οπότε χρησιμοποιήστε τον για έναν μόνο υπολογιστή, ποτέ σε αρχείο που μοιράζετε σε περισσότερα άτομα:

```json
{ "server": "https://contextindex.example.org", "enrollmentCode": "XXXX-XXXX-XXXX" }
```

**Απεγκατάσταση.** Αν η συσκευή πρέπει επίσης να εξαφανιστεί από τον διακομιστή, εκτελέστε πρώτα `contextindex-agent logout` ως κάθε
χρήστης (ή ανακαλέστε τη συσκευή αργότερα στον πίνακα ελέγχου) και στη συνέχεια:

```bash
sudo /usr/local/contextindex-agent/uninstall.sh                                  # διατηρεί τη διαμόρφωση υπολογιστή
sudo /usr/local/contextindex-agent/uninstall.sh --remove-machine-configuration   # τη διαγράφει επίσης
```

Το σενάριο απεγκατάστασης δεν διαγράφει ποτέ τα δεδομένα ενός χρήστη: η εγγραφή, η κατάσταση και τα αρχεία καταγραφής παραμένουν στον
αρχικό φάκελο κάθε χρήστη (οι διαδρομές βρίσκονται στο [Πράκτορας πελάτη](./client-agent#settings)).

## Debian και Ubuntu {#debian}

```bash
sudo apt install ./contextindex-agent-<version>-linux-x64.deb
contextindex-agent --version
```

## Fedora, RHEL και συμβατές διανομές {#rpm}

```bash
sudo dnf install ./contextindex-agent-<version>-linux-x64.rpm
contextindex-agent --version
```

### Τι κάνουν τα πακέτα Linux {#linux-background}

- Η μονάδα χρήστη systemd `contextindex-agent.service` (στο `/usr/lib/systemd/user`) **ενεργοποιείται για κάθε χρήστη** κατά την
  πρώτη εγκατάσταση (`systemctl --global enable`). Ξεκινά στην επόμενη σύνδεση κάθε χρήστη και αμέσως για τους χρήστες που είναι
  συνδεδεμένοι κατά την εγκατάσταση. Εκτελείται με τα δικαιώματα του χρήστη και γράφει το αρχείο καταγραφής του στο journal και στο
  `~/.local/state/contextindex-agent/logs`.
- Για να μην ξεκινά ο πράκτορας για όλους, εκτελέστε `sudo systemctl --global disable contextindex-agent.service`· οι αναβαθμίσεις
  διατηρούν αυτή την απόφαση. Ένας μεμονωμένος χρήστης τον απενεργοποιεί με `systemctl --user disable --now contextindex-agent.service`.
- Ο πράκτορας συγχρονίζει και ενώ ένας χρήστης είναι αποσυνδεδεμένος μόνο με ενεργοποιημένο το lingering
  (`sudo loginctl enable-linger <user>`).
- Το `/etc/contextindex-agent/agent.json` είναι αρχείο διαμόρφωσης του πακέτου: οι αναβαθμίσεις δεν αντικαθιστούν ποτέ τις αλλαγές σας.
- Οι αναβαθμίσεις επανεκκινούν τους πράκτορες που εκτελούνται με το νέο εκτελέσιμο αρχείο. Η αφαίρεση του πακέτου (`apt remove`,
  `dnf remove`) τους σταματά και αφαιρεί το εκτελέσιμο αρχείο και τη μονάδα· το `apt purge` διαγράφει επίσης το `/etc/contextindex-agent`.
  Κανένα βήμα του πακέτου δεν αγγίζει τα δεδομένα ενός χρήστη.

## Το εικονίδιο σε Linux και macOS {#tray-icon}

Τα πακέτα προσθέτουν την καταχώρηση αυτόματης εκκίνησης XDG `/etc/xdg/autostart/contextindex-agent-tray.desktop`, ώστε το
[εικονίδιο](./client-agent#tray-icon) να εμφανίζεται στην επόμενη σύνδεση στην επιφάνεια εργασίας· το `autostart install` γράφει την ίδια
καταχώρηση για το εγκατεστημένο εκτελέσιμο. Ένας χρήστης το απενεργοποιεί με ένα αρχείο με το ίδιο όνομα στο `~/.config/autostart/` που
περιέχει `Hidden=true`. Το εικονίδιο χρειάζεται GTK 3 και `libayatana-appindicator3` (ή `libappindicator3`)· το GNOME το εμφανίζει
μόνο με επέκταση AppIndicator. Χωρίς αυτά, και σε διακομιστές, ο πράκτορας λειτουργεί όπως πριν και το `contextindex-agent tray` λέει
γιατί δεν υπάρχει εικονίδιο. Στο macOS η εκκίνηση του πράκτορα στο παρασκήνιο εμφανίζει το εικονίδιο στη γραμμή μενού.

## Ρυθμίσεις για κάθε χρήστη {#settings}

Η διαμόρφωση υπολογιστή περιέχει τις ρυθμίσεις που αποφασίζει το τμήμα IT για όλους τους χρήστες· η μορφή είναι εκείνη του `agent.json`:

```json
{
  "server": "https://contextindex.example.org",
  "proxy": "http://proxy.example.org:8080",
  "tls": { "extraRootCertificate": "/etc/ssl/certs/company-root-ca.pem" },
  "extraExcludePatterns": ["*.log", "tmp/"],
  "locked": true
}
```

| Ρύθμιση | Σημασία |
|---|---|
| `server` | Η διεύθυνση του διακομιστή που χρησιμοποιεί το `enroll` όταν ο χρήστης δεν δίνει καμία. |
| `deviceName` | Το όνομα συσκευής που εμφανίζεται στον πίνακα ελέγχου (προεπιλογή: το όνομα του υπολογιστή). |
| `proxy` | Ένας ρητά ορισμένος διακομιστής μεσολάβησης αντί για τον διακομιστή μεσολάβησης του συστήματος. |
| `tls.extraRootCertificate` | Ένα πιστοποιητικό ρίζας που θεωρείται αξιόπιστο επιπλέον εκείνων του συστήματος (διακομιστής μεσολάβησης που επιθεωρεί το TLS, ιδιωτική αρχή πιστοποίησης). |
| `extraExcludePatterns` | Μοτίβα που εξαιρούνται επιπλέον των κανόνων του διακομιστή (ο πράκτορας μπορεί μόνο να είναι αυστηρότερος από τον διακομιστή). |
| `debounceSeconds`, `rescanMinutes`, `heartbeatMinutes` | Ο χρονισμός του συγχρονισμού στο παρασκήνιο. |
| `locked` | `true`: αυτές οι ρυθμίσεις υπερισχύουν των ρυθμίσεων των ίδιων των χρηστών, του περιβάλλοντος και των επιλογών γραμμής εντολών. |

Το αρχείο είναι το `/Library/Application Support/ContextIndex Agent/agent.json` σε macOS και το `/etc/contextindex-agent/agent.json`
σε Linux. Κάθε χρήστης μπορεί να το διαβάσει, επομένως δεν πρέπει να περιέχει μυστικά (ούτε κωδικούς εγγραφής ούτε κωδικούς πρόσβασης
διακομιστή μεσολάβησης). Γράψτε το με το εργαλείο ανάπτυξής σας ή με
`sudo contextindex-agent configure --scope machine --server https://contextindex.example.org`. Το `contextindex-agent configure`
δείχνει σε κάθε χρήστη ποια τιμή υπερισχύει και από πού προέρχεται.

## Διάθεση μέσω MDM (macOS) {#mdm}

1. **Πακέτο.** Ανεβάστε το `contextindex-agent-<version>-osx-arm64.pkg` στο MDM σας ως πακέτο εγκατάστασης: στο Jamf Pro ως πακέτο
   σε μια πολιτική, στο Microsoft Intune ως εφαρμογή macOS (PKG), στο Kandji ή στο Mosyle ως προσαρμοσμένη εφαρμογή. Οι εγκαταστάσεις
   μέσω MDM δεν αποκλείονται από το Gatekeeper.
2. **Ρυθμίσεις.** Αναπτύξτε ένα προφίλ διαμόρφωσης για τον τομέα προτιμήσεων `com.contextindex.agent`. Το αποθετήριο περιέχει ένα δείγμα:
   [`contrib/mdm/com.contextindex.agent.mobileconfig`](https://github.com/context-index/ContextIndex/blob/main/contrib/mdm/com.contextindex.agent.mobileconfig)
   (ορίστε τη διεύθυνση του διακομιστή σας και νέες τιμές `PayloadUUID` με `uuidgen`). Στο Jamf Pro μπορείτε, αντί γι' αυτό, να
   ανεβάσετε μόνο τις ρυθμίσεις στην ενότητα **Application & Custom Settings** και στο Intune ως **Preference file** για τον τομέα
   `com.contextindex.agent`. Τα κλειδιά είναι εκείνα του παραπάνω πίνακα. Οι ρυθμίσεις ενός προφίλ επιβάλλονται: υπερισχύουν κάθε άλλης
   πηγής, όπως μια κλειδωμένη διαμόρφωση υπολογιστή.
3. **Εγγραφή.** Κάθε χρήστης συνδέει τον υπολογιστή μία φορά με `contextindex-agent enroll` και έναν κωδικό από τον πίνακα ελέγχου
   (<span class="ci-ui" data-key="NavClientAgent">Πράκτορας πελάτη</span>)· η διεύθυνση του διακομιστή προέρχεται από το προφίλ. Ένας
   κωδικός εγγραφής ανήκει σε έναν χρήστη και λειτουργεί μία φορά, οπότε μην τον τοποθετείτε ποτέ σε προφίλ ή σε κοινόχρηστο αρχείο
   ρυθμίσεων.

**Άδειες απορρήτου.** Οι φάκελοι στην Επιφάνεια εργασίας, στα Έγγραφα και στις Λήψεις προστατεύονται από το macOS: ο πράκτορας ενδέχεται
να χρειαστεί την άδεια του χρήστη και, επειδή είναι υπογεγραμμένος ad hoc, ένα προφίλ απορρήτου (PPPC) δεν μπορεί να τον επιτρέψει εκ
των προτέρων, ενώ το macOS ενδέχεται να ρωτήσει ξανά μετά από μια ενημέρωση. Συνιστάται οι συγχρονισμένοι φάκελοι να βρίσκονται αλλού,
για παράδειγμα στο `~/src` ή στο `~/Projects`.

## Διάθεση με εργαλείο διαχείρισης στόλου (Linux) {#fleet}

Εγκαταστήστε το πακέτο από το δικό σας αποθετήριο ή κοινόχρηστο φάκελο αρχείων, γράψτε τη διαμόρφωση υπολογιστή και αφήστε την εγγραφή
σε κάθε χρήστη. Ένα παράδειγμα Ansible:

```yaml
- name: Πράκτορας πελάτη ContextIndex
  hosts: workstations
  become: true
  tasks:
    - name: Πακέτο (Debian και Ubuntu· για το RPM χρησιμοποιήστε ansible.builtin.dnf)
      ansible.builtin.apt:
        deb: "https://files.example.org/contextindex/contextindex-agent-{{ version }}-linux-x64.deb"
    - name: Διαμόρφωση υπολογιστή για κάθε χρήστη
      ansible.builtin.copy:
        dest: /etc/contextindex-agent/agent.json
        mode: "0644"
        content: |
          { "server": "https://contextindex.example.org", "locked": true }
```

Τα Puppet, Salt ή Chef κάνουν το ίδιο: τον πόρο του πακέτου και στη συνέχεια το αρχείο `/etc/contextindex-agent/agent.json`. Στις
εικόνες που δημιουργούνται χωρίς systemd σε λειτουργία η μονάδα ενεργοποιείται επίσης· ξεκινά με την πρώτη σύνδεση.

## Αντιμετώπιση προβλημάτων {#troubleshooting}

| Σύμπτωμα | Τι να κάνετε |
|---|---|
| macOS: *Δεν ήταν δυνατό το άνοιγμα του «contextindex-agent-….pkg»* | Ανοίξτε το πακέτο με δεξί κλικ > **Άνοιγμα** ή αφαιρέστε τη σήμανση καραντίνας με `xattr` (δείτε [macOS](#macos)). |
| macOS: το αρχείο ρυθμίσεων δεν ελήφθη υπόψη | Πρέπει να ονομάζεται ακριβώς `contextindex-agent.json` και να βρίσκεται δίπλα στο πακέτο. Το αρχείο καταγραφής του προγράμματος εγκατάστασης αναφέρει την αιτία: `grep contextindex-agent /var/log/install.log`. |
| Ο πράκτορας δεν εκτελείται στο παρασκήνιο | macOS: `launchctl print gui/$(id -u)/local.contextindex.agent`. Linux: `systemctl --user status contextindex-agent.service` και `systemctl --global is-enabled contextindex-agent.service`. |
| Μια ρύθμιση δεν έχει αποτέλεσμα | Το `contextindex-agent configure` εμφανίζει κάθε τιμή με την προέλευσή της: μια κλειδωμένη διαμόρφωση υπολογιστή ή ένα προφίλ MDM υπερισχύει των ρυθμίσεων του ίδιου του χρήστη. |
| Η συσκευή εξακολουθεί να εμφανίζεται μετά την απεγκατάσταση | Η αφαίρεση του πακέτου διατηρεί την εγγραφή στον διακομιστή. Ανακαλέστε τη συσκευή στον πίνακα ελέγχου ή εκτελέστε `contextindex-agent logout` πριν από την απεγκατάσταση. |
