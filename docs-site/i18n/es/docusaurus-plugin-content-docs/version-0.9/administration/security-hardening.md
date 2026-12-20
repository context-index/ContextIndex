---
title: Refuerzo de la seguridad
description: Lista de comprobación para ejecutar ContextIndex como servidor de equipo – TLS y proxies, inicio de sesión, orígenes, roles de base de datos con privilegios mínimos, secretos y el anillo de claves, conexiones salientes, plugins, supervisión y auditoría.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex es seguro de forma predeterminada en un único equipo: en modo local solo escucha en `127.0.0.1`, no establece conexiones salientes, salvo la comprobación de actualizaciones
(una solicitud al día a la API GitHub Releases sin datos de la instalación, activada de forma predeterminada y fácil de desactivar), a menos que
un administrador lo solicite y almacena sus secretos cifrados. Un **servidor de equipo** (modo central) es accesible para otras personas, por lo que requiere
tomar algunas decisiones de forma consciente. Esta página contiene la lista de comprobación; las páginas enlazadas explican cada apartado.

## Qué hace ContextIndex por sí mismo {#built-in}

| Área | Protección integrada |
|---|---|
| Red | El modo local escucha en `127.0.0.1:5184` y solo acepta los nombres de `Host` `localhost`, `127.0.0.1` y `[::1]` (protección contra ataques de revinculación de DNS). El modo central añade HSTS, cookies seguras y encabezados reenviados únicamente desde proxies de confianza. |
| Respuestas | Encabezados de seguridad en todas las páginas: Content-Security-Policy, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`; `Cache-Control: no-store` para la API y MCP; errores sin trazas de pila. |
| Cuentas | Contraseñas de al menos 12 caracteres, con hash calculado mediante PBKDF2; una cuenta se bloquea durante 15 minutos tras 5 intentos fallidos de inicio de sesión (los inicios de sesión directos desde el equipo local en modo local están sujetos a límites de solicitudes, pero nunca provocan un bloqueo). Las sesiones duran 8 horas, se renuevan con la actividad y se comprueban con la base de datos de usuarios cada minuto (`ContextIndex:Security:SessionRevalidationInterval`), por lo que deshabilitar a un usuario o reducir sus privilegios pone fin a sus sesiones dentro de ese plazo. Segundos factores opcionales (aplicación de autenticación, clave de acceso, código por correo electrónico o SMS), así como claves de acceso y enlaces de inicio de sesión sin contraseña, con una directiva que puede exigir un segundo factor ([Métodos de inicio de sesión](./sign-in-methods)). |
| Primera ejecución | Toda configuración inicial requiere un token de configuración de un solo uso que se muestra únicamente en la consola y el registro del servidor, es válido durante 30 minutos, se almacena como hash y se elimina cuando se crea el primer administrador. No hay ninguna opción para desactivarlo ([Recuperación de contraseña](./password-recovery#the-setup-token)). |
| Contraseñas olvidadas | 10 códigos de recuperación de un solo uso por cuenta local (almacenados como hashes), un enlace de restablecimiento por correo electrónico solo mientras se haya comprobado que el correo electrónico funciona, restablecimientos por parte de administradores y la línea de comandos del servidor. Las respuestas nunca revelan si una cuenta existe ([Recuperación de contraseña](./password-recovery)). |
| Límites de frecuencia | Inicio de sesión, configuración inicial, códigos de recuperación, restablecimiento de contraseñas, segundo paso y enlaces de inicio de sesión: 10 intentos por cada 5 minutos y dirección; los códigos de recuperación y del segundo paso incorrectos tienen además un límite de 5 por cuenta en 15 minutos. API y MCP: un depósito de tokens por clave de API, usuario o dirección (240 por minuto de forma predeterminada). Búsquedas, análisis de impacto e informes en la interfaz: 4 a la vez por usuario. Las solicitudes rechazadas reciben `429` con `Retry-After`. |
| Acceso | El acceso a los proyectos se deniega salvo que se haya concedido y se comprueba en cada consulta; los proyectos desconocidos y aquellos a los que se deniega el acceso se presentan de la misma forma. Las claves de API son de solo lectura salvo que se haya elegido para ellas el ámbito `write` o `admin` (solo API HTTP; `admin` solo para un administrador); los tokens OAuth son de solo lectura. `mcp:write` solo permite que las herramientas MCP de plugins cambien datos. |
| Orígenes | Solo los administradores eligen qué se lee; las carpetas de origen deben estar dentro de las raíces permitidas; el directorio de datos siempre se rechaza. Git se ejecuta sin shell, solicitudes de entrada ni asistentes de credenciales, y nunca ejecuta filtros ni hooks del repositorio. |
| Secretos | Las contraseñas de las conexiones de base de datos, los secretos de los canales y las claves OAuth se cifran con el anillo de claves de Data Protection, nunca se vuelven a mostrar, nunca se registran y nunca se incluyen en los paquetes de diagnóstico. |
| Conexiones salientes | No se utilizan servicios externos de IA. Las conexiones salientes solo se producen como resultado de acciones de un administrador (descargas de modelos con sumas de comprobación fijadas, remotos de Git, búsqueda web del chat una vez habilitada), para la [comprobación de actualizaciones](./updates#update-check) mientras esté activada (activada de forma predeterminada: una solicitud al día a la API GitHub Releases sin datos de la instalación), para el proveedor de identidad y los canales de notificación configurados, y para las [estadísticas de uso anónimas](./usage-statistics) mientras estén activadas (solo recuentos; la página muestra el informe exacto). |

## Lista de comprobación para un servidor de equipo {#checklist}

### Red y TLS {#network-and-tls}

- Ejecute en **modo central**: `ContextIndex__DeploymentMode=Central` ([Modos local y central](./deployment-modes)).
- Ofrezca acceso únicamente mediante **HTTPS**. Termine TLS en un proxy inverso (nginx, Traefik, IIS, un equilibrador de carga en la nube) o proporcione un certificado a Kestrel
  (`Kestrel:Certificates:Default:Path`).
- Si utiliza un proxy, inclúyalo en `ContextIndex__TrustedProxies__0` o `ContextIndex__TrustedNetworks__0` (CIDR). Establezca
  `ContextIndex__AllowInsecureHttp=true` **solo** cuando el proxy se comunique con ContextIndex mediante HTTP sin cifrar en una red privada.
- Establezca `ContextIndex__PublicBaseUrl` en la dirección externa. Este valor fija el emisor OAuth y el recurso MCP; si no se establece, se obtienen
  del encabezado `Host` de la solicitud.
- Establezca `AllowedHosts` en los nombres del servidor (por ejemplo, `contextindex.example.org`) para que se rechacen las solicitudes dirigidas a otros nombres de host.
- No exponga el servidor a Internet salvo que sea necesario; una VPN o una red interna es la opción predeterminada más segura.

### Inicio de sesión y acceso {#sign-in-and-access}

- Utilice el proveedor de identidad de la empresa ([Inicio de sesión único](./single-sign-on)) y asigne los grupos a roles (`AdministratorGroups`,
  `MaintainerGroups`). Mantenga `AutoProvisionUsers` activado solo si todos los miembros del directorio pueden iniciar sesión como Lector.
- Limite el número de administradores, conceda a los responsables de mantenimiento *Administrar* solo en sus proyectos y otorgue *Leer* por proyecto o grupo
  en lugar de para todos los proyectos ([Usuarios y acceso](./users-and-access)).
- Para las cuentas locales, exija un segundo factor al menos a los administradores en [Métodos de inicio de sesión](./sign-in-methods); dé preferencia a las claves de acceso y
  las aplicaciones de autenticación y mantenga los SMS desactivados salvo que no haya una opción mejor. Ofrezca acceso mediante HTTPS con un nombre de host para que funcionen las claves de acceso y establezca el identificador
  de la parte de confianza (`PublicBaseUrl` o `ContextIndex:Passkeys`) antes de que los usuarios registren claves de acceso.
- Configure y pruebe el correo electrónico ([Notificaciones](./notifications#e-mail-smtp)) para que los usuarios puedan restablecer por sí mismos las contraseñas olvidadas y mantenga al
  menos dos administradores que hayan guardado sus códigos de recuperación ([Recuperación de contraseña](./password-recovery)).
- Complete la configuración inicial justo después de la instalación: hasta entonces, el token de configuración del registro del servidor es la clave de acceso a la instalación.
- Establezca `ContextIndex:Oidc:MaxSessionLifetime` en un plazo lo bastante breve para que las bajas de los grupos surtan efecto (un día de forma predeterminada).
- Mantenga `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` desactivado y registre los clientes MCP de forma explícita
  ([Clientes OAuth](./oauth-clients)).
- Pida a los usuarios que establezcan una fecha de caducidad y una restricción de proyectos para las claves de API, y que las mantengan de solo lectura salvo que un script deba cambiar algo
  ([Acceso a la API](../user-guide/api-access)).
- Active el [agente cliente](./client-agents) solo para los usuarios que lo necesiten (roles, grupos o usuarios permitidos de su directiva). Sus
  tokens de dispositivo solo funcionan en el protocolo del agente, se comprueban en la base de datos en cada solicitud, rotan cada 7 días y revocan el
  dispositivo si se reutiliza un token sustituido. Revoque de inmediato los dispositivos de un ordenador perdido; eliminar un usuario revoca todos sus dispositivos.

### Orígenes {#sources}

- Configure `ContextIndex:AllowedSourceRoots`: en modo central no se acepta ninguna carpeta de origen hasta que se establecen las raíces. Utilice carpetas
  dedicadas para los clones, en lugar de directorios personales.
- Para las réplicas de repositorios remotos, restrinja los hosts mediante `ContextIndex:Git:AllowedRemoteHosts` y utilice una clave de despliegue a través de
  `ContextIndex:Git:SshCommand` (`ssh -i /keys/deploy_key -o IdentitiesOnly=yes -o BatchMode=yes`), nunca una clave personal.
- Ejecute ContextIndex como propietario de los repositorios en lugar de establecer `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES`.
- Mantenga la directiva de worktrees en *Automático*: bloquea los proyectos que mezclan worktrees de un mismo repositorio en modo central
  ([Configuración](./settings#indexing-defaults)).
- Agente cliente: coloque el almacén de contenido (`ContextIndex:ClientAgents:StorageDirectory`) en un volumen cifrado y haga su copia de seguridad con el directorio de datos; contiene el código fuente sincronizado de todos los empleados. Cada usuario tiene un área propia, con el nombre de un hash con clave de su id, y ninguna solicitud revela lo que almacena otro usuario ([Protocolo de sincronización del agente cliente](../developer-guide/client-agent-protocol#isolation)).

### Bases de datos {#databases}

- Utilice PostgreSQL para un servidor de equipo, con un rol propio para ContextIndex en lugar del superusuario.
- Para las bases de datos de los proyectos, utilice un rol de aprovisionamiento con `CREATEDB` (sin ser superusuario) y un **rol en tiempo de ejecución** independiente sin ese privilegio
  ([Conexiones de base de datos](./database-connections)). ContextIndex solo lee y escribe en las bases de datos de los proyectos con el rol en tiempo de ejecución.
- Cifre la conexión con el servidor de base de datos: <span class="ci-ui" data-key="TlsMode">Modo SSL/TLS</span> en *Exigir* con
  <span class="ci-ui" data-key="CertificateValidation">Validación de certificados</span> en *Entidad de certificación y nombre de host*, y el certificado raíz del servidor en
  `<data>/certificates` cuando no esté en el almacén de confianza del sistema.
- Guarde la cadena de conexión en una variable de entorno o en un almacén de secretos, nunca en un archivo `appsettings.json` bajo control de versiones.
- Mantenga `ContextIndex:Database:Migrations:AutomaticUpgrade` en `Safe`, para que el esquema de PostgreSQL solo se actualice después de que usted confirme una
  copia de seguridad.

### Secretos y el anillo de claves {#secrets-and-the-key-ring}

- Restrinja el acceso al [directorio de datos](./data-directory) a la cuenta de servicio: contiene la base de datos, las réplicas y el anillo de claves.
- En Linux y macOS, configure `ContextIndex:DataProtection:CertificatePath` (PFX) para que el anillo de claves esté cifrado en reposo. En Windows,
  DPAPI lo protege para la cuenta de servicio; conserve esa cuenta cuando migre.
- Si lo desea, proporcione certificados propios al servidor OAuth (`ContextIndex:OAuth:SigningCertificatePath`,
  `…:EncryptionCertificatePath`).
- Haga copias de seguridad de `keys/` junto con las bases de datos y protéjalas tanto como al propio servidor: contienen el anillo de claves.

### Conexiones salientes {#outbound-connections}

- En entornos aislados de la red o regulados: `ContextIndex:Updates:Allowed=false` (la comprobación de actualizaciones está activada de forma predeterminada), `ContextIndex:Chat:WebSearchAllowed=false`, las
  estadísticas de uso desactivadas ([Estadísticas de uso anónimas](./usage-statistics), o `ContextIndex:UsageStatistics:Endpoint` establecido en un
  valor vacío), y `ContextIndex:Models:DownloadBaseUrl` y `ContextIndex:Chat:DownloadBaseUrl` apuntando a una réplica interna.
- Restrinja las descargas de modelos a hosts de confianza (`ContextIndex:Chat:AllowedDownloadHosts`).
- Utilice endpoints HTTPS para los webhooks y TLS para SMTP ([Notificaciones](./notifications)).
- ONNX Runtime, que ejecuta los modelos de embedding locales, recopila de forma predeterminada en sus compilaciones oficiales datos de uso para Microsoft. ContextIndex lo desactiva antes de que se inicie ONNX Runtime en Linux y macOS y en las compilaciones de Windows con el runtime de CPU. La compilación predeterminada de Windows (DirectML) no tiene ese interruptor: su evento de inicio (versión del runtime, CPU, memoria) se sigue escribiendo en el seguimiento de eventos de Windows; los eventos posteriores están desactivados.

### Plugins {#plugins}

- Desactive `ContextIndex:Plugins:Enabled` (`false`) si no necesita ningún plugin: los plugins se ejecutan dentro del proceso de ContextIndex con sus mismos permisos. Solo se cargan los plugins que un administrador ha aprobado.
- Apruebe los plugins por su hash y establezca `ContextIndex:Plugins:Signing:RequireTrustedSignature=true` con las claves de sus editores
  ([Plugins](./plugins)).

### Supervisión y auditoría {#monitoring-and-audit}

- Configure un canal de notificación para los administradores y mantenga habilitados los eventos de seguridad (bloqueos de inicio de sesión, cambios administrativos)
  ([Notificaciones](./notifications)).
- Revise el [registro de auditoría](./security-and-audit) periódicamente y ajuste *Retención de auditoría* a su directiva
  ([Configuración](./settings#privacy-and-retention)).
- Mantenga *Registrar el texto de las búsquedas* desactivado salvo que lo necesite: las consultas pueden contener términos sensibles.
- Mantenga ContextIndex actualizado: mantenga activada la comprobación de actualizaciones (el valor predeterminado) o consulte las versiones publicadas ([Actualizaciones](./updates)).

## Páginas relacionadas {#related-pages}

- [Modos local y central](./deployment-modes).
- [Referencia de configuración](./configuration-reference).
- [El directorio de datos](./data-directory).
- [Seguridad y auditoría](./security-and-audit).
