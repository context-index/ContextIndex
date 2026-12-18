---
title: Renforcement de la sécurité
description: "Une liste de contrôle pour exploiter ContextIndex comme serveur d'équipe : TLS et proxys, connexion, sources, rôles de base de données à privilèges minimaux, secrets et trousseau de clés, connexions sortantes, plugins, supervision et audit."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex est sécurisé par défaut sur une seule machine : en mode Local, il écoute uniquement sur `127.0.0.1`, n'établit aucune connexion sortante, hormis la vérification des mises à jour
(une requête par jour à l'API GitHub Releases sans données d'installation, activée par défaut et facile à désactiver), sauf
à la demande d'un administrateur, et stocke ses secrets sous forme chiffrée. Un **serveur d'équipe** (mode Central) est accessible à d'autres personnes et nécessite donc
quelques décisions réfléchies. Cette page constitue la liste de contrôle ; les pages liées expliquent chaque point.

## Ce que ContextIndex fait automatiquement {#built-in}

| Domaine | Protection intégrée |
|---|---|
| Réseau | Le mode Local écoute sur `127.0.0.1:5184` et accepte uniquement les noms `Host` `localhost`, `127.0.0.1` et `[::1]` (protection contre le DNS rebinding). Le mode Central ajoute HSTS, des cookies sécurisés et la prise en compte des en-têtes transférés uniquement s'ils proviennent de proxys de confiance. |
| Réponses | Des en-têtes de sécurité sur chaque page : une Content-Security-Policy, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy` ; `Cache-Control: no-store` pour l'API et MCP ; des erreurs sans traces de pile. |
| Comptes | Des mots de passe d'au moins 12 caractères, hachés avec PBKDF2 ; un compte est verrouillé pendant 15 minutes après 5 échecs de connexion (les connexions directes depuis la machine locale en mode Local sont limitées en fréquence, mais n'entraînent jamais de verrouillage). Les sessions durent 8 heures, avec une expiration glissante, et sont vérifiées dans la base de données des utilisateurs toutes les minutes (`ContextIndex:Security:SessionRevalidationInterval`) : la désactivation d'un utilisateur ou la réduction de ses droits met donc fin à ses sessions dans ce délai. Des seconds facteurs facultatifs (application d'authentification, clé d'accès, code par e-mail ou SMS), ainsi que des clés d'accès et des liens de connexion sans mot de passe, avec une politique pouvant imposer un second facteur ([Méthodes de connexion](./sign-in-methods)). |
| Premier démarrage | Toute configuration au premier démarrage nécessite un jeton de configuration à usage unique, affiché uniquement dans la console et le journal du serveur, valable 30 minutes, stocké sous forme de hachage et supprimé dès que le premier administrateur existe. Aucun paramètre ne permet de le désactiver ([Récupération du mot de passe](./password-recovery#the-setup-token)). |
| Mots de passe oubliés | 10 codes de récupération à usage unique par compte local (stockés sous forme de hachages), un lien de réinitialisation par e-mail uniquement lorsque le bon fonctionnement de l'e-mail est avéré, des réinitialisations par les administrateurs et la ligne de commande sur le serveur. Les réponses ne révèlent jamais si un compte existe ([Récupération du mot de passe](./password-recovery)). |
| Limites de fréquence | Connexion, configuration, codes de récupération, réinitialisation du mot de passe, seconde étape et liens de connexion : 10 tentatives par période de 5 minutes et par adresse ; les codes de récupération et de seconde étape incorrects sont également limités à 5 par compte sur 15 minutes. API et MCP : un seau à jetons par clé d'API, utilisateur ou adresse (240 par minute par défaut). Recherches, analyses d'impact et rapports dans l'interface : 4 à la fois par utilisateur. Les requêtes rejetées reçoivent le code `429` avec `Retry-After`. |
| Accès | L'accès aux projets est refusé sauf autorisation explicite et vérifié à chaque requête ; les projets inconnus et interdits sont présentés de la même manière. Les clés d'API sont en lecture seule sauf si la portée `write` ou `admin` a été choisie pour elles (API HTTP uniquement ; `admin` réservée à un administrateur) ; les jetons OAuth sont en lecture seule. `mcp:write` permet uniquement aux outils MCP de plugins de modifier des données. |
| Sources | Seuls les administrateurs choisissent ce qui est lu ; les dossiers sources doivent se trouver sous les racines autorisées ; le répertoire de données est toujours refusé. Git s'exécute sans shell, sans invites ni assistants d'identification et n'exécute jamais les filtres ou hooks des dépôts. |
| Secrets | Les mots de passe des connexions aux bases de données, les secrets des canaux et les clés OAuth sont chiffrés avec le trousseau de clés Data Protection, ne sont jamais réaffichés, jamais consignés dans les journaux et jamais inclus dans les paquets de diagnostic. |
| Connexions sortantes | Aucun service d'IA externe. Les connexions sortantes ont lieu uniquement pour les actions d'un administrateur (téléchargements de modèles avec sommes de contrôle prédéfinies, dépôts Git distants, recherche web du chat une fois activée), pour la [vérification des mises à jour](./updates#update-check) lorsqu'elle est activée (activée par défaut : une requête par jour à l'API GitHub Releases sans données d'installation), pour le fournisseur d'identité et les canaux de notification configurés, et pour les [statistiques d'utilisation anonymes](./usage-statistics) lorsqu'elles sont activées (compteurs uniquement ; la page présente le rapport exact). |

## Liste de contrôle pour un serveur d'équipe {#checklist}

### Réseau et TLS {#network-and-tls}

- Exécutez ContextIndex en **mode Central** : `ContextIndex__DeploymentMode=Central` ([Modes Local et Central](./deployment-modes)).
- Servez uniquement du **HTTPS**. Terminez TLS au niveau d'un proxy inverse (nginx, Traefik, IIS, un équilibreur de charge cloud) ou fournissez un certificat à Kestrel
  (`Kestrel:Certificates:Default:Path`).
- Si le serveur se trouve derrière un proxy, indiquez ce dernier dans `ContextIndex__TrustedProxies__0` ou `ContextIndex__TrustedNetworks__0` (CIDR). Définissez
  `ContextIndex__AllowInsecureHttp=true` **uniquement** lorsque le proxy communique avec ContextIndex en HTTP non chiffré sur un réseau privé.
- Définissez `ContextIndex__PublicBaseUrl` sur l'adresse externe. Ce paramètre fixe l'émetteur OAuth et la ressource MCP ; sans lui, ils sont déterminés
  à partir de l'en-tête `Host` de la requête.
- Définissez `AllowedHosts` sur les noms du serveur (par exemple `contextindex.example.org`) pour refuser les requêtes destinées à d'autres noms d'hôte.
- N'exposez le serveur à Internet que si cela est nécessaire ; un VPN ou un réseau interne constitue le choix le plus sûr par défaut.

### Connexion et accès {#sign-in-and-access}

- Utilisez le fournisseur d'identité de l'entreprise ([Authentification unique](./single-sign-on)) et associez les groupes aux rôles (`AdministratorGroups`,
  `MaintainerGroups`). Ne laissez `AutoProvisionUsers` activé que si chaque membre de l'annuaire peut se connecter en tant que Lecteur.
- Limitez le nombre d'administrateurs, accordez aux responsables l'autorisation *Gérer* uniquement sur leurs projets et accordez l'autorisation *Lire* par projet ou par groupe
  plutôt que pour tous les projets ([Utilisateurs et accès](./users-and-access)).
- Pour les comptes locaux, imposez un second facteur au moins aux administrateurs dans [Méthodes de connexion](./sign-in-methods) ; privilégiez les clés d'accès et
  les applications d'authentification, et laissez les SMS désactivés sauf si aucune meilleure solution n'est possible. Servez du HTTPS avec un nom d'hôte pour que les clés d'accès fonctionnent, et définissez l'identifiant
  de la partie de confiance (`PublicBaseUrl` ou `ContextIndex:Passkeys`) avant que les utilisateurs n'enregistrent leurs clés d'accès.
- Configurez et testez l'e-mail ([Notifications](./notifications#e-mail-smtp)) pour que les utilisateurs puissent réinitialiser eux-mêmes leurs mots de passe oubliés, et conservez au
  moins deux administrateurs ayant enregistré leurs codes de récupération ([Récupération du mot de passe](./password-recovery)).
- Terminez la configuration au premier démarrage dès l'installation : jusque-là, le jeton de configuration présent dans le journal du serveur est la clé d'accès à l'installation.
- Définissez une durée `ContextIndex:Oidc:MaxSessionLifetime` suffisamment courte pour que les retraits d'appartenance aux groupes prennent effet (un jour par défaut).
- Laissez `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` désactivé et enregistrez explicitement les clients MCP
  ([Clients OAuth](./oauth-clients)).
- Demandez aux utilisateurs de définir une expiration et une restriction par projet pour leurs clés d'API, et de les laisser en lecture seule sauf si un script doit modifier quelque chose
  ([Accès API](../user-guide/api-access)).
- N'activez l'[agent client](./client-agents) que pour les utilisateurs qui en ont besoin (rôles, groupes ou utilisateurs autorisés de sa stratégie). Ses
  jetons d'appareil ne fonctionnent que dans le protocole de l'agent, sont vérifiés dans la base de données à chaque requête, sont renouvelés tous les 7 jours et
  révoquent l'appareil si un jeton remplacé est réutilisé. Révoquez immédiatement les appareils d'un ordinateur perdu ; supprimer un utilisateur révoque tous ses appareils.

### Sources {#sources}

- Configurez `ContextIndex:AllowedSourceRoots` : en mode Central, aucun dossier source n'est accepté tant que les racines ne sont pas définies. Utilisez des
  dossiers dédiés aux clones, plutôt que des répertoires personnels.
- Pour les miroirs distants, limitez les hôtes avec `ContextIndex:Git:AllowedRemoteHosts` et utilisez une clé de déploiement via
  `ContextIndex:Git:SshCommand` (`ssh -i /keys/deploy_key -o IdentitiesOnly=yes -o BatchMode=yes`), jamais une clé personnelle.
- Exécutez ContextIndex sous le compte propriétaire des dépôts plutôt que de définir `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES`.
- Conservez la politique relative aux worktrees sur *Automatique* : elle bloque les projets qui mélangent des worktrees d'un même dépôt en mode Central
  ([Paramètres](./settings#indexing-defaults)).
- Agent client : placez le stockage de contenu (`ContextIndex:ClientAgents:StorageDirectory`) sur un volume chiffré et sauvegardez-le avec le répertoire de données ; il contient le code source synchronisé de chaque employé. Chaque utilisateur a sa propre zone, nommée d'après un hachage à clé de son identifiant, et aucune requête ne révèle ce qu'un autre utilisateur stocke ([Protocole de synchronisation de l'agent client](../developer-guide/client-agent-protocol#isolation)).

### Bases de données {#databases}

- Utilisez PostgreSQL pour un serveur d'équipe, avec un rôle propre à ContextIndex plutôt que le superutilisateur.
- Pour les bases de données de projet, utilisez un rôle de provisionnement doté de `CREATEDB` (sans être superutilisateur) et un **rôle d'exécution** distinct dépourvu de ce privilège
  ([Connexions aux bases de données](./database-connections)). ContextIndex lit et écrit dans les bases de données de projet uniquement avec le rôle d'exécution.
- Chiffrez la connexion au serveur de base de données : <span class="ci-ui" data-key="TlsMode">Mode SSL/TLS</span> sur *Exiger* avec
  <span class="ci-ui" data-key="CertificateValidation">Validation du certificat</span> sur *Autorité de certification et nom d'hôte*, et le certificat racine du serveur dans
  `<data>/certificates` lorsqu'il ne figure pas dans le magasin de confiance du système.
- Conservez la chaîne de connexion dans une variable d'environnement ou un magasin de secrets, jamais dans un fichier `appsettings.json` sous gestion de versions.
- Conservez `ContextIndex:Database:Migrations:AutomaticUpgrade` sur `Safe`, afin qu'un schéma PostgreSQL ne soit mis à niveau qu'après confirmation
  d'une sauvegarde de votre part.

### Secrets et trousseau de clés {#secrets-and-the-key-ring}

- Réservez l'accès au [répertoire de données](./data-directory) au compte de service : il contient la base de données, les miroirs et le trousseau de clés.
- Sous Linux et macOS, configurez `ContextIndex:DataProtection:CertificatePath` (PFX) pour chiffrer le trousseau de clés au repos. Sous Windows,
  DPAPI le protège pour le compte de service ; conservez ce compte lors d'une migration.
- Vous pouvez fournir au serveur OAuth ses propres certificats (`ContextIndex:OAuth:SigningCertificatePath`,
  `…:EncryptionCertificatePath`).
- Sauvegardez `keys/` avec les bases de données et protégez les sauvegardes aussi bien que le serveur lui-même : elles contiennent le trousseau de clés.

### Connexions sortantes {#outbound-connections}

- Pour les environnements isolés du réseau ou réglementés, définissez `ContextIndex:Updates:Allowed=false` (la vérification des mises à jour est activée par défaut), `ContextIndex:Chat:WebSearchAllowed=false`, désactivez les
  statistiques d'utilisation ([Statistiques d'utilisation anonymes](./usage-statistics), ou définissez `ContextIndex:UsageStatistics:Endpoint` sur une valeur
  vide) et faites pointer `ContextIndex:Models:DownloadBaseUrl` et `ContextIndex:Chat:DownloadBaseUrl` vers un miroir interne.
- Limitez les téléchargements de modèles aux hôtes de confiance (`ContextIndex:Chat:AllowedDownloadHosts`).
- Utilisez des points de terminaison HTTPS pour les webhooks et TLS pour SMTP ([Notifications](./notifications)).
- ONNX Runtime, qui exécute les modèles d'embedding locaux, collecte par défaut, dans ses versions officielles, des données d'utilisation pour Microsoft. ContextIndex désactive cette collecte avant le démarrage d'ONNX Runtime sous Linux et macOS et dans les versions Windows avec le runtime CPU. La version Windows par défaut (DirectML) n'a pas ce réglage : son événement de démarrage (version du runtime, processeur, mémoire) est toujours écrit dans le suivi d'événements de Windows ; les événements suivants sont désactivés.

### Plugins {#plugins}

- Désactivez `ContextIndex:Plugins:Enabled` (`false`) si vous n'avez besoin d'aucun plugin : les plugins s'exécutent dans le processus ContextIndex avec ses droits. Seuls les plugins approuvés par un administrateur sont chargés.
- Approuvez les plugins par hachage et définissez `ContextIndex:Plugins:Signing:RequireTrustedSignature=true` avec les clés de vos éditeurs
  ([Plugins](./plugins)).

### Supervision et audit {#monitoring-and-audit}

- Configurez un canal de notification pour les administrateurs et laissez les événements de sécurité (verrouillages de connexion, modifications administratives)
  activés ([Notifications](./notifications)).
- Examinez régulièrement le [journal d'audit](./security-and-audit) et définissez la *Rétention de l'audit* conformément à votre politique
  ([Paramètres](./settings#privacy-and-retention)).
- Laissez *Enregistrer le texte des requêtes de recherche* désactivé sauf si vous en avez besoin : les requêtes peuvent contenir des termes sensibles.
- Maintenez ContextIndex à jour : laissez la vérification des mises à jour activée (valeur par défaut) ou suivez les nouvelles versions ([Mises à jour](./updates)).

## Pages connexes {#related-pages}

- [Modes Local et Central](./deployment-modes).
- [Référence de configuration](./configuration-reference).
- [Le répertoire de données](./data-directory).
- [Sécurité et audit](./security-and-audit).
