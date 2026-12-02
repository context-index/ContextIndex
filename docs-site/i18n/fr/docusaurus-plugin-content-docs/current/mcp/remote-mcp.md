---
title: MCP distant sur HTTP
description: Le point de terminaison /mcp de l'hôte web – clés d'API, serveur d'autorisation OAuth 2.1 intégré avec découverte, PKCE, consentement et enregistrement dynamique des clients, limites de débit, analyses, configuration et toutes les erreurs.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

Un hôte web ContextIndex en cours d'exécution expose MCP sur **Streamable HTTP** à l'adresse `/mcp`, pour des agents sur d'autres machines, dans des conteneurs ou pour
toute une équipe. Chaque requête est authentifiée, soumise à une limite de débit et limitée aux projets de l'utilisateur qui l'effectue. Cette page explique comment
les appelants s'authentifient, quelles sont les limites et ce que signifie chaque erreur.

## Le point de terminaison {#the-endpoint}

| | |
|---|---|
| Adresse | `<base URL>/mcp`, par exemple `https://contextindex.example.org/mcp`. Le <span class="ci-ui" data-key="Endpoint">Point de terminaison</span> de la page [Intégrations et MCP](./connect-a-client.md#remote-http-tab) affiche votre adresse. |
| Méthodes | `POST` · `GET` · `DELETE` |
| En-têtes de requête | `Content-Type: application/json`, `Accept: application/json, text/event-stream` et les informations d'authentification |
| Réponse | `text/event-stream` avec un événement `message` par requête |
| Activation | `ContextIndex:RemoteMcp:Enabled` (`true` par défaut). Lorsque la valeur est `false`, `/mcp` n'existe pas et la page Développeurs affiche un avertissement. |

L'URL de base est `ContextIndex:PublicBaseUrl` lorsque ce paramètre est défini, sinon elle utilise le schéma et l'hôte de la requête. Derrière un proxy inverse, définissez
`PublicBaseUrl` (et les proxys de confiance) pour que les métadonnées OAuth et les extraits générés indiquent l'adresse publique ; consultez
[Modes de déploiement](../administration/deployment-modes.mdx).

## Qui peut l'appeler {#authentication}

| Informations d'authentification | Mode d'envoi | Résultat |
|---|---|---|
| **Clé d'API** | `Authorization: Bearer cix_…` ou `X-Api-Key: cix_…` | L'accès en lecture du propriétaire de la clé, éventuellement limité aux projets de la clé |
| **Jeton d'accès OAuth** | `Authorization: Bearer <token>` | L'accès en lecture de l'utilisateur connecté, après consentement |
| Session du navigateur | Le cookie de session de l'interface web | L'accès en lecture de l'utilisateur (utile uniquement pour les outils exécutés dans le navigateur sur la même origine) |

Tous donnent un accès **en lecture seule** à `/mcp` : les outils intégrés ne font que lire, et les clés d'API et les jetons OAuth ne confèrent jamais de droits d'administrateur ou de gestionnaire,
même lorsqu'ils appartiennent à un administrateur. Les changements d'autorisations (droits accordés, rôles, compte désactivé) prennent effet dans un délai de 20
secondes.

La seule exception est la portée `mcp:write` (un paramètre de la clé d'API ou une portée OAuth acceptée par l'utilisateur) : elle permet
aux **outils MCP des plugins** qui modifient des données d'agir dans les projets que l'utilisateur peut gérer, une fois qu'un
administrateur a activé ces outils sous [Points d'extension](../administration/plugins.mdx#extension-points). Chacun de ces appels est
audité.

### Clés d'API {#api-keys}

Les clés d'API sont le moyen d'authentification le plus simple pour les agents. Chaque utilisateur crée les siennes sur la page
[Accès API](../user-guide/api-access.mdx) (navigation latérale <span class="ci-ui" data-key="NavDevelopers">Développeurs</span> → <span class="ci-ui" data-key="NavApiAccess">Accès API</span>), ou avec `POST /api/v1/account/api-keys` depuis une session de navigateur.

| Propriété | Règle |
|---|---|
| Format | `cix_` suivi de 43 caractères aléatoires (32 octets aléatoires, Base64 URL). Seule une empreinte SHA-256 est stockée. |
| Affichage | **Une seule fois**, à la création de la clé. Ensuite, seul son préfixe public (les 12 premiers caractères) est visible. |
| Nom | 1 à 100 caractères. |
| Expiration | 1 à 3650 jours, ou jamais. Les clés expirées sont rejetées. |
| Projets | Tous les projets que le propriétaire peut lire, ou une sélection de ces projets. Le propriétaire doit pouvoir lire chaque projet sélectionné. |
| Propriétaire | La désactivation, le verrouillage ou la suppression du propriétaire rend la clé inutilisable. |
| Révocation | Immédiate, sur la page Accès API ou avec `DELETE /api/v1/account/api-keys/{id}` ; les administrateurs peuvent révoquer la clé de n'importe quel utilisateur. |
| Dernière utilisation | Enregistrée au plus une fois toutes les 5 minutes ; affichée sur les pages Accès API et Intégrations et MCP. |

Les deux formes d'en-tête sont équivalentes. `Authorization: Bearer` doit être écrit exactement ainsi, avec une clé commençant par `cix_` ;
toute autre valeur dans `Authorization: Bearer` est traitée comme un jeton OAuth.

:::warning[Ne conservez pas les clés dans les dépôts]

Les fichiers de configuration tels que `.mcp.json` ou `.cursor/mcp.json` sont souvent inclus dans les commits. Référencez la clé au moyen d'une variable d'environnement
(`${CONTEXTINDEX_API_KEY}` dans Claude Code, `${input:…}` dans VS Code) ou conservez le fichier hors du dépôt. En cas de fuite, révoquez la clé
sur la page Accès API ; rien d'autre ne doit être modifié.

:::

### OAuth {#oauth}

ContextIndex contient un **serveur d'autorisation OAuth 2.1** (OpenIddict) qui respecte la spécification d'autorisation MCP. Les clients
compatibles avec OAuth pour MCP (Claude Code, VS Code et d'autres) n'ont besoin que de l'URL : ils découvrent le serveur, connectent l'utilisateur via le
navigateur et actualisent eux-mêmes leurs jetons. Aucune clé n'est copiée manuellement. Le serveur est activé par défaut (`ContextIndex:OAuth:Enabled`).

#### Comment un client se connecte {#oauth-flow}

1. Le client appelle `/mcp` sans jeton et reçoit `401` avec
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. Il lit les **métadonnées de la ressource protégée** (RFC 9728) à cette adresse (également disponibles à
   `/.well-known/oauth-protected-resource`) :

   ```json
   {
     "resource": "https://contextindex.example.org/mcp",
     "authorization_servers": ["https://contextindex.example.org/"],
     "bearer_methods_supported": ["header"],
     "scopes_supported": ["contextindex.read", "mcp:write"],
     "resource_name": "ContextIndex",
     "resource_documentation": "https://contextindex.example.org/developers"
   }
   ```

3. Il lit les **métadonnées du serveur d'autorisation** à `/.well-known/oauth-authorization-server` (ou
   `/.well-known/openid-configuration`) : émetteur, points de terminaison, `code_challenge_methods_supported: ["S256"]`, portées et, lorsque l'enregistrement
   dynamique est activé, `registration_endpoint`. Tous les clients sont publics (PKCE, sans secret) ; `token_endpoint_auth_methods_supported`
   et `revocation_endpoint_auth_methods_supported` ne contiennent donc que `none`.
4. Il s'enregistre s'il n'a pas encore d'ID client et si l'[enregistrement dynamique](#dynamic-client-registration) est activé.
5. Il ouvre le navigateur à `/connect/authorize` avec le **flux de code d'autorisation et PKCE** (`S256` uniquement), les portées et
   `resource=<base URL>/mcp` (RFC 8707).
6. L'utilisateur se connecte à ContextIndex (compte local ou connexion unique d'entreprise) et répond à la [page de consentement](#consent).
7. Le client échange le code à `/connect/token` et reçoit un jeton d'accès et, avec `offline_access`, un jeton d'actualisation.
8. Il appelle `/mcp` avec `Authorization: Bearer <access token>`.

#### Points de terminaison {#oauth-endpoints}

| Point de terminaison | Fonction |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`, `/.well-known/oauth-protected-resource` | Métadonnées de la ressource protégée (RFC 9728) |
| `/.well-known/oauth-authorization-server`, `/.well-known/openid-configuration` | Métadonnées du serveur d'autorisation |
| `/.well-known/jwks` | Clés publiques de signature |
| `/connect/authorize` | Autorisation (GET ou POST) ; connecte l'utilisateur et affiche la page de consentement |
| `/connect/token` | Point de terminaison des jetons : types d'octroi `authorization_code` et `refresh_token` uniquement |
| `/connect/revoke` | Révocation des jetons (RFC 7009) |
| `/connect/register` | Enregistrement dynamique des clients (RFC 7591) ; renvoie `404` s'il n'est pas activé |

#### Portées {#scopes}

| Portée | Libellé sur la page de consentement | Signification |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">rechercher et lire les connaissances de vos projets</span> | La portée de lecture. Toujours accordée, même si le client ne la demande pas. Requise dans chaque jeton. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">modifier des données dans les projets que vous gérez par les outils MCP des plugins</span> | Uniquement si elle est demandée et acceptée. Sur `/mcp` uniquement, pour les outils MCP des plugins qui modifient des données ; l'API HTTP reste en lecture seule. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">confirmer votre identité</span> | Connexion OpenID Connect |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">votre nom d'utilisateur</span> | Le nom d'utilisateur dans le jeton d'identité |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">rester connecté jusqu'à révocation (jetons d'actualisation)</span> | Émet un jeton d'actualisation |

Les autres portées demandées sont ignorées. Les clients enregistrés avant l'existence de `mcp:write` peuvent aussi la demander : ContextIndex ajoute la portée à
chaque client au démarrage (audité comme `oauth.client-updated`) ; l'utilisateur décide toujours sur la page de consentement.

#### La page de consentement {#consent}

Après s'être connecté, l'utilisateur voit <span class="ci-ui" data-key="OAuthConsentTitle">Autoriser l'application</span> :

- <span class="ci-ui">&lt;client name&gt; demande l'accès à ContextIndex en tant que &lt;user&gt;.</span>
- <span class="ci-ui">ID client &lt;id&gt; ; vous serez redirigé vers &lt;address&gt;.</span> : vérifiez que l'adresse est celle de votre
  outil (pour un agent local, `http://127.0.0.1:…` ou `http://localhost:…`).
- Pour les clients qui se sont enregistrés eux-mêmes, un avertissement : <span class="ci-ui" data-key="OAuthConsentDynamicWarning">Cette application s'est enregistrée elle-même et n'a pas été examinée par un administrateur. Ne continuez que si vous avez vous-même lancé cette connexion.</span>
- Les portées demandées et leur signification (tableau ci-dessus).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">L'accès est en lecture seule : l'application peut rechercher et lire les projets auxquels vous avez accès, mais ne peut jamais modifier de données ni administrer ContextIndex. Il prend fin lorsque vous changez votre mot de passe ou qu'un administrateur supprime l'application.</span>
  Lorsque le client demande `mcp:write`, un avertissement le remplace : <span class="ci-ui" data-key="OAuthConsentMcpWrite">L'application demande aussi à modifier des
  données : les outils MCP des plugins peuvent créer, modifier ou supprimer du contenu en votre nom dans les projets que vous pouvez gérer.
  Chaque appel est enregistré dans le journal d'audit. N'approuvez que les applications de confiance.</span>
- Les boutons <span class="ci-ui" data-key="OAuthConsentDeny">Refuser</span> et <span class="ci-ui" data-key="OAuthConsentApprove">Autoriser l'accès en lecture seule</span> (avec `mcp:write`: <span class="ci-ui" data-key="OAuthConsentApproveWrite">Autoriser l'accès</span>).

La décision est mémorisée pour chaque utilisateur et chaque client : lors de la connexion suivante du même client, la page n'est pas affichée, sauf si le client la demande
à nouveau (`prompt=consent`) ou s'il s'est enregistré lui-même (ces clients demandent toujours le consentement). <span class="ci-ui" data-key="OAuthConsentDeny">Refuser</span> renvoie
l'erreur OAuth `access_denied` au client. Lorsque la requête est mal formée ou que le client est inconnu, la page affiche
<span class="ci-msg" data-key="OAuthConsentInvalid">Cette demande d'autorisation n'est pas valide ou l'application n'est pas enregistrée.</span>

La décision vaut pour les portées acceptées : lorsqu'un client demande une portée qui n'a pas encore été acceptée (comme `mcp:write`), la
page s'affiche de nouveau.

#### Jetons {#tokens}

| | Durée de validité | Paramètre |
|---|---|---|
| Code d'autorisation | 2 minutes | – |
| Jeton d'accès | 60 minutes | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| Jeton d'actualisation | 14 jours, renouvelés à chaque utilisation | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- Les jetons d'accès sont **liés à la ressource** `<base URL>/mcp` (leur audience) et contiennent `contextindex.read`. Ils fonctionnent sur `/mcp`
  et sur les points de terminaison de lecture de l'[API HTTP](../http-api/authentication.md), jamais sur les points de terminaison de gestion ou d'administration.
- Chaque requête vérifie à nouveau l'utilisateur. **La désactivation, le verrouillage ou la suppression du compte, un changement de mot de passe ou de rôle** invalide immédiatement
  tous les jetons et jetons d'actualisation de l'utilisateur (le jeton contient une empreinte de l'estampille de sécurité du compte).
- **La suppression du client** sous <span class="ci-ui" data-key="OAuthClients">Clients OAuth</span> révoque ses consentements et tous ses jetons.
- Les clients peuvent révoquer leurs propres jetons à `/connect/revoke`.
- Les jetons sont signés et chiffrés avec des clés RSA que ContextIndex génère une seule fois et stocke dans `<data directory>/keys/oauth-*.key`,
  chiffrées avec ASP.NET Core Data Protection. Les exploitants peuvent fournir des certificats PKCS#12 à la place (`ContextIndex:OAuth:SigningCertificatePath`,
  `EncryptionCertificatePath` et leurs mots de passe).

#### Clients enregistrés {#registered-clients}

Un administrateur enregistre les clients OAuth sous <span class="ci-ui" data-key="NavDevelopers">Développeurs</span> → <span class="ci-ui" data-key="OAuthClients">Clients OAuth</span>
(`/admin/oauth-clients`, consultez [Clients OAuth](../administration/oauth-clients.mdx)) ou avec `POST /api/v1/admin/oauth-clients`. Les clients
sont **publics** (sans secret), doivent utiliser PKCE et ne peuvent utiliser que les types d'octroi par code d'autorisation et par jeton d'actualisation.

| Champ | Règle et message |
|---|---|
| ID client | Facultatif ; généré sous la forme `mcp-` suivi de 20 caractères hexadécimaux lorsqu'il est vide. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> En cas de doublon : <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| Nom d'affichage | <span class="ci-msg">A display name of 1-100 characters is required.</span> Il est affiché sur la page de consentement. |
| URI de redirection | 1 à 10 (<span class="ci-msg">At least one redirect URI is required.</span>, <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). Chaque URI doit être absolue (<span class="ci-msg">'…' is not an absolute URI.</span>), sans fragment ni informations utilisateur (<span class="ci-msg">'…' must not contain a fragment or user info.</span>), et utiliser `https`, `http://127.0.0.1`, `http://[::1]`, `http://localhost` ou un schéma à usage privé fondé sur un nom de domaine inversé tel que `com.example.app:/oauth` (sinon <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[URI de redirection de bouclage sans port]

Les agents en ligne de commande écoutent sur un port local aléatoire pour la redirection. Enregistrez l'adresse de bouclage **sans port**, par exemple
`http://127.0.0.1/callback` ou `http://localhost/callback` : une telle URI accepte n'importe quel port (RFC 8252). Fournissez l'ID client à l'agent s'il
ne peut pas s'enregistrer lui-même.

:::

#### Enregistrement dynamique des clients {#dynamic-client-registration}

De nombreux clients MCP s'enregistrent eux-mêmes (RFC 7591) au lieu de demander un ID client. Cette fonction est **désactivée par défaut** : les administrateurs enregistrent
les clients explicitement. Activez-la avec `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true`. Dès lors :

- `POST /connect/register` accepte un document JSON de métadonnées client et renvoie `201` avec `client_id`, `client_id_issued_at`,
  `client_name`, `redirect_uris`, `grant_types`, `response_types`, `token_endpoint_auth_method: "none"` et `scope` ;
- seuls les clients publics (`token_endpoint_auth_method` égal à `none` ou absent), les types d'octroi `authorization_code` et `refresh_token`, le
  type de réponse `code` et les URI de redirection de bouclage ou HTTPS sont acceptés (aucun schéma à usage privé) ; le nom est par défaut `MCP client`
  et est tronqué à 100 caractères ;
- les enregistrements sont limités par adresse client comme les connexions (10 par période de 5 minutes par défaut), consignés dans le journal d'audit, signalés comme auto-enregistrés dans
  la liste des clients, et leur page de consentement affiche toujours l'avertissement.

Les erreurs sont des documents d'erreur OAuth avec le statut `400` :

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | Les messages relatifs aux URI de redirection du tableau ci-dessus |

#### Exigences des points de terminaison OAuth {#oauth-requirements}

- **HTTPS.** `/connect/*` et `/.well-known/*` ne répondent en HTTP non chiffré qu'aux clients de bouclage (mode local, machines de développement) ou lorsque
  `ContextIndex:AllowInsecureHttp=true` (TLS se termine sur un proxy inverse). Sinon : `400` avec
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **Une adresse publique fixe en mode central.** En mode central, sans `ContextIndex:PublicBaseUrl` ni valeur explicite pour
  `AllowedHosts`, l'émetteur proviendrait de l'en-tête `Host` que chaque client peut choisir librement. Les points de terminaison OAuth renvoient alors `503` avec
  `temporarily_unavailable` et <span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> Le même texte est consigné comme avertissement au démarrage.

## Limites de débit {#rate-limits}

| Cible | Limite | Partition | Paramètres |
|---|---|---|---|
| `/mcp` et l'API HTTP | Seau à jetons : réapprovisionné à raison de 240 requêtes par minute, pics jusqu'à 240 (une minute entière), jusqu'à 20 requêtes en attente dans une file | Clé d'API, sinon utilisateur, sinon adresse client | `ContextIndex:RemoteMcp:RequestsPerMinute`, ou `ContextIndex:RateLimiting:ApiRequestsPerMinute`, `ApiBurst` (par défaut : le nombre de requêtes par minute), `ApiQueueLimit` (20) |
| `/connect/authorize`, `/connect/token`, `/connect/revoke` | 60 par minute | Adresse client | – |
| `/connect/register` (et connexion) | 10 par période de 5 minutes | Adresse client | `ContextIndex:RateLimiting:AuthPermitLimit`, `AuthWindow` |

Une requête rejetée reçoit `429 Too Many Requests` avec `Retry-After` (secondes) et un document de problème : titre
<span class="ci-msg">Too many requests</span>, détail <span class="ci-msg">Too many requests. Wait before retrying.</span> Le serveur
stdio local n'a pas de limite de débit. Consultez [Gestion des versions et limites](../http-api/versioning.md) pour l'API HTTP.

## Analyse {#analytics}

Chaque appel d'outil, sur les deux transports, est enregistré pour l'[Analyse MCP](../user-guide/mcp-analytics.mdx) : nom de l'outil, transport (`http` ou
`stdio`), résultat (réussite, erreur, annulation), durée, tailles des arguments et du résultat, nombre estimé de jetons du résultat
(caractères ÷ 4), ainsi que le projet lorsque l'appel en désigne exactement un. L'appelant est identifié uniquement à partir des informations d'authentification validées :
ID utilisateur, **ID** de la clé d'API, ID client OAuth et méthode d'authentification. **Les arguments et les résultats ne sont jamais stockés.**

Le nom `clientInfo` qu'un client déclare pour lui-même est conservé comme libellé non fiable lorsque <span class="ci-ui" data-key="StoreMcpClientLabels">Enregistrer les libellés des clients MCP</span> est activé (Paramètres de supervision ; ASCII imprimable, 64 caractères au maximum). Les requêtes MCP rejetées (401/403) déclenchent une
notification d'avertissement lorsqu'il y en a au moins 20 en 15 minutes (`mcpAuthFailureWarningCount`).

## Clients HTTP scriptés {#scripted-clients}

Les clients MCP comme Claude Code et VS Code initialisent eux-mêmes leur session. Un script ou un petit programme qui appelle `/mcp`
directement doit faire de même. `/mcp` fonctionne avec des sessions pour les clients qui s'initialisent : une requête qui porte l'en-tête
`MCP-Protocol-Version` sans `Mcp-Session-Id` valide reçoit `400`, car seule une requête `initialize` peut ouvrir une session.

1. **Envoyez d'abord `initialize`.** N'envoyez pas `Mcp-Session-Id` avec elle. La réponse contient un en-tête `Mcp-Session-Id` : conservez sa valeur.
2. **Envoyez `notifications/initialized`** avec l'en-tête de session, puis vos requêtes.
3. **Envoyez `Mcp-Session-Id` et `MCP-Protocol-Version` à chaque requête suivante.** Utilisez la version de protocole envoyée dans `initialize`.
4. **Sur `404`, la session a expiré** (ou le serveur a redémarré) : relancez `initialize` et utilisez le nouvel identifiant de session.

Une requête sans `MCP-Protocol-Version` et sans session est acceptée pour les appels `tools/list`, `tools/call` et `ping`, donc le `curl` d'une
ligne de [Connecter un agent de programmation](./connect-a-client.md) fonctionne toujours. Les scripts qui envoient l'en-tête doivent s'initialiser.

```bash
# 1. Initialize; the Mcp-Session-Id header of the response identifies the session
curl -s -D headers.txt https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"my-script","version":"1.0"}}}'
SESSION=$(grep -i '^mcp-session-id:' headers.txt | cut -d' ' -f2 | tr -d '\r')

# 2. Confirm the initialization, then call a tool with the session header
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","method":"notifications/initialized"}'
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
```

```python
import requests

URL = "https://contextindex.example.org/mcp"
PROTOCOL = "2025-06-18"
HEADERS = {
    "Authorization": "Bearer cix_YOUR_API_KEY",
    "Content-Type": "application/json",
    "Accept": "application/json, text/event-stream",
}

def post(payload, session=None):
    headers = dict(HEADERS)
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = PROTOCOL
    response = requests.post(URL, headers=headers, json=payload, timeout=30)
    response.raise_for_status()  # 400 and 404 raise here; see the table below
    return response

init = post({"jsonrpc": "2.0", "id": 1, "method": "initialize",
              "params": {"protocolVersion": PROTOCOL, "capabilities": {},
                         "clientInfo": {"name": "my-script", "version": "1.0"}}})
session = init.headers["Mcp-Session-Id"]
post({"jsonrpc": "2.0", "method": "notifications/initialized"}, session)
print(post({"jsonrpc": "2.0", "id": 2, "method": "tools/list"}, session).text)  # an event stream
```

La réponse est un flux d'événements, comme décrit dans [Connecter un agent de programmation](./connect-a-client.md). Fermez une session
dont vous n'avez plus besoin avec `DELETE /mcp` et l'en-tête `Mcp-Session-Id`.

## Erreurs {#errors}

Les problèmes liés à la requête elle-même sont signalés par des statuts HTTP ; les problèmes survenant dans un appel d'outil sont des **résultats d'outil** avec `isError: true` (consultez la
[référence des outils](./tools.md#errors)).

| Statut | Circonstances | Action à effectuer |
|---|---|---|
| `401` avec `WWW-Authenticate: Bearer resource_metadata="…"` | Aucune information d'authentification | Envoyez une clé d'API ou laissez le client exécuter le flux OAuth. |
| `401` avec `error="invalid_token"`, `error_description="The access token is invalid, expired or revoked."` | Un jeton OAuth expiré, révoqué, émis pour une autre ressource, sans `contextindex.read` ou dont l'utilisateur a été modifié | Le client actualise le jeton ou se reconnecte. |
| `401` avec `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | Une clé d'API inconnue, expirée ou révoquée, ou un propriétaire de clé désactivé | Créez une nouvelle clé. |
| `404` | `RemoteMcp:Enabled=false`, ou un proxy ne transmet pas `/mcp` | Activez le point de terminaison ou corrigez le proxy. |
| `400` avec le texte `Bad Request: A new session can only be created by an initialize request.` | Une requête avec `MCP-Protocol-Version` mais sans `Mcp-Session-Id` valide, comme celle d'un script qui ne s'est pas initialisé | Envoyez d'abord `initialize` ; voir [Clients HTTP scriptés](#scripted-clients). |
| `404` après l'émission d'une session | La session a expiré ou le serveur a redémarré | Initialisez à nouveau ; voir [Clients HTTP scriptés](#scripted-clients). |
| `406` | L'en-tête `Accept` ne contient pas `application/json` ou `text/event-stream` | Envoyez les deux. |
| `429` | Limite de débit | Attendez le nombre de secondes indiqué par `Retry-After`. |
| `400` / `503` sur `/connect/*` | Exigence HTTPS ou `PublicBaseUrl` | Consultez [Exigences des points de terminaison OAuth](#oauth-requirements). |

## Configuration {#configuration}

| Clé | Valeur par défaut | Effet |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | Expose `/mcp`. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | Débit du seau à jetons de l'API et de MCP. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | Autorise l'auto-enregistrement RFC 7591 à `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | Le serveur d'autorisation intégré et les jetons OAuth sur `/mcp` et l'API de lecture. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | Certificats PKCS#12 à la place des clés générées. |
| `ContextIndex:PublicBaseUrl` | – | Adresse publique ; fixe l'émetteur et la ressource `<PublicBaseUrl>/mcp`. Requise pour OAuth en mode central, sauf si `AllowedHosts` est défini explicitement. |
| `ContextIndex:AllowInsecureHttp` | `false` | Accepte HTTP non chiffré sur les points de terminaison OAuth (TLS sur un proxy). |

Dans les variables d'environnement, `:` devient `__` (par exemple `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). Toutes les clés :
[Référence de configuration](../administration/configuration-reference.mdx).

## Pages connexes {#related-pages}

- [Connecter un agent de programmation](./connect-a-client.md).
- [Référence des outils](./tools.md).
- [Accès API](../user-guide/api-access.mdx) et [Clients OAuth](../administration/oauth-clients.mdx).
- [Authentification de l'API HTTP](../http-api/authentication.md).
- [Renforcement de la sécurité](../administration/security-hardening.md).
