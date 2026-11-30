---
title: Yönetim ve yapılandırma
description: ContextIndex'i kimlerin yönettiği, hangi ayarların uygulamada ve hangilerinin yapılandırmada yapıldığı ve tüm yönetim sayfaları.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Bu bölüm, ContextIndex'i çalıştıran kişilere yöneliktir: dizüstü bilgisayarda kullanıcının kendisine, ekip sunucusunda ise yöneticilere.

## Kimler yönetebilir {#who-may-administer}

Bu bölümdeki sayfaları ve kullanıcı kılavuzundaki yönetim sayfalarını (panolar, modeller, eklentiler, OAuth istemcileri)
yalnızca **Yönetici** rolüne sahip kullanıcılar görür. İlk yönetici
[ilk çalıştırma kurulumunda](./getting-started/first-run-setup) oluşturulur; sonraki yöneticiler [Kullanıcılar ve Erişim](./administration/users-and-access) bölümünden veya
kimlik sağlayıcısındaki bir grup aracılığıyla ([Tek oturum açma](./administration/single-sign-on)) atanır. Yönetim sayfaları için tarayıcıda oturum açılmış olması gerekir. HTTP API üzerinden
yalnızca sahibi yönetici olan ve `admin` kapsamını taşıyan bir API anahtarı yönetim yapabilir ([anahtar kapsamları](./http-api/authentication#key-scopes));
diğer API anahtarları ve OAuth token'ları hiçbir zaman yapamaz.

## Uygulamada mı, yapılandırmada mı? {#application-or-configuration}

| | Uygulamada ayarlanır | Yapılandırmada ayarlanır |
|---|---|---|
| Nerede | Bu bölümdeki sayfalarda; yönetim veritabanında saklanır | `appsettings.json`, `ContextIndex__…` ortam değişkenleri, komut satırı |
| Kim | ContextIndex çalışırken yöneticiler; değişiklikler denetim günlüğüne kaydedilir | Sunucu başlamadan önce operatör |
| Ne | Dizinleme ve arama varsayılanları, saklama, kullanıcılar ve izinler, bildirim kanalları, izleme eşikleri, veritabanı bağlantıları, eklenti onayları, güncelleme denetimi, kullanım istatistikleri anahtarı, yapay zekâ sohbeti | Dağıtım modu, veri dizini, veritabanı, dış erişim adresi, proxy'ler, tek oturum açma, nelerin indirilebileceği veya erişime sunulabileceği, hız sınırları |
| Başvuru | Her ekranın sayfası | [Yapılandırma başvurusu](./administration/configuration-reference) |

Her ikisinin de bulunduğu durumlarda yapılandırma politikayı, uygulama ise bu politika içindeki seçimi belirler: `ContextIndex:Chat:Allowed=false` ayarı
sohbet anahtarını, `ContextIndex:Updates:Allowed=false` ayarı güncelleme denetimini, yapılandırılmış bir `ContextIndex:Database:Provider` ayarı ise
[Veritabanı](./administration/database) sayfasındaki veritabanı seçimini devre dışı bırakır.

## Sayfalar {#the-pages}

{/* ContextIndex Cloud (administration/contextindex-cloud) is not listed here on purpose; see docs-site/sidebars.ts. */}

| Sayfa | Amacı |
|---|---|
| [Yerel ve Merkezi mod](./administration/deployment-modes) | Tek makine veya ekip sunucusu. |
| [Hizmet olarak çalıştırma](./administration/running-as-a-service) | ContextIndex'i bilgisayarla birlikte başlatma (Windows hizmeti, systemd, launchd). |
| [Kullanıcılar ve Erişim](./administration/users-and-access) | Hesaplar, roller ve proje izinleri. |
| [Oturum açma yöntemleri](./administration/sign-in-methods) | İkinci faktörler, geçiş anahtarları, oturum açma bağlantıları ve SMS ile bunları kimin kullanması gerektiği. |
| [Parola kurtarma](./administration/password-recovery) | Kurtarma kodları, e-postayla sıfırlama bağlantıları ve bir yöneticinin yaptığı sıfırlamalar. |
| [Tek oturum açma](./administration/single-sign-on) | Şirketin kimlik sağlayıcısıyla oturum açma (OpenID Connect). |
| [OAuth istemcileri](./administration/oauth-clients) | OAuth ile oturum açan MCP istemcileri. |
| [Güvenlik ve Denetim](./administration/security-and-audit) | Denetim günlüğü. |
| [Tanılama](./administration/diagnostics) | Sistem sağlığı, yapılandırma ve tanılama paketi. |
| [İzleme ayarları](./administration/monitoring) | İzleme verilerinin toplanması, saklanması, uyarı eşikleri ve bütçeler. |
| [Gözlemlenebilirlik](./administration/observability) | OpenTelemetry ve Prometheus için metrikler, izler ve günlükler. |
| [Günlükler](./administration/logs) | Sunucu günlüğü: filtreler, girdiler, dışa aktarma ve silme. |
| [Bildirimler](./administration/notifications) | E-posta, Telegram ve webhook kanalları ve bu kanalların ilettiği olaylar. |
| [Veritabanı](./administration/database) | Yönetim veritabanı. |
| [Veritabanı bağlantıları](./administration/database-connections) | Proje veritabanları için PostgreSQL sunucusu. |
| [Vektör arama](./administration/vector-search) | Yerleşik vektör arama ve altyapının proje başına nasıl seçileceği. |
| [Ayarlar](./administration/settings) | Dizinleme, arama, dosya türleri, ekler, graflar ve saklama için varsayılanlar. |
| [Dizinleme performansı](./administration/indexing-performance) | Dizinleme çalıştırmalarının çalışanları, toplu işleri ve embedding zamanlayıcısı. |
| [Kaynak sınırları](./administration/resource-limits) | ContextIndex'in işlemcinin, GPU'ların ve NPU'ların ne kadarını kullanabileceği. |
| [Eklentiler](./administration/plugins) | Onaylı eklentiler, yayıncılar, paketler, genişletme noktaları ve GPU hızlandırma. |
| [Eklentiler bölümü](./plugins) | ContextIndex eklentileri, her biri için bir sayfa: hızlandırma paketleri ve Dark Mode. |
| [Güncellemeler](./administration/updates) | İsteğe bağlı güncelleme denetimi. |
| [Anonim kullanım istatistikleri](./administration/usage-statistics) | Gönderilen veriler, önizleme ve anahtar. |
| [Yapılandırma başvurusu](./administration/configuration-reference) | Tüm yapılandırma anahtarları. |
| [Veri dizini](./administration/data-directory) | Verilerin konumu, anahtar halkası, yedekler. |
| [Güvenliği sıkılaştırma](./administration/security-hardening) | Ekip sunucusu için kontrol listesi. |
