---
title: "Plugins"
description: "Os plugins do ContextIndex, uma página cada um: o que cada um acrescenta, se é gratuito, o que precisa, como o instalar a partir do catálogo de plugins, as suas definições e o que foi medido."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

O ContextIndex funciona sem qualquer plugin. Os **plugins do ContextIndex** acrescentam aceleração por hardware
e o tema escuro. São publicados pelo ContextIndex, assinados com a sua chave de
editor e lançados com cada versão do ContextIndex exatamente com a mesma versão
([versões sincronizadas](../administration/plugins.mdx#version-lockstep)).

O modo como os plugins são carregados, aprovados, licenciados e ligados aos pontos de extensão é o próprio sistema de plugins, descrito em
Administração: [Plugins](../administration/plugins.mdx), [Dados dos plugins](../administration/plugin-data.mdx) e
[Páginas, cartões e temas dos plugins](../administration/plugin-ui.mdx).

Para veres o próximo passo de um plugin instalado, executa `contextindex plugins status <plugin-id>`.

Abre o nome de um plugin para veres a visão geral, as permissões, a licença, os dados e os detalhes técnicos.

Pesquisa por nome, editor ou contributo. Usa os filtros para encontrares os plugins que requerem atenção e abre a próxima ação na linha. Usa o botão de carregamento para instalares um pacote.

## Os plugins {#the-plugins}

| Plugin | O que acrescenta |
|---|---|
| [Aceleração NVIDIA](./nvidia-acceleration.mdx) | CUDA e TensorRT for RTX da NVIDIA para modelos de embeddings, a compilação CUDA do llama.cpp para modelos de chat. |
| [Aceleração AMD](./amd-acceleration.mdx) | MIGraphX da AMD para modelos de embeddings em GPU Radeon. |
| [Aceleração Intel](./intel-acceleration.mdx) | OpenVINO da Intel para modelos de embeddings em GPU Intel. |
| [Dark Mode](./dark-mode.mdx) | O tema escuro do ContextIndex. |

[Suporte de GPU por sistema operativo](./gpu-support.mdx) · [Relatório de desempenho](https://performance.contextindex.ch/pt/)

Cada página começa com o mesmo resumo (**Resumo**): compatibilidade, instalação, definições, medições e
estatísticas de utilização.

## Instalar a partir do catálogo de plugins {#install}

1. Abra [<span class="ci-ui" data-key="PluginStoreTitle">Loja de plugins</span>](../administration/plugin-store.mdx) e procure o plugin pelo nome ou identificador. Verifique se o servidor cumpre os requisitos do pacote.
2. Selecione <span class="ci-ui" data-key="PluginCatalogInstall">Instalar</span>. Antes de descarregar, leia as [condições dos plugins gratuitos](../administration/plugins.mdx#free-plugin-terms), caso sejam apresentadas.
3. Verifique o editor, as permissões e o pacote e selecione <span class="ci-ui" data-key="PluginApprove">Aprovar</span>. Para um plugin que precisa de uma licença própria, adicione a [licença](../administration/plugins.mdx#licenses).
4. Em <span class="ci-ui" data-key="PluginFeatures">Funcionalidades</span>, ative as funcionalidades indicadas na página do plugin.

O mesmo funciona com um pacote carregado e com a CLI (`contextindex plugins catalog-plugins`,
`contextindex plugins catalog-install <plugin-id>`); consulte [CLI: plugins](../cli/plugins.md).

## Plugins gratuitos e licenças {#pricing}

- Os **plugins gratuitos** (os pacotes de aceleração e o Dark Mode) não custam nada. Antes da instalação confirma os respetivos
  [termos de plugin gratuito](../administration/plugins.mdx#free-plugin-terms); a confirmação fica guardada com o registo de instalação.
  Recebem automaticamente uma [licença gratuita para este computador](../administration/plugins.mdx#free-licence), incluindo a utilização
  comercial; sem ela, ficam inativos.
- Os **outros plugins** precisam de uma licença própria; alguns oferecem uma licença **Personal** gratuita para utilização não comercial.
- Sem uma licença utilizável, um plugin destes não faz nada: o ContextIndex comporta-se como sem ele.

## Estatísticas de utilização {#usage-statistics}

Quando as estatísticas de utilização anónimas estão ativadas, os plugins do ContextIndex contam a sua utilização como
`feature:plugin.<plugin>.*`: apenas contagens e classes, nunca nomes, textos, caminhos ou utilizadores
([Contadores de plugins](../administration/usage-statistics.mdx#plugin-meters)).

Após a aprovação, o estado indica se o plugin está pronto, precisa de uma licença ou exige um reinício.

Filtre pelos pacotes instalados ou pelas atualizações disponíveis. Após a instalação, reveja e aprove o pacote no mesmo painel lateral.

[Extensões de código](../administration/settings.mdx#analyzer-registry) · [Hardware](../user-guide/local-ai-models.mdx#gpu-acceleration) · [Espaços vetoriais](../user-guide/projects.mdx#vector-spaces)
