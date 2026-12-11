---
title: "Einen Download überprüfen"
description: "Prüfe, ob ein ContextIndex-Download genau die Datei ist, die von der Release-Pipeline erstellt wurde: die SHA-256-Prüfsumme, die schlüssellose Signatur von SHA256SUMS.txt, die Build-Herkunft, die Signatur des Docker-Images sowie die Warnungen von SmartScreen und Gatekeeper."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Jedes ContextIndex-Release auf [GitHub](https://github.com/context-index/ContextIndex/releases) enthält alles, was du brauchst, um zu prüfen, ob eine
Datei genau diejenige ist, die von der Release-Pipeline des Projekts erstellt wurde:

| Datei / Prüfung | Was damit nachgewiesen wird |
|---|---|
| `SHA256SUMS.txt` | Die SHA-256-Prüfsumme jeder Datei des Releases (Archive, Installationspakete `.msi`, `.pkg`, `.deb` und `.rpm`, `.nupkg`-Pakete, SBOMs). |
| `SHA256SUMS.txt.sigstore.json` | Eine schlüssellose [Sigstore](https://www.sigstore.dev/)-Signatur von `SHA256SUMS.txt`, erstellt von der Release-Pipeline von `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | Die eigene Signatur des Inhabers von `SHA256SUMS.txt` mit dem Release-Signaturschlüssel des Projekts, offline hinzugefügt, nachdem das Release veröffentlicht wurde. Die Release-Pipeline hat diesen Schlüssel nie. |
| Build-Herkunft (`gh attestation verify`) | Welches Repository, welcher Workflow und welcher Commit die jeweilige Datei erstellt haben. |
| Signatur des Container-Images (`cosign verify`) | Das Image `ghcr.io/context-index/contextindex` wurde von derselben Pipeline hochgeladen und signiert, anhand seines Digests. |

Die Programme von ContextIndex sind **nicht mit einem kostenpflichtigen Codesignaturzertifikat signiert** (keine Windows-Authenticode-Signatur, keine Apple Developer ID
und keine Notarisierung). Das ist eine bewusste Entscheidung für ein kostenloses Produkt; das Programm funktioniert in beiden Fällen gleich. Die sichtbare Folge ist eine
Warnung von Windows SmartScreen oder macOS Gatekeeper, wenn du ein Programm aus einem heruntergeladenen Archiv zum ersten Mal startest
([siehe unten](#windows-smartscreen)). Die Prüfungen auf dieser Seite ersetzen das Vertrauen, das dir ein Zertifikat geben würde.

Die Befehle verwenden Version `0.9.0` als Beispiel; verwende die Version, die du heruntergeladen hast.

## 1. Nur von der Release-Seite herunterladen {#download}

Lade die Dateien von `https://github.com/context-index/ContextIndex/releases` zusammen mit `SHA256SUMS.txt` (und für Schritt 3
`SHA256SUMS.txt.sigstore.json`) in einen gemeinsamen Ordner herunter. Verwende keine Kopien von anderen Websites oder Spiegelservern.

## 2. Prüfsumme überprüfen {#checksum}

Die Prüfsumme zeigt, dass die Datei nach der Erstellung des Releases weder verändert noch beschädigt wurde. `SHA256SUMS.txt` enthält eine Zeile pro Datei:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 oder 7), im Downloadordner:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Nur eine Datei:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminal), im Downloadordner:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, im Downloadordner (prüft jede heruntergeladene Datei und überspringt diejenigen, die du nicht heruntergeladen hast):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

Jede andere Ausgabe als `OK` (oder `MISMATCH` in PowerShell) bedeutet: Lösche die Datei und lade sie erneut von der Release-Seite herunter. Falls die Prüfsumme weiterhin
nicht übereinstimmt, verwende die Datei nicht und [melde das Problem](../developer-guide/contributing#reporting-vulnerabilities).

## 3. Signatur von SHA256SUMS.txt überprüfen (empfohlen) {#signature}

Eine Prüfsumme allein beweist nur, dass die Datei mit `SHA256SUMS.txt` übereinstimmt. Die Signatur beweist, dass `SHA256SUMS.txt` selbst von der
Release-Pipeline des Repositorys erstellt wurde. Zusammen decken beide Prüfungen daher jede Datei des Releases ab. Die Signatur ist *schlüssellos*, das heisst, sie wurde mit einem
kurzlebigen Zertifikat erstellt, das für den GitHub-Actions-Workflow-Lauf ausgestellt wurde, und ist im öffentlichen Transparenzprotokoll von Sigstore verzeichnet
([Rekor](https://search.sigstore.dev/)). Es gibt keinen Projektschlüssel, den du herunterladen oder dem du vertrauen musst.

Installiere [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 oder neuer (zum Beispiel mit `brew install cosign` oder mit der
Binärdatei für deine Plattform aus den [cosign-Releases](https://github.com/sigstore/cosign/releases)) und führe dann im Downloadordner Folgendes aus:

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

Was die Identität bedeutet: ausschliesslich der Workflow `.github/workflows/release.yml` des Repositorys `context-index/ContextIndex`, gestartet von
`main`, von einem Wartungsbranch `release/X.Y` oder durch ein Vorabversions-Tag `vX.Y.Z-…`, signiert von GitHub Actions (dem OIDC-Aussteller). Eine
Signatur aus einem anderen Repository, Fork, Workflow oder Branch besteht die Prüfung nicht. Führe anschliessend [Schritt 2](#checksum) aus: Eine Datei, die mit einer korrekt
signierten `SHA256SUMS.txt` übereinstimmt, ist die Datei, die von der Pipeline erstellt wurde.

Optional mit der [GitHub CLI](https://cli.github.com/): Der Build-Herkunftsnachweis nennt das Repository, den Workflow und den genauen Commit:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Signatur des Inhabers überprüfen {#owner-signature}

Schritt 3 weist nach, welche Pipeline das Release erstellt hat. Zusätzlich signiert der Inhaber des Projekts `SHA256SUMS.txt` jedes
offiziellen Releases offline mit dem eigenen Release-Signaturschlüssel des Projekts, nachdem das Release veröffentlicht wurde. Die
Release-Pipeline hat diesen Schlüssel nie, daher gilt diese Signatur auch dann, wenn die Pipeline oder ein GitHub-Konto missbraucht
würde. Lade `SHA256SUMS.txt.sig` von der Release-Seite in denselben Ordner herunter. Hat ein Release noch keine `SHA256SUMS.txt.sig`,
hat der Inhaber es noch nicht signiert: Prüfe später erneut und verlass dich bis dahin auf die Schritte 2 und 3.

Der öffentliche Schlüssel (ECDSA P-256) liegt auch im Repository als [`keys/release-signing.pub`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pub). Speichere ihn als
`release-signing.pem`:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

Sein Fingerabdruck (SHA-256 des Schlüssels) muss `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40` sein. Vergleiche ihn mit einer zweiten Quelle (diese Seite und das Repository), bevor du dem Schlüssel vertraust.

**Linux und macOS** (OpenSSL oder LibreSSL), im Download-Ordner:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), im Download-Ordner:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

In einem Klon des Repositorys erledigen `scripts/release/verify-owner-signature.sh` (Linux, macOS) und
`scripts/release/verify-owner-signature.ps1` (Windows PowerShell 5.1 und 7) beide Prüfungen mit dem Schlüssel des Repositorys, zum
Beispiel `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

`Verification failure` (oder `False`) bedeutet: Verwende die in `SHA256SUMS.txt` aufgeführten Dateien nicht und
[melde es](../developer-guide/contributing#reporting-vulnerabilities). Das Format, für andere Werkzeuge: ECDSA P-256 über den SHA-256 von
`SHA256SUMS.txt`, DER-kodiert.

## Windows SmartScreen {#windows-smartscreen}

Wenn du `web\ContextIndex.Web.exe` oder `cli\contextindex.exe` aus dem Windows-Archiv zum ersten Mal startest, zeigt Windows möglicherweise Folgendes an:

> **Windows protected your PC**
> Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.
> App: ContextIndex.Web.exe · Publisher: Unknown publisher

Das passiert, weil das Programm keine Authenticode-Signatur hat und SmartScreen noch nicht bekannt ist; es handelt sich nicht um einen Malware-Fund. Fahre nur fort,
wenn du das Archiv von der Release-Seite heruntergeladen hast **und** die Prüfsumme (und idealerweise die Signatur) erfolgreich überprüft wurde:

- Klicke auf **Weitere Informationen** und dann auf **Trotzdem ausführen** (einmal pro Programm und Version), oder
- besser noch vor dem Entpacken: Rechtsklick auf die `.zip`-Datei → **Eigenschaften** → **Zulassen** aktivieren → **OK** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). Die entpackten Dateien tragen dann keine Markierung „aus dem Internet heruntergeladen“, und
  SmartScreen fragt nicht für jedes Programm nach.

Wenn **Smart App Control** aktiviert ist (Windows 11), können unsignierte Programme ohne Schaltfläche *Trotzdem ausführen* blockiert werden. Verwende
stattdessen das [.NET-Tool](#net-tool) oder das [Docker-Image](#docker-image); das Abschalten von Smart App Control betrifft das gesamte System und wird
nicht allein für ContextIndex empfohlen.

## macOS Gatekeeper {#macos-gatekeeper}

Die Programme im Archiv `osx-arm64` sind ad hoc signiert (wie von Apple Silicon verlangt), aber nicht von Apple notarisiert. Wenn das Archiv über einen Browser
heruntergeladen wurde, markiert macOS es als unter Quarantäne gestellt. Beim Start von `web/ContextIndex.Web` oder `cli/contextindex` erscheint eine Meldung wie diese:

> **"contextindex" Not Opened** - Apple could not verify "contextindex" is free of malware that may harm your Mac or compromise your
> privacy. (Older versions: *"contextindex" cannot be opened because the developer cannot be verified.*)

Fahre erst fort, nachdem die Prüfsumme (und idealerweise die Signatur) erfolgreich überprüft wurde. Entferne die Quarantänemarkierung einmalig vom entpackten Ordner:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

Alternativ nach dem ersten blockierten Start: **Systemeinstellungen → Datenschutz & Sicherheit → Dennoch öffnen** (macOS 15 und neuer; bei älteren
Versionen Rechtsklick auf das Programm → **Öffnen**). Das Archiv enthält viele native Bibliotheken, daher ist der Befehl `xattr` der praktische Weg.
Dateien, die mit `curl` oder `gh release download` heruntergeladen werden, werden nicht unter Quarantäne gestellt. Mehr zu macOS: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

Es erscheint keine Meldung; das System prüft keine Signaturen. Überprüfe die Prüfsumme (und die Signatur) trotzdem, bevor du das Archiv entpackst.

## .NET-Tool {#net-tool}

Die CLI als .NET-Tool (`ContextIndex.Cli*.nupkg`, [CLI-Installation](../cli/index.md#net-tool)) wird weder von SmartScreen noch von
Gatekeeper geprüft und zeigt keine Warnung, denn sie wird über `dotnet` ausgeführt (ohne eigene unsignierte ausführbare Datei), und die Pakete haben keine NuGet-Signatur.
Überprüfe die heruntergeladenen `.nupkg`-Dateien mit [Schritt 2](#checksum) und [Schritt 3](#signature) (die Dateien sind in `SHA256SUMS.txt` aufgeführt) und
installiere sie anschliessend **nur** aus diesem Ordner:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

`--source <folder>` stellt sicher, dass kein gleichnamiges Paket aus einem anderen Feed stammt; die Pakete werden nicht auf nuget.org veröffentlicht.

## Docker-Image {#docker-image}

Das Image `ghcr.io/context-index/contextindex` wird anhand seines Digests signiert (die Versionshinweise nennen das Tag und den Digest). Docker selbst zeigt
keine Warnung an und prüft die Signatur nicht. Überprüfe sie daher, bevor du eine neue Version verwendest:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

Prüfe nach `docker compose … pull`, ob das Tag, das du ausführst, auf den überprüften Digest verweist:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Einführung in Organisationen {#enterprise}

Ohne Codesignaturzertifikat gibt es keinen Herausgeber, den man zulassen könnte. Verwaltete Geräte lassen ContextIndex daher über den
Hash oder die Quelle zu:

- **Einmal zentral prüfen.** Eine Administratorin oder ein Administrator führt die Schritte 2 bis 4 auf einem Staging-Rechner aus und legt
  die geprüften Dateien auf eine interne Freigabe oder in ein Artefakt-Repository. Die Geräte installieren nur von dort; die meisten
  Softwareverteilungen können den SHA-256 aus `SHA256SUMS.txt` verlangen.
- **Windows.** Lass die geprüften Dateien über den Hash zu, nicht über den Herausgeber: mit einem Datei-Hash-Indikator (Zulassen) in
  Microsoft Defender for Endpoint oder einer Hash-Regel in App Control for Business (WDAC) oder AppLocker. Jede Version hat neue Hashes,
  passe die Regeln also mit jedem Release an. Dateien, die von einer internen Freigabe kopiert oder aus der `.msi` über Intune oder
  Configuration Manager installiert werden, tragen keine Markierung „aus dem Internet heruntergeladen“, daher fragt SmartScreen nicht.
  Smart App Control kennt keine Ausnahmen pro Programm; verwaltete Geräte verwenden meist stattdessen App Control for Business.
- **macOS.** Dateien, die deine Geräteverwaltung kopiert oder installiert, werden nicht unter Quarantäne gestellt, daher fragt
  Gatekeeper nicht. Laden Benutzer das Archiv selbst herunter, entfernen sie die Quarantäne-Markierung nach den Prüfungen
  ([oben](#macos-gatekeeper)).
- **Docker und Kubernetes.** Starte das Image über seinen geprüften Digest (`image@sha256:…`), nicht über den Tag. Eine
  Zulassungsrichtlinie (zum Beispiel der Sigstore policy-controller oder Kyverno) kann die schlüssellose Signatur mit der Identität aus
  [Schritt 3](#signature) verlangen.
- **Netzwerke ohne Internetzugang.** Kopiere `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` und den öffentlichen Schlüssel zusammen mit den
  Dateien: Die Schritte 2 und 4 funktionieren offline.

## Was die Prüfungen dir nicht sagen {#limits}

Die Prüfungen beweisen, dass eine Datei oder ein Image unverändert ist und von der Release-Pipeline von `context-index/ContextIndex` aus einem Commit des
Repositorys erstellt wurde. Die Prüfungen sind keine Sicherheitsüberprüfung des Codes. Wie Releases erstellt und freigegeben werden:
[Mitwirken und Releases](../developer-guide/contributing#checksums-and-signatures).

## Verwandte Seiten {#related-pages}

- [Installation](./index.md): die Dateien eines Releases.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Updates](../administration/updates): Der integrierte Download prüft die Prüfsumme, aber nicht die Signatur.
