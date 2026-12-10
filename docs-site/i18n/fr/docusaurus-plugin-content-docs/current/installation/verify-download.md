---
title: "Vérifier un téléchargement"
description: "Vérifiez qu'un téléchargement de ContextIndex correspond exactement au fichier produit par le pipeline de publication : la somme de contrôle SHA-256, la signature sans clé de SHA256SUMS.txt, la provenance de compilation, la signature de l'image Docker et les avertissements de SmartScreen et de Gatekeeper."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Chaque version de ContextIndex publiée sur [GitHub](https://github.com/context-index/ContextIndex/releases) est accompagnée des éléments nécessaires pour vérifier qu'un
fichier correspond exactement à celui produit par le pipeline de publication du projet :

| Fichier / vérification | Ce que cela prouve |
|---|---|
| `SHA256SUMS.txt` | La somme de contrôle SHA-256 de chaque fichier de la version (archives, paquets d'installation `.msi`, `.pkg`, `.deb` et `.rpm`, paquets `.nupkg`, SBOM). |
| `SHA256SUMS.txt.sigstore.json` | Une signature sans clé [Sigstore](https://www.sigstore.dev/) de `SHA256SUMS.txt`, créée par le pipeline de publication de `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | La signature personnelle de `SHA256SUMS.txt` par le propriétaire, avec la clé de signature des versions du projet, ajoutée hors ligne après la publication de la version. Le pipeline de publication n'a jamais cette clé. |
| Provenance de compilation (`gh attestation verify`) | Le dépôt, le workflow et le commit qui ont produit chaque fichier. |
| Signature de l'image de conteneur (`cosign verify`) | L'image `ghcr.io/context-index/contextindex` a été publiée et signée par le même pipeline, par empreinte. |

Les programmes de ContextIndex ne sont **pas signés avec un certificat de signature de code payant** (aucune signature Windows Authenticode, aucun Apple Developer ID
ni aucune notarisation). C'est un choix délibéré pour un produit gratuit ; le programme fonctionne de la même manière dans les deux cas. L'effet visible est un
avertissement de Windows SmartScreen ou de macOS Gatekeeper au premier démarrage d'un programme issu d'une archive téléchargée
([ci-dessous](#windows-smartscreen)). Les vérifications de cette page remplacent la confiance qu'un certificat vous apporterait.

Les commandes utilisent la version `0.9.0` à titre d'exemple ; utilisez la version que vous avez téléchargée.

## 1. Télécharger uniquement depuis la page de la version {#download}

Téléchargez les fichiers depuis `https://github.com/context-index/ContextIndex/releases`, ainsi que `SHA256SUMS.txt` (et, pour l'étape 3,
`SHA256SUMS.txt.sigstore.json`), dans un même dossier. N'utilisez pas de copies provenant d'autres sites ou de miroirs.

## 2. Vérifier la somme de contrôle {#checksum}

La somme de contrôle indique que le fichier n'a été ni modifié ni endommagé après la compilation de la version. `SHA256SUMS.txt` contient une ligne par fichier :
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 ou 7), dans le dossier de téléchargement :

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Pour un seul fichier :

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminal), dans le dossier de téléchargement :

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, dans le dossier de téléchargement (vérifie chaque fichier téléchargé et ignore ceux que vous n'avez pas téléchargés) :

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

Tout résultat autre que `OK` (ou `MISMATCH` dans PowerShell) signifie que vous devez supprimer le fichier et le télécharger à nouveau depuis la page de la version. Si la somme de contrôle
ne correspond toujours pas, n'utilisez pas le fichier et [signalez le problème](../developer-guide/contributing#reporting-vulnerabilities).

## 3. Vérifier la signature de SHA256SUMS.txt (recommandé) {#signature}

Une somme de contrôle seule prouve uniquement que le fichier correspond à `SHA256SUMS.txt`. La signature prouve que `SHA256SUMS.txt` lui-même a été créé par le
pipeline de publication du dépôt ; ensemble, ils couvrent donc chaque fichier de la version. La signature est *sans clé* : elle a été créée avec un
certificat de courte durée délivré à l'exécution du workflow GitHub Actions et elle est consignée dans le journal de transparence public de Sigstore
([Rekor](https://search.sigstore.dev/)). Vous n'avez aucune clé du projet à télécharger ni à considérer comme fiable.

Installez [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 ou une version ultérieure (par exemple avec `brew install cosign`, ou avec le
binaire pour votre plateforme disponible dans les [versions de cosign](https://github.com/sigstore/cosign/releases)), puis, dans le dossier de téléchargement :

```bash
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
# Verified OK
```

Windows PowerShell :

```powershell
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json `
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' `
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

Signification de l'identité : seul le workflow `.github/workflows/release.yml` du dépôt `context-index/ContextIndex`, lancé depuis
`main`, depuis une branche de maintenance `release/X.Y` ou par un tag de préversion `vX.Y.Z-…`, signé par GitHub Actions (l'émetteur OIDC), est accepté. Une
signature provenant de tout autre dépôt, fork, workflow ou branche échoue à la vérification. Exécutez ensuite [l'étape 2](#checksum) : un fichier qui correspond à un
`SHA256SUMS.txt` correctement signé est le fichier produit par le pipeline.

Facultatif, avec la [CLI GitHub](https://cli.github.com/) : la provenance de compilation indique le dépôt, le workflow et le commit exact :

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Vérifier la signature du propriétaire {#owner-signature}

L'étape 3 prouve quel pipeline a construit la version. En plus, le propriétaire du projet signe hors ligne le fichier `SHA256SUMS.txt`
de chaque version officielle avec la clé de signature des versions propre au projet, après la publication de la version. Le pipeline de
publication n'a jamais cette clé : cette signature reste donc valable même si le pipeline ou un compte GitHub était détourné.
Téléchargez `SHA256SUMS.txt.sig` depuis la page de la version dans le même dossier. Si une version n'a pas encore de
`SHA256SUMS.txt.sig`, le propriétaire ne l'a pas encore signée : vérifiez plus tard et fiez-vous aux étapes 2 et 3 en attendant.

La clé publique (ECDSA P-256) se trouve aussi dans le dépôt sous [`keys/release-signing.pub`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pub). Enregistrez-la
sous le nom `release-signing.pem` :

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

Son empreinte (SHA-256 de la clé) doit être `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40`. Comparez-la avec une deuxième source (cette page et le dépôt) avant de faire confiance à la clé.

**Linux et macOS** (OpenSSL ou LibreSSL), dans le dossier de téléchargement :

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), dans le dossier de téléchargement :

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

Dans un clone du dépôt, `scripts/release/verify-owner-signature.sh` (Linux, macOS) et `scripts/release/verify-owner-signature.ps1`
(Windows PowerShell 5.1 et 7) effectuent les deux vérifications avec la clé du dépôt, par exemple `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

`Verification failure` (ou `False`) signifie : n'utilisez pas les fichiers listés dans `SHA256SUMS.txt` et
[signalez-le](../developer-guide/contributing#reporting-vulnerabilities). Le format, pour d'autres outils : ECDSA P-256 sur le SHA-256 de
`SHA256SUMS.txt`, encodé en DER.

## Windows SmartScreen {#windows-smartscreen}

Lorsque vous lancez `web\ContextIndex.Web.exe` ou `cli\contextindex.exe` depuis l'archive Windows pour la première fois, Windows peut afficher :

> **Windows protected your PC**
> Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.
> App: ContextIndex.Web.exe · Publisher: Unknown publisher

Cela se produit parce que le programme n'a pas de signature Authenticode et n'est pas encore connu de SmartScreen ; cela ne signifie pas qu'un logiciel malveillant a été détecté. Continuez uniquement
si vous avez téléchargé l'archive depuis la page de la version **et** si sa somme de contrôle (et idéalement sa signature) a été vérifiée avec succès :

- cliquez sur **Informations complémentaires**, puis sur **Exécuter quand même** (une fois par programme et par version), ou
- mieux, avant l'extraction : faites un clic droit sur le `.zip` → **Propriétés** → cochez **Débloquer** → **OK** (PowerShell :
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). Les fichiers extraits ne portent alors aucune marque « téléchargé depuis Internet » et
  SmartScreen ne vous demande pas de confirmation pour chaque programme.

Lorsque le **Contrôle intelligent des applications** est activé (Windows 11), les programmes non signés peuvent être bloqués sans bouton *Exécuter quand même*. Utilisez
[l'outil .NET](#net-tool) ou [l'image Docker](#docker-image) à la place ; désactiver le Contrôle intelligent des applications est une décision qui concerne l'ensemble du système et qui
n'est pas recommandée pour le seul usage de ContextIndex.

## macOS Gatekeeper {#macos-gatekeeper}

Les programmes de l'archive `osx-arm64` portent une signature ad hoc (comme l'exige Apple Silicon), mais ne sont pas notarisés par Apple. Lorsqu'un navigateur
a téléchargé l'archive, macOS la marque comme étant en quarantaine, et le lancement de `web/ContextIndex.Web` ou de `cli/contextindex` affiche un message tel que :

> **"contextindex" Not Opened** - Apple could not verify "contextindex" is free of malware that may harm your Mac or compromise your
> privacy. (Older versions: *"contextindex" cannot be opened because the developer cannot be verified.*)

Continuez uniquement après avoir vérifié avec succès la somme de contrôle (et idéalement la signature). Retirez une fois la marque de quarantaine du dossier extrait :

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

Autre possibilité, après le premier lancement bloqué : **Réglages Système → Confidentialité et sécurité → Ouvrir quand même** (macOS 15 et versions ultérieures ; sur les versions
antérieures, faites un clic droit sur le programme → **Ouvrir**). L'archive contient de nombreuses bibliothèques natives ; la commande `xattr` est donc la méthode la plus pratique.
Les fichiers téléchargés avec `curl` ou `gh release download` ne sont pas mis en quarantaine. Pour en savoir plus sur macOS : [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

Rien ne s'affiche ; le système ne vérifie pas les signatures. Vérifiez tout de même la somme de contrôle (et la signature) avant d'extraire l'archive.

## Outil .NET {#net-tool}

La CLI sous forme d'outil .NET (`ContextIndex.Cli*.nupkg`, [installation de la CLI](../cli/index.md#net-tool)) n'est pas vérifiée par SmartScreen ni par
Gatekeeper et n'affiche aucun avertissement : elle s'exécute via `dotnet` (sans exécutable non signé qui lui soit propre), et les paquets ne sont pas signés par NuGet.
Vérifiez les fichiers `.nupkg` que vous avez téléchargés en suivant [l'étape 2](#checksum) et [l'étape 3](#signature) (ils figurent dans `SHA256SUMS.txt`), puis
installez-les **uniquement** depuis ce dossier :

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

`--source <folder>` garantit qu'aucun paquet du même nom ne provient d'un autre flux ; les paquets ne sont pas publiés sur nuget.org.

## Image Docker {#docker-image}

L'image `ghcr.io/context-index/contextindex` est signée par empreinte (les notes de version indiquent le tag et l'empreinte). Docker lui-même n'affiche
aucun avertissement et ne vérifie pas la signature ; vérifiez-la donc avant d'utiliser une nouvelle version :

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

Après `docker compose … pull`, vérifiez que le tag que vous exécutez correspond à l'empreinte vérifiée :

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Déploiement en entreprise {#enterprise}

Sans certificat de signature de code, il n'y a pas d'éditeur à autoriser : les appareils gérés autorisent donc ContextIndex par hachage
ou par source :

- **Vérifier une seule fois, de manière centrale.** Un administrateur exécute les étapes 2 à 4 sur une machine de préproduction et place
  les fichiers vérifiés sur un partage interne ou dans un dépôt d'artefacts. Les appareils installent uniquement depuis cet emplacement ;
  la plupart des outils de distribution de logiciels peuvent exiger le SHA-256 de `SHA256SUMS.txt`.
- **Windows.** Autorisez les fichiers vérifiés par hachage, pas par éditeur : un indicateur de hachage de fichier (Autoriser) dans
  Microsoft Defender for Endpoint, ou une règle de hachage dans App Control for Business (WDAC) ou AppLocker. Chaque version a de
  nouveaux hachages : mettez les règles à jour à chaque version. Les fichiers copiés depuis un partage interne ou installés à partir du
  `.msi` par Intune ou Configuration Manager ne portent pas la marque « téléchargé depuis Internet », donc SmartScreen ne demande rien.
  Smart App Control n'a pas d'exceptions par programme ; les appareils gérés utilisent généralement App Control for Business à la place.
- **macOS.** Les fichiers copiés ou installés par votre outil de gestion des appareils ne sont pas mis en quarantaine, donc Gatekeeper ne
  demande rien. Lorsque les utilisateurs téléchargent eux-mêmes l'archive, ils retirent la marque de quarantaine après les vérifications
  ([ci-dessus](#macos-gatekeeper)).
- **Docker et Kubernetes.** Exécutez l'image par son condensé vérifié (`image@sha256:…`), pas par son tag. Une politique d'admission
  (par exemple le Sigstore policy-controller ou Kyverno) peut exiger la signature sans clé avec l'identité de l'[étape 3](#signature).
- **Réseaux sans accès à Internet.** Copiez `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` et la clé publique avec les fichiers : les étapes 2
  et 4 fonctionnent hors ligne.

## Ce que les vérifications ne vous disent pas {#limits}

Elles prouvent qu'un fichier ou une image n'a pas été modifié et a été produit par le pipeline de publication de `context-index/ContextIndex` à partir d'un commit
du dépôt. Elles ne constituent pas un examen de sécurité du code. Pour savoir comment les versions sont compilées et approuvées :
[Contribution et versions](../developer-guide/contributing#checksums-and-signatures).

## Pages connexes {#related-pages}

- [Installation](./index.md) : les fichiers d'une version.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Mises à jour](../administration/updates) : le téléchargement intégré vérifie la somme de contrôle, mais pas la signature.
