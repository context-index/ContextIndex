---
title: Autenticación
description: Cómo reconoce la API HTTP a quien realiza la llamada (sesión del navegador, clave de API, token de acceso OAuth), el encabezado CSRF, qué rol requiere cada endpoint y la diferencia entre 401 y 403.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Todos los endpoints de `/api/v1`, excepto `GET /api/v1/health`, requieren que quien realiza la llamada esté autenticado. ContextIndex acepta tres tipos de credenciales.
Lo que puede hacer quien realiza la llamada depende del tipo de credencial **y** del rol y los permisos de proyecto del usuario.

| Credencial | Cómo se envía | Qué permite hacer |
|---|---|---|
| [Sesión del navegador](#browser-session) | La cookie `ContextIndex.Auth` obtenida al iniciar sesión en `/account/login` | Todo lo que permitan el rol y los permisos de proyecto del usuario. Las solicitudes que modifican el estado también necesitan el [encabezado CSRF](#the-csrf-header). |
| [Clave de API](#api-keys) | `X-Api-Key: cix_…` o `Authorization: Bearer cix_…` | Depende de los [ámbitos](#key-scopes) de la clave: `read` (todas las claves) lee los endpoints de conocimiento y del explorador de grafos, el documento OpenAPI y `/mcp`; `write` añade los endpoints de gestión, indexación, chat y notificaciones del propietario; `admin` añade la administración (solo claves de administradores). Siempre, como máximo, lo que puede hacer el propietario, para los proyectos del propietario (o un subconjunto de ellos). |
| [Token de acceso OAuth](#oauth-access-tokens) | `Authorization: Bearer <access token>` | **Solo lectura**: los mismos endpoints que una clave de API, para los proyectos del usuario. El servidor de autorización integrado lo emite para clientes MCP. |

## Cómo se elige la credencial {#how-the-credential-is-chosen}

El servidor examina cada solicitud en este orden:

1. Si hay un encabezado `X-Api-Key` o un encabezado `Authorization` que comienza por `Bearer cix_`: la solicitud se comprueba como una **clave de API**.
   `X-Api-Key` tiene prioridad cuando ambos están presentes.
2. En caso contrario, si el servidor OAuth está habilitado (`ContextIndex:OAuth:Enabled`, valor predeterminado `true`) y la solicitud contiene
   `Authorization: Bearer <token>` con un token no vacío: el token se comprueba como un **token de acceso OAuth**.
3. En caso contrario, se utiliza la **cookie de sesión**. `Authorization: Bearer` con un token vacío no constituye una credencial: un cliente cuyo campo de token esté vacío
   sigue funcionando con la sesión del navegador (en esto se basa la referencia de la API en `/api/docs`).

Una credencial presente pero no válida no se ignora sin más: la solicitud recibe una respuesta `401`.

## Sesión del navegador {#browser-session}

Al iniciar sesión en la interfaz web (con una cuenta local en `/account/login` o mediante inicio de sesión único), se crea la cookie de sesión.

| Propiedad | Valor |
|---|---|
| Nombre | `ContextIndex.Auth` |
| Atributos | `HttpOnly`, `SameSite=Lax`; `Secure` siempre en modo central (salvo que `ContextIndex:AllowInsecureHttp` sea `true`); en los demás casos, cuando la solicitud utiliza HTTPS |
| Duración | 8 horas, con renovación deslizante (cada uso la prolonga); es una cookie de sesión y no se conserva tras cerrar el navegador |
| Revalidación | Aproximadamente cada minuto (`ContextIndex:Security:SessionRevalidationInterval`, valor predeterminado `00:01:00`): una cuenta deshabilitada o bloqueada, un cambio de contraseña o el restablecimiento del sello de seguridad ponen fin a la sesión. Cuando un usuario cambia su propia contraseña, se cierran de este modo todas las sesiones de la cuenta, incluida la actual, y se invalidan sus tokens OAuth; las claves de API siguen funcionando. |

Las sesiones del navegador permiten acceder a todos los endpoints que su usuario puede usar. Las claves de API permiten acceder a los endpoints de gestión, chat, supervisión y notificaciones solo
con el ámbito `write`, y a los endpoints de administración solo con el ámbito `admin`; los tokens OAuth nunca lo permiten. Las credenciales propias de la cuenta
(contraseña, códigos de recuperación, métodos de inicio de sesión) solo se cambian en una sesión del navegador.

En las llamadas sin autenticar a `/api`, `/mcp` y `/openapi`, el servidor nunca redirige a la página de inicio de sesión. Cada respuesta `401` incluye un
desafío `WWW-Authenticate: Bearer` (RFC 9110), con independencia de qué parte del servidor la haya generado. Sin credenciales:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="Use an API key (X-Api-Key or Authorization: Bearer cix_...)"
```

Con una clave de API (`X-Api-Key` o `Authorization: Bearer cix_...`) desconocida, caducada o revocada, o cuyo propietario esté deshabilitado:

```text
WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."
```

Un token de acceso OAuth no válido en `/mcp` recibe el desafío OAuth con `resource_metadata` ([Tokens de acceso OAuth](#oauth-access-tokens)).

Un script que necesite un endpoint de gestión puede iniciar sesión como el navegador (consulta el ejemplo
[Iniciar la indexación](./index.md#example-indexing)). Utiliza preferentemente claves de API siempre que el acceso de lectura sea suficiente.

## El encabezado CSRF {#the-csrf-header}

Las solicitudes autenticadas mediante cookies que modifican algo (todos los métodos excepto `GET`, `HEAD` y `OPTIONS`) en los endpoints de gestión, chat,
supervisión, notificaciones, base de datos de proyecto y administración deben incluir:

```text
X-Requested-With: ContextIndex
```

Los navegadores no pueden enviar este encabezado al servidor de otro sitio sin una solicitud de comprobación previa de CORS, y ContextIndex no habilita CORS, por lo que una
página web de otro sitio no puede hacer que tu navegador modifique datos en ContextIndex. Las solicitudes autenticadas con una clave de API o un token OAuth están exentas (un
navegador nunca los adjunta por sí solo), aunque tampoco pueden acceder a estos endpoints.

Sin el encabezado, la respuesta es `403`:

```json
{ "title": "CSRF check failed", "status": 403, "detail": "Missing X-Requested-With: ContextIndex header." }
```

La referencia de la API en `/api/docs` rellena de antemano el encabezado para las operaciones que modifican el estado.

## Claves de API {#api-keys}

Las claves de API están destinadas a scripts, trabajos de CI y clientes MCP que solo realizan lecturas. Créalas y revócalas en <span class="ci-ui" data-key="NavApiAccess">Acceso a la API</span> en
la interfaz web (consulta [Acceso a la API](../user-guide/api-access.mdx)) o mediante la propia API.

### Formato y almacenamiento {#key-format}

- Una clave consta de `cix_` seguido de 43 caracteres (32 bytes aleatorios, Base64url): por ejemplo, `cix_EXAMPLEonlyNotARealKey000000000000000000000`.
- El **secreto se muestra una sola vez**, en la respuesta a la solicitud que lo crea. ContextIndex solo almacena su hash SHA-256 y el **prefijo** (los
  primeros 12 caracteres, `cix_EXAMPLEo`), que se muestra en las listas para distinguir las claves.
- Cada clave tiene un propietario (el usuario que la creó u otro usuario si la crea un administrador), un nombre, una caducidad opcional y una
  lista opcional de proyectos.

### Enviar una clave {#sending-a-key}

```bash
curl -H "X-Api-Key: cix_…" http://127.0.0.1:5184/api/v1/projects
curl -H "Authorization: Bearer cix_…" http://127.0.0.1:5184/api/v1/projects
```

Ambos encabezados son equivalentes. En `Authorization`, escribe `Bearer` exactamente así (B mayúscula y un espacio) antes de la clave.

### Qué puede hacer una clave: ámbitos {#key-scopes}

| Ámbito | Añade | Quién puede tenerlo |
|---|---|---|
| `read` | Los endpoints de conocimiento y del explorador de grafos, `/openapi/v1.json` y `/mcp`. Todas las claves lo tienen; una clave creada sin ámbitos (todas las claves creadas antes de que existieran los ámbitos) es de solo lectura. | Todos |
| `write` | Las acciones no administrativas del propietario a través de `/api/v1`: gestión e indexación de los proyectos que el propietario puede gestionar, ejecuciones, chat, supervisión de los proyectos con acceso de lectura, la configuración de notificaciones y el idioma del propietario. | Todos (nunca supera los derechos del propietario) |
| `admin` | La administración (`/api/v1/admin/…`, crear y eliminar proyectos, crear claves para otros usuarios). Implica `write`. | Claves de administradores, sin lista de proyectos |

- Los ámbitos se aplican **solo en la API HTTP**: en `/mcp`, todas las claves leen, sean cuales sean sus ámbitos.
- Los cambios de la infraestructura de bases de datos (conexiones, base de datos de gestión, bases de datos de proyectos) necesitan, además del ámbito `admin`, `ContextIndex:Api:AllowInfrastructureWithApiKeys=true` en el servidor (desactivado de forma predeterminada); si no, responden `403`.
- Una clave nunca hace más de lo que su propietario puede hacer **en ese momento**: la clave `admin` de un administrador al que se le retira el rol pierde la administración de inmediato, y las
  claves de un propietario deshabilitado dejan de funcionar.
- Las credenciales del propietario nunca son accesibles con una clave: cambiar la contraseña, los códigos de recuperación y los métodos de inicio de sesión requiere una sesión
  del navegador.
- Una solicitud con una clave de API no necesita el encabezado CSRF (los navegadores nunca envían claves por sí solos).

### Qué puede leer una clave {#what-a-key-can-read}

- Sin el ámbito `write` ni el ámbito `admin`, una clave es **de solo lectura**: permite acceder a los endpoints de conocimiento y del explorador de grafos,
  a `/openapi/v1.json` y a `/mcp`. Todos los demás endpoints responden con `403`, aunque la clave pertenezca a un administrador.
- Sin una lista de proyectos, la clave puede leer lo que su propietario pueda leer **en ese momento**. Con una lista de proyectos, puede leer la **intersección** entre la lista
  y el acceso actual del propietario: al quitar un permiso al propietario, también se le quita a la clave. Los cambios de permisos surten efecto
  en unos 20 segundos.
- La clave de un usuario deshabilitado deja de funcionar.

### Crear una clave mediante la API {#creating-a-key}

`POST /api/v1/account/api-keys` con una sesión del navegador y el encabezado CSRF (o con una clave que tenga el ámbito `admin`):

```json
{ "name": "CI pipeline", "projectIds": ["shop-docs"], "expiresInDays": 90, "scopes": ["write"] }
```

`projectIds`, `expiresInDays` y `scopes` son opcionales (sin lista: el acceso del propietario; sin caducidad: válida hasta que se revoque; sin ámbitos:
solo lectura). Los administradores pueden añadir `"ownerUserId"` para emitir una clave para otro usuario. Una clave con el ámbito `admin` también puede crear claves,
nunca con más ámbitos de los que tiene ella misma. En el servidor, `contextindex api-keys create --user <name> --scope write --expires-in-days 90`
emite una clave sin navegador ([modo remoto de la CLI](../cli/remote-mode.md)). La respuesta contiene el secreto:

```json
{ "id": "dc0029b5-1898-4ca1-9d62-4a2e93e4ef55", "name": "CI pipeline", "prefix": "cix_EXAMPLEo",
  "secret": "cix_EXAMPLEonlyNotARealKey000000000000000000000", "expiresAt": "2027-02-20T21:18:44+00:00", "projectIds": ["shop-docs"] }
```

| Mensaje | Estado | Causa | Solución |
|---|---|---|---|
| <span class="ci-msg" data-key="Svc_ApiKeyNameRequired">Se requiere un nombre de 1 a 100 caracteres.</span> | 400 (campo `name`) | El nombre está vacío o tiene más de 100 caracteres | Asigna un nombre corto a la clave. |
| <span class="ci-msg" data-key="Svc_ApiKeyExpiryRange">La caducidad debe estar entre 1 y 3650 días.</span> | 400 (campo `expiresInDays`) | `expiresInDays` es inferior a 1 o superior a 3650 | Utiliza un valor de 1 a 3650 u omítelo para que no caduque. |
| <span class="ci-msg">Unknown project(s): \{0}</span> | 400 (campo `projectIds`) | Un identificador de proyecto de la lista no existe | Utiliza los identificadores de proyecto que se muestran en <span class="ci-ui" data-key="DiagRptProjects">Proyectos</span>. |
| <span class="ci-msg" data-key="Svc_ApiKeyProjectsNotReadable">Solo puedes limitar las claves a proyectos que puedes leer.</span> | 403 | La lista contiene un proyecto que no puedes leer | Quítalo o solicita acceso de lectura a un administrador. |
| <span class="ci-msg" data-key="Svc_ApiKeySignInRequired">Solo los usuarios que han iniciado sesión pueden crear claves de API.</span> | 403 | La solicitud se ha realizado con un token OAuth o con una clave de API sin el ámbito `admin` | Crea las claves con una sesión del navegador o con una clave `admin`. |
| <span class="ci-msg">Unknown scope: use read, write or admin.</span> | 400 (campo `scopes`) | Un ámbito distinto de `read`, `write` y `admin` | Utiliza esos tres. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeNeedsAdministrator">Solo las claves de administradores pueden tener el ámbito admin.</span> | 400 (campo `scopes`) | El propietario no es administrador | Utiliza `write` o emite la clave para un administrador. |
| <span class="ci-msg" data-key="Svc_ApiKeyAdminScopeAllProjects">Las claves con el ámbito admin no pueden limitarse a proyectos.</span> | 400 (campo `projectIds`) | `admin` junto con una lista de proyectos | Omite la lista. |
| <span class="ci-msg" data-key="Svc_ApiKeyScopeExceedsCaller">Una clave de API no puede crear una clave con más ámbitos de los que tiene ella misma.</span> | 403 | Una clave `admin` ha solicitado más de lo que tiene | Solicita menos ámbitos. |
| <span class="ci-msg" data-key="Svc_ApiKeyOtherUsersAdminOnly">Solo los administradores pueden crear claves para otros usuarios.</span> | 403 | Se intenta crear una clave para otro usuario sin el rol de administrador | Solicítalo a un administrador. |

### Listar y revocar {#listing-and-revoking}

| Solicitud | Efecto |
|---|---|
| `GET /api/v1/account/api-keys` | Tus claves: `id`, `name`, `prefix`, `ownerUserId`, `projectIds`, `createdAt`, `expiresAt`, `lastUsedAt` (se actualiza como máximo una vez cada 5 minutos), `revokedAt`. Nunca el secreto ni su hash. |
| `GET /api/v1/account/api-keys?all=true` | Administradores: las claves de todos los usuarios. |
| `DELETE /api/v1/account/api-keys/{id}` | Revoca la clave inmediatamente (`204`). Los usuarios pueden revocar sus propias claves; los administradores, cualquier clave. Revocar una clave ya revocada también devuelve `204`. |

Mensajes de revocación: <span class="ci-msg" data-key="Svc_ApiKeyNotFound">Clave de API no encontrada.</span> (`404`), <span class="ci-msg" data-key="Svc_ApiKeyCannotRevoke">No puedes revocar esta clave.</span>
(`403`, la clave pertenece a otro usuario y tú no eres administrador).

Las claves desconocidas, caducadas y revocadas reciben una respuesta `401`, igual que cuando falta una credencial. La creación y la revocación de claves se registran en el registro
de auditoría (`apikey.created`, `apikey.revoked`).

## Tokens de acceso OAuth {#oauth-access-tokens}

Los clientes MCP compatibles con OAuth (por ejemplo, Claude Code o VS Code) obtienen tokens de acceso del servidor de autorización OAuth 2.1
integrado en ContextIndex; el usuario inicia sesión y confirma el acceso una sola vez. El flujo, el registro de clientes y los endpoints se describen
en [MCP remoto a través de HTTP](../mcp/remote-mcp.md).

Los mismos tokens se aceptan en los endpoints de conocimiento y del explorador de grafos de la API HTTP:

```bash
curl -H "Authorization: Bearer <access token>" http://127.0.0.1:5184/api/v1/search?q=orders
```

Un token se acepta cuando:

- su firma, cifrado, periodo de validez y emisor son válidos y no se ha revocado;
- su audiencia es el recurso MCP de este servidor, `<base URL>/mcp` (`ContextIndex:PublicBaseUrl` si está configurado; de lo contrario, se obtiene de la
  solicitud);
- tiene el ámbito `contextindex.read`;
- su usuario sigue existiendo, está habilitado, no está bloqueado y no ha cambiado sus credenciales desde que se emitió el token.

Los tokens no incluyen roles y son de solo lectura, salvo que el ámbito `mcp:write`, si el usuario lo ha consentido, permite a las herramientas MCP de los plugins cambiar datos en `/mcp` ([MCP remoto](../mcp/remote-mcp.md#authentication)). Los tokens de acceso tienen una duración predeterminada de 60 minutos (`ContextIndex:OAuth:AccessTokenLifetimeMinutes`);
los tokens de actualización, de 14 días (`ContextIndex:OAuth:RefreshTokenLifetimeDays`). Un token rechazado recibe una respuesta `401` con
`WWW-Authenticate: Bearer error="invalid_token", error_description="The access token is invalid, expired or revoked.", resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.

## Roles y permisos de proyecto {#roles-and-project-permissions}

| Rol | Significado |
|---|---|
| Administrador | Todos los proyectos y toda la administración. Se comprueba de nuevo en la base de datos en cada solicitud de administración, por lo que un administrador al que se le retire el rol o se deshabilite pierde el acceso de inmediato. |
| Mantenedor | Lee los proyectos a los que se le ha concedido acceso y gestiona (configuración, carpetas e indexación) los proyectos para los que tiene la concesión **Administrar**. |
| Lector | Lee los proyectos a los que se le ha concedido acceso. |

Las concesiones se otorgan por proyecto o para todos los proyectos, a usuarios, roles o grupos del proveedor de identidad: consulta
[Usuarios y acceso](../administration/users-and-access.mdx). Los usuarios que no son administradores solo ven los proyectos a los que se les ha concedido acceso (denegación por defecto). El rol
limita todas las concesiones, sea cual sea la vía por la que lleguen al usuario: para un Lector, una concesión **Administrar**, también si se otorga a un grupo, cuenta como **Leer**
([El rol limita todas las concesiones](../administration/users-and-access.mdx#the-role-caps-every-grant)).

## Quién puede llamar a qué {#who-may-call-what}

| Endpoints | Sesión del navegador | Clave de API (ámbito) | Token OAuth |
|---|---|---|---|
| `GET /api/v1/health` | sí (anónimo) | sí | sí |
| Conocimiento, explorador de grafos, `/openapi/v1.json` | proyectos con acceso de lectura | proyectos con acceso de lectura, limitados por la lista de proyectos de la clave | proyectos con acceso de lectura |
| `/api/docs` (la página de referencia) | sí | 403 | 403 |
| `GET /api/v1/manage/projects`, `GET /api/v1/manage/projects/{id}` | proyectos que puedes ver (rutas de carpetas solo para los proyectos que puedes gestionar) | `write` | 403 |
| `POST` y `DELETE /api/v1/manage/projects…` (crear, eliminar) | administradores | `admin` | 403 |
| `PUT /api/v1/manage/projects/{id}`, `…/index`, `…/git`, `/api/v1/manage/runs…` | proyectos que puedes gestionar | `write` | 403 |
| `/api/v1/manage/projects/{projectId}/storage` (estado, comprobación) | proyectos que puedes gestionar | `write` | 403 |
| `…/storage/plan`, `/change`, `/revert`, `/purge-shared-copy`, `/engine-index…` | administradores | `admin` | 403 |
| `/api/v1/account/api-keys` | claves propias; los administradores, todas las claves | `write` (enumerar, revocar); `admin` (crear) | 403 |
| `/api/v1/reports…` | proyectos con acceso de lectura | `write` | 403 |
| `/api/v1/chat…` | solo conversaciones propias (los demás usuarios, incluidos los administradores, reciben `404`) | `write` | 403 |
| `/api/v1/monitoring…` | proyectos con acceso de lectura; para confirmar las alertas de proyecto se requiere permiso de gestión, y para las alertas del sistema, el rol de administrador | `write` | 403 |
| `/api/v1/account/notifications…`, `/api/v1/account/language` | solo las de tu propio usuario | `write` | 403 |
| `/api/v1/admin/…` | administradores | `admin` | 403 |

## 401 o 403 {#401-or-403}

| Estado | Significado | Causas habituales |
|---|---|---|
| `401 Unauthorized` | No hay una credencial válida | No hay encabezado ni sesión; una clave de API mal escrita, caducada o revocada; el propietario de la clave está deshabilitado; un token OAuth caducado o revocado |
| `403 Forbidden` | La credencial es válida, pero no se permite el acceso | Una clave de API sin el ámbito necesario, o un token OAuth, en un endpoint de gestión o administración; falta un rol o un permiso de proyecto; falta el encabezado CSRF |
| `404 Not Found` | También se utiliza para proyectos y documentos que no puedes leer | Para no revelar la existencia de otros proyectos |

Los detalles de los problemas y sus textos se enumeran en [Errores](./errors.md#authentication-and-authorization).

## Páginas relacionadas {#related-pages}

- [API HTTP](./index.md), [Errores](./errors.md), [Versionado y límites](./versioning.md).
- [Acceso a la API](../user-guide/api-access.mdx): claves de API en la interfaz web.
- [MCP remoto a través de HTTP](../mcp/remote-mcp.md): OAuth para clientes MCP.
- [Usuarios y acceso](../administration/users-and-access.mdx) y [Clientes OAuth](../administration/oauth-clients.mdx).
- [Refuerzo de la seguridad](../administration/security-hardening.md).
