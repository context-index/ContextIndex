---
title: "Başlangıç"
description: "Buradan başla: ContextIndex'in ne yaptığı, makinenin gereksinimleri ve indirmeden ilk aramaya ve ilk kodlama ajanının bağlanmasına kadar izlenecek yol."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Bu bölüm seni sıfırdan çalışan bir kuruluma götürür: bir proje dizinlenmiş, sen bu projede arama yapmış olursun ve kodlama ajanın
dosyalarını tek tek okumak yerine ContextIndex'e sorar.

## İzlenecek yol {#the-path}

| Adım | Sayfa | Süre |
|---|---|---|
| 1. ContextIndex'in ne olduğunu ve dosyalarınla ne yaptığını anla | [ContextIndex nedir?](./getting-started/what-is-contextindex) | 3 dakika |
| 2. Makinenin uygun olup olmadığını kontrol et | [Sistem gereksinimleri](./getting-started/system-requirements) | 2 dakika |
| 3. İndir, başlat, yönetici hesabını oluştur, bir projeyi dizinle, arama yap, bir ajan bağla | [Hızlı başlangıç](./getting-started/quick-start) | 5 ila 10 dakika ve dizinleme süresi |
| 4. Kurulum sayfasının ayrıntıları: SQLite veya PostgreSQL, kurulum token'ı | [İlk çalıştırma kurulumu](./getting-started/first-run-setup) | gerektiğinde |
| 5. Her yerde kullanılan terimleri öğrenin: projeler, kaynak klasörler, parçalar, embedding'ler, varlıklar | [Kavramlar ve sözlük](./getting-started/concepts) | 5 dakika |

## Hangi kurulum? {#which-installation}

| Durum | Kurulum | Veritabanı |
|---|---|---|
| Kendi Windows bilgisayarın | [Windows](./installation/windows) | [SQLite](./installation/sqlite) (varsayılan) |
| Kendi Linux iş istasyonun | [Linux](./installation/linux) | SQLite |
| Apple Silicon işlemcili bir Mac | [macOS](./installation/macos) | SQLite |
| Kapsayıcılar veya hiçbir şey yüklemeden hızlı bir deneme | [Docker](./installation/docker) | SQLite veya overlay ile PostgreSQL |
| Bir ekip için sunucu | [Linux](./installation/linux) veya [Docker](./installation/docker), Merkezi mod | [pgvector ile PostgreSQL](./installation/postgresql) |

Tüm kurulumlar aynı özellikleri sunar. Yalnızca yerel yapay zekâ sohbetinin GPU hızlandırması platforma bağlıdır (x64 üzerinde Windows ve Linux;
bkz. [Sistem gereksinimleri](./getting-started/system-requirements#gpu-optional)).

## Başlangıçtan sonra {#after-the-start}

- [Kullanıcı kılavuzu](./user-guide), web arayüzünün tüm ekranlarını açıklar.
- [Yönetim ve yapılandırma](./administration), kullanıcıları, oturum açmayı, veritabanlarını, ayarları ve güvenliği kapsar.
- [Sorun giderme](./troubleshooting), sorunları mesajlara ve belirtilere göre listeler.
