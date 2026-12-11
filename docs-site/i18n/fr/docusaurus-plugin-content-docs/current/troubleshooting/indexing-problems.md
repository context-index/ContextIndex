---
title: "Problèmes d'indexation"
description: "Exécutions d'indexation qui échouent, se terminent avec des erreurs, se bloquent, restent en file d'attente ou omettent des fichiers : où trouver la cause, tous les messages concernant la politique de sources, Git, la lecture des fichiers, les embeddings et les bases de données, et les mesures à prendre."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

Une exécution d'indexation lit les dossiers sources d'un projet, analyse les fichiers modifiés, établit les relations et calcule les embeddings. Cette
page explique comment déterminer pourquoi une exécution n'a pas produit le résultat attendu et ce que signifie chaque message.

## Où chercher {#where-to-look}

| Emplacement | Informations affichées |
|---|---|
| **Supervision → Tâches d'indexation** | <span class="ci-ui" data-key="IndexingNow">Indexation en cours</span> (progression en direct : fichiers, embeddings, erreurs), <span class="ci-ui" data-key="ProjectStatus">Statut du projet</span>, <span class="ci-ui" data-key="RunHistory">File d'attente et historique des exécutions</span> (<span class="ci-ui" data-key="RunHistoryHint">Cliquez sur une exécution pour afficher ses diagnostics.</span>) et <span class="ci-ui" data-key="DiagnosticsTitle">Diagnostics d'indexation</span>. |
| La page du projet | <span class="ci-ui" data-key="RecentRuns">Exécutions récentes</span>, <span class="ci-ui" data-key="IndexNow">Indexer maintenant</span>, <span class="ci-ui" data-key="FullRebuild">Reconstruction complète</span>, avertissements concernant les dossiers. |
| La Vue d'ensemble | Éléments nécessitant votre attention, tels que <span class="ci-ui">Échec de la dernière exécution d'indexation · …</span>, <span class="ci-ui">… fichiers en échec · …</span>, <span class="ci-ui">… n'a pas encore été indexé</span>, <span class="ci-ui">… fragments sont en attente d'embeddings</span>, avec <span class="ci-ui" data-key="OpenJobAndRetry">Ouvrir la tâche et réessayer</span>. |
| Notifications | <span class="ci-ui">Échec de l'indexation de …</span>, <span class="ci-ui">Échec de … fichiers de …</span>, <span class="ci-ui">L'index de … est obsolète</span>, <span class="ci-ui">Modèle d'embedding '…' indisponible</span>. |
| Le journal du serveur | Problèmes de surveillance des fichiers, disponibilité de Git et tout ce qui n'est pas lié à une exécution particulière. |

:::tip[Les diagnostics de niveau Info sont masqués par défaut]

La liste des diagnostics commence avec <span class="ci-ui" data-key="MinimumSeverity">Gravité minimale</span> = avertissement. Les fichiers ignorés (binaires, générés) font l'objet de diagnostics de niveau *info* :
sélectionnez une exécution dans l'historique (la liste passe alors au niveau info), ou définissez la gravité minimale sur
<span class="ci-ui" data-key="SeverityInfo">Info</span>.

:::

## Statuts des exécutions {#run-statuses}

| Statut | Signification | Mesure à prendre |
|---|---|---|
| <span class="ci-ui" data-key="JobQueued">En file d'attente</span> | En attente : une autre exécution du même projet est en cours, trop d'exécutions ont lieu simultanément ou un autre processus indexe le projet. | Patientez. Consultez [Reste en file d'attente](#stays-queued). |
| <span class="ci-ui" data-key="DeletionRunning">En cours</span> | En cours ; la phase indique l'étape : <span class="ci-ui" data-key="Phase_scanning">Analyse des dossiers</span>, <span class="ci-ui" data-key="Phase_indexing">Indexation des fichiers</span>, <span class="ci-ui" data-key="Phase_analyzing-corpus">Analyse du code</span>, <span class="ci-ui" data-key="PhaseLinkMs">Liaison</span>, <span class="ci-ui" data-key="LuEmbedding">Calcul des vecteurs</span>. | – |
| <span class="ci-ui" data-key="RunStatus_Succeeded">Réussie</span> | Tout a été lu ; des avertissements restent possibles. | – |
| <span class="ci-ui" data-key="RunStatus_CompletedWithErrors">Terminée avec des erreurs</span> | Le projet est consultable par la recherche, mais le traitement d'au moins un fichier ou dossier a échoué. Un dossier rejeté par la politique de sources ou absent du disque conduit également à ce statut, souvent avec *0 failed*. | Ouvrez les diagnostics de l'exécution ; les fichiers en échec seront retraités lors de la prochaine exécution. |
| <span class="ci-ui" data-key="AccelerationState_failed">Échec</span> | L'exécution s'est arrêtée sur une erreur (affichée comme erreur de l'exécution et comme diagnostic de l'étape *run*). | Lisez l'erreur ; corrigez-la ; sélectionnez <span class="ci-ui" data-key="IndexNow">Indexer maintenant</span>. |
| <span class="ci-ui" data-key="CloudDownloadStatus_cancelled">Annulé</span> | Annulée par un utilisateur (*Cancelled.*, ou *Cancelled before start.* pour une exécution en file d'attente), ou parce que le projet a été supprimé. | – |
| <span class="ci-ui" data-key="ChatStatusInterrupted">Interrompue</span> | ContextIndex s'est arrêté pendant l'exécution (*Interrupted by an application restart.*). | Aucune action : la prochaine exécution reprend de façon incrémentielle ; avec <span class="ci-ui" data-key="IndexOnStartup">Indexer au démarrage</span>, elle démarre automatiquement. |

Le résumé d'une exécution indique, par exemple, `12 added, 3 changed, 0 renamed, 1 deleted, 5,402 unchanged, 0 failed; 17 unresolved
relations; 340 chunks embedded` (avec `, … pending` lorsque des embeddings manquent encore).

## Dossiers qui ne sont pas indexés {#folders-that-are-not-indexed}

### La politique de sources {#the-source-policy}

Chaque exécution vérifie la conformité de chaque dossier à la politique de sources du serveur. Un dossier qui l'enfreint est ignoré, son index existant est conservé et
l'exécution signale une erreur :

`Folder '<name>' is not indexed: <reason>`

| Motif | Cause | Solution |
|---|---|---|
| *the folder overlaps the ContextIndex data directory, which is never indexed.* | Le dossier est le répertoire de données, se trouve à l'intérieur de celui-ci ou en est un parent. | Choisissez un dossier en dehors du répertoire de données. |
| *the folder overlaps a protected location of the ContextIndex installation, which is never indexed.* | Le dossier du programme, une base de données en dehors du répertoire de données, des sauvegardes ou des certificats. | Choisissez un autre dossier. |
| *central deployments index only folders under ContextIndex:AllowedSourceRoots, and no roots are configured.* | Mode Central sans racines sources. | Un administrateur configure `ContextIndex:AllowedSourceRoots` et redémarre le serveur. |
| *the folder is not inside an allowed source root (ContextIndex:AllowedSourceRoots).* | Le dossier se trouve en dehors de toutes les racines configurées. | Ajoutez une racine (par exemple `ContextIndex__AllowedSourceRoots__1=/srv/docs`) et redémarrez, ou déplacez le dossier. |
| *the folder is a link whose target is outside the allowed source roots (ContextIndex:AllowedSourceRoots).* | Un lien symbolique ou une jonction pointe en dehors des racines. | Enregistrez la cible à l'intérieur d'une racine, ou ajoutez la cible comme racine. |
| *network (UNC) paths are only accepted under an explicitly allowed UNC root (ContextIndex:AllowedSourceRoots).* | `\\server\share\…` sans racine correspondante. | Ajoutez le partage comme racine (`ContextIndex__AllowedSourceRoots__2=\\fileserver\docs`). |
| *the folder is not on a local fixed drive and no source roots (ContextIndex:AllowedSourceRoots) are configured.* | Windows, mode Local : un lecteur réseau, optique ou inconnu. | Ajoutez le lecteur ou le dossier comme racine, ou copiez les sources sur un lecteur local. |
| *the remote host is not allowed (ContextIndex:Git:AllowedRemoteHosts).* | Un miroir distant sur un hôte qui ne figure pas dans la liste. | Ajoutez l'hôte à `ContextIndex:Git:AllowedRemoteHosts`. |
| *device paths (\\?\…, \\.\…) are not accepted. …* | Un chemin de périphérique Windows. | Saisissez un chemin de lecteur (`C:\…`) ou un chemin UNC. |
| *the path cannot be resolved by the server: a symbolic link or junction in it is broken or not accessible. …* | Un lien rompu dans le chemin. | Corrigez le lien ou enregistrez directement sa cible. |

Les racines sont lues au démarrage : redémarrez après les avoir modifiées. **Administration → Diagnostics → Politique des dossiers sources** répertorie chaque
dossier enregistré qui enfreint la politique (<span class="ci-ui">… dossiers enregistrés enfreignent la politique de sources et ne sont pas
indexés</span>), avec l'entrée de configuration qui permettrait de l'autoriser. Les emplacements qu'aucune configuration ne peut autoriser affichent
<span class="ci-ui" data-key="SourcePolicyNotFixable">La configuration ne peut pas autoriser cet emplacement : modifiez le chemin du dossier ou supprimez le dossier.</span>

### Le dossier est absent ou illisible {#the-folder-is-missing-or-unreadable}

| Message | Cause | Solution |
|---|---|---|
| `No source connector can read folder '<name>'.` | Le dossier n'existe plus sur le serveur (supprimé, renommé, lecteur ou partage non monté, volume Docker non monté), ou son mode Git nécessite Git et Git n'est pas installé. | Restaurez ou montez le dossier, corrigez son chemin ou installez Git. L'index existant du dossier est conservé. |
| `Scanning '<name>' failed after <n> attempt(s): <message>` | L'énumération du dossier a échoué après les nouvelles tentatives (3 par défaut). | Lisez le message sous-jacent (ci-dessous). |
| `Cannot read directory '<path>': Access to the path '…' is denied.` (avertissement) | Aucune autorisation de lecture pour un sous-dossier. | Accordez l'accès en lecture au compte qui exécute ContextIndex. Tant qu'une analyse est incomplète, les fichiers manquants ne sont **pas** retirés de l'index : `The scan was incomplete; <n> missing file(s) were kept in the index for safety.` |
| `Could not read file: …` (erreur, avec le nombre de tentatives) | Un fichier n'a pas pu être lu, par exemple parce qu'il est verrouillé par un autre programme ou faute d'autorisation. Sa version précédente reste consultable par la recherche. | Corrigez l'autorisation ; la prochaine exécution réessaiera de le lire. |
| `The project has no enabled source folders.` | Tous les dossiers sont désactivés ou aucun n'existe. | Ajoutez ou activez un dossier (<span class="ci-ui" data-key="NoFoldersHint">Ajoutez au moins un dossier source pour indexer ce projet.</span>). |

Lors de l'enregistrement d'un dossier, le chemin est vérifié : <span class="ci-msg" data-key="SourcePathDoesNotExist">Le dossier n'existe pas ou n'est pas accessible au serveur.</span>
N'oubliez pas que le chemin se trouve **sur le serveur** (dans Docker : le chemin dans le conteneur, `/sources/...`). ContextIndex n'analyse pas le dossier
avant l'enregistrement : <span class="ci-ui" data-key="NoDryRunHint">ContextIndex n'analyse pas les dossiers avant l'enregistrement : le nombre de fichiers, les fichiers ignorés et les erreurs sont
signalés par la première exécution d'indexation.</span>

### Git {#git}

| Message | Cause | Solution |
|---|---|---|
| `Git is not installed or not on PATH.`, ou dans le journal `Git is not available; Git-aware indexing falls back to file-system enumeration.` | Git est absent. Les dossiers d'arbre de travail sont lus comme de simples dossiers ; les dossiers associés à une référence Git ou à un miroir distant ne peuvent pas être lus. | Installez Git et ajoutez-le au `PATH` du compte qui exécute ContextIndex (également pour les services et les agents launchd). |
| Aucune branche, aucun commit ni indicateur de modifications non commitées pour un dépôt | Git refuse le dépôt parce qu'il appartient à un autre utilisateur (*dubious ownership*) ; le dossier est lu comme de simples fichiers. | Exécutez ContextIndex avec le compte du propriétaire ou, pour les dépôts de confiance, définissez `CONTEXTINDEX_GIT_TRUST_ALL_REPOSITORIES=true`. |
| `Git ref '<ref>' was not found: …` | La branche, le tag ou le commit n'existe pas (ou Git a refusé le dépôt, voir ci-dessus). | Corrigez la référence ; récupérez-la dans le dépôt. |
| `'<path>' is no longer a Git working tree.` | Le dossier `.git` a été retiré ou déplacé. | Corrigez le dépôt ou définissez le mode Git sur <span class="ci-ui" data-key="GitModeNone">Système de fichiers uniquement</span>. |
| `Cloning the remote mirror failed: …` | URL incorrecte, absence de réseau ou échec de l'authentification. ContextIndex ne demande jamais d'identifiants (aucune invite, aucun agent SSH). | Utilisez une URL sans identifiants intégrés, configurez une clé SSH avec `ContextIndex:Git:SshCommand` (par exemple `ssh -i /keys/deploy -o IdentitiesOnly=yes -o BatchMode=yes`) et autorisez l'hôte. |
| `Fetching the remote mirror failed; indexing the last fetched state: …` (avertissement) | Le dépôt distant n'était pas accessible cette fois-ci. | Le dernier état récupéré est indexé ; corrigez le réseau ou les identifiants. |
| `git … exceeded <n> s.` | Git a pris plus de 5 minutes (énumération) ou de 30 minutes (clonage ou récupération). | Vérifiez le dépôt et le réseau ; les très grands dépôts peuvent nécessiter un premier clonage manuel. |
| `Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.` | Deux dossiers correspondent à des worktrees ou à des branches différents du même dépôt, et le paramètre <span class="ci-ui" data-key="WorktreeMixingPolicy">Mélange de worktrees/branches d'un même dépôt dans un projet</span> l'interdit (par défaut en mode Central). | Placez chaque worktree dans son propre projet, indexez l'autre branche sous forme d'instantané (mode Git <span class="ci-ui" data-key="GitModeRef">Branche / tag / commit</span>) ou désactivez un dossier. |

## Fichiers absents de l'index {#files-that-are-missing-from-the-index}

La plupart des exclusions sont intentionnelles et silencieuses. Vérifiez-les dans cet ordre :

| Motif | Détails | Modification à effectuer |
|---|---|---|
| L'extension n'est pas incluse | Dossiers de documentation : `.md .markdown .txt .html .htm .mmd .mermaid .svg` et `.sql`. Dossiers de code : les extensions de code et de configuration des langages pris en charge, ainsi que `.md .markdown .txt`. `.xml`, `.pdf`, `.docx`, `.rst` et `.adoc` ne sont pas inclus par défaut. La liste <span class="ci-ui" data-key="IncludeExtensions">Extensions incluses</span> propre à un dossier remplace entièrement les valeurs par défaut. | Administration → Paramètres : <span class="ci-ui" data-key="DocumentationExtensions">Extensions des fichiers de documentation</span>, <span class="ci-ui" data-key="CodeExtensions">Extensions des fichiers de code</span> ; ou la liste du dossier ; ou le type de dossier <span class="ci-ui" data-key="KindMixed">Mixte</span>. |
| Un motif d'exclusion correspond | Les <span class="ci-ui" data-key="GlobalExcludePatterns">Motifs d'exclusion globaux</span> excluent `.git/ .vs/ .idea/ .vscode/ bin/ obj/ node_modules/ build/ dist/ out/ target/ coverage/ vendor/ .venv/ __pycache__/`, entre autres, ainsi que les fichiers générés et de verrouillage (`*.min.js`, `*.g.cs`, `*.Designer.cs`, `*.lock`, `package-lock.json`, `go.sum`, …). | Retirez le motif dans Paramètres, ou vérifiez les <span class="ci-ui" data-key="ExcludePatterns">Motifs d'exclusion</span> du dossier. |
| `.gitignore` | Avec <span class="ci-ui" data-key="RespectGitIgnore">Respecter .gitignore</span> (activé par défaut), les fichiers ignorés par Git ne sont pas indexés. Les fichiers suivis sont indexés même s'ils correspondent à `.gitignore`. | Désactivez cette option pour le dossier si vous avez besoin des fichiers ignorés. |
| Trop volumineux | Les fichiers dépassant la <span class="ci-ui" data-key="MaxFileSizeKb">Taille de fichier maximale (Ko)</span> effective (celle du dossier, sinon celle du projet, sinon la valeur par défaut du serveur de 256 Mo ; au plus 4 Go) sont ignorés et signalés : un diagnostic d'avertissement *Skipped: … is larger than the maximum file size of …* et une entrée sous <span class="ci-ui" data-key="FileLimitsTitle">Fichiers ignorés et limités</span> sur la page de l'exécution et dans l'onglet qualité du projet. Un fichier qui dépasse la limite est retiré de l'index lors de la prochaine exécution. | <span class="ci-ui">Porter à …</span> à côté du dossier (un clic, journalisé), ou les limites sur la page du projet et dans les paramètres. Voir [Fichiers volumineux](../user-guide/large-files.md). |
| Un fichier contenant des secrets | `.env` et `.env.*` (sauf les modèles comme `.env.example`), les clés et certificats (`.pem`, `.key`, `.pfx`, `.p12`, …), les fichiers d'identifiants (`credentials.json`, `.npmrc`, `.pypirc`, `nuget.config`, `kubeconfig`, …), tout ce qui se trouve sous `.ssh/ .gnupg/ .aws/ .azure/ .kube/ .m2/`, ainsi que les fichiers de configuration dont le nom contient *secret* ne sont **jamais** indexés. | Non configurable, par conception. |
| Binaire ou généré | *Skipped binary file.* (un octet NUL ou de nombreux caractères de contrôle au début) et *Skipped generated file.* (marqueurs tels que `<auto-generated`, `@generated`, `Code generated by`, `DO NOT EDIT`) sont des diagnostics de niveau info, listés avec leur motif sous <span class="ci-ui" data-key="FileLimitsTitle">Fichiers ignorés et limités</span>. Le type est détecté d'après le contenu, jamais d'après la taille. | Non configurable. |
| Un lien symbolique | Les liens et les points d'analyse à l'intérieur d'un dossier ne sont pas suivis. Les sous-modules Git sont ignorés. | Enregistrez la cible du lien ou le sous-module comme un dossier distinct. |
| Pas encore indexé | La planification est définie sur <span class="ci-ui" data-key="IndexingModeManual">Manuel</span>, ou le prochain intervalle n'est pas encore arrivé. | <span class="ci-ui" data-key="IndexNow">Indexer maintenant</span>. |

Les fichiers texte qui ne sont pas valides en UTF-8 sont lus en Windows-1252 et listés avec le motif *Encodage*. Les motifs trop nombreux ou non valides sont signalés par
`Invalid pattern '<pattern>': <reason>`.

## La recherche sémantique ne trouve rien de nouveau {#semantic-search-finds-nothing-new}

Les embeddings sont calculés après l'indexation des fichiers. Les problèmes à cette étape ne font jamais échouer l'exécution ; la recherche par mots-clés fonctionne et les fragments restent
*en attente* :

| Message (diagnostic ou notification) | Cause | Solution |
|---|---|---|
| `Semantic search is disabled for this project (no embedding profile).` | Le projet n'a pas de profil d'embedding. | Choisissez un profil pour le projet. |
| `Embedding model unavailable: Model files for '<model>' are not installed. …` | Le modèle n'a jamais été téléchargé ou a été supprimé. | Téléchargez-le dans IA → Modèles et embeddings, ou avec `contextindex models download <model>`. Les projets sont à nouveau indexés automatiquement après le téléchargement. |
| `Embedding failed: …` | Le modèle a échoué sur un lot (par exemple par manque de mémoire). | Lisez le message ; réduisez la charge provenant d'autres tâches ; relancez l'indexation. |
| `<endpoint> is not reachable or the model '<model>' is not available: …` | Un serveur d'embedding externe (Ollama ou compatible OpenAI) est à l'arrêt. | Démarrez-le ou changez de profil. |
| <span class="ci-ui">Modèle d'embedding '…' indisponible</span> : *La recherche sémantique se rabat sur la recherche par mots-clés et les nouveaux fragments ne reçoivent pas d'embeddings.* | Même problème, sous forme de notification. | Comme ci-dessus. |

Changer le modèle ou le profil d'un projet recalcule les embeddings de l'ensemble du projet lors de sa prochaine exécution (<span class="ci-ui" data-key="EmbeddingProfileHint">Changer de modèle recalcule les embeddings du
projet lors de la prochaine exécution d'indexation.</span>) ; les vecteurs de modèles différents ne sont jamais mélangés.

## Reste en file d'attente {#stays-queued}

| Cause | Comment la reconnaître | Solution |
|---|---|---|
| Un autre processus indexe le projet | La CLI (`contextindex index`) ou un autre hôte web utilisant le même répertoire de données détient le verrou du projet. L'exécution attend et réessaie toutes les 15 s (journal : `Project … is being indexed by another process; run … waits`). | Attendez que l'autre processus termine, ou arrêtez-le. |
| Trop d'exécutions simultanées | Seul un nombre limité de projets sont indexés en parallèle (`ContextIndex:Monitoring:Budgets:MaxConcurrentIndexingRuns`). | Patientez ou augmentez la limite. |
| Le dossier `locks` n'est pas accessible en écriture | L'exécution attend indéfiniment, comme si un autre processus détenait le verrou. | Accordez au compte l'accès en écriture à `<data>/locks`. |

Le verrou est un fichier par projet dans `<data>/locks`. Le système d'exploitation le libère lorsqu'un processus se termine ; un processus qui plante ne
laisse donc jamais de verrou obsolète.

## Une exécution dure très longtemps ou semble bloquée {#a-run-takes-very-long-or-seems-to-hang}

Il n'y a pas de limite de durée pour une exécution complète, mais ses étapes sont limitées : un analyseur s'arrête après 60 s par fichier
(`Analyzer '<id>' timed out after 60 s.`) et est mis en pause pour l'exécution après 25 échecs consécutifs
(`Analyzer '<id>' is disabled for this run after repeated failures.`, affiché sous la forme <span class="ci-ui" data-key="CircuitOpen">En pause (échecs répétés)</span>) ;
les commandes Git s'arrêtent après 5 ou 30 minutes.

- **La première exécution sur un grand dépôt** prend plusieurs minutes (durée mesurée : environ 3 minutes pour 5 500 fichiers sans embeddings), auxquelles s'ajoute le calcul des
  embeddings. Les exécutions suivantes ne lisent que les modifications.
- **La limite CPU** : l'indexation utilise au maximum la <span class="ci-ui" data-key="IndexingMaxCpuPercent">Limite CPU de l'indexation</span> (par défaut 50 % des threads du processeur,
  Administration → Paramètres). Augmentez-la pour accélérer l'indexation sur une machine sur laquelle vous ne travaillez pas.
- **Les grandes solutions C#** : le code C# très volumineux fait l'objet d'une analyse syntaxique uniquement (`C# corpus too large for semantic analysis …`), ce qui est plus rapide.
- **Annulez** une exécution avec <span class="ci-ui" data-key="CancelRun">Annuler l'exécution</span> dans l'historique des exécutions ; elle s'arrête au fichier suivant.

## Des relations vers un projet lié manquent {#linked-project-relations}

Un plugin d'analyse peut créer des relations vers un projet lié. Lorsqu'il n'y parvient pas, les diagnostics de l'exécution en indiquent la raison
([relations abandonnées](../developer-guide/analyzers#dropped-relations)) :

| Diagnostic | Cause | Solution |
|---|---|---|
| <span class="ci-msg" data-key="Svc_RelationTargetProjectRejected">La relation a été ignorée, car l’identifiant « … » du projet cible est invalide ou le projet n’est pas directement lié au projet source.</span> | L'analyseur a désigné un projet qui n'est pas lié à celui-ci. | Liez le projet, ou corrigez l'analyseur. |
| <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissing">… relation(s) ont été abandonnées : la clé cible n’existe pas dans le projet lié.</span> <span class="ci-msg" data-key="Svc_RelationsDroppedTargetMissingBy">… relation(s) de « … » ont été abandonnées : la clé cible n’existe pas dans le projet lié.</span> | Le projet lié n'a pas la clé, ou n'est pas encore indexé. | Indexez le projet lié, puis de nouveau celui-ci. |

## Bases de données {#databases}

| Message | Cause | Solution |
|---|---|---|
| `SqliteException: SQLite Error 13: 'database or disk is full'.` | Le lecteur du répertoire de données est plein. | Libérez de l'espace (les anciennes sauvegardes dans `<data>/backups` ne sont jamais supprimées automatiquement). |
| `SQLite Error 5: 'database is locked'.` | Un autre programme verrouille le fichier de base de données (outil de sauvegarde, antivirus, client de synchronisation). | Excluez le répertoire de données de ces programmes. |
| `The PostgreSQL knowledge database of project '<id>' is unavailable. It was not replaced by another database; check the database server and the connection profile.` | Le serveur PostgreSQL n'est pas accessible ou la connexion enregistrée est incorrecte. | [Échec des vérifications de connexion à PostgreSQL](./postgresql-connection). |
| `The PostgreSQL database of project '<id>' cannot be opened: no PostgreSQL connection profile is configured.` | La connexion dans Connexions aux bases de données a été retirée. | Enregistrez-la à nouveau. |
| `Too many PostgreSQL project databases are in use at the same time; try again shortly (ContextIndex:Storage:PostgresMaxOpenDatabases).` | Tous les emplacements de base de données sont restés occupés pendant une minute. | Réessayez ; augmentez la limite en respectant le [budget de connexions](../installation/postgresql#the-connection-budget). |
| `The knowledge database <db> has schema version <n>, written by a newer ContextIndex version; …` | La base de données du projet a été mise à niveau par une version plus récente. | Réutilisez la version plus récente ou restaurez la sauvegarde. |
| `… needs an upgrade to version <n>. This process does not upgrade databases: start the web host or run 'contextindex migrate'.` | La CLI a trouvé une ancienne base de données de projet. | Démarrez l'hôte web une fois, ou exécutez `contextindex migrate`. |

## La CLI : `contextindex index` {#the-cli-contextindex-index}

| Sortie | Code de sortie | Signification |
|---|---|---|
| `Indexing <id>...` puis `<id>: Succeeded — …` | 0 | Terminé (`CompletedWithErrors` renvoie également 0). |
| `<id>: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.` | 1 | L'hôte web indexe actuellement le projet ; les autres projets continuent. |
| `<id>: Failed — …` ou `Cancelled` | 1 | Consultez le message. |
| `error: No projects to index. Create one with 'contextindex projects add'.` | 2 | Aucun projet (activé) dans ce répertoire de données : vérifiez `--data` / `ContextIndex__DataDirectory`. |
| `error: …` | 2 | Une erreur de configuration ou de base de données, par exemple un ancien schéma (exécutez `contextindex migrate`). |

Les exécutions de la CLI apparaissent dans l'historique des exécutions de l'interface web, mais sans progression en direct. Lorsque l'hôte web démarre alors qu'une exécution de la CLI est
encore en cours, il la marque comme Interrompue.

## Le mode surveillance ne réagit pas {#watch-mode-does-not-react}

- Seuls les dossiers dont le mode Git est Auto, Arbre de travail ou Système de fichiers uniquement sont surveillés ; **les références Git et les miroirs distants ne sont jamais surveillés**
  (ils suivent l'intervalle).
- Les modifications sous `.git/` et les fichiers dont les extensions ne sont pas incluses sont ignorés.
- Un dossier qui ne peut pas être surveillé est signalé sur la page du projet et déclenche une notification, voir [ci-dessous](#watch-failed).
- Les lecteurs réseau et les montages de liaison Docker sous Windows et macOS peuvent ne pas transmettre les événements de modification. Utilisez le mode Intervalle dans ce cas.

### Échec de la surveillance des modifications {#watch-failed}

Un dossier d'un projet en mode surveillance qui ne peut pas être surveillé, ou dont la surveillance s'arrête sur une erreur, ne passe plus inaperçu (les versions
précédentes l'inscrivaient uniquement dans le journal et les modifications cessaient d'être indexées sans signalement) :

- La **page du projet** affiche l'avertissement <span class="ci-ui" data-key="WatchProblemTitle">Les modifications ne sont pas surveillées.</span> avec le motif, par exemple
  <span class="ci-msg">Le dossier '…' ne peut pas être surveillé : la limite de surveillances de fichiers du système d'exploitation est atteinte (Linux : augmentez
  fs.inotify.max_user_watches et fs.inotify.max_user_instances). En attendant, les modifications sont indexées par des exécutions manuelles.</span>, ou
  <span class="ci-msg">Le dossier '…' ne peut pas être surveillé : …</span> et <span class="ci-msg">La surveillance des modifications du dossier '…'
  s'est arrêtée : …</span> avec l'erreur du système d'exploitation.
- La **notification** <span class="ci-ui">Échec de la surveillance des modifications de …</span> (type `indexing.watch_failed`, avertissement, destinée aux lecteurs du
  projet) : <span class="ci-ui">… Le projet est en mode surveillance : lancez l'indexation manuellement pour prendre en compte les modifications jusqu'à ce que la surveillance fonctionne
  à nouveau.</span> Elle est résolue automatiquement dès que le dossier est à nouveau surveillé.
- Une surveillance qui s'est arrêtée est rétablie au prochain cycle du planificateur ; un problème passager se résout donc automatiquement.

En attendant, lancez les exécutions manuellement (<span class="ci-ui" data-key="IndexNow">Indexer maintenant</span>) ou passez le projet en mode *Intervalle*. Sous **Linux**, la
cause habituelle dans les grands dépôts est la limite inotify du noyau : chaque dossier surveillé nécessite une surveillance et chaque processus de surveillance une
instance. Vérifiez et augmentez les limites (en tant que root) :

```bash
sysctl fs.inotify.max_user_watches fs.inotify.max_user_instances      # the current values
sudo sysctl -w fs.inotify.max_user_watches=524288 fs.inotify.max_user_instances=512
printf 'fs.inotify.max_user_watches=524288\nfs.inotify.max_user_instances=512\n' | sudo tee /etc/sysctl.d/90-contextindex.conf
```

Les limites s'appliquent par utilisateur : le compte du service et les autres programmes du même utilisateur (IDE, outils de synchronisation de fichiers) les partagent. Dans un conteneur,
ce sont les limites de l'hôte.

## Un index obsolète {#a-stale-index}

<span class="ci-ui">L'index de … est obsolète</span> : aucune exécution réussie depuis plus de 72 heures (configurable) pour un projet qui n'est pas en mode
Manuel. La bannière <span class="ci-ui">… est peut-être obsolète</span> signifie que les sources ont changé depuis la dernière indexation réussie. Consultez les
dernières exécutions du projet pour en connaître la cause.

## Pages connexes {#related-pages}

- [Tâches d'indexation](../user-guide/indexing-jobs)
- [Projets](../user-guide/projects)
- [Paramètres](../administration/settings)
- [Le GPU n'est pas utilisé](./gpu-not-used), [Échec des vérifications de connexion à PostgreSQL](./postgresql-connection)
