---
title: "Sorun giderme"
description: "Mesaja, ekrana veya belirtiye göre çözümü bulun ve yardım istemeden önce gerekli bilgileri toplayın."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex'in gösterdiği her mesajın bir nedeni ve bu belgelerde bir çözümü vardır. Sayfanın üst kısmındaki arama kutusunda
mesajın tam metnini arayın veya aşağıdaki belirtilerden başlayın.

## Belirtiye göre {#by-symptom}

| Belirti | Sayfa |
|---|---|
| ContextIndex başlangıçta kapanıyor, sayfaya erişilemiyor, *400 Bad Request*, yükseltme reddediliyor | [ContextIndex başlamıyor](./troubleshooting/startup-problems) |
| Yanlış parola, kilitli hesap, *Harici oturum açma başarısız oldu*, oturumun kapanması, kurulum token'ı | [Oturum açma sorunları](./troubleshooting/sign-in-problems) |
| PostgreSQL bağlantı testi başarısız oluyor (bağlantı, kimlik doğrulama, TLS, CREATEDB, çalışma zamanı rolü) | [PostgreSQL bağlantı denetimleri başarısız oluyor](./troubleshooting/postgresql-connection) |
| *pgvector kullanılabilir* veya *Yeni veritabanlarında pgvector* denetimi başarısız oluyor | [pgvector kullanılamıyor](./troubleshooting/pgvector-not-available) |
| Dizinleme çalışması başarısız oluyor, hatalarla tamamlanıyor, kuyrukta kalıyor, dosyalar veya klasörler eksik | [Dizinleme sorunları](./troubleshooting/indexing-problems) |
| GPU bulunmasına rağmen yerel yapay zekâ sohbeti CPU üzerinde çalışıyor | [GPU kullanılmıyor](./troubleshooting/gpu-not-used) |
| Kodlama ajanı ContextIndex'i başlatamıyor veya ContextIndex'e erişemiyor, hiçbir proje görmüyor, 401 alıyor | [Kodlama ajanı ContextIndex'i kullanamıyor](./troubleshooting/mcp-connection) |

## Ekrana göre {#by-screen}

| Ekran | Sorunların açıklandığı yer |
|---|---|
| İlk çalıştırma kurulumu | [İlk çalıştırma kurulumu → Mesajlar ve çözümler](./getting-started/first-run-setup#messages-and-solutions) |
| Oturum aç | [Oturum açma sorunları](./troubleshooting/sign-in-problems#the-messages) |
| İzleme → Dizinleme İşleri | [Dizinleme sorunları](./troubleshooting/indexing-problems) |
| Yapay zekâ → Yerel yapay zekâ modelleri | [Yerel yapay zekâ modelleri](./user-guide/local-ai-models), [GPU kullanılmıyor](./troubleshooting/gpu-not-used) |
| Yönetim → Veritabanı bağlantıları | [PostgreSQL bağlantı denetimleri başarısız oluyor](./troubleshooting/postgresql-connection) |
| Yönetim → Veritabanı | [PostgreSQL bağlantı denetimleri başarısız oluyor → Yönetim → Veritabanı](./troubleshooting/postgresql-connection#administration--database-the-management-database) |
| Yönetim → Tanılama → Kaynak klasör politikası | [Dizinleme sorunları → Kaynak politikası](./troubleshooting/indexing-problems#the-source-policy) |

## Yardım istemeden önce bilgi toplama {#collect-information-before-asking-for-help}

1. Metin olarak kopyalanmış **mesajın tam metni** (yalnızca ekran görüntüsü değil) ve nerede göründüğü.
2. **Sürüm**: `contextindex version` (sürüm, çalışma zamanı, platform).
3. **Kurulum**: sürüm arşivi, Docker veya kaynak koddan derleme; platform; Yerel veya Merkezi mod; SQLite veya PostgreSQL.
4. Sorunun oluştuğu zamanın öncesini ve sonrasını kapsayan **günlük**: konsol, `journalctl -u contextindex` veya `docker compose logs contextindex`.
5. **`contextindex info`**: JSON biçiminde sürüm, veri dizini, veritabanı ve modeller (bağlantı dizesi gizlenir).
6. Dizinleme için: çalışmanın tanılama bilgileri (İzleme → Dizinleme İşleri bölümünde çalışmayı seçin). GPU için: GPU panelindeki neden ve teknik
   ayrıntı.

Yöneticiler ayrıca **Yönetim → Tanılama** bölümünden bir tanılama paketi indirebilir (bkz.
[Tanılama](./administration/diagnostics)).

:::danger[Gizli bilgileri asla paylaşmayın]

Bir günlük, yapılandırma veya mesaj paylaşmadan önce parolaları, parola içeren bağlantı dizelerini, API anahtarlarını (`cix_…`), token'ları,
kurulum token'ını ve özel ana bilgisayar adlarını kaldırın. Yedekler ve `keys` klasörü gizli bilgiler içerir: bunları asla eklemeyin.

:::

## İlgili sayfalar {#related-pages}

- [Kurulum](./installation)
- [Yönetim ve yapılandırma](./administration)
