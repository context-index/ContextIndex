---
title: Reforço da segurança
description: Uma lista de verificação para executar o ContextIndex como servidor de equipa – TLS e proxies, início de sessão, origens, funções de base de dados com privilégios mínimos, segredos e o conjunto de chaves, ligações de saída, plugins, monitorização e auditoria.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

O ContextIndex é seguro por predefinição numa única máquina: no modo Local, escuta apenas em `127.0.0.1`, não estabelece ligações de saída além da verificação de atualizações
(um pedido por dia à API GitHub Releases sem dados da instalação, ativada por predefinição e fácil de desativar) a menos que
um administrador o solicite e guarda os seus segredos encriptados. Um **servidor de equipa** (modo Central) está acessível a outras pessoas, pelo que exige
algumas decisões ponderadas. Esta página é a lista de verificação; as páginas indicadas nas ligações explicam cada parte.

## O que o ContextIndex faz por si só {#built-in}

| Área | Proteção incorporada |
|---|---|
| Rede | O modo Local associa-se a `127.0.0.1:5184` e aceita apenas os nomes `Host` `localhost`, `127.0.0.1` e `[::1]` (proteção contra DNS rebinding). O modo Central acrescenta HSTS, cookies seguros e cabeçalhos reencaminhados apenas de proxies de confiança. |
| Respostas | Cabeçalhos de segurança em todas as páginas: uma Content-Security-Policy, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`; `Cache-Control: no-store` para a API e o MCP; erros sem rastreios da pilha. |
| Contas | Palavras-passe com pelo menos 12 caracteres, com hash calculado através de PBKDF2; uma conta é bloqueada durante 15 minutos após 5 tentativas falhadas de início de sessão (os inícios de sessão diretos a partir da máquina local no modo Local estão sujeitos a limites de pedidos, mas nunca provocam bloqueio). As sessões duram 8 horas, com renovação deslizante, e são verificadas na base de dados de utilizadores a cada minuto (`ContextIndex:Security:SessionRevalidationInterval`), pelo que desativar um utilizador ou reduzir os seus privilégios termina as suas sessões dentro desse prazo. Segundos fatores opcionais (aplicação de autenticação, chave de acesso, código por e-mail ou SMS) e chaves de acesso e ligações de início de sessão sem palavra-passe, com uma política que pode exigir um segundo fator ([Métodos de início de sessão](./sign-in-methods)). |
| Primeira execução | Toda a configuração inicial exige um token de configuração de utilização única, apresentado apenas na consola e no registo do servidor, válido durante 30 minutos, guardado como hash e eliminado quando existe o primeiro administrador. Não existe nenhuma opção para o desativar ([Recuperação da palavra-passe](./password-recovery#the-setup-token)). |
| Palavras-passe esquecidas | 10 códigos de recuperação de utilização única por conta local (guardados como hashes), uma ligação de reposição por e-mail apenas enquanto estiver comprovado que o e-mail funciona, reposições por administradores e a linha de comandos no servidor. As respostas nunca revelam se uma conta existe ([Recuperação da palavra-passe](./password-recovery)). |
| Limites de pedidos | Início de sessão, configuração, códigos de recuperação, reposição da palavra-passe, segundo passo e ligações de início de sessão: 10 tentativas por cada 5 minutos e endereço; os códigos de recuperação e do segundo passo incorretos têm ainda um limite de 5 por conta em 15 minutos. API e MCP: um balde de tokens por chave de API, utilizador ou endereço (240 por minuto por predefinição). Pesquisas, análises de impacto e relatórios na interface: 4 em simultâneo por utilizador. Os pedidos rejeitados recebem `429` com `Retry-After`. |
| Acesso | O acesso aos projetos é negado a menos que seja concedido e é verificado em todas as consultas; os projetos desconhecidos e os de acesso proibido são apresentados da mesma forma. As chaves de API são apenas de leitura, a menos que se tenha escolhido para elas o âmbito `write` ou `admin` (apenas API HTTP; `admin` só para um administrador); os tokens OAuth são apenas de leitura. `mcp:write` só permite que as ferramentas MCP de plugins alterem dados. |
| Origens | Apenas os administradores escolhem o que é lido; as pastas de origem têm de estar sob as raízes permitidas; o diretório de dados é sempre recusado. O Git é executado sem shell, pedidos interativos ou auxiliares de credenciais e nunca executa filtros ou hooks dos repositórios. |
| Segredos | As palavras-passe das ligações de base de dados, os segredos dos canais e as chaves OAuth são encriptados com o conjunto de chaves do Data Protection, nunca voltam a ser apresentados, nunca são incluídos nos registos nem fazem parte dos pacotes de diagnóstico. |
| Ligações de saída | Nenhum serviço externo de IA. As ligações de saída ocorrem apenas para ações de um administrador (transferências de modelos com somas de verificação fixadas, repositórios Git remotos, a pesquisa na web do chat depois de ativada), para a [verificação de atualizações](./updates#update-check) enquanto estiver ativada (ativada por predefinição: um pedido por dia à API GitHub Releases sem dados da instalação), para o fornecedor de identidade e os canais de notificação configurados, e para as [estatísticas de utilização anónimas](./usage-statistics) enquanto estiverem ativadas (apenas contagens; a página mostra o relatório exato). |

## Lista de verificação para um servidor de equipa {#checklist}

### Rede e TLS {#network-and-tls}

- Execute no **modo Central**: `ContextIndex__DeploymentMode=Central` ([Modos Local e Central](./deployment-modes)).
- Disponibilize apenas **HTTPS**. Termine o TLS num proxy inverso (nginx, Traefik, IIS, um balanceador de carga na nuvem) ou forneça um certificado ao Kestrel
  (`Kestrel:Certificates:Default:Path`).
- Se estiver por trás de um proxy, inclua-o em `ContextIndex__TrustedProxies__0` ou `ContextIndex__TrustedNetworks__0` (CIDR). Defina
  `ContextIndex__AllowInsecureHttp=true` **apenas** quando o proxy comunicar com o ContextIndex através de HTTP sem encriptação numa rede privada.
- Defina `ContextIndex__PublicBaseUrl` com o endereço externo. Esta definição fixa o emissor OAuth e o recurso MCP; sem ela, são obtidos
  a partir do cabeçalho `Host` do pedido.
- Defina `AllowedHosts` com os nomes do servidor (por exemplo, `contextindex.example.org`) para que os pedidos dirigidos a outros nomes de anfitrião sejam recusados.
- Não exponha o servidor à Internet a menos que seja necessário; uma VPN ou uma rede interna é a opção mais segura por predefinição.

### Início de sessão e acesso {#sign-in-and-access}

- Utilize o fornecedor de identidade da empresa ([Início de sessão único](./single-sign-on)) e mapeie os grupos para funções (`AdministratorGroups`,
  `MaintainerGroups`). Mantenha `AutoProvisionUsers` ativado apenas se todos os membros do diretório puderem iniciar sessão como Leitor.
- Mantenha um número reduzido de administradores, atribua aos responsáveis de manutenção a permissão *Gerir* apenas nos respetivos projetos e conceda a permissão *Ler* por projeto ou grupo,
  em vez de a conceder para todos os projetos ([Utilizadores e acesso](./users-and-access)).
- Para as contas locais, exija um segundo fator pelo menos aos administradores em [Métodos de início de sessão](./sign-in-methods); prefira chaves de acesso e
  aplicações de autenticação e deixe o SMS desativado, a menos que não exista uma opção melhor. Disponibilize HTTPS com um nome de anfitrião para que as chaves de acesso funcionem e defina o
  identificador da entidade confiadora (`PublicBaseUrl` ou `ContextIndex:Passkeys`) antes de os utilizadores registarem chaves de acesso.
- Configure e teste o e-mail ([Notificações](./notifications#e-mail-smtp)) para que os utilizadores possam repor as palavras-passe esquecidas por si próprios e mantenha pelo
  menos dois administradores que tenham guardado os seus códigos de recuperação ([Recuperação da palavra-passe](./password-recovery)).
- Conclua a configuração inicial imediatamente após a instalação: até esse momento, o token de configuração no registo do servidor é a chave de acesso à instalação.
- Defina `ContextIndex:Oidc:MaxSessionLifetime` com uma duração suficientemente curta para que a remoção de membros dos grupos produza efeito (um dia por predefinição).
- Deixe `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` desativado e registe explicitamente os clientes MCP
  ([Clientes OAuth](./oauth-clients)).
- Peça aos utilizadores que atribuam às chaves de API uma data de expiração e uma restrição de projeto, e que as mantenham apenas de leitura, a menos que um script tenha de alterar algo
  ([Acesso à API](../user-guide/api-access)).
- Ligue o [agente cliente](./client-agents) só para os utilizadores que precisam dele (funções, grupos ou utilizadores permitidos da sua política). Os seus
  tokens de dispositivo só funcionam no protocolo do agente, são verificados na base de dados em cada pedido, rodam a cada 7 dias e revogam o
  dispositivo se um token substituído for reutilizado. Revogue de imediato os dispositivos de um computador perdido; eliminar um utilizador revoga todos os seus dispositivos.

### Origens {#sources}

- Configure `ContextIndex:AllowedSourceRoots`: no modo Central, nenhuma pasta de origem é aceite até serem definidas as raízes. Utilize
  pastas dedicadas aos clones, em vez de diretórios pessoais.
- Para espelhos remotos, restrinja os anfitriões com `ContextIndex:Git:AllowedRemoteHosts` e utilize uma chave de implementação através de
  `ContextIndex:Git:SshCommand` (`ssh -i /keys/deploy_key -o IdentitiesOnly=yes -o BatchMode=yes`), nunca uma chave pessoal.
- Execute o ContextIndex como proprietário dos repositórios, em vez de definir `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES`.
- Mantenha a política de worktrees em *Automático*: bloqueia projetos que misturam worktrees de um mesmo repositório no modo Central
  ([Definições](./settings#indexing-defaults)).
- Agente cliente: coloque o armazenamento de conteúdo (`ContextIndex:ClientAgents:StorageDirectory`) num volume encriptado e faça a cópia de segurança com o diretório de dados; contém o código-fonte sincronizado de todos os funcionários. Cada utilizador tem uma área própria, com o nome de um hash com chave do seu id, e nenhum pedido revela o que outro utilizador armazena ([Protocolo de sincronização do agente cliente](../developer-guide/client-agent-protocol#isolation)).

### Bases de dados {#databases}

- Utilize PostgreSQL para um servidor de equipa, com uma função própria para o ContextIndex, em vez do superutilizador.
- Para as bases de dados dos projetos, utilize uma função de aprovisionamento com `CREATEDB` (sem privilégios de superutilizador) e uma **função de execução** separada sem essa permissão
  ([Ligações de base de dados](./database-connections)). O ContextIndex lê e escreve nas bases de dados dos projetos apenas com a função de execução.
- Encripte a ligação ao servidor de base de dados: <span class="ci-ui" data-key="TlsMode">Modo SSL/TLS</span> em *Exigir* com
  <span class="ci-ui" data-key="CertificateValidation">Validação de certificados</span> em *Autoridade de certificação e nome do anfitrião*, e o certificado de raiz do servidor em
  `<data>/certificates` quando não estiver no arquivo de certificados fidedignos do sistema.
- Mantenha a cadeia de ligação numa variável de ambiente ou num cofre de segredos, nunca em `appsettings.json` sob controlo de versões.
- Mantenha `ContextIndex:Database:Migrations:AutomaticUpgrade` em `Safe`, para que um esquema PostgreSQL só seja atualizado depois de confirmar uma
  cópia de segurança.

### Segredos e o conjunto de chaves {#secrets-and-the-key-ring}

- Restrinja o [diretório de dados](./data-directory) à conta do serviço: contém a base de dados, os espelhos e o conjunto de chaves.
- No Linux e no macOS, configure `ContextIndex:DataProtection:CertificatePath` (PFX) para que o conjunto de chaves seja encriptado em repouso. No Windows,
  o DPAPI protege-o para a conta do serviço; mantenha essa conta ao migrar.
- Opcionalmente, atribua certificados próprios ao servidor OAuth (`ContextIndex:OAuth:SigningCertificatePath`,
  `…:EncryptionCertificatePath`).
- Faça uma cópia de segurança de `keys/` juntamente com as bases de dados e mantenha as cópias de segurança tão seguras como o próprio servidor: contêm o conjunto de chaves.

### Ligações de saída {#outbound-connections}

- Ambientes isolados da rede ou regulamentados: `ContextIndex:Updates:Allowed=false` (a verificação de atualizações está ativada por predefinição), `ContextIndex:Chat:WebSearchAllowed=false`, as
  estatísticas de utilização desativadas ([Estatísticas de utilização anónimas](./usage-statistics), ou `ContextIndex:UsageStatistics:Endpoint` definido com um
  valor vazio), e `ContextIndex:Models:DownloadBaseUrl` e `ContextIndex:Chat:DownloadBaseUrl` a apontar para um espelho interno.
- Restrinja as transferências de modelos a anfitriões em que confia (`ContextIndex:Chat:AllowedDownloadHosts`).
- Utilize endpoints HTTPS para webhooks e TLS para SMTP ([Notificações](./notifications)).
- O ONNX Runtime, que executa os modelos de embedding locais, recolhe por predefinição, nas suas compilações oficiais, dados de utilização para a Microsoft. O ContextIndex desativa esta recolha antes de o ONNX Runtime arrancar em Linux e macOS e nas compilações para Windows com o runtime de CPU. A compilação predefinida para Windows (DirectML) não tem esse interruptor: o seu evento de arranque (versão do runtime, CPU, memória) continua a ser escrito no rastreio de eventos do Windows; os eventos seguintes estão desativados.

### Plugins {#plugins}

- Desative `ContextIndex:Plugins:Enabled` (`false`) se não precisar de nenhum plugin: os plugins são executados dentro do processo do ContextIndex com os respetivos privilégios. Só são carregados os plugins aprovados por um administrador.
- Aprove os plugins por hash e defina `ContextIndex:Plugins:Signing:RequireTrustedSignature=true` com as chaves dos seus editores
  ([Plugins](./plugins)).

### Monitorização e auditoria {#monitoring-and-audit}

- Configure um canal de notificação para os administradores e mantenha os eventos de segurança (bloqueios de início de sessão, alterações administrativas)
  ativados ([Notificações](./notifications)).
- Reveja o [registo de auditoria](./security-and-audit) regularmente e defina a *Retenção de auditoria* de acordo com a sua política
  ([Definições](./settings#privacy-and-retention)).
- Mantenha *Registar o texto das consultas de pesquisa* desativado a menos que seja necessário: as consultas podem conter termos sensíveis.
- Mantenha o ContextIndex atualizado: mantenha a verificação de atualizações ativada (a predefinição) ou acompanhe as versões ([Atualizações](./updates)).

## Páginas relacionadas {#related-pages}

- [Modos Local e Central](./deployment-modes).
- [Referência de configuração](./configuration-reference).
- [O diretório de dados](./data-directory).
- [Segurança e auditoria](./security-and-audit).
