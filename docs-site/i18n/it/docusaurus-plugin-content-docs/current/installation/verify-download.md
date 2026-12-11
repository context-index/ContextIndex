---
title: "Verificare un download"
description: "Verifica che un file scaricato di ContextIndex sia esattamente quello prodotto dalla pipeline di rilascio: il checksum SHA-256, la firma senza chiave di SHA256SUMS.txt, la provenienza della build, la firma dell'immagine Docker e gli avvisi di SmartScreen e Gatekeeper."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Ogni versione di ContextIndex pubblicata su [GitHub](https://github.com/context-index/ContextIndex/releases) include tutto ciò che serve per verificare che un
file sia esattamente quello prodotto dalla pipeline di rilascio del progetto:

| File / verifica | Cosa dimostra |
|---|---|
| `SHA256SUMS.txt` | Il checksum SHA-256 di ogni file della versione (archivi, pacchetti di installazione `.msi`, `.pkg`, `.deb` e `.rpm`, pacchetti `.nupkg`, SBOM). |
| `SHA256SUMS.txt.sigstore.json` | Una firma senza chiave [Sigstore](https://www.sigstore.dev/) di `SHA256SUMS.txt`, generata dalla pipeline di rilascio di `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | La firma personale del proprietario su `SHA256SUMS.txt` con la chiave di firma delle versioni del progetto, aggiunta offline dopo la pubblicazione della versione. La pipeline di rilascio non ha mai questa chiave. |
| Provenienza della build (`gh attestation verify`) | Quali repository, workflow e commit hanno prodotto ciascun file. |
| Firma dell'immagine container (`cosign verify`) | L'immagine `ghcr.io/context-index/contextindex`, identificata dal digest, è stata pubblicata e firmata dalla stessa pipeline. |

I programmi di ContextIndex **non sono firmati con un certificato di firma del codice a pagamento** (nessuna firma Windows Authenticode, nessun Apple Developer ID
né autenticazione notarile). È una scelta deliberata per un prodotto gratuito; il programma funziona allo stesso modo in entrambi i casi. L'effetto visibile è un
avviso di Windows SmartScreen o macOS Gatekeeper al primo avvio di un programma da un archivio scaricato
([vedi sotto](#windows-smartscreen)). Le verifiche descritte in questa pagina forniscono le garanzie di attendibilità che darebbe un certificato.

I comandi usano la versione `0.9.0` come esempio; usa la versione che hai scaricato.

## 1. Scarica solo dalla pagina delle versioni {#download}

Scarica i file da `https://github.com/context-index/ContextIndex/releases`, insieme a `SHA256SUMS.txt` (e, per il passaggio 3,
`SHA256SUMS.txt.sigstore.json`), in un'unica cartella. Non usare copie provenienti da altri siti o mirror.

## 2. Verifica il checksum {#checksum}

Il checksum dimostra che il file non è stato modificato o danneggiato dopo la creazione della versione. `SHA256SUMS.txt` contiene una riga per ogni file:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 o 7), nella cartella dei download:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Per un solo file:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminale), nella cartella dei download:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, nella cartella dei download (verifica tutti i file scaricati e ignora quelli che non hai scaricato):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

Qualsiasi risultato diverso da `OK` (o `MISMATCH` in PowerShell) significa: elimina il file e scaricalo di nuovo dalla pagina delle versioni. Se continua
a non corrispondere, non usarlo e [segnala il problema](../developer-guide/contributing#reporting-vulnerabilities).

## 3. Verifica la firma di SHA256SUMS.txt (consigliato) {#signature}

Un checksum da solo dimostra soltanto che il file corrisponde a `SHA256SUMS.txt`. La firma dimostra che `SHA256SUMS.txt` stesso è stato generato dalla
pipeline di rilascio del repository, quindi insieme consentono di verificare ogni file della versione. La firma è *senza chiave*: è stata generata con un
certificato di breve durata rilasciato all'esecuzione del workflow di GitHub Actions ed è registrata nel registro pubblico di trasparenza di Sigstore
([Rekor](https://search.sigstore.dev/)). Non devi scaricare alcuna chiave del progetto né considerarla attendibile.

Installa [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 o successivo (ad esempio con `brew install cosign`, oppure scaricando il
binario per la tua piattaforma dalle [versioni di cosign](https://github.com/sigstore/cosign/releases)), poi, nella cartella dei download:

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

Cosa indica l'identità: solo il workflow `.github/workflows/release.yml` del repository `context-index/ContextIndex`, avviato da
`main`, da un branch di manutenzione `release/X.Y` o da un tag di versione preliminare `vX.Y.Z-…`, con firma di GitHub Actions (l'emittente OIDC). Una
firma proveniente da qualsiasi altro repository, fork, workflow o branch non supera la verifica. Esegui quindi il [passaggio 2](#checksum): un file che corrisponde a un
`SHA256SUMS.txt` con firma valida è il file prodotto dalla pipeline.

Facoltativo, con la [CLI di GitHub](https://cli.github.com/): la provenienza della build indica il repository, il workflow e il commit esatto:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Verificare la firma del proprietario {#owner-signature}

Il passaggio 3 dimostra quale pipeline ha creato la versione. In più, il proprietario del progetto firma offline il file
`SHA256SUMS.txt` di ogni versione ufficiale con la chiave di firma delle versioni propria del progetto, dopo la pubblicazione. La
pipeline di rilascio non ha mai questa chiave, quindi questa firma resta valida anche se la pipeline o un account GitHub venissero usati
in modo improprio. Scarica `SHA256SUMS.txt.sig` dalla pagina della versione nella stessa cartella. Se una versione non ha ancora
`SHA256SUMS.txt.sig`, il proprietario non l'ha ancora firmata: ricontrolla più tardi e nel frattempo affidati ai passaggi 2 e 3.

La chiave pubblica (ECDSA P-256) si trova anche nel repository come [`keys/release-signing.pub`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pub). Salvala come
`release-signing.pem`:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

La sua impronta (SHA-256 della chiave) deve essere `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40`. Confrontala con una seconda fonte (questa pagina e il repository) prima di fidarti della chiave.

**Linux e macOS** (OpenSSL o LibreSSL), nella cartella di download:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), nella cartella di download:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

In un clone del repository, `scripts/release/verify-owner-signature.sh` (Linux, macOS) e `scripts/release/verify-owner-signature.ps1`
(Windows PowerShell 5.1 e 7) eseguono entrambi i controlli con la chiave del repository, per esempio `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

`Verification failure` (o `False`) significa: non usare i file elencati in `SHA256SUMS.txt` e
[segnalalo](../developer-guide/contributing#reporting-vulnerabilities). Il formato, per altri strumenti: ECDSA P-256 sullo SHA-256 di
`SHA256SUMS.txt`, codificata in DER.

## Windows SmartScreen {#windows-smartscreen}

Quando avvii per la prima volta `web\ContextIndex.Web.exe` o `cli\contextindex.exe` dall'archivio per Windows, Windows potrebbe mostrare:

> **PC protetto da Windows**
> Microsoft Defender SmartScreen ha impedito l'avvio di un'app non riconosciuta. L'esecuzione di questa app potrebbe costituire un rischio per il PC.
> App: ContextIndex.Web.exe · Autore: Autore sconosciuto

Questo accade perché il programma non ha una firma Authenticode ed è nuovo per SmartScreen; non si tratta del rilevamento di un malware. Continua solo
se hai scaricato l'archivio dalla pagina delle versioni **e** la verifica del checksum (e idealmente della firma) ha avuto esito positivo:

- fai clic su **Ulteriori informazioni**, poi su **Esegui comunque** (una volta per ogni programma e versione), oppure
- meglio ancora, prima di estrarre l'archivio: fai clic con il pulsante destro sul file `.zip` → **Proprietà** → seleziona **Annulla blocco** → **OK** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). I file estratti non avranno il contrassegno «scaricato da Internet» e
  SmartScreen non chiederà conferma per ogni programma.

Con **Controllo intelligente delle app** attivato (Windows 11), i programmi non firmati possono essere bloccati senza un pulsante *Esegui comunque*. Usa
lo [strumento .NET](#net-tool) o l'[immagine Docker](#docker-image); disattivare Controllo intelligente delle app è una decisione che riguarda l'intero sistema e
non è consigliabile farlo solo per ContextIndex.

## macOS Gatekeeper {#macos-gatekeeper}

I programmi dell'archivio `osx-arm64` hanno una firma ad hoc (come richiesto da Apple Silicon), ma non sono autenticati da Apple. Quando l'archivio viene
scaricato tramite un browser, macOS lo contrassegna come in quarantena e l'avvio di `web/ContextIndex.Web` o `cli/contextindex` mostra un messaggio simile a questo:

> **«contextindex» non è stato aperto** - Apple non ha potuto verificare che «contextindex» sia privo di malware che potrebbero danneggiare il Mac o compromettere la tua
> privacy. (Versioni precedenti: *Impossibile aprire «contextindex» perché lo sviluppatore non può essere verificato.*)

Continua solo dopo che la verifica del checksum (e idealmente della firma) ha avuto esito positivo. Rimuovi una volta il contrassegno di quarantena dalla cartella estratta:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

In alternativa, dopo il primo avvio bloccato: **Impostazioni di Sistema → Privacy e sicurezza → Apri comunque** (macOS 15 e successivi; nelle versioni
precedenti fai clic con il pulsante destro sul programma → **Apri**). L'archivio contiene molte librerie native, quindi il comando `xattr` è la soluzione più pratica.
I file scaricati con `curl` o `gh release download` non vengono messi in quarantena. Per saperne di più su macOS: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

Non viene mostrato nulla; il sistema non verifica le firme. Verifica comunque il checksum (e la firma) prima di estrarre l'archivio.

## Strumento .NET {#net-tool}

La CLI distribuita come strumento .NET (`ContextIndex.Cli*.nupkg`, [Installazione della CLI](../cli/index.md#net-tool)) non viene verificata da SmartScreen o
Gatekeeper e non mostra avvisi: viene eseguita tramite `dotnet` (senza un proprio eseguibile non firmato) e i pacchetti non hanno una firma NuGet.
Verifica i file `.nupkg` che hai scaricato seguendo il [passaggio 2](#checksum) e il [passaggio 3](#signature) (sono elencati in `SHA256SUMS.txt`), poi
installa **solo** da quella cartella:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

`--source <folder>` garantisce che nessun pacchetto con lo stesso nome provenga da un altro feed; i pacchetti non sono pubblicati su nuget.org.

## Immagine Docker {#docker-image}

L'immagine `ghcr.io/context-index/contextindex` è firmata per digest (le note di rilascio indicano il tag e il digest). Docker
non mostra avvisi e non verifica la firma, quindi verificala prima di usare una nuova versione:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

Dopo `docker compose … pull`, verifica che il tag che esegui corrisponda al digest verificato:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Distribuzione nelle organizzazioni {#enterprise}

Senza un certificato di firma del codice non c'è un editore da consentire, quindi i dispositivi gestiti consentono ContextIndex tramite
hash o tramite origine:

- **Verificare una sola volta, in modo centralizzato.** Un amministratore esegue i passaggi da 2 a 4 su una macchina di staging e mette i
  file verificati su una condivisione interna o in un repository di artefatti. I dispositivi installano solo da lì; la maggior parte degli
  strumenti di distribuzione del software può richiedere lo SHA-256 di `SHA256SUMS.txt`.
- **Windows.** Consenti i file verificati tramite hash, non tramite editore: un indicatore di hash del file (Consenti) in Microsoft
  Defender for Endpoint, oppure una regola hash in App Control for Business (WDAC) o AppLocker. Ogni versione ha hash nuovi, quindi
  aggiorna le regole a ogni versione. I file copiati da una condivisione interna o installati dal `.msi` tramite Intune o Configuration
  Manager non hanno il contrassegno «scaricato da Internet», quindi SmartScreen non chiede nulla. Smart App Control non prevede eccezioni
  per programma; i dispositivi gestiti di solito usano invece App Control for Business.
- **macOS.** I file copiati o installati dal tuo strumento di gestione dei dispositivi non vengono messi in quarantena, quindi Gatekeeper
  non chiede nulla. Quando gli utenti scaricano l'archivio da soli, rimuovono il contrassegno di quarantena dopo i controlli
  ([sopra](#macos-gatekeeper)).
- **Docker e Kubernetes.** Esegui l'immagine tramite il suo digest verificato (`image@sha256:…`), non tramite il tag. Una policy di
  ammissione (per esempio il Sigstore policy-controller o Kyverno) può richiedere la firma senza chiave con l'identità del
  [passaggio 3](#signature).
- **Reti senza accesso a Internet.** Copia `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` e la chiave pubblica insieme ai file: i passaggi 2 e 4
  funzionano offline.

## Cosa non dimostrano queste verifiche {#limits}

Dimostrano che un file o un'immagine non ha subito modifiche ed è stato prodotto dalla pipeline di rilascio di `context-index/ContextIndex` a partire da un commit
del repository. Non costituiscono una revisione della sicurezza del codice. Per sapere come vengono create e approvate le versioni:
[Contributi e rilasci](../developer-guide/contributing#checksums-and-signatures).

## Pagine correlate {#related-pages}

- [Installazione](./index.md): i file di una versione.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Aggiornamenti](../administration/updates): la funzione di download integrata verifica il checksum, ma non la firma.
