---
title: "Eklentiler"
description: "ContextIndex’in eklentileri, her biri için bir sayfa: her birinin ne eklediği, ücretsiz olup olmadığı, neye ihtiyaç duyduğu, Eklenti kataloğundan nasıl kurulacağı, ayarları ve nelerin ölçüldüğü."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex hiçbir eklenti olmadan çalışır. **ContextIndex eklentileri** donanım hızlandırma
ve koyu tema ekler. ContextIndex tarafından yayımlanır, onun yayıncı anahtarıyla imzalanır ve her
ContextIndex sürümüyle tam olarak aynı sürüm numarasıyla yayımlanır ([sürüm eşzamanlılığı](../administration/plugins.mdx#version-lockstep)).

Eklentilerin nasıl yüklendiği, onaylandığı, lisanslandığı ve genişletme noktalarına bağlandığı eklenti sisteminin kendisidir ve Yönetim
altında anlatılır: [Eklentiler](../administration/plugins.mdx), [Eklenti verileri](../administration/plugin-data.mdx) ve
[Eklenti sayfaları, kartları ve temaları](../administration/plugin-ui.mdx).

Kurulu bir eklentinin sonraki adımını görmek için şu komutu çalıştırın `contextindex plugins status <plugin-id>`.

Genel bakışı, izinleri, lisansı, verileri ve teknik bilgileri görmek için eklentinin adını açın.

Ada, yayıncıya veya sağlanan özelliğe göre arayın. Filtrelerle işlem gerektiren eklentileri bulun ve satırdaki sonraki işlemi açın. Paket kurmak için yükleme düğmesini kullanın.

## Eklentiler {#the-plugins}

| Eklenti | Ne ekler |
|---|---|
| [NVIDIA hızlandırma](./nvidia-acceleration.mdx) | Embedding modelleri için NVIDIA’nın CUDA ve TensorRT for RTX’i, sohbet modelleri için llama.cpp’nin CUDA derlemesi. |
| [AMD hızlandırma](./amd-acceleration.mdx) | Radeon GPU’larda embedding modelleri için AMD’nin MIGraphX’i. |
| [Intel hızlandırma](./intel-acceleration.mdx) | Intel GPU’larda embedding modelleri için Intel’in OpenVINO’su. |
| [Dark Mode](./dark-mode.mdx) | ContextIndex’in koyu teması. |

[İşletim sistemine göre GPU desteği](./gpu-support.mdx) · [Performans raporu](https://performance.contextindex.ch/tr/)

Her sayfa aynı genel bakışla başlar (**Bir bakışta**): uyumluluk, kurulum, ayarlar, ölçümler ve kullanım istatistikleri.

## Eklenti kataloğundan kurulum {#install}

1. [<span class="ci-ui" data-key="PluginStoreTitle">Eklenti mağazası</span>](../administration/plugin-store.mdx) bölümünü açıp eklentiyi adıyla veya kimliğiyle arayın. Sunucunun paket gereksinimlerini karşıladığını doğrulayın.
2. <span class="ci-ui" data-key="PluginCatalogInstall">Kur</span> seçeneğini seçin. İndirmeden önce gösteriliyorsa [ücretsiz eklenti koşullarını](../administration/plugins.mdx#free-plugin-terms) okuyun.
3. Yayıncıyı, izinleri ve paketi inceleyip <span class="ci-ui" data-key="PluginApprove">Onayla</span> seçeneğini seçin. Kendi lisansını gerektiren bir eklenti için [lisansı](../administration/plugins.mdx#licenses) ekleyin.
4. <span class="ci-ui" data-key="PluginFeatures">Özellikler</span> altında eklentinin sayfasında belirtilen işlevleri etkinleştirin.

Aynısı yüklenen bir paketle ve CLI ile de çalışır (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`); bkz. [CLI: plugins](../cli/plugins.md).

## Ücretsiz eklentiler ve lisanslar {#pricing}

- **Ücretsiz eklentiler** (hızlandırma paketleri ve Dark Mode) hiçbir şey tutmaz. Kurulumdan önce
  [ücretsiz eklenti koşullarını](../administration/plugins.mdx#free-plugin-terms) onaylarsınız; onayınız kurulum kaydıyla birlikte saklanır.
  Ticari kullanım dahil, [bu bilgisayar için ücretsiz bir lisansı](../administration/plugins.mdx#free-licence) otomatik olarak alırlar; bu lisans
  olmadan etkin değildirler.
- **Diğer eklentiler** kendi lisanslarını gerektirir; bazıları ticari olmayan kullanım için ücretsiz bir **Personal** lisansı sunar.
- Kullanılabilir bir lisans olmadan böyle bir eklenti çalışmaz: ContextIndex eklenti yokmuş gibi davranır.

## Kullanım istatistikleri {#usage-statistics}

Anonim kullanım istatistikleri açıkken ContextIndex eklentileri kullanımlarını `feature:plugin.<plugin>.*` olarak sayar: yalnızca sayımlar
ve sınıflar, asla adlar, metinler, yollar veya kullanıcılar değil ([Eklenti sayaçları](../administration/usage-statistics.mdx#plugin-meters)).

Onaydan sonra durum, eklentinin hazır olduğunu veya lisans ya da yeniden başlatma gerektiğini gösterir.

Yüklü paketleri veya güncellemeleri filtreleyin. Yüklediğiniz paketi aynı yan panelde inceleyip onaylayın.

[Kod uzantıları](../administration/settings.mdx#analyzer-registry) · [Donanım](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Vektör uzayları](../user-guide/projects.mdx#vector-spaces)
