---
title: "Documentation et captures d'écran"
description: "Comment ce site de documentation est construit, rédigé et traduit, comment le composant Screenshot vérifie sa numérotation et comment le générateur de captures d'écran produit les images du site et du README à partir de l'application réelle."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Ce site fait partie du dépôt : les pages, les captures d'écran et le générateur qui les produit sont versionnés avec le code, de sorte qu'une
modification d'un écran et celle de sa documentation peuvent faire l'objet d'une seule pull request. Cette page explique le fonctionnement
des différents éléments. La version courte destinée aux rédacteurs se trouve dans `docs-site/README.md`.

## Le site {#the-site}

| Élément | Détails |
|---|---|
| Générateur | [Docusaurus](https://docusaurus.io/) 3 avec TypeScript, dans `docs-site/`. Les versions sont fixées précisément (`.npmrc` contient `save-exact=true`) et enregistrées dans le dépôt avec `package-lock.json`. |
| Node.js | 20 ou version ultérieure (`engines` dans `package.json` ; Node 24 est utilisé pour le développement). Le site est la seule partie du dépôt qui nécessite Node. |
| Langues | Les neuf langues du produit (`LOCALES` dans `docusaurus.config.ts`) : l'anglais est la langue source, l'arabe se lit de droite à gauche. |
| Hors ligne | Le site ne charge ni polices, ni scripts, ni service de recherche depuis des services tiers ; seules les captures d'écran proviennent de leur dépôt public sur GitHub (voir [Emplacement des images](#where-the-images-live)). Les polices sont les fichiers du produit lui-même (intégrés lors de la compilation depuis `src/ContextIndex.Web/wwwroot/fonts`), la recherche utilise un index local construit avec le site ([@easyops-cn/docusaurus-search-local](https://github.com/easyops-cn/docusaurus-search-local)), et aucun outil d'analyse d'audience n'est utilisé. |
| Indexation | `noIndex: true` tant que le site est en préversion : les moteurs de recherche sont invités à ne pas l'indexer. |
| Rigueur | `onBrokenLinks`, `onBrokenAnchors`, `onDuplicateRoutes` et les hooks de liens et d'images Markdown sont tous définis sur `throw` : un lien ou une ancre invalide fait échouer la compilation. |

### Commandes {#commands}

```bash
cd docs-site
npm ci                            # once, and after package-lock.json changes
npm run start                     # English at http://127.0.0.1:3000/, reloads on every change
npm run start -- --locale ar      # one other language (de, fr, es, it, pt, tr, el, ar)
npm run build -- --locale en      # build English only: fast, and checks every link
npm run build                     # all nine languages into docs-site/build
npm run serve                     # serve the build with the language switcher at http://127.0.0.1:3000/
npm run typecheck                 # TypeScript check of the configuration and components
```

Le serveur de développement affiche une seule langue à la fois ; le site compilé les contient toutes (l'allemand sous `/de/`, l'arabe sous `/ar/` …). Exécutez
`npm run build -- --locale en` avant chaque commit et la commande complète `npm run build` avant une pull request.

### Configuration {#configuration}

Au début de `docs-site/docusaurus.config.ts` :

| Paramètre | Signification |
|---|---|
| `LICENSE_URL` | La cible du lien **Licence** dans l'en-tête et le pied de page : le texte publié de la licence, `https://github.com/context-index/ContextIndex/blob/main/LICENSE.md` (CISAL 1.1). |
| `SITE_URL` | L'URL publique du site, `https://docs.contextindex.ch` (GitHub Pages) ; variable d'environnement `DOCS_URL` pour un autre déploiement. |
| `BASE_URL` | Le chemin de base, `/` (le site se trouve à l'adresse `https://docs.contextindex.ch/`) ; variable d'environnement `DOCS_BASE_URL`. |
| `LOCALES` | Les langues ; `localeConfigs` définit leurs libellés, la langue HTML (`de-CH` pour l'allemand) et le sens de lecture (`rtl` pour l'arabe). |

### Structure {#structure}

| Chemin | Contenu |
|---|---|
| `docs/` | Les pages en anglais, un dossier par section : `getting-started`, `installation`, `user-guide`, `administration`, `plugins`, `developer-guide`, `cli`, `mcp`, `http-api`, `troubleshooting`, `benchmarks`, `about` |
| `sidebars.ts` | L'architecture de l'information : une barre latérale par onglet de section, chaque page dans l'ordre de lecture. Toute nouvelle page doit y être ajoutée. |
| `i18n/<locale>/` | Les traductions (voir [Traduction des pages](#translating-pages)) |
| `src/css/` | L'apparence du site web (contextindex.ch), reprise telle quelle : `fonts.css` (les polices, chargées depuis `src/ContextIndex.Web/wwwroot/fonts`), `tokens.css` (les tokens de couleur, clair et sombre) et `site.css` (barre supérieure et pied de page) ; `custom.css` fait correspondre le thème Docusaurus à ces tokens et met en forme la navigation, les tableaux, les encadrés, le code et les styles `ci-ui` et `ci-msg` |
| `src/components/` | `Screenshot` (captures d'écran adaptées au thème et à la langue, avec vérification des repères numérotés) et `MadeInSwitzerland` (la ligne du pied de page) |
| `src/theme/` | Deux extensions du thème : `Navbar` (la barre supérieure du site web, les onglets de section qui restent visibles pendant le défilement, et la recherche) et `Footer` (le pied de page du site web) |
| `src/pages/` | La page d'accueil ; `/docs` y redirige |
| `src/data/screenshots.json` | Produit par le générateur de captures d'écran : dimensions, type et repères numérotés de chaque capture d'écran. Ne le modifiez jamais manuellement. |
| `screenshots/` | Ignoré par Git, uniquement pour travailler sur les captures d'écran : les images du générateur, récupérées depuis la branche `docs-screenshots` (voir [Emplacement des images](#where-the-images-live)) |
| `scripts/` | Entre autres les vérifications des captures d'écran, `check-screenshots.mjs` et `check-built-images.mjs`, ainsi que `fetch-screenshots.mjs` (voir [Emplacement des images](#where-the-images-live)) |
| `static/img/brand/` | Copies des logos de `docs/brand` |

## Rédaction des pages {#writing-pages}

La documentation est rédigée comme le manuel d'un appareil : chaque écran, chaque commande, chaque paramètre et chaque message, avec sa
cause et sa solution, dans un langage accessible aux utilisateurs et aux nouveaux développeurs.

- **En-tête de métadonnées** : `title` et `description`. La description tient en une phrase ; elle sert aussi d'extrait dans les résultats de recherche. Utilisez `.mdx` lorsque la
  page importe des composants (les captures d'écran), `.md` dans les autres cas.
- **Une page par écran** dans le guide utilisateur, dans l'ordre de navigation du produit : l'utilité de l'écran et son emplacement, une
  capture d'écran avec des repères numérotés, une liste numérotée qui explique chaque numéro, puis les détails, les paramètres, les messages et les solutions, les cas
  d'utilisation et les pages associées. Les pages de référence (CLI, MCP, API HTTP) suivent le code : chaque commande, option, outil et erreur.
- **Citez le produit à l'identique.** Les libellés proviennent de `src/ContextIndex.Web/Resources/SharedResource.resx` (les textes en anglais), les messages
  du code (`ServiceMessages.cs`, les fichiers de ressources, les exceptions). Balisez les libellés de l'interface avec `<span class="ci-ui">…</span>`
  et les messages cités avec `<span class="ci-msg">…</span>`. N'inventez jamais de comportements, de limites, de valeurs par défaut ou de messages : vérifiez chacun dans
  `src/` et `tests/`.
- **Encadrés** : `:::tip`, `:::info`, `:::note`, `:::warning`, `:::danger`, avec un titre entre crochets : `:::warning[Choose now]`.
- **Les titres** reçoivent des ancres explicites, `## The data directory {#the-data-directory}`, afin que les liens continuent de fonctionner lorsqu'un titre est
  reformulé ou traduit.
- **Les liens** entre les pages sont des liens Markdown relatifs (`../troubleshooting/pgvector-not-available`, `./testing#tests`). La compilation échoue
  en cas de liens ou d'ancres invalides.
- **Les pages non rédigées** conservent l'encadré d'information « Cette page est en cours de rédaction » et la liste des sujets qu'elles couvriront, afin que la barre latérale affiche
  l'ensemble du plan.
- **MDX** : les pages sont au format MDX ; les caractères `{` et `<` en dehors du code sont donc interprétés comme des expressions JavaScript et des balises. Placez les espaces réservés tels que `{0}`,
  `<path>` ou `<plugin>` dans des segments de code en ligne.

## Le composant Screenshot {#the-screenshot-component}

```mdx
import Screenshot from '@site/src/components/Screenshot';

<Screenshot
  name="ai-models/card-pinned"
  alt="A second model pinned to the integrated GPU"
  marks={[{n: 1, region: 'pinned'}, {n: 2, region: 'pin-fallback'}, {n: 3, region: 'device'}, {n: 4, region: 'one-slot'}]}
/>
```

| Propriété | Signification |
|---|---|
| `name` | Une capture d'écran du générateur, par exemple `setup/page`. Elle doit exister dans `src/data/screenshots.json`. |
| `alt` | Le texte alternatif (traduit avec la page). |
| `marks` | Les repères numérotés dessinés dans l'image, avec `n` à partir de 1 dans l'ordre, chacun accompagné du nom de sa région. |
| `caption` | Légende facultative sous l'image. |
| `width` | Largeur maximale d'affichage facultative en pixels CSS (par défaut : la largeur de l'image elle-même, limitée par la colonne). |

Son fonctionnement :

- Il affiche les deux variantes du thème et laisse CSS montrer celle qui correspond au mode de couleur du site (`ci-only-light`, `ci-only-dark`).
- La page affiche une capture dans la langue du lecteur si le registre la marque comme à jour et si les zones numérotées correspondent à `marks`. Si la variante manque, est obsolète ou ne correspond plus à la page, un message traduit s’affiche et la légende reste visible. Si une image ne peut pas être chargée, un texte traduit accompagné du texte alternatif la remplace.
- Chaque image est un lien vers son fichier en taille réelle.

## Le générateur de captures d'écran {#the-screenshot-generator}

Toutes les captures d'écran proviennent de **l'application réelle** : `tools/showcase` (qui ne fait pas partie de la solution) héberge la véritable application web issue de la
compilation de ce dépôt sur un port de bouclage libre, avec de nouveaux répertoires de données, la pilote avec Playwright (Chromium) et compose les images.
Il comporte deux scénarios.

### Captures d'écran de la documentation (`--scenario docs`) {#documentation-screenshots}

```bash
dotnet run --project tools/showcase -c Release -- --scenario docs --postgres-admin "Host=127.0.0.1;Port=5432;Username=postgres"
```

| Option | Effet |
|---|---|
| `--work <dir>` | Dossier de travail : répertoires de données, clones des projets d'exemple, captures brutes (`docs-captures`). Par défaut : `artifacts/docs-screenshots` (ignoré par Git). |
| `--cache <dir>` | Cache des modèles (le modèle d'embedding et les modèles de chat, conservés entre les exécutions). Par défaut : `<work>/cache`. |
| `--site <dir>` | Le site de documentation. Par défaut : `docs-site` ; les dimensions et les repères sont placés dans `src/data/screenshots.json`. |
| `--screenshots <dir>` | L'extraction de la branche `docs-screenshots` dans laquelle les images sont écrites (`<dir>/img/docs`). Par défaut : `<site>/screenshots` (`npm run fetch-screenshots -- --worktree`). |
| `--langs a,b` | Uniquement certaines des neuf langues (`en`, `de`, `fr`, `es`, `it`, `pt`, `tr`, `el`, `ar`). Les images et les entrées JSON des autres langues sont conservées. Sans cette option, toutes les langues sont traitées. |
| `--docs-steps a,b` | Exécute uniquement certaines étapes, dans cet ordre : `setup`, `models`, `admin` (le reste du guide utilisateur et de l'administration, sur une copie des données de `models`), `workspace` (la partie Espace de travail du guide utilisateur, sur les données de `models`), `troubleshooting`. `admin` et `workspace` nécessitent un dossier de travail dans lequel `models` a été exécuté. Sans cette option, toutes les étapes sont exécutées. Les captures et les entrées JSON des autres étapes sont conservées. |
| `--reuse-data` | Conserve les projets d'exemple indexés lors de l'exécution précédente au lieu de les indexer à nouveau (travail sur les captures et les modèles de composition). |
| `--compose-only` | Ne démarre pas l'application : génère à nouveau les images à partir des dernières captures. `--only setup/,ai-models/card` limite l'opération aux noms commençant par ces préfixes. |
| `--postgres-admin <connection string>` | Une connexion de superutilisateur PostgreSQL avec pgvector installé. Sans cette connexion, les captures d'écran d'échec PostgreSQL sont ignorées. |
| `--chat-models id,id` | Identifiants du catalogue des modèles de chat. Par défaut : `granite-3.3-2b-instruct-q4km` et `qwen2.5-0.5b-instruct-q4km`. |
| `--hash-embeddings` | Solution de repli hors ligne pour le modèle d'embedding (déterministe, non sémantique). |

Ce qui est réel :

- Les données proviennent de **véritables projets publics** (eShop, OpenIddict, MudBlazor, Spring PetClinic, FastAPI et Gin), clonés avec un historique limité à des
  commits fixes (`Docs/RealRepositories.cs`) et indexés avec le véritable modèle d'embedding ; les modèles de chat sont de véritables modèles locaux ; les
  états d'échec sont réels (par exemple, un rôle PostgreSQL sans CREATEDB). Voir [Projets d'exemple](../about/example-projects.md).
- Les échecs PostgreSQL utilisent des **rôles temporaires** (`Docs/PostgresFixtures.cs`) : rien n'est désinstallé, les rôles du même nom que l'outil
  n'a pas créés ne sont jamais modifiés, tout ce qu'il crée est supprimé ensuite, et le serveur n'est jamais arrêté ni reconfiguré.
- Chaque capture d'écran est prise dans les neuf langues du produit, en mode clair et sombre, dans une fenêtre de 1200 × 900 avec un facteur d'échelle de l'appareil de 2.
  La langue de l'interface est changée au moyen du cookie de culture, comme le fait le sélecteur de langue ; l'arabe se lit de droite à gauche et ses repères sont
  inversés en miroir.
- Plusieurs processus du générateur peuvent s'exécuter en même temps, chacun avec son propre dossier `--work` (et donc ses propres répertoires de données) et ses
  propres `--langs` : les hôtes utilisent des ports de bouclage libres, chaque processus dispose de son propre navigateur, le cache des modèles peut être partagé, les rôles
  PostgreSQL portent un suffixe dérivé du dossier de travail (qui n'apparaît pas dans les images) et `screenshots.json` est fusionné sous la protection d'un fichier de verrou.
  Compilez l'outil une seule fois (`dotnet build tools/showcase -c Release`) et lancez les processus à partir de sa sortie, afin qu'ils ne compilent pas en même temps.
- Une capture d'écran qui montrerait le nom d'utilisateur Windows, le chemin du profil utilisateur ou le dossier de travail est **refusée**
  (`Screenshot … would show '…' (a local path or the user name).`). L'administrateur est `admin` / *Administrator*, comme le suggère la
  configuration initiale ; aucune personne fictive n'apparaît.

### Emplacement des images {#where-the-images-live}

Les images **ne se trouvent pas dans main et ne font pas partie du site** : environ 9 000 fichiers (neuf langues, deux thèmes), modifiés à chaque
changement de l'interface, alourdiraient chaque clone et rendraient le site plus volumineux que ne l'autorise GitHub Pages. Elles se trouvent dans le dépôt
public `context-index/contextindex-docs-screenshots`, qui contient uniquement `img/docs/<name>.<lang>.<theme>.webp`, un README et la licence, avec un tag
par publication. Chaque page y fait référence et le navigateur charge les images dans la page. main conserve `src/data/screenshots.json`
(dimensions et repères), pour que le texte ne se déplace pas pendant le chargement d'une image.

`docs-site/docs-images.config.json` est le seul endroit qui indique où se trouvent les images : `repository`, `base` (l'adresse, avec les espaces réservés
`{repository}`, `{owner}`, `{name}` et `{tag}`) et `tags` (le tag de chaque version ; `current` désigne *À venir*). `src/components/imageUrl.ts`
en construit toutes les adresses.

| Commande (dans `docs-site/`) | Utilisation |
|---|---|
| `npm run check-images` | Vérifie sans compilation que chaque page ne cite que des captures enregistrées qui ont une image. `-- --images <dir>` compare un dossier aux sommes de contrôle enregistrées, `-- --remote` recherche les images dans les tags du dépôt des images. |
| `npm run check-built-images` | Ouvre dans Chrome cinq pages de la compilation terminée, dont une en arabe et en thème sombre, et vérifie que leurs images se chargent. |
| `npm run check-screenshots` | Compte les captures affichées par chaque version avant chaque compilation de production. |
| `npm run fetch-screenshots` | Une copie des images du générateur (`img/docs` de la branche `docs-screenshots`) dans `docs-site/screenshots/`, pour examiner les nouvelles captures avant leur publication : tant que le dossier existe, le serveur de développement les affiche dans *À venir*. Utilise la branche locale lorsqu'elle est en avance. Options : `--remote`, `--branch`, `--depth 1`, `--ref <ref>`. |
| `npm run fetch-screenshots -- --worktree` | Un worktree Git de la branche, pour le générateur : enregistrez-y les nouvelles images dans un commit. |

Le workflow `.github/workflows/docs-site.yml` exécute les vérifications, compile toutes les langues et déploie le site sur GitHub Pages tant que le dépôt
est public. Pour une pull request, il se limite à la compilation et aux vérifications.

### Types d'images {#image-types}

| Type | Capture avec | Composition |
|---|---|---|
| Vue de page | `shots.PageAsync(page, variant, name, url, regions, marks, until, below, fade)` : la fenêtre depuis le haut de la page jusqu'à la fin de la page ou de l'élément `until` | La page dans une fenêtre de navigateur (barre de titre avec l'adresse, filet fin, ombre douce) sur le fond des images du README, d'une largeur de 1100 pixels CSS. `fade` : la fenêtre dépasse vers le bas et s'estompe là où la page se poursuit. |
| Vue de détail | `shots.DetailAsync(page, variant, name, selector, regions, marks, pad, focus)` : un élément, recadré avec précision | Présenté en suspension sur le fond, à sa taille dans l'application, avec des marges généreuses. `pad` : l'élément fait partie d'une surface plus grande et reçoit un panneau de la couleur de cette surface ; `focus` : seule la partie autour des régions marquées est conservée, les bords découpés s'estompent. |
| Image annotée | `regions` et `marks` de l'un ou l'autre type | Jusqu'à cinq repères : un contour à distance du texte et des commandes de la région, une pastille numérotée à son début, un voile léger sur le reste. À partir de six : uniquement des pastilles, à côté du début de chaque région. Les pastilles ne recouvrent jamais le texte, les commandes ou d'autres pastilles. |

`regions` est une liste de noms de régions et de sélecteurs CSS à l'intérieur de la page ou de l'élément. `marks` est la liste des noms de régions à numéroter, dans
l'ordre ; sans cette liste, chaque région est numérotée dans l'ordre indiqué.

### Ajout d'une capture d'écran {#adding-a-screenshot}

1. Placez le code de capture dans le scénario : une méthode d'étape dans `Docs/DocsScenario.cs` ou dans son propre fichier dans `tools/showcase/Docs/`
   (un fichier par domaine permet de séparer les travaux menés en parallèle), et enregistrez l'étape avec une ligne dans `RunAsync` :
   `if (Runs("<step>")) await MyAreaAsync(browser);`.
2. Dans l'étape, démarrez un hôte, parcourez `DocsVariant.All` (les langues de l'exécution, clair et sombre), ouvrez la page et appelez `PageAsync` ou
   `DetailAsync` avec un nom `<area>/<shot>`, les régions et les repères. Utilisez des attributs `data-testid` ou des sélecteurs stables pour les
   régions.
3. Exécutez uniquement votre étape : `--docs-steps <step>`. Le générateur fusionne ses entrées dans `src/data/screenshots.json` et laisse les autres
   intactes.
4. Utilisez l'image avec `<Screenshot name="<area>/<shot>" marks={…} />` et expliquez chaque numéro dans une liste numérotée en dessous.
5. Examinez les variantes de chaque image (`screenshots/img/docs/<name>.<lang>.<theme>.webp`) avant de les enregistrer dans un commit : les images dans
   `docs-site/screenshots` (branche `docs-screenshots`), `screenshots.json` dans main ; poussez d'abord la branche.

Pour travailler sur les modèles de composition, `--compose-only --only <area>/` génère à nouveau les images à partir des captures en quelques secondes. Le modèle de composition est
`tools/showcase/templates/docs/shot.html`, rendu par `Docs/DocsComposer.cs` et encodé en WebP
(qualité 80, couleurs complètes : un PNG à palette produirait des bandes dans le fond et les ombres).

### Images de présentation du README (scénario par défaut) {#readme-showcase-images}

Sans `--scenario`, le générateur produit les images promotionnelles du README du dépôt dans `docs/images/showcase` :

```bash
dotnet run --project tools/showcase -c Release
```

Il crée sept projets de démonstration **fictifs** (`Corpus/`, `demo-content/` : sources générées par pile technologique, ainsi que des ADR, des procédures d'exploitation et du
code rédigés à la main), les indexe, effectue de véritables recherches REST et appels MCP, puis capture le tableau de bord, la recherche, le graphe, la page Développeurs, les modèles, le chat
et une page en arabe. Le chat IA de ces images est scénarisé (`ShowcaseChatBackend.cs`, pastille du modèle "Scripted demo answers") ; ses
citations renvoient aux passages retournés par la véritable recherche documentaire.

| Option | Effet |
|---|---|
| `--work <dir>` | Par défaut : `artifacts/showcase` |
| `--out <dir>` | Dossier de sortie des PNG. Par défaut : `docs/images/showcase` |
| `--reuse-data` | Démarre avec le répertoire de données existant du dossier de travail |
| `--steps a,b` | Capture uniquement certaines étapes (`dashboard`, `search`, `graph`, `developers`, `models`, `chat`, `arabic`) |
| `--compose-only`, `--only hero,bento` | Génère uniquement les compositions, ou seulement certaines d'entre elles |
| `--hash-embeddings`, `--cache <dir>` | Comme dans le scénario de documentation |

Les compositions sont `hero`, `devices`, `perspective`, `floating`, `highlight` et `bento`, chacune sous les noms `<name>-light.png` et
`<name>-dark.png` ; `tools/showcase/README.example.md` montre comment un README les intègre avec `<picture>` et des sources claires et sombres. Les
modèles de composition utilisent les couleurs de la marque, les polices du produit et les assemblages de logo et de nom de `docs/brand`.

## Traduction des pages {#translating-pages}

L'anglais est la langue source. Une traduction est une copie du fichier anglais au même chemin sous `i18n/<locale>/` :

```text
docs-site/docs/getting-started/first-run-setup.mdx
docs-site/i18n/de/docusaurus-plugin-content-docs/current/getting-started/first-run-setup.mdx
```

| Fichier | Éléments traduits |
|---|---|
| `i18n/<locale>/docusaurus-plugin-content-docs/current/…` | Les pages |
| `i18n/<locale>/docusaurus-plugin-content-docs/current.json` | Les libellés de la barre latérale |
| `i18n/<locale>/docusaurus-theme-classic/navbar.json`, `footer.json` | L'en-tête et le pied de page |
| `i18n/<locale>/code.json` | Les textes des composants React et des pages |

Une page sans traduction s'affiche en anglais dans la langue concernée ; une langue peut donc être complétée page par page. Après avoir modifié les
textes des composants, de la barre de navigation ou du pied de page, actualisez les fichiers JSON avec `npm run write-translations -- --locale de` (la commande conserve
les traductions existantes et ajoute les nouvelles clés avec le texte anglais).

Conventions :

- **Toutes les langues s'adressent au lecteur de manière informelle**, comme le produit (voir [Localisation](./localization.md#translation-rules)) :
  allemand « du » et orthographe suisse (sans « ß »), italien « tu », espagnol « tú », turc « sen » ; le français, le portugais et le grec conservent leur
  registre formel actuel jusqu'à leur conversion. **Arabe** : arabe standard moderne.
- **Les libellés de l'interface** sont écrits exactement comme le produit les affiche dans la langue concernée : reprenez-les dans
  `SharedResource.<lang>.resx`, afin que la documentation corresponde à l'écran.
- Conservez le code, les commandes, les identifiants, les clés de configuration, les noms de fichiers, les URL, les clés de l'en-tête de métadonnées, les propriétés des composants (`name`, `region`),
  les ancres des titres, les types d'encadrés et la structure Markdown à l'identique. Traduisez `title`, `description`, `alt`, `caption`, les
  titres des encadrés et le texte.
- Relisez chaque traduction : structure intacte, liens et ancres fonctionnels (`npm run build` les vérifie), aucun ajout ni omission.

## Versions {#versions}

Le site conserve une version de la documentation par version mineure (0.9, 0.10, …). `/docs/…` est la dernière publication, `/docs/0.9/…` une plus ancienne et `/docs/next/…` les pages de `main` (*À venir*). Le menu des versions, sous la barre supérieure, permet de passer de l'une à l'autre et reste sur la même page lorsque les deux versions la contiennent. Tant qu'aucune version n'est créée, le site n'a pas de versions et `/docs` correspond à `main`.

- **Ce que vous modifiez** est toujours `main` : `docs/` et `i18n/<code>/docusaurus-plugin-content-docs/current/`. Une version créée est une copie figée ; ne la modifiez que pour corriger une erreur dans une publication déjà faite, puis modifiez aussi `main`.
- **La création** a lieu une fois par publication, dans la pull request qui contient ses notes de version ([Créer la version de la documentation](./contributing.md#documentation-version)) : `npm run docs-version -- cut <release>` copie les pages, les traductions, les barres latérales et les captures d'écran que montrent les pages. Une publication ultérieure de la même version mineure (une bêta, la version stable, un correctif) met cette copie à jour.
- **Les composants** (`src/components`, `src/theme`) sont partagés par toutes les versions, car une version créée n'est pas construite à partir de sa propre source : gardez leurs propriétés rétrocompatibles.
- **Les captures d'écran** ne font pas partie du site : une version n'ajoute donc que ses pages. `docs-images.config.json` indique le tag du dépôt des images que chaque version affiche ; une version garde ses images lorsque celles de `main` changent.
- **La taille.** GitHub Pages accepte un site jusqu'à 1 Go. Chaque build indique où se trouvent les octets et échoue au-delà de 950 Mo (`DOCS_MAX_SITE_MB`) ; construisez alors moins de versions (`DOCS_ONLY_VERSIONS`, liste séparée par des virgules ; `current` désigne *À venir*).
- **L'application** ouvre les pages de sa propre version (`ContextIndex:Documentation:Version` modifie ce comportement ; [Référence de configuration](../administration/configuration-reference#documentation)).

## Mise à niveau de Docusaurus {#upgrading-docusaurus}

Procédez aux mises à niveau de manière réfléchie : choisissez des versions publiées depuis au moins deux semaines, modifiez `package.json`, exécutez `npm install`, `npm run build`, puis
vérifiez les pages en mode clair, en mode sombre et en arabe.

## Pages connexes {#related-pages}

- [Système de conception](./design-system.md) : les tokens, les polices et l'identité de marque du produit réutilisés par le site.
- [Localisation](./localization.md) : les traductions du produit.
- [Contribution et versions](./contributing.md).
- [Projets d'exemple](../about/example-projects.md).
