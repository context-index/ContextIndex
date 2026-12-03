---
title: "PostgreSQL con pgvector"
description: "Utilice un servidor PostgreSQL para la base de datos de gestión y las bases de datos de proyecto: requisitos del servidor, el rol de aprovisionamiento con CREATEDB, el rol opcional en tiempo de ejecución, pgvector en template1, TLS, el presupuesto de conexiones y cómo conectar ContextIndex."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex puede almacenar sus datos en un servidor PostgreSQL en lugar de archivos SQLite. Esta es la configuración recomendada para servidores de equipos, para muchos
usuarios simultáneos y para proyectos muy grandes: los vectores permanecen en la base de datos con un índice HNSW (pgvector) en lugar de cargarse
en memoria. La búsqueda por palabras clave encuentra y ordena los resultados exactamente igual que en SQLite ([Búsqueda por palabras clave en
PostgreSQL](../administration/database#keyword-search-on-postgresql)), por lo que un proyecto ofrece los mismos resultados en ambos.

PostgreSQL se utiliza en dos ámbitos independientes:

| Qué | Dónde se elige | Notas |
|---|---|---|
| **Base de datos de gestión** (usuarios, configuración, proyectos, ejecuciones) | En la [configuración inicial](../getting-started/first-run-setup#postgresql), mediante la configuración o, más adelante, en Administración → Base de datos | Una base de datos, `contextindex` de forma predeterminada. Si se cambia más adelante, se empieza con una base de datos vacía. |
| **Bases de datos de proyecto** (una por proyecto) | El servidor guardado en **Administración → Conexiones de base de datos**; para cada proyecto, en el asistente de proyectos o mediante *Cambiar base de datos* | Cada proyecto obtiene su propia base de datos `ci_<project-id>_<hash>` en ese servidor. |

Puede combinarlos: una base de datos de gestión SQLite con bases de datos de proyecto PostgreSQL, o a la inversa. La configuración inicial
también guarda el servidor indicado en Conexiones de base de datos, de modo que los proyectos nuevos pueden utilizarlo de inmediato.

## Requisitos del servidor {#server-requirements}

| Requisito | Motivo | Comprobado mediante |
|---|---|---|
| PostgreSQL **13 o posterior** | Funciones necesarias para el esquema | <span class="ci-ui" data-key="CheckServerVersion">Versión de PostgreSQL</span> |
| La extensión **pgvector** instalada en el servidor | Vectores y su índice HNSW | <span class="ci-ui" data-key="CheckPgvectorAvailable">pgvector disponible</span> |
| pgvector habilitado en `template1` (o un superusuario, o pgvector marcado como extensión de confianza) | Una base de datos de proyecto nueva debe poder habilitar pgvector; pgvector no es una extensión de confianza | <span class="ci-ui" data-key="CheckPgvectorInstallable">pgvector en bases de datos nuevas</span> |
| Un rol con **CREATEDB** (el usuario de aprovisionamiento) | Cada proyecto obtiene su propia base de datos, creada por este rol y de su propiedad | <span class="ci-ui" data-key="CheckCreateDatabase">Privilegio de creación de bases de datos</span> |
| Suficientes conexiones (`max_connections`) | Cada proceso de ContextIndex mantiene pools de conexiones | La sección *Conexiones* de Conexiones de base de datos |

La instalación de pgvector en Windows, Debian/Ubuntu, Red Hat, macOS, Docker y servicios de nube gestionada se describe paso a paso en
[pgvector no está disponible](../troubleshooting/pgvector-not-available#install-pgvector).

## 1. Instale PostgreSQL y pgvector {#1-install-postgresql-and-pgvector}

| Plataforma | PostgreSQL | pgvector |
|---|---|---|
| Debian, Ubuntu | `sudo apt install postgresql-17` desde el [repositorio APT de PostgreSQL](https://wiki.postgresql.org/wiki/Apt) | `sudo apt install postgresql-17-pgvector` |
| Red Hat, Rocky, Alma, Fedora | el [repositorio Yum de PostgreSQL](https://www.postgresql.org/download/linux/redhat/) | `sudo dnf install pgvector_17` |
| Windows | el instalador de EDB | compílelo con las herramientas de C++ de Visual Studio ([pasos](../troubleshooting/pgvector-not-available#windows-edb-installer)) |
| macOS | Homebrew o Postgres.app | `brew install pgvector`; Postgres.app lo incluye |
| Docker | la imagen `pgvector/pgvector:pg17` (u otra versión principal) | incluido; el archivo complementario de Compose de ContextIndex lo prepara todo ([Docker](./docker#postgresql-composereleasepostgresyaml)) |
| Servicio de nube gestionada | PostgreSQL 13+ del proveedor | habilite la extensión `vector` en la configuración del proveedor |

Sustituya `17` por su versión principal. Cualquier versión a partir de la 13 funciona; utilice una actual.

## 2. Cree los roles {#2-create-the-roles}

Conéctese como superusuario (por ejemplo, `sudo -u postgres psql`) y ejecute:

```sql
-- The provisioning user: creates and owns the project databases and their schema. Not a superuser.
CREATE ROLE contextindex LOGIN CREATEDB PASSWORD 'choose-a-long-password';

-- Optional, recommended: the runtime user for all reads and writes. No CREATEDB.
CREATE ROLE contextindex_runtime LOGIN PASSWORD 'choose-another-long-password';

-- pgvector for every database created from now on (new databases are copies of template1).
\c template1
CREATE EXTENSION IF NOT EXISTS vector;
```

| Rol | Privilegios | Uso |
|---|---|---|
| Usuario de aprovisionamiento (`contextindex`) | `LOGIN CREATEDB` | Crear las bases de datos de proyecto, ser su propietario y migrar su esquema (esquema de conocimiento, índice HNSW por modelo de embeddings). Si se utiliza PostgreSQL como base de datos de gestión, también es propietario de esa base de datos. |
| Usuario en tiempo de ejecución (`contextindex_runtime`, opcional) | Solo `LOGIN` | Todas las lecturas y escrituras de las bases de datos de proyecto. ContextIndex le concede, para cada base de datos de proyecto nueva, `CONNECT` (revocado de `PUBLIC`), `SELECT, INSERT, UPDATE, DELETE` sobre las tablas y `USAGE, SELECT` sobre las secuencias, también como privilegios predeterminados. Sin DDL. |

Sin un usuario en tiempo de ejecución, el usuario de aprovisionamiento lo hace todo. Un superusuario también sirve como usuario de aprovisionamiento, pero en ese caso la comprobación muestra
<span class="ci-ui">'postgres' es un superusuario (un rol con solo CREATEDB es suficiente y más seguro).</span> ContextIndex nunca concede
`CREATEDB` ni derechos de superusuario a nadie.

## 3. Permita la conexión {#3-allow-the-connection}

Cuando ContextIndex se ejecute en un equipo distinto al de PostgreSQL:

```ini title="postgresql.conf"
listen_addresses = '*'          # or the server's address
ssl = on                        # with ssl_cert_file and ssl_key_file
```

```text title="pg_hba.conf"
# TYPE   DATABASE  USER                               ADDRESS          METHOD
hostssl  all       contextindex,contextindex_runtime  10.0.0.20/32     scram-sha-256
```

Se necesita `all` porque cada proyecto crea una base de datos nueva (`ci_…`), y las comprobaciones también se conectan a la base de datos de mantenimiento
`postgres` y a `template1`. Después, recargue PostgreSQL (`SELECT pg_reload_conf();`).

## 4. TLS {#4-tls}

| Modo | Significado |
|---|---|
| <span class="ci-ui" data-key="TlsRequire">Exigir</span> | Con cifrado. Con la validación de certificados <span class="ci-ui" data-key="ValidateFull">Entidad de certificación y nombre de host</span> (la predeterminada), <span class="ci-ui" data-key="ValidateCa">Entidad de certificación</span> o <span class="ci-ui" data-key="ValidateNone">Ninguna (solo cifrar)</span>. |
| <span class="ci-ui" data-key="TlsPrefer">Preferir (TLS cuando se ofrezca)</span> | Con cifrado cuando el servidor ofrece TLS; no se valida el certificado. |
| <span class="ci-ui" data-key="TlsDisable">Deshabilitar (sin cifrar)</span> | Sin TLS. Solo en el mismo equipo o dentro de una red de Docker. |

Para un certificado de servidor emitido por su propia entidad de certificación, coloque el certificado raíz (`.crt`, `.pem` o `.cer`) en la
carpeta `certificates` del [directorio de datos](../administration/data-directory) y selecciónelo como <span class="ci-ui" data-key="RootCertificate">Certificado raíz</span>.
De lo contrario, se utiliza el almacén de confianza del sistema operativo. La configuración inicial ofrece los tres modos con validación completa
frente al almacén de confianza del sistema operativo; más adelante puede seleccionar un certificado raíz en Conexiones de base de datos.

## 5. Conecte ContextIndex {#5-connect-contextindex}

### En la configuración inicial {#in-the-first-run-setup}

Seleccione <span class="ci-ui" data-key="SetupUsePostgres">Usar PostgreSQL en su lugar</span>, introduzca el host, el puerto, el usuario de aprovisionamiento, su contraseña, el nombre de la base de datos de gestión
y el modo TLS, y seleccione <span class="ci-ui" data-key="SetupUsePostgresSubmit">Probar y usar PostgreSQL</span>. Todos los campos y comprobaciones se explican en
[Configuración inicial](../getting-started/first-run-setup#postgresql).

### Mediante la configuración {#by-configuration}

Para despliegues automatizados o en contenedores, configure la base de datos de gestión en el entorno:

```bash
ContextIndex__Database__Provider=PostgreSql
ContextIndex__Database__ConnectionString="Host=db.example.org;Port=5432;Database=contextindex;Username=contextindex;Password=<password>;SSL Mode=VerifyFull;Maximum Pool Size=20"
```

La cadena de conexión utiliza el formato de Npgsql. Si la base de datos no existe, las migraciones la crean durante el primer inicio.
En ese caso, la configuración tiene prioridad sobre la página de configuración inicial y sobre Administración → Base de datos. Guarde la contraseña en variables de entorno o en un
almacén de secretos, no en un archivo del repositorio. La CLI lee las mismas variables de entorno.

### Bases de datos de proyecto: Conexiones de base de datos {#project-databases-database-connections}

En **Administración → Conexiones de base de datos**, la única conexión PostgreSQL de la instalación tiene estos campos:

| Campo | Predeterminado | Significado |
|---|---|---|
| <span class="ci-ui" data-key="HostOrIp">Nombre de host o dirección IP</span> | – | El servidor |
| <span class="ci-ui" data-key="Port">Puerto</span> | 5432 | De 1 a 65535 |
| <span class="ci-ui" data-key="ProvisioningUser">Usuario de aprovisionamiento</span> | – | <span class="ci-ui" data-key="ProvisioningUserHint">Necesita CREATEDB; es propietario de las bases de datos de proyecto y de su esquema.</span> |
| <span class="ci-ui" data-key="Password">Contraseña</span> | – | <span class="ci-ui" data-key="PasswordRequiredHint">Se almacena cifrada; nunca se vuelve a mostrar.</span> Si se deja vacío al editar, se conserva la contraseña almacenada. |
| <span class="ci-ui" data-key="RuntimeUser">Usuario en tiempo de ejecución (recomendado)</span> | vacío | <span class="ci-ui" data-key="RuntimeUserHint">Un rol restringido sin CREATEDB para todas las lecturas y escrituras; vacío = el usuario de aprovisionamiento.</span> |
| <span class="ci-ui" data-key="RuntimePassword">Contraseña en tiempo de ejecución</span> | – | Habilitado cuando se introduce un usuario en tiempo de ejecución |
| <span class="ci-ui" data-key="TlsMode">Modo SSL/TLS</span> | Exigir | <span class="ci-ui" data-key="TlsModeHint">Exija TLS para los servidores a los que se accede a través de una red.</span> |
| <span class="ci-ui" data-key="CertificateValidation">Validación de certificados</span> | Entidad de certificación y nombre de host | Solo con Exigir |
| <span class="ci-ui" data-key="RootCertificate">Certificado raíz</span> | Almacén de confianza del sistema operativo | Archivos de la carpeta `certificates` |
| <span class="ci-ui" data-key="ConnectionTimeout">Tiempo de espera de conexión</span> | 15 s | De 1 a 300 s |
| <span class="ci-ui" data-key="MaintenanceDatabase">Base de datos de mantenimiento</span> | `postgres` | <span class="ci-ui" data-key="MaintenanceDatabaseHint">Se usa para comprobaciones a nivel de servidor y CREATE DATABASE (normalmente postgres).</span> |

<span class="ci-ui" data-key="TestConnection">Probar conexión</span> ejecuta once comprobaciones y no cambia nada en el servidor. <span class="ci-ui" data-key="AllowProvisioningProbe">Autorizar una prueba de aprovisionamiento</span>
también crea una base de datos temporal `ci_probe_…`, habilita pgvector, utiliza una tabla (como usuario en tiempo de ejecución)
y vuelve a eliminarla. <span class="ci-ui" data-key="SaveChanges">Guardar cambios</span> (en la barra de guardado que aparece tras un cambio) realiza primero las comprobaciones y no permite guardar un usuario de aprovisionamiento sin CREATEDB.
Todas las comprobaciones y mensajes con sus soluciones: [Fallan las comprobaciones de la conexión PostgreSQL](../troubleshooting/postgresql-connection). La página
en sí: [Conexiones de base de datos](../administration/database-connections).

A continuación, seleccione PostgreSQL como opción predeterminada para los proyectos nuevos en la sección *Nuevos proyectos* de la misma página, o para cada proyecto en el asistente
de proyectos (<span class="ci-ui" data-key="KnowledgeDatabase">Base de datos de conocimiento</span>).

## El presupuesto de conexiones {#the-connection-budget}

Cada proceso de ContextIndex (el host web, cada comando de la CLI y cada servidor MCP local) tiene sus propios pools de conexiones:

| Pool | Tamaño predeterminado |
|---|---|
| Base de datos de gestión | El **tamaño máximo de pool de 100** predeterminado de Npgsql, salvo que se establezca otro en la cadena de conexión |
| Bases de datos de proyecto | `PostgresMaxOpenDatabases` (14) × (`PostgresMaxPoolSizePerDatabase` (5) + 1 para el propietario del esquema si se utiliza un usuario en tiempo de ejecución) = **84** por proceso (70 sin un usuario en tiempo de ejecución) |

PostgreSQL acepta 100 conexiones de forma predeterminada (`max_connections`), 3 de ellas reservadas para superusuarios. Varios procesos pueden superar
este límite; en ese caso, las conexiones nuevas fallan con `sorry, too many clients already`. Conexiones de base de datos muestra el peor caso de su configuración en la
sección *Conexiones* (<span class="ci-ui" data-key="DbConnBudgetExceeded">El servidor puede quedarse sin conexiones</span>) e indica qué cambiar:

- establezca `Maximum Pool Size=20` (o un valor similar) en la cadena de conexión de la base de datos de gestión;
- reduzca `ContextIndex:Storage:PostgresMaxPoolSizePerDatabase` o `ContextIndex:Storage:PostgresMaxOpenDatabases`;
- aumente `max_connections` en el servidor (el archivo complementario de Docker Compose lo establece en 200), o interponga un gestor de pools de conexiones como PgBouncer;
- ejecute menos procesos de ContextIndex contra el servidor al mismo tiempo.

## Actualizaciones y copias de seguridad {#upgrades-and-backups}

- ContextIndex **no realiza copias de seguridad de las bases de datos PostgreSQL**. Haga copias de seguridad con `pg_dump` (o con las copias de seguridad o la recuperación a un momento dado
  de su plataforma): de la base de datos de gestión y de cada base de datos de proyecto (`ci_…`).
- De forma predeterminada, el host web **no permite** actualizar el esquema de una base de datos PostgreSQL. Haga una copia de seguridad y, después, ejecute
  `contextindex migrate --confirm-backup` con la versión nueva. Consulte [Actualización](./upgrading#postgresql-direct-installation-or-server).
- La **versión 2 del esquema de conocimiento** (búsqueda por palabras clave que encuentra y ordena los resultados exactamente igual que SQLite) también requiere esta actualización confirmada:
  `contextindex migrate --confirm-backup`. El paso solo añade dos columnas; los fragmentos existentes se rellenan en segundo plano y
  la búsqueda sigue funcionando durante todo el proceso. Consulte [Búsqueda por palabras clave en PostgreSQL](../administration/database#keyword-search-on-postgresql).
- El anillo de claves del directorio de datos descifra las contraseñas guardadas: haga una copia de seguridad junto con los volcados. Consulte
  [Copia de seguridad y restauración](./backup-and-restore#postgresql).

## Páginas relacionadas {#related-pages}

- [pgvector no está disponible](../troubleshooting/pgvector-not-available)
- [Fallan las comprobaciones de la conexión PostgreSQL](../troubleshooting/postgresql-connection)
- [Docker y Docker Compose](./docker)
- [Conexiones de base de datos](../administration/database-connections) y [Base de datos](../administration/database)
