---
title: Kodlama asistanlarında tıklanabilir kaynaklar
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

import Screenshot from '@site/src/components/Screenshot';

Claude Code veya Codex CLI kullanırken numaralı kaynaklar isteyin ve terminal yanıtındaki dosya ve satır bağlantısını açın. Cursor veya VS Code Copilot kullanırken bağlantıyı sohbetten açın. Dosyanın nasıl açılacağını ve belirtilen satıra gidilip gidilmeyeceğini terminal veya düzenleyici belirler. MCP kaynaklarını gösteren bir istemcide dizine alınan bölümü doğrudan açabilirsiniz.

İstemci çalışma klasörlerini bildirdiğinde ContextIndex kaynağı yerel kopyayla eşleştirir. Depo üst verileri yoksa benzersiz bir klasör adı yeterli olabilir. Eşleşme bulunamazsa kontrol paneli bağlantısı dizindeki satırları açar. Stdio ile kontrol paneli bağlantıları almak için `ContextIndex:PublicBaseUrl` değerini ayarlayın.

Profilinizde yerel dosyayı, kontrol panelini veya ikisini birden (varsayılan) seçin. HTTP kaydedilen seçimi kullanır. Stdio her iki hedefi de sunar. `cite_sources` istemi numaralandırılmış Markdown bağlantıları ister.

<Screenshot name="profile/citation-links" alt="Kodlama asistanlarında kaynak bağlantıları" />

Stdio ile `changedSinceIndexing`, hem yerel kopyanın farklı bir işleme geçtiğini hem de belirtilen satırların değiştiğini gösterir. `deletedLocally` durumunda yerel bağlantı sunulmaz. Yerel kopya istemci bilgisayarında bulunduğundan HTTP `unverified` durumunu bildirir.

[İstemciyi bağlama](./connect-a-client.md)
