---
title: "Verificar uma transferência"
description: "Verifique se uma transferência do ContextIndex é exatamente o ficheiro criado pelo pipeline de publicação: a soma de verificação SHA-256, a assinatura sem chave de SHA256SUMS.txt, a proveniência da compilação, a assinatura da imagem Docker e os avisos do SmartScreen e do Gatekeeper."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Cada versão do ContextIndex no [GitHub](https://github.com/context-index/ContextIndex/releases) inclui o necessário para verificar se um
ficheiro é exatamente aquele que o pipeline de publicação do projeto criou:

| Ficheiro / verificação | O que comprova |
|---|---|
| `SHA256SUMS.txt` | A soma de verificação SHA-256 de cada ficheiro da versão (arquivos, pacotes de instalação `.msi`, `.pkg`, `.deb` e `.rpm`, pacotes `.nupkg`, SBOMs). |
| `SHA256SUMS.txt.sigstore.json` | Uma assinatura sem chave do [Sigstore](https://www.sigstore.dev/) de `SHA256SUMS.txt`, criada pelo pipeline de publicação de `context-index/ContextIndex`. |
| `SHA256SUMS.txt.sig` | A assinatura própria do proprietário sobre `SHA256SUMS.txt` com a chave de assinatura de versões do projeto, adicionada offline depois de a versão ser publicada. O pipeline de lançamento nunca tem esta chave. |
| Proveniência da compilação (`gh attestation verify`) | Que repositório, workflow e commit criaram cada ficheiro. |
| Assinatura da imagem de contentor (`cosign verify`) | A imagem `ghcr.io/context-index/contextindex` foi enviada e assinada pelo mesmo pipeline, por digest. |

Os programas do ContextIndex **não são assinados com um certificado pago de assinatura de código** (sem assinatura Windows Authenticode, sem Apple Developer ID
nem notarização). É uma escolha deliberada para um produto gratuito; o programa funciona da mesma forma em qualquer dos casos. O efeito visível é um
aviso do Windows SmartScreen ou do macOS Gatekeeper na primeira vez que inicia um programa a partir de um arquivo transferido
([abaixo](#windows-smartscreen)). As verificações desta página substituem a confiança que um certificado lhe daria.

Os comandos usam a versão `0.9.0` como exemplo; use a versão que transferiu.

## 1. Transferir apenas a partir da página da versão {#download}

Transfira os ficheiros de `https://github.com/context-index/ContextIndex/releases`, juntamente com `SHA256SUMS.txt` (e, para o passo 3,
`SHA256SUMS.txt.sigstore.json`), para uma única pasta. Não use cópias de outros sites ou espelhos.

## 2. Verificar a soma de verificação {#checksum}

A soma de verificação mostra que o ficheiro não foi alterado nem danificado após a criação da versão. `SHA256SUMS.txt` tem uma linha por ficheiro:
`<sha256>  <file name>`.

**Windows** (PowerShell 5.1 ou 7), na pasta de transferências:

```powershell
Get-Content .\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '  ', 2
    if (Test-Path -LiteralPath $name) {
        $actual = (Get-FileHash -LiteralPath $name -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -eq $hash) { "OK        $name" } else { "MISMATCH  $name  - do not use this file" }
    }
}
```

Apenas um ficheiro:

```powershell
Get-FileHash .\contextindex-0.9.0-win-x64.zip -Algorithm SHA256   # compare with the line of that file in SHA256SUMS.txt
```

**macOS** (Terminal), na pasta de transferências:

```bash
grep '  contextindex-0.9.0-osx-arm64.tar.gz$' SHA256SUMS.txt | shasum -a 256 -c
# contextindex-0.9.0-osx-arm64.tar.gz: OK
```

**Linux**, na pasta de transferências (verifica todos os ficheiros transferidos e ignora os que não transferiu):

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
# contextindex-0.9.0-linux-x64.tar.gz: OK
```

Qualquer resultado diferente de `OK` (ou `MISMATCH` no PowerShell) significa: elimine o ficheiro e transfira-o novamente da página da versão. Se continuar
a não corresponder, não o use e [comunique o problema](../developer-guide/contributing#reporting-vulnerabilities).

## 3. Verificar a assinatura de SHA256SUMS.txt (recomendado) {#signature}

Uma soma de verificação, por si só, apenas comprova que o ficheiro corresponde a `SHA256SUMS.txt`. A assinatura comprova que o próprio `SHA256SUMS.txt` foi criado pelo
pipeline de publicação do repositório, pelo que, em conjunto, abrangem todos os ficheiros da versão. A assinatura é *sem chave*: foi criada com um
certificado de curta duração emitido para a execução do workflow do GitHub Actions e está registada no registo público de transparência do Sigstore
([Rekor](https://search.sigstore.dev/)). Não existe nenhuma chave do projeto que tenha de transferir ou em que tenha de confiar.

Instale o [cosign](https://docs.sigstore.dev/cosign/system_config/installation/) 3.0 ou posterior (por exemplo, `brew install cosign`, ou o
binário para a sua plataforma disponível nas [versões do cosign](https://github.com/sigstore/cosign/releases)) e, em seguida, na pasta de transferências:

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

O que significa a identidade: apenas o workflow `.github/workflows/release.yml` do repositório `context-index/ContextIndex`, iniciado a partir de
`main`, de uma branch de manutenção `release/X.Y` ou por uma tag de pré-lançamento `vX.Y.Z-…`, assinado pelo GitHub Actions (o emissor OIDC). Uma
assinatura de qualquer outro repositório, fork, workflow ou branch falha a verificação. Execute depois o [passo 2](#checksum): um ficheiro que corresponda a um
`SHA256SUMS.txt` corretamente assinado é o ficheiro que o pipeline criou.

Opcionalmente, com a [CLI do GitHub](https://cli.github.com/): a proveniência da compilação identifica o repositório, o workflow e o commit exato:

```bash
gh attestation verify contextindex-0.9.0-linux-x64.tar.gz --repo context-index/ContextIndex
```

## 4. Verificar a assinatura do proprietário {#owner-signature}

O passo 3 prova qual pipeline criou a versão. Além disso, o proprietário do projeto assina offline o `SHA256SUMS.txt` de cada versão
oficial com a chave de assinatura de versões do próprio projeto, depois de a versão ser publicada. O pipeline de lançamento nunca tem
esta chave, por isso esta assinatura continua válida mesmo que o pipeline ou uma conta do GitHub fossem usados indevidamente. Transfira
`SHA256SUMS.txt.sig` da página da versão para a mesma pasta. Se uma versão ainda não tiver `SHA256SUMS.txt.sig`, o proprietário ainda
não a assinou: volte a verificar mais tarde e, entretanto, confie nos passos 2 e 3.

A chave pública (ECDSA P-256) também está no repositório como [`keys/release-signing.pem`](https://github.com/context-index/ContextIndex/blob/main/keys/release-signing.pem). Guarde-a como
`release-signing.pem`:

```text
-----BEGIN PUBLIC KEY-----
MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEjfqGYChp+AyFZyQQQSelBZzZnffs
ftAYlAurTDpGVdFdrriDUV+aCvSPig/zlZK6/Yi8QhPnziqjeRIPn8/1Dw==
-----END PUBLIC KEY-----
```

A sua impressão digital (SHA-256 da chave) tem de ser `8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40`. Compare-a com uma segunda fonte (esta página e o repositório) antes de confiar na chave.

**Linux e macOS** (OpenSSL ou LibreSSL), na pasta de transferência:

```bash
openssl pkey -pubin -in release-signing.pem -outform DER | shasum -a 256
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40  -
openssl dgst -sha256 -verify release-signing.pem -signature SHA256SUMS.txt.sig SHA256SUMS.txt
# Verified OK
```

**Windows** (PowerShell 7), na pasta de transferência:

```powershell
$key = [Security.Cryptography.ECDsa]::Create()
$key.ImportFromPem((Get-Content .\release-signing.pem -Raw))
-join ([Security.Cryptography.SHA256]::HashData($key.ExportSubjectPublicKeyInfo()) | ForEach-Object { $_.ToString('x2') })
# 8d20eaba3e3dfd5a0814807dea82da22029b531167e268cd9c00168f35f4ed40
$key.VerifyData([IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt"), [IO.File]::ReadAllBytes("$PWD\SHA256SUMS.txt.sig"), 'SHA256', 'Rfc3279DerSequence')
# True
```

Num clone do repositório, `scripts/release/verify-owner-signature.sh` (Linux, macOS) e `scripts/release/verify-owner-signature.ps1`
(Windows PowerShell 5.1 e 7) fazem as duas verificações com a chave do repositório, por exemplo `scripts/release/verify-owner-signature.sh ~/Downloads/SHA256SUMS.txt`.

`Verification failure` (ou `False`) significa: não use os ficheiros listados em `SHA256SUMS.txt` e
[comunique-o](../developer-guide/contributing#reporting-vulnerabilities). O formato, para outras ferramentas: ECDSA P-256 sobre o SHA-256
de `SHA256SUMS.txt`, codificada em DER.

## Windows SmartScreen {#windows-smartscreen}

Quando inicia `web\ContextIndex.Web.exe` ou `cli\contextindex.exe` a partir do arquivo para Windows pela primeira vez, o Windows pode mostrar:

> **Windows protected your PC**
> Microsoft Defender SmartScreen prevented an unrecognized app from starting. Running this app might put your PC at risk.
> App: ContextIndex.Web.exe · Publisher: Unknown publisher

Isto acontece porque o programa não tem uma assinatura Authenticode e é novo para o SmartScreen; não se trata de uma deteção de malware. Continue apenas
se tiver transferido o arquivo da página da versão **e** a soma de verificação (e, idealmente, a assinatura) tiver sido validada:

- clique em **Mais informações** e depois em **Executar mesmo assim** (uma vez por programa e versão), ou
- de preferência, antes de extrair: clique com o botão direito do rato no `.zip` → **Propriedades** → selecione **Desbloquear** → **OK** (PowerShell:
  `Unblock-File .\contextindex-0.9.0-win-x64.zip`). Os ficheiros extraídos ficam assim sem a marca «transferido da Internet» e o
  SmartScreen não pede confirmação para cada programa.

Com o **Controlo Inteligente de Aplicações** ativado (Windows 11), os programas não assinados podem ser bloqueados sem um botão *Executar mesmo assim*. Use a
[ferramenta .NET](#net-tool) ou a [imagem Docker](#docker-image) em alternativa; desativar o Controlo Inteligente de Aplicações é uma decisão que afeta todo o sistema e que
não se recomenda apenas por causa do ContextIndex.

## macOS Gatekeeper {#macos-gatekeeper}

Os programas do arquivo `osx-arm64` têm uma assinatura ad hoc (conforme exigido pelo Apple Silicon), mas não são notarizados pela Apple. Quando um navegador
transfere o arquivo, o macOS marca-o como estando em quarentena, e iniciar `web/ContextIndex.Web` ou `cli/contextindex` mostra uma mensagem como:

> **"contextindex" Not Opened** - Apple could not verify "contextindex" is free of malware that may harm your Mac or compromise your
> privacy. (Older versions: *"contextindex" cannot be opened because the developer cannot be verified.*)

Continue apenas depois de validar a soma de verificação (e, idealmente, a assinatura). Remova a marca de quarentena da pasta extraída uma única vez:

```bash
xattr -dr com.apple.quarantine ~/Applications/contextindex-0.9.0-osx-arm64
```

Em alternativa, após o primeiro início bloqueado: **Definições do Sistema → Privacidade e segurança → Abrir mesmo assim** (macOS 15 e posterior; nas versões
anteriores, clique com o botão direito do rato no programa → **Abrir**). O arquivo contém muitas bibliotecas nativas, pelo que o comando `xattr` é a forma prática.
Os ficheiros transferidos com `curl` ou `gh release download` não são colocados em quarentena. Mais sobre macOS: [macOS](./macos#gatekeeper-and-quarantine).

## Linux {#linux}

Não é mostrado nada; o sistema não verifica assinaturas. Ainda assim, verifique a soma de verificação (e a assinatura) antes de extrair o arquivo.

## Ferramenta .NET {#net-tool}

A CLI como ferramenta .NET (`ContextIndex.Cli*.nupkg`, [instalação da CLI](../cli/index.md#net-tool)) não é verificada pelo SmartScreen nem pelo
Gatekeeper e não mostra qualquer aviso: é executada através de `dotnet` (sem um executável próprio não assinado), e os pacotes não são assinados pelo NuGet.
Verifique os ficheiros `.nupkg` que transferiu com o [passo 2](#checksum) e o [passo 3](#signature) (estão listados em `SHA256SUMS.txt`) e depois
instale **apenas** a partir dessa pasta:

```bash
dotnet tool install -g ContextIndex.Cli --version 0.9.0 --source ./contextindex-0.9.0
```

`--source <folder>` garante que nenhum pacote com o mesmo nome vem de outro feed; os pacotes não são publicados em nuget.org.

## Imagem Docker {#docker-image}

A imagem `ghcr.io/context-index/contextindex` é assinada por digest (as notas de versão indicam a tag e o digest). O próprio Docker não mostra
qualquer aviso nem verifica a assinatura, pelo que deve verificá-la antes de usar uma nova versão:

```bash
cosign verify ghcr.io/context-index/contextindex@sha256:<digest from the release notes> \
  --certificate-identity-regexp '^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$' \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify oci://ghcr.io/context-index/contextindex:0.9.0 --repo context-index/ContextIndex   # optional: build provenance
```

Após `docker compose … pull`, confirme que a tag que executa corresponde ao digest verificado:

```bash
docker image inspect --format '{{index .RepoDigests 0}}' ghcr.io/context-index/contextindex:0.9.0
```

## Implementação em organizações {#enterprise}

Sem certificado de assinatura de código não há editor a permitir, por isso os dispositivos geridos permitem o ContextIndex por hash ou
por origem:

- **Verificar uma vez, de forma centralizada.** Um administrador executa os passos 2 a 4 numa máquina de testes e coloca os ficheiros
  verificados numa partilha interna ou num repositório de artefactos. Os dispositivos instalam apenas a partir daí; a maioria das
  ferramentas de distribuição de software pode exigir o SHA-256 de `SHA256SUMS.txt`.
- **Windows.** Permita os ficheiros verificados por hash, não por editor: um indicador de hash de ficheiro (Permitir) no Microsoft
  Defender for Endpoint, ou uma regra de hash no App Control for Business (WDAC) ou no AppLocker. Cada versão tem hashes novos, por isso
  atualize as regras em cada versão. Os ficheiros copiados de uma partilha interna ou instalados a partir do `.msi` pelo Intune ou pelo
  Configuration Manager não têm a marca «transferido da Internet», pelo que o SmartScreen não pergunta. O Smart App Control não tem
  exceções por programa; os dispositivos geridos costumam usar o App Control for Business em vez dele.
- **macOS.** Os ficheiros que a sua ferramenta de gestão de dispositivos copia ou instala não ficam em quarentena, pelo que o Gatekeeper
  não pergunta. Quando os utilizadores transferem o arquivo eles próprios, removem a marca de quarentena depois das verificações
  ([acima](#macos-gatekeeper)).
- **Docker e Kubernetes.** Execute a imagem pelo seu digest verificado (`image@sha256:…`), não pela etiqueta. Uma política de admissão
  (por exemplo o Sigstore policy-controller ou o Kyverno) pode exigir a assinatura sem chave com a identidade do [passo 3](#signature).
- **Redes sem acesso à Internet.** Copie `SHA256SUMS.txt`, `SHA256SUMS.txt.sig` e a chave pública juntamente com os ficheiros: os passos
  2 e 4 funcionam offline.

## O que as verificações não lhe dizem {#limits}

Comprovam que um ficheiro ou uma imagem não sofreu alterações e foi criado pelo pipeline de publicação de `context-index/ContextIndex` a partir de um commit do
repositório. Não constituem uma revisão de segurança do código. Como as versões são criadas e aprovadas:
[Contribuições e versões](../developer-guide/contributing#checksums-and-signatures).

## Páginas relacionadas {#related-pages}

- [Instalação](./index.md): os ficheiros de uma versão.
- [Windows](./windows), [Linux](./linux), [macOS](./macos), [Docker](./docker).
- [Atualizações](../administration/updates): a transferência integrada verifica a soma de verificação, mas não a assinatura.
