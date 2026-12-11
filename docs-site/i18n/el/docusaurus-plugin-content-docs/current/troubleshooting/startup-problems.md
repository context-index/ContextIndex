---
title: "Το ContextIndex δεν ξεκινά"
description: "Ο web host τερματίζεται κατά την εκκίνηση ή η σελίδα δεν είναι προσβάσιμη: θύρες, ονόματα host, αναβαθμίσεις βάσης δεδομένων, σφάλματα ρυθμίσεων, ο κατάλογος δεδομένων και βιβλιοθήκες συστήματος που λείπουν."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Όταν το ContextIndex δεν ξεκινά, η αιτία αναφέρεται στο **αρχείο καταγραφής** του web host: στο παράθυρο της κονσόλας (ξεκινήστε το από τερματικό ώστε να
μην κλείσει), στο journal του systemd (`journalctl -u contextindex`), στο αρχείο καταγραφής του πράκτορα εκκίνησης ή στην έξοδο της εντολής `docker compose logs contextindex`.
Ένα ContextIndex που εκτελείται αποθηκεύει επίσης το αρχείο καταγραφής του στο `<data>/logs` ([τοπική αποθήκη καταγραφών](../administration/observability#local-log-store)), όμως μια εκκίνηση που αποτυγχάνει
νωρίς ίσως δεν αφήσει τίποτα εκεί, γι’ αυτό δείτε πρώτα τις παραπάνω εξόδους.

## Οι πρώτες γραμμές μιας κανονικής εκκίνησης {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

Ελέγξτε τον κατάλογο δεδομένων και τη βάση δεδομένων στην πρώτη γραμμή: πολλές αναφορές για «χαμένα δεδομένα» οφείλονται σε διεργασία που εκτελείται με άλλον λογαριασμό ή
άλλο `ContextIndex__DataDirectory` και επομένως βλέπει άλλη (κενή) εγκατάσταση. Το `database:` αναφέρει τον πάροχο και την προέλευση της
επιλογής: `default`, `database.json` (επιλέχθηκε κατά τη ρύθμιση) ή `configuration`.

## Μηνύματα κατά την εκκίνηση {#messages-at-start}

| Μήνυμα στο αρχείο καταγραφής | Αιτία | Λύση |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | Άλλο πρόγραμμα ή δεύτερο ContextIndex χρησιμοποιεί τη θύρα. | Σταματήστε το ή ξεκινήστε με `--urls http://127.0.0.1:<port>` (ή `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | Μια νέα έκδοση χρησιμοποιεί μια βάση δεδομένων PostgreSQL: ο web host δεν αναβαθμίζει το PostgreSQL χωρίς αντίγραφο ασφαλείας. | [Δημιουργήστε αντίγραφο ασφαλείας και εκτελέστε τη μετεγκατάσταση](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | Μια παλαιότερη έκδοση ξεκίνησε με νεότερη βάση δεδομένων. | Ξεκινήστε τη νεότερη έκδοση ή [επιστρέψτε στην προηγούμενη](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | Η συμβολοσειρά σύνδεσης παραπέμπει στη βάση δεδομένων άλλης εφαρμογής. | Χρησιμοποιήστε μια κενή βάση δεδομένων. |
| Σφάλμα αναβάθμισης που αναφέρει τον χώρο που λείπει | Μια αναβάθμιση του SQLite απαιτεί επαληθευμένο αντίγραφο ασφαλείας και ο δίσκος είναι υπερβολικά γεμάτος. | Ελευθερώστε χώρο στη μονάδα δίσκου του καταλόγου δεδομένων (ή του φακέλου αντιγράφων ασφαλείας) και ξεκινήστε ξανά. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | Η ενιαία σύνδεση είναι ενεργοποιημένη, αλλά η ρύθμισή της είναι ελλιπής. | Ολοκληρώστε τη ρύθμιση του `ContextIndex:Oidc` ή απενεργοποιήστε το. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | Μη έγκυρη καταχώριση διακομιστή μεσολάβησης. | Διορθώστε την. |
| `Couldn't find a valid ICU package installed on the system.` | Linux χωρίς ICU. | Εγκαταστήστε το πακέτο ICU της διανομής. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (κρίσιμο, η εκκίνηση συνεχίζεται) | Η κεντρική λειτουργία ακούει σε διεύθυνση δικτύου μέσω HTTP. | Τοποθετήστε έναν αντίστροφο διακομιστή μεσολάβησης TLS μπροστά από την εφαρμογή· η σύνδεση δεν λειτουργεί μέσω απλού HTTP στην κεντρική λειτουργία. |
| Προειδοποίηση ότι ο εκδότης OAuth θα προερχόταν από την κεφαλίδα host του αιτήματος (κεντρική λειτουργία) | Δεν έχει οριστεί ούτε το `PublicBaseUrl` ούτε ρητά το `AllowedHosts`. Η απομακρυσμένη σύνδεση MCP (OAuth) απαντά τότε με *503*. | Ορίστε το `ContextIndex:PublicBaseUrl` (ή το `AllowedHosts`) και επανεκκινήστε. |

Τα σφάλματα δικαιωμάτων για τον κατάλογο δεδομένων (*Access to the path … is denied*) σημαίνουν ότι ο λογαριασμός που εκτελεί το ContextIndex δεν μπορεί να γράψει
στον κατάλογο δεδομένων του: διορθώστε τον κάτοχο και τα δικαιώματα ή ορίστε το `ContextIndex__DataDirectory` σε φάκελο που ανήκει στον λογαριασμό.

## Εκτελείται, αλλά η σελίδα δεν ανοίγει {#it-runs-but-the-page-does-not-open}

| Σύμπτωμα | Αιτία | Λύση |
|---|---|---|
| *Δεν είναι δυνατή η πρόσβαση σε αυτόν τον ιστότοπο* από άλλον υπολογιστή | Η τοπική λειτουργία ακούει μόνο στη διεύθυνση `127.0.0.1`. | Χρησιμοποιήστε το ίδιο το σύστημα, μια σήραγγα SSH (`ssh -L 5184:127.0.0.1:5184 server`) ή ρυθμίστε έναν διακομιστή ([Λειτουργίες ανάπτυξης](../administration/deployment-modes)). |
| *400 Bad Request* | Η τοπική λειτουργία δέχεται μόνο τα `localhost`, `127.0.0.1` και `[::1]` ως ονόματα host. | Χρησιμοποιήστε το `http://127.0.0.1:5184` ή ορίστε το `AllowedHosts`. |
| Docker: η σελίδα δεν είναι προσβάσιμη | Η θύρα δημοσιεύεται στη διεύθυνση `127.0.0.1` του **συστήματος**· από άλλον υπολογιστή δεν είναι προσβάσιμη εκ σχεδιασμού. Ή το κοντέινερ δεν βρίσκεται ακόμη σε υγιή κατάσταση. | `docker compose ps` (κατάσταση υγείας), `docker compose logs contextindex`. |
| Η σελίδα φορτώνεται, αλλά δεν ανταποκρίνεται σε ενέργειες πίσω από διακομιστή μεσολάβησης | Ο διακομιστής μεσολάβησης δεν προωθεί συνδέσεις WebSocket. | Ρυθμίστε τις αναβαθμίσεις σύνδεσης WebSocket (κεφαλίδες `Upgrade` και `Connection`). Δείτε το [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| Κάθε σελίδα εμφανίζει την αρχική ρύθμιση | Δεν υπάρχει χρήστης σε **αυτόν** τον κατάλογο δεδομένων και τη βάση δεδομένων. | Ελέγξτε την πρώτη γραμμή του αρχείου καταγραφής· δείτε [Προβλήματα σύνδεσης → Η ρύθμιση πρώτης εκτέλεσης](./sign-in-problems#the-first-run-setup). |

Το `/health` απαντά χωρίς σύνδεση και είναι η κατάλληλη διεύθυνση για παρακολούθηση και ελέγχους υγείας των κοντέινερ.

## Σχετικές σελίδες {#related-pages}

- [Αναβάθμιση](../installation/upgrading)
- [Εγκατάσταση σε Windows](../installation/windows), [Linux](../installation/linux), [macOS](../installation/macos), [Docker](../installation/docker)
- [Ο κατάλογος δεδομένων](../administration/data-directory)
