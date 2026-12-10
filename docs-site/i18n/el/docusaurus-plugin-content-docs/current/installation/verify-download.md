---
title: "Επαλήθευση λήψης"
description: "Ελέγξτε ότι ένα αρχείο λήψης του ContextIndex είναι ακριβώς το αρχείο που δημιούργησε η διαδικασία έκδοσης: το άθροισμα ελέγχου SHA-256, την υπογραφή χωρίς κλειδί του SHA256SUMS.txt, την προέλευση του build, την υπογραφή της εικόνας Docker και τις προειδοποιήσεις των SmartScreen και Gatekeeper."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Κάθε έκδοση του ContextIndex στο [GitHub](https://github.com/context-index/ContextIndex/releases) συνοδεύεται από όσα χρειάζεστε για να ελέγξετε ότι ένα
αρχείο είναι ακριβώς αυτό που δημιούργησε η διαδικασία έκδοσης του έργου:

| Αρχείο / έλεγχος | Τι αποδεικνύει |
|---|---|
| `SHA256SUMS.txt` | Το άθροισμα ελέγχου SHA-256 κάθε αρχείου της έκδοσης (αρχεία αρχειοθέτησης, πακέτα εγκατάστασης `.msi`, `.pkg`, `.deb` και `.rpm`, πακέτα `.nupkg`, SBOM). |
| `SHA256SUMS.txt.sigstore.json` | Μια υπογραφή [Sigstore](https://www.sigstore.dev/) χωρίς κλειδί για το `SHA256SUMS.txt`, η οποία δημιουργήθηκε από τη διαδικασία έκδοσης του `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | Η προσωπική υπογραφή του κατόχου για το `SHA256SUMS.txt` με το κλειδί υπογραφής εκδόσεων του έργου, που προστίθεται εκτός σύνδεσης μετά τη δημοσίευση της έκδοσης. Η διαδικασία έκδοσης δεν έχει ποτέ αυτό το κλειδί. |
| Προέλευση του build (`gh attestation verify`) | Ποιο αποθετήριο, ποια ροή εργασίας και ποιο commit δημιούργησαν κάθε αρχείο. |
| Υπογραφή εικόνας κοντέινερ (`cosign verify`) | Η εικόνα `ghcr.io/context-index/contextindex` μεταφορτώθηκε και υπογράφηκε από την ίδια διαδικασία, βάσει της σύνοψης κατακερματισμού της. |

Τα προγράμματα του ContextIndex **δεν είναι υπογεγραμμένα με επί πληρωμή πιστοποιητικό υπογραφής κώδικα** (δεν διαθέτουν υπογραφή Windows Authenticode, Apple Developer ID
ή επικύρωση από την Apple). Πρόκειται για συνειδητή επιλογή για ένα δωρεάν προϊόν· το πρόγραμμα λειτουργεί με τον ίδιο τρόπο σε κάθε περίπτωση. Το ορατό αποτέλεσμα είναι μια
προειδοποίηση από το Windows SmartScreen ή το macOS Gatekeeper την πρώτη φορά που εκκινείτε ένα πρόγραμμα από ένα αρχείο αρχειοθέτησης που έχετε λάβει
([παρακάτω](#windows-smartscreen)). Οι έλεγχοι αυτής της σελίδας αντικαθιστούν την εμπιστοσύνη που θα σας παρείχε ένα πιστοποιητικό.

Οι εντολές χρησιμοποιούν ως παράδειγμα την έκδοση `0.9.0`· χρησιμοποιήστε την έκδοση που λάβατε.

## 1. Λήψη μόνο από τη σελίδα εκδόσεων {#download}

Πραγματοποιήστε λήψη των αρχείων από το `https://github.com/context-index/ContextIndex/releases`, μαζί με το `SHA256SUMS.txt` (και, για το βήμα 3,
το `SHA256SUMS.txt.sigstore.json`), στον ίδιο φάκελο. Μη χρησιμοποιείτε αντίγραφα από άλλους ιστότοπους ή κατοπτρικούς διακομιστές.

## 2. Έλεγχος του αθροίσματος ελέγχου {#checksum}

Το άθροισμα ελέγχου δείχνει ότι το αρχείο δεν τροποποιήθηκε ούτε υπέστη αλλοίωση μετά τη δημιουργία της έκδοσης. Το `SHA256SUMS.txt` περιέχει μία γραμμή ανά αρχείο:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 ή 7), στον φάκελο λήψης:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Μόνο ένα αρχείο:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Τερματικό), στον φάκελο λήψης:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, στον φάκελο λήψης (ελέγχει κάθε αρχείο που λάβατε και παραλείπει όσα δεν λάβατε):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

Οποιοδήποτε αποτέλεσμα εκτός από `OK` (ή το `MISMATCH` στο PowerShell) σημαίνει: διαγράψτε το αρχείο και πραγματοποιήστε ξανά λήψη του από τη σελίδα εκδόσεων. Αν εξακολουθεί
να μην αντιστοιχεί, μην το χρησιμοποιήσετε και [αναφέρετε το πρόβλημα](../developer-guide/contributing#reporting-vulnerabilities).

## 3. Έλεγχος της υπογραφής του SHA256SUMS.txt (συνιστάται) {#signature}

Ένα άθροισμα ελέγχου από μόνο του αποδεικνύει μόνο ότι το αρχείο αντιστοιχεί στο `SHA256SUMS.txt`. Η υπογραφή αποδεικνύει ότι το ίδιο το `SHA256SUMS.txt` δημιουργήθηκε από τη
διαδικασία έκδοσης του αποθετηρίου, επομένως οι δύο έλεγχοι μαζί καλύπτουν κάθε αρχείο της έκδοσης. Η υπογραφή είναι *χωρίς κλειδί*: δημιουργήθηκε με ένα
πιστοποιητικό μικρής διάρκειας ισχύος που εκδόθηκε για την εκτέλεση της ροής εργασίας GitHub Actions και έχει καταχωριστεί στο δημόσιο αρχείο καταγραφής διαφάνειας του Sigstore
([Rekor](https://search.sigstore.dev/)). Δεν υπάρχει κλειδί του έργου που χρειάζεται να λάβετε ή να εμπιστευτείτε.

Εγκαταστήστε το [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 ή νεότερο (για παράδειγμα με το `brew install cosign` ή με το
δυαδικό αρχείο για την πλατφόρμα σας από τις [εκδόσεις του cosign](https://github.com/sigstore/cosign/releases)) και, στη συνέχεια, στον φάκελο λήψης:

```bash
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
# Verified OK
```

Windows PowerShell:

```powershell
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json `
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' `
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

Τι σημαίνει η ταυτότητα: μόνο η ροή εργασίας `.github/workflows/release.yml` του αποθετηρίου `context-index/ContextIndex`, η οποία εκκινήθηκε από τον κλάδο
`main`, από έναν κλάδο συντήρησης `release/X.Y` ή από μια ετικέτα προέκδοσης `vX.Y.Z-…`, με υπογραφή από το GitHub Actions (τον εκδότη OIDC). Μια
υπογραφή από οποιοδήποτε άλλο αποθετήριο, διακλάδωση αποθετηρίου, ροή εργασίας ή κλάδο αποτυγχάνει στον έλεγχο. Στη συνέχεια εκτελέστε το [βήμα 2](#checksum): ένα αρχείο που αντιστοιχεί σε ένα σωστά
υπογεγραμμένο `SHA256SUMS.txt` είναι το αρχείο που δημιούργησε η διαδικασία.

Προαιρετικά, με το [GitHub CLI](https://cli.github.com/): τα στοιχεία προέλευσης του build αναφέρουν το αποθετήριο, τη ροή εργασίας και το ακριβές commit:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Έλεγχος της υπογραφής του κατόχου {#owner-signature}

Το βήμα 3 αποδεικνύει ποια διαδικασία έκδοσης δημιούργησε την έκδοση. Επιπλέον, ο κάτοχος του έργου υπογράφει εκτός σύνδεσης το
`SHA256SUMS.txt` κάθε επίσημης έκδοσης με το δικό του κλειδί υπογραφής εκδόσεων του έργου, αφού δημοσιευτεί η έκδοση. Η διαδικασία
έκδοσης δεν έχει ποτέ αυτό το κλειδί, οπότε η υπογραφή αυτή παραμένει έγκυρη ακόμη κι αν γινόταν κατάχρηση της διαδικασίας ή ενός
λογαριασμού GitHub. Κατεβάστε το `SHA256SUMS.txt.sig` από τη σελίδα της έκδοσης στον ίδιο φάκελο. Αν μια έκδοση δεν έχει ακόμη
`SHA256SUMS.txt.sig`, ο κάτοχος δεν την έχει υπογράψει ακόμη: ελέγξτε ξανά αργότερα και μέχρι τότε βασιστείτε στα βήματα 2 και 3.

Το δημόσιο κλειδί (ECDSA P-256) υπάρχει επίσης στο αποθετήριο ως [`keys/release-signing.pub`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pub). Αποθηκεύστε το
ως `release-signing.pem`:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

Το αποτύπωμά του (SHA-256 του κλειδιού) πρέπει να είναι `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40`. Συγκρίνετέ το με μια δεύτερη πηγή (αυτή τη σελίδα και το αποθετήριο) προτού εμπιστευτείτε το κλειδί.

**Linux και macOS** (OpenSSL ή LibreSSL), στον φάκελο λήψης:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), στον φάκελο λήψης:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

Σε έναν κλώνο του αποθετηρίου, τα `scripts/release/verify-owner-signature.sh` (Linux, macOS) και
`scripts/release/verify-owner-signature.ps1` (Windows PowerShell 5.1 και 7) κάνουν και τους δύο ελέγχους με το κλειδί του αποθετηρίου,
για παράδειγμα `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

Το `Verification failure` (ή `False`) σημαίνει: μη χρησιμοποιήσετε τα αρχεία που αναφέρονται στο `SHA256SUMS.txt` και
[αναφέρετέ το](../developer-guide/contributing#reporting-vulnerabilities). Η μορφή, για άλλα εργαλεία: ECDSA P-256 πάνω στο SHA-256 του
`SHA256SUMS.txt`, με κωδικοποίηση DER.

## Windows SmartScreen {#windows-smartscreen}

Όταν εκκινείτε για πρώτη φορά το `web\ContextIndex.Web.exe` ή το `cli\contextindex.exe` από το αρχείο αρχειοθέτησης για Windows, τα Windows ενδέχεται να εμφανίσουν:

> **Τα Windows προστάτευσαν τον υπολογιστή σας**
> Το Microsoft Defender SmartScreen απέτρεψε την εκκίνηση μιας μη αναγνωρισμένης εφαρμογής. Η εκτέλεση αυτής της εφαρμογής ενδέχεται να θέσει τον υπολογιστή σας σε κίνδυνο.
> Εφαρμογή: ContextIndex.Web.exe · Εκδότης: Άγνωστος εκδότης

Αυτό συμβαίνει επειδή το πρόγραμμα δεν διαθέτει υπογραφή Authenticode και είναι νέο για το SmartScreen· δεν αποτελεί ένδειξη εντοπισμού κακόβουλου λογισμικού. Συνεχίστε μόνο
αν λάβατε το αρχείο αρχειοθέτησης από τη σελίδα εκδόσεων **και** ο έλεγχος του αθροίσματος ελέγχου του (και ιδανικά της υπογραφής) ήταν επιτυχής:

- επιλέξτε **Περισσότερες πληροφορίες** και στη συνέχεια **Εκτέλεση ούτως ή άλλως** (μία φορά ανά πρόγραμμα και έκδοση) ή
- κατά προτίμηση, πριν από την αποσυμπίεση: κάντε δεξί κλικ στο `.zip` → **Ιδιότητες** → επιλέξτε **Κατάργηση αποκλεισμού** → **Εντάξει** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). Τα αποσυμπιεσμένα αρχεία δεν φέρουν τότε τη σήμανση «λήψη από το διαδίκτυο» και το
  SmartScreen δεν ζητά επιβεβαίωση για κάθε πρόγραμμα.

Με ενεργοποιημένο τον **Έξυπνο έλεγχο εφαρμογών** (Windows 11), τα ανυπόγραφα προγράμματα ενδέχεται να αποκλειστούν χωρίς κουμπί *Εκτέλεση ούτως ή άλλως*. Χρησιμοποιήστε το
[εργαλείο .NET](#net-tool) ή την [εικόνα Docker](#docker-image)· η απενεργοποίηση του Έξυπνου ελέγχου εφαρμογών είναι μια απόφαση που αφορά ολόκληρο το σύστημα και
δεν συνιστάται μόνο για το ContextIndex.

## macOS Gatekeeper {#macos-gatekeeper}

Τα προγράμματα του αρχείου αρχειοθέτησης `osx-arm64` είναι υπογεγραμμένα ad hoc (όπως απαιτεί το Apple Silicon), αλλά δεν έχουν επικυρωθεί από την Apple. Όταν η λήψη του αρχείου αρχειοθέτησης
έγινε από πρόγραμμα περιήγησης, το macOS το επισημαίνει ως αρχείο σε καραντίνα και η εκκίνηση του `web/ContextIndex.Web` ή του `cli/contextindex` εμφανίζει ένα μήνυμα όπως:

> **Δεν έγινε άνοιγμα του «contextindex»** - Η Apple δεν μπόρεσε να επαληθεύσει ότι το «contextindex» δεν περιέχει κακόβουλο λογισμικό που μπορεί να βλάψει το Mac σας ή να θέσει σε κίνδυνο το
> απόρρητό σας. (Παλαιότερες εκδόσεις: *Δεν είναι δυνατό το άνοιγμα του «contextindex», επειδή δεν είναι δυνατή η επαλήθευση του δημιουργού του.*)

Συνεχίστε μόνο αφού ο έλεγχος του αθροίσματος ελέγχου (και ιδανικά της υπογραφής) είναι επιτυχής. Αφαιρέστε μία φορά τη σήμανση καραντίνας από τον αποσυμπιεσμένο φάκελο:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

Εναλλακτικά, μετά την πρώτη αποκλεισμένη εκκίνηση: **Ρυθμίσεις συστήματος → Απόρρητο και ασφάλεια → Άνοιγμα οπωσδήποτε** (macOS 15 και νεότερες εκδόσεις· στις παλαιότερες
εκδόσεις κάντε δεξί κλικ στο πρόγραμμα → **Άνοιγμα**). Το αρχείο αρχειοθέτησης περιέχει πολλές εγγενείς βιβλιοθήκες, επομένως η εντολή `xattr` είναι ο πρακτικός τρόπος.
Τα αρχεία που λαμβάνονται με `curl` ή `gh release download` δεν τίθενται σε καραντίνα. Περισσότερα για το macOS: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

Δεν εμφανίζεται τίποτα· το σύστημα δεν ελέγχει υπογραφές. Επαληθεύστε οπωσδήποτε το άθροισμα ελέγχου (και την υπογραφή) πριν αποσυμπιέσετε το αρχείο αρχειοθέτησης.

## Εργαλείο .NET {#net-tool}

Το CLI ως εργαλείο .NET (`ContextIndex.Cli*.nupkg`, [Εγκατάσταση CLI](../cli/index.md#net-tool)) δεν ελέγχεται από το SmartScreen ή το
Gatekeeper και δεν εμφανίζει προειδοποίηση: εκτελείται μέσω του `dotnet` (χωρίς δικό του ανυπόγραφο εκτελέσιμο αρχείο), ενώ τα πακέτα δεν διαθέτουν υπογραφή NuGet.
Επαληθεύστε τα αρχεία `.nupkg` που λάβατε με το [βήμα 2](#checksum) και το [βήμα 3](#signature) (περιλαμβάνονται στο `SHA256SUMS.txt`) και, στη συνέχεια,
εγκαταστήστε τα **μόνο** από αυτόν τον φάκελο:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

Το `--source <folder>` διασφαλίζει ότι κανένα πακέτο με το ίδιο όνομα δεν προέρχεται από άλλη πηγή πακέτων· τα πακέτα δεν δημοσιεύονται στο nuget.org.

## Εικόνα Docker {#docker-image}

Η εικόνα `ghcr.io/context-index/contextindex` υπογράφεται βάσει της σύνοψης κατακερματισμού της (οι σημειώσεις έκδοσης αναφέρουν την ετικέτα και τη σύνοψη κατακερματισμού). Το ίδιο το Docker δεν εμφανίζει
προειδοποίηση και δεν ελέγχει την υπογραφή, επομένως επαληθεύστε την πριν χρησιμοποιήσετε μια νέα έκδοση:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

Μετά το `docker compose … pull`, ελέγξτε ότι η ετικέτα που εκτελείτε αντιστοιχεί στην επαληθευμένη σύνοψη κατακερματισμού:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Ανάπτυξη σε οργανισμούς {#enterprise}

Χωρίς πιστοποιητικό υπογραφής κώδικα δεν υπάρχει εκδότης που να μπορεί να επιτραπεί, οπότε οι διαχειριζόμενες συσκευές επιτρέπουν το
ContextIndex με βάση το hash ή την πηγή:

- **Έλεγχος μία φορά, κεντρικά.** Ένας διαχειριστής εκτελεί τα βήματα 2 έως 4 σε έναν υπολογιστή δοκιμών και τοποθετεί τα ελεγμένα αρχεία
  σε έναν εσωτερικό κοινόχρηστο φάκελο ή σε ένα αποθετήριο αντικειμένων. Οι συσκευές εγκαθιστούν μόνο από εκεί· τα περισσότερα εργαλεία
  διανομής λογισμικού μπορούν να απαιτούν το SHA-256 από το `SHA256SUMS.txt`.
- **Windows.** Επιτρέψτε τα ελεγμένα αρχεία με βάση το hash, όχι τον εκδότη: με έναν δείκτη hash αρχείου (Allow) στο Microsoft Defender
  for Endpoint ή με έναν κανόνα hash στο App Control for Business (WDAC) ή στο AppLocker. Κάθε έκδοση έχει νέα hash, οπότε ενημερώνετε
  τους κανόνες σε κάθε έκδοση. Τα αρχεία που αντιγράφονται από εσωτερικό κοινόχρηστο φάκελο ή εγκαθίστανται από το `.msi` μέσω Intune ή
  Configuration Manager δεν φέρουν τη σήμανση «λήψη από το Διαδίκτυο», οπότε το SmartScreen δεν ρωτά. Το Smart App Control δεν έχει
  εξαιρέσεις ανά πρόγραμμα· οι διαχειριζόμενες συσκευές συνήθως χρησιμοποιούν αντί γι' αυτό το App Control for Business.
- **macOS.** Τα αρχεία που αντιγράφει ή εγκαθιστά το εργαλείο διαχείρισης συσκευών σας δεν μπαίνουν σε καραντίνα, οπότε το Gatekeeper
  δεν ρωτά. Όταν οι χρήστες κατεβάζουν οι ίδιοι το αρχείο, αφαιρούν τη σήμανση καραντίνας μετά τους ελέγχους
  ([παραπάνω](#macos-gatekeeper)).
- **Docker και Kubernetes.** Εκτελέστε την εικόνα με το ελεγμένο digest της (`image@sha256:…`), όχι με την ετικέτα. Μια πολιτική
  εισαγωγής (για παράδειγμα το Sigstore policy-controller ή το Kyverno) μπορεί να απαιτεί την υπογραφή χωρίς κλειδί με την ταυτότητα του
  [βήματος 3](#signature).
- **Δίκτυα χωρίς πρόσβαση στο Διαδίκτυο.** Αντιγράψτε τα `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` και το δημόσιο κλειδί μαζί με τα αρχεία:
  τα βήματα 2 και 4 λειτουργούν εκτός σύνδεσης.

## Τι δεν σας αποκαλύπτουν οι έλεγχοι {#limits}

Αποδεικνύουν ότι ένα αρχείο ή μια εικόνα δεν έχει τροποποιηθεί και δημιουργήθηκε από τη διαδικασία έκδοσης του `context-index/ContextIndex` από ένα commit του
αποθετηρίου. Δεν αποτελούν έλεγχο ασφάλειας του κώδικα. Πώς δημιουργούνται και εγκρίνονται οι εκδόσεις:
[Συνεισφορά και εκδόσεις](../developer-guide/contributing#checksums-and-signatures).

## Σχετικές σελίδες {#related-pages}

- [Εγκατάσταση](./index.md): τα αρχεία μιας έκδοσης.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Ενημερώσεις](../administration/updates): η ενσωματωμένη λειτουργία λήψης επαληθεύει το άθροισμα ελέγχου, αλλά όχι την υπογραφή.
