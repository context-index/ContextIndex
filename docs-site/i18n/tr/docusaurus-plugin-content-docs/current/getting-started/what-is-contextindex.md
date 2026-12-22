---
title: "ContextIndex nedir?"
description: "Kodunuzu ve belgelerinizi dizinleyen ve kodlama ajanlarınıza kaynaklarla desteklenen kanıtlarla yanıt veren, önce çevrimdışı çalışmayı esas alan bir bilgi motoru."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import ThemedImage from '@theme/ThemedImage';
import useBaseUrl from '@docusaurus/useBaseUrl';

ContextIndex, **yazılım projeleri için bir bilgi ve bağlam motorudur**. Klasörlerden ve Git depolarından kaynak kodunuzu, belgelerinizi ve
yapılandırmanızı okur, bunlardan aranabilir bir dizin ve bilgi grafı oluşturur ve bunlarla ilgili soruları yanıtlar: web arayüzünde,
HTTP API üzerinden, komut satırında ve Claude Code, VS Code veya Cursor gibi kodlama ajanlarının araçları çağırmak için kullandığı
arayüz olan **Model Context Protocol (MCP)** aracılığıyla.

Bir ajan, binlerce dosyayı okumak yerine *"Orders tablosunu değiştirirsem hangi uygulamalar, hizmetler, tablolar ve tetikleyiciler
etkilenebilir?"* diye sorabilir ve bağımlılık yollarını, her ilişkinin kesinlik düzeyini ve kaynağın tam dosya ve satırını içeren
gruplandırılmış bir yanıt alabilir.

Her şey kendi makinenizde veya kendi sunucunuzda çalışır. Bulut hizmeti veya hesap gerekmez. Ağ yalnızca bir model indirdiğinizde,
yapay zekâ sohbetinin isteğe bağlı web aramasını kullandığınızda veya anonim kullanım istatistiklerini gönderdiğinizde ve güncelleme denetimi
için (varsayılan olarak açık, GitHub'a kurulum verisi içermeyen günde bir istek; yöneticiler kapatabilir) kullanılır.

## Neler yapar {#what-it-does}

| Alan | Sunduğu özellikler | Daha fazlası |
|---|---|---|
| **Dizinleme** | Proje başına istenilen sayıda salt okunur klasör ve Git deposu: belgeler (Markdown, metin, HTML ve SVG diyagramları, Mermaid), kod (anlamsal analizcilerle C#, SQL ve Dart/Flutter; yapısal bir analizciyle TypeScript, JavaScript, Python, Java, Kotlin, Go, Rust, PHP, Ruby, Swift, C/C++, shell, PowerShell ve daha fazlası) ve yapılandırma (YAML, JSON, TOML, INI, Dockerfiles, Makefiles, derleme bildirim dosyaları). Artımlı çalışır: yalnızca değişen dosyalar yeniden okunur. | [Projeler](../user-guide/projects), [Dizinleme işleri](../user-guide/indexing-jobs) |
| **Ara** | Hibrit arama: anahtar kelime araması (BM25) ve yerel embedding'ler üzerinde anlamsal arama; tek bir sıralamada birleştirilir. Proje, tür, dal ve yol filtreleri ile satır numaralı alıntılar sunar. | [Ara](../user-guide/search) |
| **Bilgi grafı** | Uygulamalar, hizmetler, sınıflar, metotlar, uç noktalar, tablolar, sütunlar, anahtarlar, tetikleyiciler, yordamlar ve aralarındaki ilişkiler; her biri bir kesinlik düzeyiyle sunulur: *doğrulanmış*, *belgelenmiş*, *çıkarımsal* veya *bilinmiyor*. | [Bilgi Gezgini](../user-guide/knowledge-explorer), [Graf gezgini](../user-guide/graph-explorer) |
| **Etki Analizi** | Bir varlık değiştirildiğinde bağımlılıkların her iki yönünde, projeler arasında da nelerin etkilenebileceğini yollar, döngüler ve bir Mermaid diyagramıyla gösterir. | [Etki Analizi](../user-guide/impact-analysis) |
| **Yapay zekâ sohbeti** (isteğe bağlı, varsayılan olarak açık; indirilmiş bir model gerektirir) | Yerel bir dil modelinden (llama.cpp, CPU üzerinde veya Vulkan aracılığıyla GPU üzerinde), dizinlenen kanıtlara dayanan ve doğrulanmış kaynak atıfları içeren yanıtlar. | [Yapay zekâ sohbeti](../user-guide/ai-chat), [Yerel yapay zekâ modelleri](../user-guide/local-ai-models) |
| **MCP sunucusu** | Kodlama ajanları için salt okunur araçlar: arama, belgeler, tablolar, varlıklar, ilişkiler, bağımlılıklar, etki, mimari, proje yapısı, dizinleme durumu, token kullanımı ve eklenti verileri; numaralandırılmış, tıklanabilir kaynaklarla. Yerel olarak stdio üzerinden, uzaktan ise API anahtarı veya OAuth ile HTTP üzerinden çalışır. | [MCP](../mcp/), [Bir istemci bağlayın](../mcp/connect-a-client) |
| **HTTP API ve CLI** | `/api/docs` adresinde etkileşimli belgeleri bulunan sürümlenmiş bir REST API ve dizinleme, arama, kullanıcılar, modeller, yedeklemeler ve geçişler için `contextindex` komut satırı aracı. | [HTTP API](../http-api/), [CLI başvurusu](../cli/) |
| **Ekip sunucusu** | HTTPS arkasında Merkezi mod, pgvector ile PostgreSQL, kurumsal oturum açma (OpenID Connect), roller ve proje izinleri, API anahtarları, denetim günlüğü, izleme ve bildirimler. | [Dağıtım modları](../administration/deployment-modes) |

Web arayüzü dokuz dilde (İngilizce, Almanca, Fransızca, İspanyolca, İtalyanca, Portekizce, Türkçe, Yunanca ve Arapça),
açık temayla kullanılabilir; koyu tema, eklenti kataloğundan ücretsiz edinilen [Dark Mode](../plugins/dark-mode.mdx) eklentisidir.

## Neler yapmaz {#what-it-does-not-do}

- **Kaynaklarınızı asla değiştirmez.** Klasörler ve depolar yalnızca okunur. ContextIndex yalnızca kendi veritabanlarına ve kendi
  [veri dizinine](../administration/data-directory) yazar.
- **Tahminlerini gizlemez.** Bir ayrıştırıcı veya derleyici tarafından bulunan ilişki *doğrulanmış*; belgelerde belirtilen ilişki
  *belgelenmiş*; ada dayalı bir tahmin ise *çıkarımsal* olarak işaretlenir ve yalnızca istediğinizde gösterilir. Çözümlenemeyen
  başvurular, çözümlenmemiş olarak bildirilir.
- **Gizli bilgileri dizinlemez.** `.env` dosyaları, özel anahtarlar, sertifikalar, kimlik bilgisi dosyaları ve benzeri dosyalar,
  klasörün ayarları ne olursa olsun asla dizinlenmez.
- **Buluta ihtiyaç duymaz.** Embedding modelleri ve sohbet modelleri yerel olarak çalışır. Dışarıya yapılan her bağlantıyı siz başlatırsınız
  veya kapatabilirsiniz: model indirmeleri, güncelleme denetimi (varsayılan olarak açıktır; yöneticiler **Yönetim → Güncellemeler** altından kapatır), yapay zekâ sohbetinin web araması ve
  anonim kullanım istatistikleri (ilk çalıştırma kurulumunda bir seçenektir; daha sonra **Yönetim → Kullanım istatistikleri** altında bulunur).

## Bileşenler birlikte nasıl çalışır {#how-the-parts-fit-together}

<ThemedImage
  alt="ContextIndex nasıl çalışır: Kodunuz, belgeleriniz ve veritabanı şemalarınız kendi bilgisayarınızda analiz edilir, gömülür ve bir bilgi grafında dizinlenir; siz ve yapay zekâ kodlama ajanları (MCP ve HTTP API üzerinden) kaynakları dosya ve satıra kadar belirtilen yanıtlar alırsınız."
  sources={{
    light: useBaseUrl('/img/diagrams/how-it-works-light.svg'),
    dark: useBaseUrl('/img/diagrams/how-it-works-dark.svg'),
  }}
/>

ContextIndex iki programdan oluşur:

- **Web sunucusu** (`ContextIndex.Web`): web arayüzü, HTTP API, uzak MCP uç noktası (`/mcp`) ve arka planda
  dizinleme. Varsayılan olarak yalnızca aynı makineden erişilebilen `http://127.0.0.1:5184` adresinde dinler.
- **Komut satırı aracı** (`contextindex`): terminalde dizinleme, arama ve yönetim ile bir kodlama ajanının stdio üzerinden
  kendiliğinden başlattığı **yerel MCP sunucusu** (`contextindex mcp`).

Her ikisi de aynı veri dizinini ve aynı veritabanlarını kullanır. Bu belgelerde kullanılan terimler
[Kavramlar ve sözlük](./concepts) sayfasında açıklanmıştır.

## Kimler içindir {#who-it-is-for}

| Kullanıcı | Tipik kurulum |
|---|---|
| Kendi makinesinde çalışan bir geliştirici | Sürüm arşivi, SQLite, Yerel mod. Kodlama ajanınız `contextindex mcp` komutunu başlatır. |
| Bir ekip | HTTPS arkasında Merkezi modda merkezi bir sunucu, pgvector ile PostgreSQL, kurumsal oturum açma, API anahtarlarıyla uzak MCP. |
| Değerlendirme yapanlar | SQLite ve depolarınızdan bir veya ikisiyle sürüm arşivi veya Docker Compose. |

## Sonraki adımlar {#next-steps}

- [Sistem gereksinimleri](./system-requirements): makinenizin ihtiyaç duyduğu özellikler.
- [Hızlı başlangıç](./quick-start): indirmeden ilk aramaya ve bağlanan ilk kodlama ajanına kadar.
- [Kurulum](../installation/): her platform için ayrıntılar.
