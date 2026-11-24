---
title: "contextindex projects"
description: "Répertoriez, créez et supprimez des projets en ligne de commande : spécification des dossiers, planifications, messages de validation et exemples."
---

`contextindex projects` permet de gérer les projets sans l'application web : pour les configurations automatisées par script, les conteneurs et les serveurs sans navigateur. L'application
web affiche immédiatement les projets créés ici et propose tous les paramètres absents de la CLI (descriptions, liens, extensions,
exclusions, stockage, autorisations).

```text
contextindex projects list
contextindex projects add <id> [--name <name>] [--schedule Manual|Interval|Watch|Inherit] --folder <spec> [--folder <spec> ...]
contextindex projects remove <id>
```

`contextindex projects` sans sous-commande équivaut à `projects list`. Toute autre sous-commande échoue avec
<span class="ci-msg">error: Unknown projects sub-command. Use list, add or remove.</span> (code de sortie `2`).

## projects list {#projects-list}

Affiche chaque projet avec ses dossiers :

```text
shop  Shop system  (enabled, Inherit)
    - docs: /srv/sources/shop-system [Mixed, git Auto]
    - mirror:  [Mixed, git RemoteMirror main, remote https://git.example.org/platform.git]
```

Ligne 1 : identifiant, nom, `enabled` ou `disabled`, et planification (`Inherit`, `Manual`, `Interval` ou `Watch`). Pour chaque dossier : nom, chemin,
type (`Documentation`, `Code`, `Mixed`), mode Git (`Auto`, `WorkingTree`, `Ref`, `RemoteMirror`, `None`), référence si elle est définie
et, pour un miroir distant, son URL distante. Aucun projet : aucune sortie, code de sortie `0`.

## projects add {#projects-add}

Crée un projet dans le stockage de projets par défaut de l'installation (*Administration → Base de données*).

| Argument / option | Valeur par défaut | Effet |
|---|---|---|
| `<id>` | obligatoire | L'identifiant du projet : 1–63 lettres minuscules, chiffres, `-` ou `_`, commençant par une lettre ou un chiffre. Les majuscules sont converties en minuscules (`Shop` devient `shop`). Il ne peut pas être modifié par la suite. |
| `--name <name>` | l'identifiant | Le nom d'affichage, de 1–120 caractères. |
| `--schedule <mode>` | `Inherit` | `Inherit` (la planification par défaut des paramètres), `Manual`, `Interval` ou `Watch`. Insensible à la casse ; une valeur inconnue devient `Inherit` sans message. Avec `Interval`, l'intervalle est celui défini par défaut dans les paramètres ; modifiez-le dans l'application web. |
| `--folder <spec>` | aucun | Un dossier source ; répétez l'option pour ajouter d'autres dossiers (64 au maximum). Vous pouvez créer un projet sans dossiers et le compléter dans l'application web. |

### Spécification d'un dossier {#the-folder-specification}

```text
name=path[;kind=documentation|code|mixed][;ref=branch][;remote=url][;scope=local|approved][;git=mode]
```

| Élément | Valeur par défaut | Signification |
|---|---|---|
| `name=path` | obligatoire, en premier | Le nom du dossier (1–63 lettres minuscules, chiffres, `-` ou `_`, unique dans le projet ; les majuscules sont converties en minuscules) et son chemin **absolu** tel qu'il est vu par cette machine (ou par le conteneur). Pour un miroir distant, laissez le chemin vide : `mirror=`. |
| `kind=` | `documentation` | `documentation`, `code` ou `mixed`. |
| `ref=` | – | Une branche, un tag ou un commit : indexe cette référence à partir des objets Git (mode Git `Ref`), jamais le worktree. |
| `remote=` | – | L'URL d'un dépôt distant (`https://`, `ssh://` ou `git@host:path`, sans identifiants) : ContextIndex conserve un miroir privé dans le répertoire de données et indexe la référence (mode Git `RemoteMirror`). Nécessite un `ref=` (avant ou après cet élément). |
| `scope=` | `local` | `local` ou `approved`. Les sources approuvées sont celles que les agents obtiennent avec `approvedOnly=true`. |
| `git=` | déduit, voir ci-dessous | Le mode Git défini explicitement : `Auto`, `WorkingTree`, `Ref`, `RemoteMirror` ou `None` (système de fichiers simple, même dans un dépôt). |

Les éléments sont séparés par `;`, les espaces qui les entourent sont supprimés et les valeurs sont insensibles à la casse (sauf les noms, chemins, références et
URL). `name=path` vient en premier ; **les autres éléments peuvent apparaître dans n'importe quel ordre**, chacun au maximum une fois. Le mode Git est déduit des éléments, et non
de leur ordre :

1. `git=` s'il est fourni ;
2. sinon `RemoteMirror` s'il y a un `remote=` ;
3. sinon `Ref` s'il y a un `ref=` ;
4. sinon `Auto`.

Ainsi, `ref=main;remote=<url>` et `remote=<url>;ref=main` correspondent au même miroir distant. (Les versions antérieures appliquaient les éléments de gauche à
droite, et le dernier élément parmi `ref=` et `remote=` déterminait le mode.) Les motifs d'inclusion et d'exclusion, la taille maximale des fichiers et la prise en compte de `.gitignore`
conservent leurs valeurs par défaut ; modifiez-les dans l'application web.

En cas de réussite : <span class="ci-msg">Project '&lt;id&gt;' created with &lt;n&gt; folder(s).</span> Le projet n'est pas encore indexé : exécutez
[`contextindex index <id>`](./index-command.md), ou laissez sa planification s'en charger dans l'application web.

### Messages de validation {#validation-messages}

Les erreurs de validation commencent par <span class="ci-msg">error: Validation failed:</span>, suivi de paires `field: message`, séparées par
`;`. Code de sortie `2`.

| Message | Cause |
|---|---|
| <span class="ci-msg">Id: Use 1-63 lowercase letters, digits, '-' or '_' (starting with a letter or digit).</span> | L'identifiant contient des espaces ou d'autres caractères, commence par `-` ou `_`, ou est trop long. |
| <span class="ci-msg">Id: A project with id '&lt;id&gt;' already exists.</span> | L'identifiant est déjà utilisé. |
| <span class="ci-msg">Name: A name of 1-120 characters is required.</span> | `--name` est vide ou trop long. |
| <span class="ci-msg">Folders: A project can have at most 64 source folders.</span> | Trop d'options `--folder`. |
| <span class="ci-msg">Folders: Folder name '&lt;name&gt;' is used twice.</span> | Deux dossiers portent le même nom. |
| <span class="ci-msg">Folders: The folder '&lt;path&gt;' is configured more than once with the same mode.</span> | Le même chemin apparaît deux fois avec le même mode Git et la même référence. |
| <span class="ci-msg">Folders[&lt;name&gt;].Name: Use 1-63 lowercase letters, digits, '-' or '_'.</span> | Nom de dossier non valide. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The path must be absolute (as seen by the server).</span> | Un chemin relatif tel que `./docs`. |
| <span class="ci-msg">Folders[&lt;name&gt;].Path: The folder does not exist or is not accessible to the server.</span> | Chemin incorrect, ou autorisation manquante pour l'utilisateur qui exécute la CLI. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required when indexing a Git ref.</span> | `git=Ref` sans `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: A branch, tag or commit is required for remote mirrors.</span> | `remote=` sans `ref=`. |
| <span class="ci-msg">Folders[&lt;name&gt;].GitRef: The Git ref contains unsupported characters.</span> | Une référence qui commence par `-`, contient `..` ou présente une autre forme non sûre. |
| <span class="ci-msg">Folders[&lt;name&gt;].RemoteUrl: A remote repository URL (https://host/path, ssh://host/path or git@host:path) without embedded credentials is required.</span> | Une URL non prise en charge, ou contenant un mot de passe. |

Autres erreurs :

| Message | Cause |
|---|---|
| <span class="ci-msg">error: Usage: contextindex projects add &lt;id&gt; [--name N] [--schedule Manual\|Interval\|Watch\|Inherit] --folder name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode] ...</span> | Identifiant manquant. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;' must start with name=path (name=path[;kind=documentation\|code\|mixed][;ref=branch][;remote=url][;scope=local\|approved][;git=mode]).</span> | Le premier élément d'une valeur `--folder` ne contient pas de `=` ou de nom. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;part&gt;' must look like key=value (…).</span> | Un élément suivant ne contient pas de `=` ou de valeur (les versions antérieures plantaient à cet endroit). |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;key&gt;=' is given twice.</span> | Un élément apparaît deux fois. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': unknown part '&lt;key&gt;='. Use kind=, ref=, remote=, scope= or git= (…).</span> | Un élément est mal orthographié. |
| <span class="ci-msg">error: Folder '&lt;spec&gt;': '&lt;value&gt;' is not a valid kind= value. Use one of: documentation, code, mixed.</span> | Une valeur `kind=` inconnue ; il en va de même pour `scope=` (`local, approved`) et `git=` (`Auto, WorkingTree, Ref, RemoteMirror, None`). |
| Un message de la politique des sources, par exemple <span class="ci-msg">Network (UNC) paths are only accepted under an explicitly allowed UNC root. …</span> | Le chemin se trouve en dehors des racines sources autorisées (`ContextIndex__AllowedSourceRoots__*`), est un chemin de périphérique, un lien rompu ou le répertoire de données lui-même, ou l'hôte distant n'est pas autorisé (`ContextIndex__Git__AllowedRemoteHosts__*`). Le message indique l'entrée de configuration qui permettrait de l'autoriser. Consultez [Renforcement de la sécurité](../administration/security-hardening.md). |

## projects remove {#projects-remove}

```text
contextindex projects remove <id>
```

Supprime le projet et ses données d'index, et le retire des autorisations, des périmètres des clés d'API, des liens de projets, des exécutions et des diagnostics. Sa
base de données de projet est **mise hors service**, sans être supprimée : le fichier ou la base de données PostgreSQL est conservé jusqu'à ce qu'un administrateur le supprime dans
*Administration → Connexions aux bases de données*. **Les fichiers sources et les dépôts ne sont jamais modifiés.** Sortie :
<span class="ci-msg">Removed (index data deleted; source files untouched).</span> Aucune confirmation n'est demandée ; la suppression est
consignée dans le journal d'audit.

| Message | Cause |
|---|---|
| <span class="ci-msg">error: Usage: contextindex projects remove &lt;id&gt;</span> | Identifiant manquant. |
| <span class="ci-msg">error: Project '&lt;id&gt;' was not found.</span> | Identifiant incorrect. |

## Exemples {#examples}

bash :

```bash
contextindex projects add shop --name "Shop system" \
  --folder "docs=/srv/sources/shop/docs;kind=documentation" \
  --folder "api=/srv/sources/shop/src;kind=code;ref=main;scope=approved"
contextindex projects add platform --schedule Interval \
  --folder "mirror=;kind=mixed;ref=main;remote=https://git.example.org/platform.git"
contextindex projects list
contextindex projects remove shop
```

PowerShell (accent grave pour les retours à la ligne) :

```powershell
contextindex projects add shop --name "Shop system" `
  --folder "docs=D:\Sources\shop\docs;kind=documentation" `
  --folder "api=D:\Sources\shop\src;kind=code;ref=main;scope=approved"
```

Docker (chemins tels qu'ils sont montés dans le conteneur) :

```bash
docker compose exec contextindex contextindex projects add shop --folder "docs=/sources/shop;kind=mixed"
```

## Pages connexes {#related-pages}

- [Projets](../user-guide/projects.mdx) dans le guide utilisateur : tous les paramètres des projets.
- [contextindex index](./index-command.md).
- [Référence de la CLI](./index.md) : configuration et codes de sortie.
