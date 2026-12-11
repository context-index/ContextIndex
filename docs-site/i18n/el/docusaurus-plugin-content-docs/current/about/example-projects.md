---
title: Παραδείγματα έργων
description: Τα δημόσια έργα που εμφανίζονται στα στιγμιότυπα οθόνης αυτής της τεκμηρίωσης, με τις άδειες χρήσης και τους συνδέσμους τους.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Τα στιγμιότυπα οθόνης αυτής της τεκμηρίωσης δείχνουν το ContextIndex να επεξεργάζεται πραγματικό κώδικα. Για τον σκοπό αυτό, έξι δημόσια έργα ευρετηριάζονται όπως
έχουν δημοσιευτεί, σε συγκεκριμένη έκδοση. Αποτελούν **μόνο παραδείγματα**: το ContextIndex δεν συνδέεται με αυτά τα έργα ή τους δημιουργούς τους, ούτε έχει την έγκριση ή τη χορηγία τους.
Τα ονόματα και ο κώδικάς τους ανήκουν στους αντίστοιχους κατόχους τους.

| Έργο | Έκδοση που εμφανίζεται | Άδεια χρήσης | Πηγή | Τι είναι |
|---|---|---|---|---|
| eShop | commit `ab10e4c` | MIT | [github.com/dotnet/eShop](https://github.com/dotnet/eShop) | Εφαρμογή αναφοράς .NET για ηλεκτρονικό κατάστημα, βασισμένη στο .NET Aspire με μικροϋπηρεσίες. |
| OpenIddict | `7.9.0` | Apache-2.0 | [github.com/openiddict/openiddict-core](https://github.com/openiddict/openiddict-core) | Στοίβα διακομιστή και πελάτη OpenID Connect για το ASP.NET Core. |
| MudBlazor | `v9.14.0` | MIT | [github.com/MudBlazor/MudBlazor](https://github.com/MudBlazor/MudBlazor) | Βιβλιοθήκη στοιχείων Material Design για το Blazor. |
| Spring PetClinic | commit `500158f` | Apache-2.0 | [github.com/spring-projects/spring-petclinic](https://github.com/spring-projects/spring-petclinic) | Δείγμα εφαρμογής Spring Boot για κτηνιατρική κλινική. |
| FastAPI | `0.165.0` | MIT | [github.com/fastapi/fastapi](https://github.com/fastapi/fastapi) | Πλαίσιο ανάπτυξης εφαρμογών ιστού σε Python για τη δημιουργία API με υποδείξεις τύπων. |
| Gin | `v1.12.0` | MIT | [github.com/gin-gonic/gin](https://github.com/gin-gonic/gin) | Πλαίσιο ανάπτυξης εφαρμογών ιστού HTTP γραμμένο σε Go. |

## Πώς δημιουργούνται τα στιγμιότυπα οθόνης {#how-the-screenshots-are-made}

Τα στιγμιότυπα οθόνης προέρχονται από την πραγματική εφαρμογή και όχι από μακέτες. Ένα εργαλείο παραγωγής στο αποθετήριο (`tools/showcase`, σενάριο
`docs`) κλωνοποιεί αυτά τα έργα στις παραπάνω εκδόσεις, εκκινεί το ContextIndex με έναν νέο κατάλογο δεδομένων, τα ευρετηριάζει, λαμβάνει τα
στιγμιότυπα οθόνης στο φωτεινό θέμα (τη σελίδα του Dark Mode επίσης στο σκοτεινό θέμα), σε κάθε γλώσσα, και τα αποθηκεύει σε αυτόν τον ιστότοπο. Τα έργα δεν τροποποιούνται και δεν
αναδιανέμονται: διαβάζονται από έναν προσωρινό κλώνο και τα στιγμιότυπα οθόνης δείχνουν μόνο όσα εμφανίζει το ContextIndex σχετικά με αυτά (ονόματα
αρχείων, σύντομα αποσπάσματα, αριθμητικά στοιχεία).

Για να αναπαραγάγετε τα στιγμιότυπα οθόνης, ανατρέξτε στην ενότητα [Τεκμηρίωση και στιγμιότυπα οθόνης](../developer-guide/documentation).
