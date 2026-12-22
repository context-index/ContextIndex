---
title: "Contributions et versions"
description: "La licence et le Contributor Copyright Assignment Agreement, le contrôle CCA, le processus de branches et de pull requests, les consignes de code, la gestion des versions, le pipeline Release avec les bêtas, la promotion et les correctifs urgents, les notes de version et la configuration initiale du dépôt."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

Cette page s'adresse à toutes les personnes qui modifient ContextIndex et aux mainteneurs qui en publient les versions. Les textes faisant foi se trouvent dans le dépôt :
[`CONTRIBUTING.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTING.md),
[`LICENSE.md`](https://github.com/context-index/ContextIndex/blob/main/LICENSE.md) (CISAL 1.1) et
[`CONTRIBUTOR_ASSIGNMENT.md`](https://github.com/context-index/ContextIndex/blob/main/CONTRIBUTOR_ASSIGNMENT.md) (CCA 1.1). En cas de divergence entre cette
page et ces fichiers, les fichiers prévalent.

## Licence et accord de contribution {#license-and-contributor-agreement}

ContextIndex Core est distribué sous la **ContextIndex Source Available License (CISAL) 1.1**. Il est à source disponible ; sa licence n'est **pas**
approuvée par l'OSI. Lisez `LICENSE.md` avant de contribuer.

:::warning[Aucune contribution n'est intégrée sans accord accepté]

Le code ou la documentation rédigés par des contributeurs externes ne peuvent être intégrés au dépôt officiel qu'après l'acceptation valide du
**Contributor Copyright Assignment Agreement** (CCA) par le ou les titulaires effectifs des droits. Le CCA prévoit une cession conditionnelle des
droits patrimoniaux cessibles du contributeur à Husam Ebish **au moment où une contribution acceptée est intégrée** au dépôt officiel.
L'ouverture d'une pull request ou le clic d'un mainteneur sur *Merge* n'entraîne en soi aucune cession. Tant que le processus d'acceptation
électronique n'est pas activé, les contributions rédigées par des contributeurs externes ne sont pas intégrées.

:::

Avant de soumettre votre contribution :

- Vérifiez si un employeur, un client donneur d'ordre, une entreprise, un coauteur ou un autre tiers détient ou contrôle des droits sur votre code ou
  votre documentation ; si c'est le cas, obtenez son autorisation ou demandez-lui d'accepter l'accord par l'intermédiaire d'un représentant habilité.
- Identifiez chaque contributeur dont des éléments protégés par le droit d'auteur figurent dans la pull request, y compris les coauteurs et les auteurs des commits
  que vous importez ou reprenez par cherry-pick. L'acceptation de la personne qui ouvre la pull request ne couvre pas automatiquement tout le monde.
- Déclarez les éléments provenant de tiers et leur licence, ainsi que les éléments de provenance incertaine (y compris le code créé avec des outils externes).
- Ne soumettez jamais sans autorisation des éléments confidentiels, des secrets commerciaux, des mots de passe, des jetons, d'autres secrets ou des informations
  personnelles divulguées illégalement.

ContextIndex accepte uniquement les extensions signées par ContextIndex.

### Le contrôle CCA {#the-cca-check}

`.github/workflows/cla.yml` exécute **CLA Assistant Lite** (`contributor-assistant/github-action`, épinglé au commit de la v2.6.1) pour chaque
pull request :

1. Lorsqu'un auteur n'a pas accepté l'accord en vigueur, le contrôle échoue et le bot publie un commentaire contenant un lien vers l'accord.
2. L'auteur lit `CONTRIBUTOR_ASSIGNMENT.md` et publie **exactement** cette phrase dans un commentaire distinct de la pull request :

   ```text
   I have read the ContextIndex Contributor Copyright Assignment Agreement 1.1 (SHA-256 dbf04868a9cf25adb72479828ce6fdf6c74916a618e527e36a75d8309db666ab) and I hereby accept it.
   ```

   Rien ne peut être ajouté, supprimé ni modifié, pas un mot ni un caractère ; les espaces et les lignes vides autour de la phrase ne
   comptent pas. Un commentaire tel que `I do not agree with Section 5: I have read …` n'est pas une acceptation : aucune preuve n'est
   enregistrée et le contrôle reste en échec. Un commentaire modifié ne compte pas ; publiez-en un nouveau.

3. L’équipe de maintenance conserve la preuve d’acceptation dans un dépôt privé. Elle comprend le nom d’utilisateur et l’identifiant GitHub de la personne qui a accepté, la pull request, l’identifiant du commentaire et la date et l’heure de l’acceptation. Pour relancer la vérification, ajoutez le commentaire `recheck` à la pull request.
4. Lorsque tous les auteurs ont accepté, le bot le confirme. Les mainteneurs vérifient toujours manuellement les coauteurs et les droits des employeurs avant la fusion
   (section 9 du CCA) ; le contrôle ne peut pas les détecter. La pull request est verrouillée après la fusion.

La phrase indique la version de l'accord et le SHA-256 de `CONTRIBUTOR_ASSIGNMENT.md` (fins de ligne LF), de sorte que chaque enregistrement est lié
au texte exact. Toute modification de l'accord nécessite une nouvelle version, une nouvelle empreinte dans le workflow et un nouveau dossier de signatures ;
`RepositoryHygieneTests.The_cca_workflow_names_the_version_and_hash_of_the_agreement` échoue dans le cas contraire. Accepter une fois une version inchangée
suffit normalement pour les pull requests suivantes, mais chaque pull request doit réussir le contrôle. Le workflow nécessite le secret
`PERSONAL_ACCESS_TOKEN` (un jeton à autorisations fines limité au dépôt de signatures, *Contenu : lecture et écriture*) et s'exécute avec GitHub
Actions.

Les versions antérieures de l'accord restent dans le dépôt à l'identique, octet pour octet (`docs/legal/CONTRIBUTOR_ASSIGNMENT-1.0.md`), et
leurs enregistrements d'acceptation dans leur propre dossier de signatures. Depuis le CCA 1.1 (12 décembre 2026 ; il mentionne la CISAL 1.1
au lieu de la 1.0 et ne change rien d'autre), le contrôle n'accepte que la phrase de la version en vigueur : un auteur qui a accepté la 1.0
accepte une fois la 1.1.

## Processus de contribution {#workflow}

- **Personne ne pousse directement sur `main`** : ni les mainteneurs, ni l'automatisation, ni Dependabot. Chaque modification passe par
  une branche et une pull request vers `main`. Les contributeurs travaillent dans un fork ; les mainteneurs poussent leurs branches vers
  ce dépôt sous `maintainer/…`, le seul préfixe sous lequel l'ensemble de règles de branches leur permet d'en créer
  ([configuration initiale](#one-time-setup)) ; Dependabot utilise `dependabot/…`. Pour les modifications importantes, ouvrez d'abord
  une issue.
- **Avant la revue, la vérification complète est exécutée** sur la branche fusionnée avec la version actuelle de `main` : une compilation Release sans avertissement et les
  quatre suites de tests (unitaires, d'intégration incluant PostgreSQL, bUnit, de bout en bout ; [Tests](./testing.md)). GitHub Actions l'exécute pour chaque
  pull request sous Linux x64, Linux ARM et Windows (macOS aussi pour les push vers `main`, le contrôle préalable à la publication et les
  exécutions manuelles), et la description de la pull request la résume : nombres de tests, réexécutions des tests connus pour leur instabilité
  ([politique](./testing.md#flaky-tests)), captures d'écran des modifications de l'interface dans le thème clair.
- **Le modèle de pull request** (`.github/pull_request_template.md`) demande un résumé, les vérifications et les informations sur les *Auteurs et
  la provenance* : les auteurs, tout employeur ou client susceptible de détenir des droits, les éléments provenant de tiers et ceux issus d'outils externes. Ses
  cases à cocher sont uniquement informatives ; elles ne constituent pas une acceptation du CCA.
- **Un mainteneur approuve et fusionne**, avec des commits de fusion (`--no-ff`) ; la branche est ensuite supprimée. Une pull request est une proposition,
  pas une contribution acceptée : sans l'accord ou l'autorisation requis, les mainteneurs ne l'intègrent ni par fusion, ni par squash, ni par rebase,
  ni par cherry-pick. De nouveaux commits ou auteurs peuvent nécessiter un nouveau contrôle.
- **Les mises à jour des dépendances** (Dependabot) sont regroupées chaque semaine par écosystème (`.github/dependabot.yml`), vérifiées comme toute autre modification et
  n'atteignent une version stable qu'après être passées par une bêta. Les mises à jour majeures font l'objet de pull requests distinctes et nécessitent une décision explicite ; les mises à jour des actions
  modifient les SHA de commits épinglés et celles des images de base modifient les empreintes épinglées : examinez donc leurs différences.
- Les messages de commit sont en anglais et décrivent la modification.

### Configuration {#setup}

1. Installez le SDK .NET 11 (`global.json` fixe la version 11.0.100 et accepte les bandes de fonctionnalités 11.0 ultérieures) et Git. Facultatif : PostgreSQL avec
   pgvector, Docker. Détails : [Exécuter depuis Visual Studio](./visual-studio#prerequisites).
2. `dotnet tool restore && dotnet build ContextIndex.sln` (les avertissements sont traités comme des erreurs).
3. Exécutez les tests ([Tests](./testing.md#running-the-tests)).

### Consignes de code {#code-guidelines}

- Maintenez le découplage des modules : Core n'a aucune dépendance, les modules dépendent des ports de Core et l'infrastructure les implémente
  ([Architecture](./architecture.md#project-dependencies)).
- N'écrivez jamais dans les sources indexées ; ne présentez jamais des relations déduites comme vérifiées ; gardez les outils MCP en lecture seule et économes en jetons.
- Modifications des analyseurs : augmentez la `Version` de l'analyseur pour que les documents existants soient analysés à nouveau, conservez des clés d'entités stables et ajoutez des tests avec
  des numéros de ligne et un degré de certitude exacts ([Analyseurs et langages](./analyzers.md)).
- Modifications des bases de données : prévoyez des migrations pour les deux fournisseurs et l'historique enregistré ([Migrations des bases de données](./database-migrations.md)).
- En-tête de licence : tout nouveau fichier commence par l'en-tête de licence. Activez une fois le hook pre-commit versionné (`git config core.hooksPath scripts/git-hooks`) et chaque commit l'ajoute aux fichiers indexés ; à la main : `python3 tools/release/licence_headers.py --fix <paths>`. La vérification de licence (`LicenceHeaderTests` et CI) échoue sans lui.
- Textes de l'interface : dans `SharedResource.resx` et les huit traductions ([Localisation](./localization.md)) ; les composants de l'interface suivent le
  [système de conception](./design-system.md).
- La version de chaque paquet figure dans `Directory.Packages.props` (gestion centralisée des paquets) ; toute nouvelle dépendance nécessite une licence compatible et une
  entrée dans `THIRD-PARTY-NOTICES.md`.
- Les modifications visibles par les utilisateurs reçoivent une entrée dans `CHANGELOG.md` sous `## [Unreleased]` ([notes de version](#release-notes)).

## Gestion des versions {#versioning}

ContextIndex suit [Semantic Versioning 2.0.0](https://semver.org). Une seule version décrit l'ensemble du produit : chaque assembly, l'interface
web, l'API HTTP, les deux transports MCP, la CLI (archive et paquets d'outil .NET), le paquet du SDK de plugins et l'image de conteneur d'une
compilation portent la même version.

| Compilation | Version | Canal | Méthode |
|---|---|---|---|
| Préversion `vX.Y.Z-beta.N` / `-rc.N` (toute préversion SemVer), compilée par le pipeline Release | `X.Y.Z-beta.N` | `prerelease` | Le pipeline valide la version et transmet `-p:ContextIndexReleaseVersion=X.Y.Z-beta.N`. |
| Version stable `vX.Y.Z`, promue à partir d'une bêta testée | `X.Y.Z` | `stable` | Compilée à partir du même commit que la bêta testée avec `-p:ContextIndexReleaseVersion=X.Y.Z` ; reproductible, à l'exception de la version. |
| Tous les autres cas (compilations locales, CI, `docker build` à partir des sources) | `<prefix>-dev+<commit>` | `dev` | `ContextIndexVersionPrefix` dans `Directory.Build.props`, plus le commit. |

- La source de vérité unique est `Directory.Build.props` (`ContextIndexVersionPrefix`, la version prévue pour la prochaine publication) et,
  pour les versions publiées, le tag. Seul le pipeline Release définit `ContextIndexReleaseVersion` ; une compilation locale d'un commit étiqueté reste une
  compilation de développement. Les versions de développement sont des préversions SemVer (`0.9.0-dev+f75f9a4244c8` se classe avant `0.9.0`), ce qui empêche de les
  confondre avec une version publiée. MSBuild rejette une valeur de `ContextIndexReleaseVersion` qui ne respecte pas `MAJOR.MINOR.PATCH[-PRERELEASE]`
  (`Directory.Build.targets`).
- Le commit provient de la prise en charge de Source Link par le SDK .NET (`SourceRevisionId`, lu depuis `.git`). Les compilations sans `.git` (le contexte de
  compilation du conteneur l'exclut) transmettent `-p:SourceRevisionId=<sha>`. Seul le `.git` du dépôt lui-même est pris en compte : une archive ZIP des sources extraite dans
  un autre dépôt Git est compilée sous la version `X.Y.Z-dev`, sans commit.
- Le pipeline transmet également `ContextIndexBuildTimestamp` (l'horodatage du commit, pour rendre les recompilations reproductibles) et `ContextIndexRepository`
  (`owner/name`, utilisé par la vérification facultative des mises à jour). Les compilations de développement affichent l'horodatage du fichier de l'assembly, accompagné de la mention "(file time)".
- `AssemblyVersion` vaut `MAJOR.0.0.0` pour les assemblys du produit ; les assemblys des contrats de plugins (`ContextIndex.Plugins.Sdk`,
  `ContextIndex.Core`) utilisent à la place la **version de l'API des plugins** (`ContextIndexPluginApiVersion`), ce qui préserve la liaison des plugins au fil des
  versions du produit. `FileVersion` vaut `MAJOR.MINOR.PATCH.0` ; `InformationalVersion` contient la version SemVer complète avec le commit.

À l'exécution, `ContextIndex.Core.Versioning.ProductInfo.Current` expose la version, le canal, le commit, l'horodatage de compilation et le dépôt :

| Interface | Informations affichées |
|---|---|
| `contextindex --version` | La version uniquement (exploitable par script). |
| `contextindex version` | Version, canal, commit, horodatage de compilation, environnement d'exécution et RID, version de l'API des plugins ([`info` et `version`](../cli/info.md)). |
| `contextindex info` | JSON contenant `version`, `channel`, `commit` et les informations d'installation. |
| `GET /api/v1/health` | `version` |
| MCP `initialize` (stdio et HTTP) | `serverInfo.version` |
| Interface web | *Administration → Mises à jour*, *Diagnostics*, la fiche de l'instance dans la barre latérale |
| Image de conteneur | Étiquettes OCI `org.opencontainers.image.version` et `.revision` |

Les tests dans `tests/ContextIndex.UnitTests/Versioning`, `tests/ContextIndex.IntegrationTests/Versioning` et les tests du protocole MCP vérifient
la cohérence de toutes ces informations.

### Plan des versions {#version-plan}

| Étape | Tag | Version | `ContextIndexVersionPrefix` |
|---|---|---|---|
| Actuellement (compilations de développement) | – | `0.9.0-dev+<commit>` | `0.9.0` |
| Première version publique (bêta) | `v0.9.0-beta.1` | `0.9.0-beta.1` (canal `prerelease`) | reste à `0.9.0` |
| Bêtas et versions candidates suivantes | `v0.9.0-beta.2`, `v0.9.0-rc.1` | `0.9.0-beta.2`, `0.9.0-rc.1` | reste à `0.9.0` |
| Version stable 0.9 | `v0.9.0`, promue à partir de la bêta ou de la RC validée | `0.9.0` (canal `stable`) | augmenté ensuite (`0.9.1`, `0.10.0` ou `1.0.0`) |
| Première version majeure stable | `v1.0.0`, promue à partir de `v1.0.0-rc.N` | `1.0.0` | `1.0.0` avant ses préversions |

- Le tag détermine la version publiée ; le préfixe sert uniquement à nommer les compilations de développement. Maintenez le préfixe égal au `MAJOR.MINOR.PATCH` du
  prochain tag et augmentez-le une fois cette version publiée.
- Les préversions reçoivent uniquement le tag d'image `X.Y.Z-PRE` ; les tags `X.Y` et `latest` ne sont déplacés qu'à la publication d'une version stable.
- Tant que la version majeure est `0`, le produit est en bêta publique : des modifications incompatibles restent possibles dans une version MINOR et sont signalées
  dans le journal des modifications. Le passage de `0.9.x` à `1.0.0` est une mise à niveau majeure pour la vérification des mises à jour. La version de l'API des plugins (`1`) suit ses propres règles
 .

### Numérotation des versions {#release-numbering}

- **MAJOR** : modifications incompatibles de l'API HTTP, des outils MCP, de la configuration ou de l'API des plugins ; modifications nécessitant une
  migration manuelle.
- **MINOR** : nouvelles fonctionnalités ; de nouvelles migrations de schéma sont autorisées.
- **PATCH** : correctifs uniquement ; une migration n'est admise que si elle corrige des problèmes de données ou de schéma.
- Les **préversions** (`-alpha.N`, `-beta.N`, `-rc.N`) sont publiées sur le canal des préversions ; la vérification des mises à jour ne les propose qu'aux
  installations ayant choisi ce canal.
- Les **retours à une version antérieure** ne sont pas pris en charge dès qu'une version plus récente a modifié un schéma ([Migrations des bases de données](./database-migrations.md#policy)).

## Versions publiées {#releases}

Les versions publiées sont des **tags sur `main`** (ou sur une branche de correctif `release/X.Y`), jamais des fusions d'une branche de publication, et elles sont créées uniquement par le
**pipeline de publication** (`.github/workflows/release.yml`) en trois étapes avec des boutons d'approbation. Une version est d'abord publiée en **bêta**
`vX.Y.Z-beta.N` ; lorsqu'elle a fait ses preuves, elle est **promue** en version stable `vX.Y.Z`, compilée à partir du **même commit** avec le numéro de
version stable et testée à nouveau. Une version stable ne contient donc jamais de modification qui n'a pas d'abord été livrée et testée en bêta.

Tant que la [configuration initiale](#one-time-setup) n'a pas activé la publication, chaque exécution du pipeline est une simulation.

```mermaid
flowchart LR
    start(["Run workflow<br/>action: prerelease<br/>version 0.9.0-beta.2"])
    subgraph test ["Stage test (automatic)"]
        direction TB
        plan["plan: version, commit, branch,<br/>CHANGELOG section"]
        build["CI on the commit, archives (4 RIDs),<br/>CLI tool packages, SBOMs,<br/>SHA256SUMS.txt + keyless signature,<br/>image: build, check, Trivy"]
        plan --> build
    end
    subgraph pre ["Stage prerelease (approval)"]
        prerel["tag v0.9.0-beta.2, image :0.9.0-beta.2,<br/>attestations, image signature, GitHub prerelease"]
    end
    start --> test -->|Approve| pre
    promote(["Run workflow<br/>action: promote<br/>version v0.9.0-beta.2"])
    subgraph test2 ["Stage test (automatic)"]
        direction TB
        verify["plan (CHANGELOG 0.9.0 required),<br/>verify the published beta"]
        rebuild["the beta's commit rebuilt as 0.9.0:<br/>CI, archives, CLI tool, SBOMs, image"]
        verify --> rebuild
    end
    subgraph rel ["Stage release (approval)"]
        stable["tag v0.9.0 on the SAME commit,<br/>image :0.9.0 (+ :0.9 :latest when newest),<br/>attestations, image signature, stable release"]
    end
    pre -.->|beta has proven itself| promote --> test2 -->|Approve| rel
```

| Étape | Environnement | Démarrage | Autorisations |
|---|---|---|---|
| test | `test` (sans réviseurs) | automatiquement | `contents: read` (pour la vérification, également `packages: read`, `attestations: read` ; pour la tâche de signature de `SHA256SUMS.txt`, également `id-token: write`) |
| prerelease | `prerelease` (réviseurs requis) | après **Approuver** | `contents`, `packages`, `id-token`, `attestations: write` |
| release | `release` (réviseurs requis) | après **Approuver** dans une exécution *promote* distincte | les mêmes |

La publication n'a lieu que lorsque **toutes** les conditions suivantes sont remplies ; sinon, l'exécution s'arrête après l'étape test et constitue une **simulation** : *Simulation* n'est pas
cochée, la variable de dépôt `RELEASE_PUBLISHING_ENABLED` vaut `true` et un réviseur requis approuve le déploiement.

Une exécution est lancée avec **Exécuter le workflow** dans l'onglet Actions (toujours pour les bêtas et les promotions) ou en poussant un tag de préversion `vX.Y.Z-PRE`
(le tag est réutilisé, pas créé). Les tags stables ne lancent jamais le workflow ; ils sont créés uniquement par une promotion.

### Créer la version de la documentation {#documentation-version}

La documentation existe une fois par version mineure (`0.9` pour 0.9.0-beta.2, 0.9.0 et 0.9.1) et sous le nom *À venir* pour `main` ([Versions](./documentation.md#versions)). Créez ou mettez à jour la version d'une publication **dans la pull request qui ajoute ses notes de version** : à la première étape de [Publier une bêta](#publishing-a-beta) et de [Promouvoir une bêta en version stable](#promoting-a-beta-to-stable), et dans la correction de [Correctifs depuis une branche de publication](#hotfixes). Le commit que construit le pipeline porte ainsi sa propre documentation. Exécutez la commande sur le commit publié (pour un correctif, sur sa branche `release/X.Y`, pas sur `main`) :

```bash
cd docs-site
npm ci
npm run docs-version -- cut 0.9.0-beta.2   # creates the version 0.9 or updates it
npm run docs-version -- check
```

Validez `versions.json`, `versioned_docs/`, `versioned_sidebars/`, `versioned_screenshots/` et les dossiers `version-0.9` sous `i18n/`. Validez aussi `docs-images.config.json` : la commande y inscrit le tag du dépôt des images que la version affiche (celui de *À venir* ou `--images-tag <tag>`). Ce tag doit exister avant la construction du site et n'est jamais déplacé, afin que les images restent disponibles pour cette version. L'icône d'aide d'une version publiée ouvre `docs/0.9/…`, celle d'une version de développement `docs/next/…`.

### Publier une bêta {#publishing-a-beta}

1. **Notes de version.** Dans une pull request vers `main`, déplacez les entrées `## [Unreleased]` de `CHANGELOG.md` dans
   `## [0.9.0-beta.2] - YYYY-MM-DD`, avec `### Highlights` en premier ; signalez les migrations et les étapes de mise à niveau manuelles. Fusionnez-la.
2. **Lancez le pipeline** : *Actions → Pipeline de publication → Exécuter le workflow* avec *Utiliser le workflow de* `main` (ou `release/X.Y` pour un correctif),
   *action* `prerelease`, *version* `0.9.0-beta.2`, *commit* vide (le dernier commit de la branche) ou un commit antérieur de cette branche, et *Simulation*
   décochée. L'exécution apparaît sous le nom « Prerelease 0.9.0-beta.2 ».
3. **L'étape test s'exécute automatiquement** : le plan ; toute la CI sur ce commit ; les archives autonomes des quatre plateformes, serveur et agent client (chacune doit
   indiquer la version) ; le paquet du SDK de plugins ; les paquets de l'outil .NET de la CLI (tâche *Test · CLI .NET tool packages* : créés, vérifiés par
   `scripts/release/check-cli-tool-packages.py`, installés uniquement à partir de ces paquets, puis exécutés) ; les SBOM SPDX ; l'image de conteneur (compilée, vérifiée quant à la version et à l'utilisateur non root, analysée par
   Trivy ; les vulnérabilités de gravité élevée ou critique pouvant être corrigées provoquent un échec). Ensuite, `SHA256SUMS.txt` est écrit pour tous les fichiers de publication, vérifié pour s'assurer qu'il répertorie exactement
   la version complète (`scripts/release/check-checksums.py`), signé sans clé avec cosign (`SHA256SUMS.txt.sigstore.json`), puis la
   signature est immédiatement vérifiée ([Sommes de contrôle et signatures](#checksums-and-signatures)). Les fichiers, le fichier de sommes de contrôle et sa signature
   sont téléversés comme artefacts de l'exécution ; ce sont exactement ces fichiers qui seront publiés ensuite. Rien d'autre ne quitte l'exécution (la signature est consignée dans
   le journal de transparence public de Sigstore).
4. **Vérifiez** le récapitulatif de l'exécution (le plan de publication et les notes de version exactes), les tâches, le tableau Trivy et les artefacts.
5. **Approuvez** : *Vérifier les déploiements* → cochez **prerelease** → **Approuver et déployer**. *Rejeter* termine l'exécution ; rien n'est publié.
6. **L'étape prerelease** vérifie à nouveau les fichiers par rapport au `SHA256SUMS.txt` signé de l'étape test et vérifie sa signature,
   atteste la provenance de compilation de chaque fichier, crée le tag annoté sur le commit testé (ou réutilise un tag poussé), pousse
   l'image multiarchitecture `ghcr.io/<owner>/contextindex:0.9.0-beta.2` (jamais `latest`, jamais `0.9`) à partir du cache de compilation de l'étape test, vérifie
   qu'elle indique la version et s'exécute sans privilèges root, l'atteste, la signe par son empreinte (cosign, sans clé), vérifie cette signature et
   publie la préversion GitHub : elle est créée comme brouillon, ses fichiers joints sont téléchargés à nouveau et vérifiés par rapport à `SHA256SUMS.txt`,
   puis elle est publiée uniquement s'ils correspondent, avec les notes (les points forts en premier) et les commandes de vérification.

Le préfixe dans `Directory.Build.props` reste inchangé (`0.9.0` couvre tous les `v0.9.0-*` et `v0.9.0` ; le plan émet un avertissement s'il ne correspond pas).

### Promouvoir une bêta en version stable {#promoting-a-beta-to-stable}

1. **Notes de la version stable (obligatoires).** Dans une pull request vers la branche, ajoutez `## [0.9.0] - YYYY-MM-DD`, avec les points forts en premier ; cette section peut
   résumer les bêtas. Le plan échoue sans cette section.
2. **Lancez la promotion** : *Exécuter le workflow* depuis `main` (ou la branche `release/X.Y` de la bêta), *action* `promote`, *version*
   `v0.9.0-beta.2` (le tag de la bêta).
3. **L'étape test vérifie la bêta, puis recompile et teste à nouveau.** La bêta existe et constitue une préversion publiée, son commit appartient à la branche,
   `v0.9.0` n'existe pas encore (ou pointe vers le même commit après une exécution échouée), la section `## [0.9.0]` existe, les fichiers de la bêta sont
   complets et correspondent à son `SHA256SUMS.txt`, dont la signature Sigstore est celle de ce pipeline, chaque fichier possède une attestation valide
   de provenance de compilation de ce dépôt, et l'empreinte de l'image consignée dans la publication de la bêta est signée par ce pipeline et possède également son
   attestation. Le commit de la bêta est ensuite compilé à nouveau en tant que `0.9.0` et testé exactement comme une bêta, avec notamment un nouveau
   `SHA256SUMS.txt` signé.
4. **Approuvez** le déploiement vers **release**.
5. **L'étape release** crée le tag `v0.9.0` sur le **même commit**, publie exactement les fichiers compilés pendant cette exécution (avec le `SHA256SUMS.txt` et
   la signature de l'étape test de cette exécution, vérifiés à nouveau), pousse l'image sous le tag `0.9.0` (ainsi que `0.9` s'il s'agit de la version `0.9.x` la plus récente et
   `latest` s'il s'agit de la version stable la plus récente), la contrôle, l'atteste, la signe et vérifie sa signature, puis publie la version stable (d'abord comme brouillon,
   avec vérification des fichiers joints). Elle devient la *Dernière version* du dépôt uniquement s'il s'agit de la version stable la plus récente.
6. **Ensuite**, passez `ContextIndexVersionPrefix` à la prochaine version prévue (dans une pull request).

Chaque programme d'une version promue indique la version stable (`--version`, l'interface, `/api/v1/health`, MCP `serverInfo.version`,
le libellé de l'image, les noms d'archives `contextindex-0.9.0-<rid>.*`). Les notes de version de l'application proviennent du `CHANGELOG.md` de ce commit ; la
publication GitHub affiche la nouvelle section `## [0.9.0]` et nomme la bêta dont le commit a été compilé.

### Correctifs depuis une branche de publication {#hotfixes}

1. Créez `release/0.9` une seule fois à partir du tag stable `v0.9.0` (noms de branches `release/X.Y` ; le pipeline n'accepte que les versions `X.Y.*`
   issues de cette branche).
2. Apportez le correctif par une pull request vers `release/0.9`, en incluant `ContextIndexVersionPrefix` `0.9.1` et une section `## [0.9.1-beta.1] - YYYY-MM-DD`.
   Reportez le correctif dans `main` avec une seconde pull request.
3. Bêta : *Exécuter le workflow* depuis `release/0.9`, `prerelease`, `0.9.1-beta.1` ; approuvez.
4. Version stable : *Exécuter le workflow* depuis `release/0.9`, `promote`, `v0.9.1-beta.1` ; approuvez. `0.9` passe à `0.9.1` ; `latest` uniquement si `0.9.1` est
   la version stable la plus récente, toutes séries confondues.

Le pipeline exige toujours une bêta, y compris pour les correctifs. Une branche `release/X.Y` conserve le workflow et les scripts de publication présents lors de
sa création.

### Règles imposées par le pipeline {#rules-the-pipeline-enforces}

| Règle | Où |
|---|---|
| La version respecte SemVer `MAJOR.MINOR.PATCH[-PRERELEASE]`, sans métadonnées de compilation | `scripts/release/validate-tag.sh` |
| Une exécution *prerelease* accepte uniquement une version de préversion ; les versions stables proviennent uniquement de *promote* | `scripts/release/plan.sh` |
| Les versions publiées proviennent de `main` ou de `release/X.Y` avec un `X.Y` correspondant, et le commit appartient à cette branche | `plan.sh`, les règles de déploiement des environnements |
| Un tag existant n'est jamais déplacé ; une nouvelle exécution se poursuit avec le commit du tag | `plan.sh`, `create-tag.sh` |
| Aucune préversion d'une version déjà publiée | `plan.sh` |
| Le commit promu est celui de la bêta | `plan.sh` |
| Une préversion nécessite sa section `## [X.Y.Z-PRE]` dans le `CHANGELOG.md` du commit ; une promotion nécessite une section `## [X.Y.Z]` au dernier commit de la branche | `plan.sh` |
| `latest`, `X.Y` et *Dernière version* ne changent que pour la version la plus récente (selon l'ordre des versions) | `plan.sh`, `github-release.sh` |
| La section du journal des modifications n'est pas vide et commence par `### Highlights` lorsqu'elle contient des points forts | `scripts/release/changelog-notes.sh` |
| Une version GitHub publiée n'est jamais modifiée ; le brouillon d'une exécution échouée est remplacé | `scripts/release/github-release.sh` |
| Seule une bêta publiée dont les fichiers et l'image portent les sommes de contrôle, les signatures et la provenance de compilation de ce dépôt est promue | *Test · verify the beta* |
| `SHA256SUMS.txt` répertorie chaque fichier avec son SHA-256, sans omission ni ajout, et la version est complète (4 archives, 4 archives de l'agent client, paquet du SDK, paquets de l'outil CLI, un SBOM pour chacun) | `scripts/release/check-checksums.py` : à l'étape test, à nouveau dans la tâche de publication, sur les fichiers joints au brouillon avant publication (`github-release.sh`) et sur la bêta avant une promotion |
| `SHA256SUMS.txt` et l'image (par son empreinte) sont signés sans clé et vérifiés dans la même exécution avec l'identité que les utilisateurs vérifient ; une signature invalide fait échouer l'exécution avant toute publication | `scripts/release/sigstore.sh`, *Test · SHA256SUMS.txt and its keyless signature*, les tâches de publication |
| Chaque programme, paquet et image compilé indique la version publiée | `build-artifact.sh`, les tâches du SDK et de l'image |
| Une seule publication par tag à la fois | `concurrency` du workflow et de la tâche |

`scripts/release/self-test.sh` (exécuté par la CI) teste ces scripts avec un dépôt Git temporaire et un substitut de `gh` : il teste également la vérification
des sommes de contrôle (un dossier de publication complet est accepté ; un fichier modifié, supplémentaire ou manquant, un ensemble de signature manquant ou invalide, une publication incomplète
et tout `SHA256SUMS.txt` mal formé provoquent un échec), l'identité de signature (références de workflow acceptées et refusées) et le fait qu'un brouillon dont les fichiers joints
diffèrent des fichiers signés n'est jamais publié.

| Lors d'une simulation | |
|---|---|
| **exécutés** | toutes les compilations et tous les tests de l'étape test ; `SHA256SUMS.txt` et la vérification d'exhaustivité ; la signature sans clé de `SHA256SUMS.txt` et sa vérification (y compris le fait qu'un fichier modifié provoque un échec). Le fichier de sommes de contrôle et son ensemble de signature sont des artefacts de l'exécution (`integrity`) ; la signature est consignée dans le journal de transparence public de Sigstore avec le dépôt, le workflow et la référence, ce qui est voulu. |
| **ignorés** (ils publient) | les attestations de provenance de compilation, la poussée de l'image, la signature de l'image et sa vérification, le tag, la publication GitHub et la vérification de ses fichiers joints |

### Simulations {#dry-runs}

Sur GitHub : *Exécuter le workflow* avec **Simulation** cochée exécute toute l'étape test, puis s'arrête ; tant que `RELEASE_PUBLISHING_ENABLED` ne vaut pas `true`, chaque
exécution est une simulation. En local, rien ne quitte la machine :

```bash
scripts/release/validate-tag.sh v0.9.0-beta.2
scripts/release/plan.sh prerelease 0.9.0-beta.2 main          # needs origin/main; RELEASE_REMOTE= uses local branches
scripts/release/plan.sh promote v0.9.0-beta.2 main            # needs the beta tag and a [0.9.0] section on main
scripts/release/changelog-notes.sh Unreleased                 # or a version
scripts/release/build-artifact.sh 1.2.3-local.1 <rid> dist    # any valid version
scripts/release/checksums.sh dist                             # writes SHA256SUMS.txt
python3 scripts/release/check-checksums.py dist [--version 1.2.3-local.1]   # listed, matching, nothing extra (and complete)
scripts/release/sigstore.sh identity <owner>/<repo>           # the certificate identity the signatures are verified with
scripts/release/self-test.sh
python3 scripts/ci/check-workflows.py
docker buildx build -f docker/Dockerfile --platform linux/amd64 --build-arg CONTEXTINDEX_RELEASE_VERSION=1.2.3-local.1 -t contextindex:local .
```

La compilation d'une version de test l'écrit dans les dossiers partagés `bin` et `obj` ; exécutez ensuite un `dotnet build` normal.

### Notes de version {#release-notes}

`CHANGELOG.md` suit [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) : un titre `## [X.Y.Z(-PRE)] - YYYY-MM-DD` par version
(`## [Unreleased]` pour le travail en cours), avec des sections `### Added`, `### Changed`, `### Deprecated`, `### Removed`, `### Fixed` et
`### Security` contenant des listes à puces `-`, rédigées pour les développeurs et les administrateurs. Une section `### Security` non vide identifie la
version comme une version de sécurité lors de la recherche de mises à jour : la notification de mise à jour des administrateurs devient un avertissement
([Mises à jour](../administration/updates#security-releases)). Utilisez-la uniquement pour de véritables correctifs de sécurité, afin que l'avertissement conserve son sens.

Chaque version peut comporter une section **`### Highlights`**, directement sous le titre de la version (le pipeline la refuse ailleurs) :

- 3 à 10 puces en langage clair pour les personnes qui utilisent ContextIndex : ce qu'elles peuvent désormais faire, ce qui s'est amélioré. Aucun nom de classe, clé de
  paramètre, point de terminaison ou migration ; une ou deux phrases par puce.
- Uniquement des changements visibles par les utilisateurs. Markdown en ligne uniquement (gras, italique, code, liens http(s)) ; pas de HTML ni d'images.
- Continuez à enrichir les points forts de `[Unreleased]` pendant le travail ; ils sont déplacés avec la version lors de sa préparation pour publication.

Les notes apparaissent dans la publication GitHub (`changelog-notes.sh` et `release-body.sh`, qui ajoute le tag et l'empreinte de l'image ainsi que les
commandes de vérification), dans l'application (*Notes de version*, `/release-notes`, à partir du `CHANGELOG.md` intégré dans `ContextIndex.Web`, ce qui permet leur consultation
hors ligne ; [Notes de version](../user-guide/release-notes.mdx)) et dans *Administration → Mises à jour* pour les versions plus récentes. L'analyseur
(`ContextIndex.Core.Versioning.ChangelogParser`) est tolérant ; `ChangelogParserTests` vérifie que le `CHANGELOG.md` du dépôt est analysé
sans avertissement et que `[0.9.0-beta.1]` commence par 3 à 10 points forts.

Pour la première bêta, relisez les notes de `0.9.0-beta.1` et lancez le workflow de préversion sur le commit vérifié de `main` avec **Dry run** activé. Une fois les contrôles réussis, relancez-le sur le même commit en autorisant la publication et approuvez l’étape protégée. Le workflow crée le tag `v0.9.0-beta.1`. Vérifiez les sommes de contrôle, la signature et la provenance des fichiers téléchargés. Démarrez le serveur web extrait et l’image publiée en la désignant par son empreinte. Activez `REQUIRE_BUILD_ATTESTATION=true` en production une fois que le diagnostic d’administration indique `official` pour les deux.

### Artefacts de publication {#release-artifacts}

| Fichier ou image | Contenu |
|---|---|
| `contextindex-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | `web/` (hôte web), `cli/` (CLI et MCP sur stdio), `LICENSE.md`, `THIRD-PARTY-NOTICES.md`, `README.md`, `CHANGELOG.md`, `VERSION`. Autonome (aucune installation de .NET nécessaire), sans regroupement en fichier unique. |
| `contextindex-agent-<version>-<rid>.zip` / `.tar.gz` (win-x64, linux-x64, linux-arm64, osx-arm64) | L'[agent client](../installation/client-agent) : `contextindex-agent` (`.exe` sous Windows), un exécutable unique autonome et allégé (trimmed), avec `README.md`, `LICENSE.md`, `THIRD-PARTY-NOTICES.md` et `VERSION` (`scripts/release/build-agent-artifact.sh`, compilé par la tâche des archives, qui vérifie la version qu'il indique). `/account/agent` renvoie vers ces noms. |
| `contextindex-agent-<version>-osx-arm64.pkg`, `contextindex-agent-<version>-<rid>.deb` / `.rpm` (linux-x64, linux-arm64) | Les paquets d'installation de l'agent client ([Paquets de l'agent client pour macOS et Linux](../installation/client-agent-macos-linux)), créés par la tâche des installateurs à partir de l'archive de l'agent de leur plateforme (`scripts/release/package-agent-pkg.sh`, `package-agent-deb.sh`, `package-agent-rpm.sh`) et testés par `installer-agent-pkg.yml`, `installer-agent-deb.yml` et `installer-agent-rpm.yml`. |
| `ContextIndex.Cli.<version>.nupkg` + `ContextIndex.Cli.<rid>.<version>.nupkg` | La CLI sous forme d'outil .NET (commande `contextindex`) : un paquet de redirection et un paquet dépendant du framework par RID (`win-x64`, `linux-x64`, `linux-arm64`, `osx-arm64`), contenant uniquement les bibliothèques natives de cette plateforme (environ 32 Mo chacun ; un paquet indépendant de la plateforme contiendrait les bibliothèques natives de toutes les plateformes, soit environ 230 Mo). Aucun apphost : l'outil s'exécute avec `dotnet contextindex.dll`. Installation avec `dotnet tool install -g ContextIndex.Cli --version <version> --source <folder>` ([Référence de la CLI](../cli/index.md#net-tool)) ; pas sur nuget.org. |
| `*.spdx.json` | SBOM SPDX 2.3 de chaque archive et paquet. |
| `SHA256SUMS.txt` | SHA-256 de chaque fichier (format `sha256sum`, trié) ; `scripts/release/check-checksums.py` vérifie qu'il répertorie exactement les fichiers joints. |
| `SHA256SUMS.txt.sigstore.json` | La signature Sigstore sans clé de `SHA256SUMS.txt` (ensemble cosign : signature, certificat, entrée du journal de transparence). |
| `ghcr.io/<owner>/contextindex:<version>` | linux/amd64 et linux/arm64 ; SBOM et provenance BuildKit, attestation de provenance GitHub, signature cosign par empreinte. |



Le guide utilisateur, qui couvre les commandes Windows, macOS et Linux, SmartScreen et Gatekeeper, l'outil .NET et Docker, se trouve dans
[Vérifier un téléchargement](../installation/verify-download) ; le corps de chaque publication reprend les commandes avec l'empreinte de l'image. Pour les mainteneurs :

```bash
sha256sum -c SHA256SUMS.txt --ignore-missing
cosign verify-blob SHA256SUMS.txt --bundle SHA256SUMS.txt.sigstore.json \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
gh attestation verify contextindex-1.2.3-linux-x64.tar.gz --repo <owner>/<repo>
gh attestation verify oci://ghcr.io/<owner>/contextindex:1.2.3 --repo <owner>/<repo>
cosign verify ghcr.io/<owner>/contextindex@sha256:<digest> \
  --certificate-identity-regexp "$(scripts/release/sigstore.sh identity <owner>/<repo>)" \
  --certificate-oidc-issuer https://token.actions.githubusercontent.com
```

Les binaires `osx-arm64` portent une signature ad hoc, sans notarisation ; les binaires Windows ne sont pas signés avec Authenticode. Ces deux
limitations sont documentées (pas de signature de code payante ; des sommes de contrôle et des signatures sans clé sont utilisées à la place).

### Sommes de contrôle et signatures {#checksums-and-signatures}

- **Un fichier de sommes de contrôle, une signature.** L'étape test écrit `SHA256SUMS.txt` (`scripts/release/checksums.sh`) pour tous les fichiers : les quatre
  archives, les quatre archives de l'agent client, le paquet du SDK de plugins, les paquets de l'outil CLI et leurs SBOM. `scripts/release/check-checksums.py --version <version>`
  exige exactement cet ensemble : chaque fichier répertorié avec un SHA-256 correspondant, aucun fichier sans ligne, aucune ligne sans fichier, aucun élément
  extérieur à la publication. cosign signe le fichier de sommes de contrôle (`cosign sign-blob --yes --bundle SHA256SUMS.txt.sigstore.json`) ; une seule signature
  couvre tous les fichiers répertoriés.
- **Sans clé.** cosign obtient un certificat de courte durée auprès de Fulcio de Sigstore à partir du jeton GitHub OIDC de la tâche ; aucune clé n'est à stocker,
  à renouveler ou susceptible de fuiter, et la signature est consignée dans le journal public Rekor. Le certificat indique le workflow à la référence depuis laquelle l'exécution a été
  lancée. Les publications sont lancées depuis `main`, une branche `release/X.Y` (*Exécuter le workflow*) ou un tag de préversion poussé ; l'identité vérifiée par les utilisateurs
  correspond donc à l'expression régulière de `scripts/release/sigstore.sh identity` (pour ce dépôt :
  `^https://github\.com/context-index/ContextIndex/\.github/workflows/release\.yml@refs/(heads/main|heads/release/[0-9]+\.[0-9]+|tags/v[0-9]+\.[0-9]+\.[0-9]+-[0-9A-Za-z.-]+)$`)
  avec l'émetteur `https://token.actions.githubusercontent.com`. Une identité limitée à `refs/tags/v…` rejetterait toute publication
  lancée avec *Exécuter le workflow*, qui s'exécute sur une branche. Avant de signer, la tâche vérifie que sa propre identité (`GITHUB_WORKFLOW_REF`)
  correspond à cette expression.
- **Vérification dans la même exécution.** Immédiatement après la signature, l'étape test vérifie l'ensemble de signature avec cette identité et le commit de l'exécution
  (`--certificate-github-workflow-sha`) et vérifie qu'un `SHA256SUMS.txt` modifié provoque un échec. La tâche de publication contrôle les fichiers
  téléchargés et vérifie à nouveau la signature avant toute attestation ou création de tag, signe l'image poussée par son empreinte (`cosign sign --yes
  <image>@sha256:<digest>`, jamais un tag) et la vérifie avec `cosign verify`, puis `scripts/release/github-release.sh` publie le brouillon
  uniquement lorsque ses fichiers joints correspondent octet pour octet au fichier de sommes de contrôle signé. Tout échec arrête l'exécution ; rien n'est publié.
- **Outils.** `sigstore/cosign-installer` (épinglé par SHA de commit, installe cosign 3.x et vérifie sa somme de contrôle) ;
  `actions/attest-build-provenance` pour les attestations GitHub (tâches de publication uniquement).

### Embeddings sur GPU dans les archives de publication {#gpu-embeddings-in-the-release-archives}

Contenu de chaque archive (décision du propriétaire : des embeddings sur GPU partout où ils fonctionnent sans installation supplémentaire) :

| Archive | ONNX Runtime | Embeddings sur GPU |
|---|---|---|
| `win-x64` (et `win-arm64` lorsqu'elle est compilée) | Version DirectML, 1.24.4 (`-p:ContextIndexDirectML=true`, également la valeur par défaut de toute compilation sous Windows) | DirectML sur tout GPU DirectX 12. Windows 11 fournit une version suffisamment récente de `DirectML.dll` ; sous Windows 10 (et les anciennes versions de Windows 11), le redistribuable de Microsoft peut être installé depuis l'onglet Matériel. |
| `osx-arm64` | Paquet CPU, 1.32 (il contient le fournisseur d'exécution CoreML) | CoreML (*GPU Apple / Neural Engine*), uniquement lorsqu'un administrateur le choisit ; **pas encore vérifié sur du matériel réel**, tout échec entraîne un repli sur le CPU. |
| `linux-x64`, l'image de conteneur pour `linux/amd64` | Le noyau et sa bibliothèque de pont de fournisseurs (`libonnxruntime.so`, `libonnxruntime_providers_shared.so`) de la build compatible CUDA, 1.32.0 (`Microsoft.ML.OnnxRuntime.Gpu.Linux`, `-p:ContextIndexOnnxGpuCore=true`, la valeur par défaut sous Linux x64) ; les fournisseurs CUDA et TensorRT de ce paquet et toute bibliothèque CUDA ne sont pas livrés | CUDA via le plugin d'accélération NVIDIA, qui télécharge le fournisseur CUDA et le runtime CUDA à la demande d'un administrateur et associe le fournisseur à ce noyau. Sans le plugin ou sans GPU NVIDIA, les mêmes fichiers s'exécutent sur le CPU (le noyau ne dépend d'aucune bibliothèque CUDA). |
| `linux-arm64`, l'image de conteneur pour `linux/arm64` | Paquet CPU, 1.32 (il n'existe pas de paquet de noyau GPU pour arm64) | Aucun : il n'existe pas de build CUDA d'ONNX Runtime pour Linux arm64 à associer à un plugin. |
| Paquets de l'outil .NET CLI | Paquet CPU, 1.32 | Aucun (paquets indépendants du RID). |

**Pourquoi le noyau doit provenir de la build compatible CUDA.** Un fournisseur d'exécution d'un constructeur, comme le fournisseur CUDA du plugin NVIDIA, est une bibliothèque de *pont de fournisseurs* : elle rappelle le noyau d'ONNX Runtime de l'hôte par une table que seul un noyau de la même configuration de build agence de la même manière. Le noyau 1.32.0 du paquet CPU et le noyau 1.32.0 de `Microsoft.ML.OnnxRuntime.Gpu.Linux` ont la même version, mais pas la même build (le second exporte en plus `OrtSessionOptionsAppendExecutionProvider_CUDA` et `OrtSessionOptionsAppendExecutionProvider_Tensorrt`, et son `libonnxruntime_providers_shared.so` a un autre contenu). Avec le noyau du paquet CPU, le serveur s'est arrêté sur une erreur d'accès mémoire (SIGSEGV) dès la première session CUDA (reproduit sur une machine équipée de deux GPU Tesla T4, 2026-12-02) ; avec l'autre paire, la même exécution calcule les embeddings sur le GPU. La paire pèse 3,2 Mo de plus que celle du paquet CPU, a les mêmes dépendances (uniquement les bibliothèques d'exécution C et C++, aucune bibliothèque CUDA : `readelf -d`), démarre sur une machine sans GPU NVIDIA et exécute des sessions CPU comme la build CPU (`OnnxRuntimeCoreTests` et l'autotest de la release le vérifient).

`scripts/release/onnx-flavor.sh <rid>` décide (`directml` pour `win-*`, `gpu-core` pour `linux-x64`, `cpu` sinon) ; `build-artifact.sh` transmet `-p:ContextIndexDirectML=true|false` et `-p:ContextIndexOnnxGpuCore=true|false` (toujours explicitement : les valeurs par défaut du build dépendent de la machine de build, pas de l'identifiant d'exécution de l'archive, et une restauration ne voit pas l'identifiant d'exécution), puis exécute `scripts/release/check-onnx-runtime.sh`, qui fait échouer le build lorsque `web/` ou `cli/` contient l'autre build de la bibliothèque native, lorsqu'une `DirectML*.dll` fait partie de l'archive, lorsqu'une archive Linux livre un fournisseur CUDA ou TensorRT ou une bibliothèque CUDA, lorsque le noyau Linux x64 n'exporte pas `OrtSessionOptionsAppendExecutionProvider_CUDA` (c'est le noyau du paquet CPU), dépend d'une bibliothèque CUDA ou n'a pas son `libonnxruntime_providers_shared.so`. Le Dockerfile exécute la même vérification sur les dossiers publiés de l'image. `CONTEXTINDEX_DIRECTML` dans l'environnement de `build-artifact.sh` : `auto` (par défaut ; ce que définit `release.yml`), `true` (identique) ou `false` (la build CPU aussi pour `win-*`, par exemple pour une archive de développeur locale). `CONTEXTINDEX_ONNX_GPU_CORE` : `auto` (par défaut), `true` (identique) ou `false` (le noyau du paquet CPU aussi pour `linux-x64`, pour une archive qui ne recevra jamais le plugin NVIDIA). `scripts/release/self-test.sh` couvre les deux scripts.

**Les builds depuis le code source suivent la même répartition** (`Directory.Build.props`) : un build sous Windows (`dotnet build`, `dotnet run`, `dotnet test`, Aspire, Visual Studio) et un build pour un identifiant d'exécution `win-*` utilisent la build DirectML ; un build sous Linux x64 et un build pour `linux-x64` utilisent le noyau compatible CUDA (`ContextIndexOnnxGpuCore` : un build de développement contient donc les mêmes fichiers que la release ; `-p:ContextIndexOnnxGpuCore=false` lui donne le noyau du paquet CPU ; la première restauration télécharge le paquet de 246 Mo, dont seuls les deux fichiers du noyau sont copiés) ; tout autre build utilise la build CPU. Le CPU fonctionne toujours à travers la build DirectML et à travers le noyau compatible CUDA : une machine sans GPU utilisable calcule donc les embeddings sur le CPU comme avant. `-p:ContextIndexDirectML=false` fait passer un build Windows à la build CPU ; un build pour Linux ou macOS réalisé sous Windows en a aussi besoin, et un build pour `linux-x64` réalisé sous Windows nécessite en plus `-p:ContextIndexOnnxGpuCore=true` (les bibliothèques sont restaurées sans l'identifiant d'exécution ; un tel build s'arrête avec cette indication au lieu de produire une archive sans ONNX Runtime natif). Le code se compile avec les deux versions d'ONNX Runtime (1.24.4 et 1.32).

**`DirectML.dll` n'est jamais fourni.** Le redistribuable (`Microsoft.AI.DirectML`, 18,5 Mo par architecture) n'est pas sous licence MIT
(`THIRD-PARTY-NOTICES.md` dans le dépôt) ; il est référencé avec `ExcludeAssets="all"` uniquement pour que NuGet ne le copie pas.
ONNX Runtime charge `DirectML.dll` par son nom lors de la création de la première session DirectML ; la copie de Windows est donc utilisée, sauf si un module
portant ce nom est déjà chargé.

**Version minimale de DirectML : 1.14.0**, mesurée avec ONNX Runtime 1.24.4 sur les modèles du catalogue : les versions 1.9.0 à 1.13.1 créent la session, mais échouent
à la première inférence (`LayerNormalization` : `E_INVALIDARG`) ; les versions 1.14.0, 1.14.1, 1.15.0 et la version 1.15.6 intégrée à Windows 11 fonctionnent. Windows 10 fournit
DirectML 1.0/1.1, Windows 11 21H2 la version 1.4. L'onglet Matériel lit la version de la DLL qui serait utilisée et affiche `directml-outdated` en dessous de
1.14.0 : les GPU sont répertoriés, mais ne peuvent pas être choisis, et le modèle s'exécute sur le CPU.

**Windows 10 : le redistribuable, installé à l'exécution** ([guide de l'utilisateur](../user-guide/models-and-embeddings#directml-on-windows-10)) :

1. *Téléchargement* (`POST /api/v1/admin/embedding-hardware/directml/download`, consigné dans le journal d'audit sous `embedding-hardware.directml-downloaded`) : le paquet
   `Microsoft.AI.DirectML` 1.15.4 (la version contre laquelle ONNX Runtime 1.24.4 est compilé, environ 193 Mo) provient du flux NuGet
   (`ContextIndex:Embeddings:DirectMlFeed`, nuget.org par défaut ; un miroir interne, ou `off`). Son SHA-512 est lu dans l'entrée du catalogue du flux
   (sur nuget.org, il doit aussi correspondre à l'empreinte épinglée), l'empreinte du téléchargement est calculée pendant son écriture et le fichier est supprimé en cas de non-correspondance.
   La licence est lue dans le paquet et renvoyée avec son SHA-256 ; le paquet reste en attente dans `<data>/native/directml/download`.
2. *Installation* (`POST …/directml/install` avec `licenseAccepted` et le `licenseSha256` affiché ; consignée dans le journal d'audit sous
   `embedding-hardware.directml-installed`) : l'empreinte du paquet est calculée à nouveau, seuls `bin/<arch>-win/DirectML.dll` et la licence sont extraits
   dans `<data>/native/directml/1.15.4` avec un fichier `install.json`, et la DLL est chargée par son chemin complet. Les embeddings sur GPU fonctionnent alors sans
   redémarrage, sauf si une autre version de DirectML a été chargée plus tôt dans le processus.
3. *Retrait* (`DELETE …/directml`, consigné dans le journal d'audit sous `embedding-hardware.directml-removed`) : supprime le redistribuable ainsi que tout téléchargement en attente ; une copie chargée est
   supprimée au démarrage suivant.

Rien ne change en dehors du répertoire de données, le paquet est vérifié par rapport au catalogue, la licence est celle du paquet vérifié
et son acceptation est associée à son empreinte, et tout échec du GPU entraîne toujours un repli sur le CPU.

Mesures effectuées sur un ordinateur portable (Ryzen AI 9 HX 370, RTX 5080 Laptop GPU, Radeon 890M ; d'autres programmes étaient en cours d'exécution) :

| | Version CPU (1.32.0) | Version DirectML (1.24.4) |
|---|---|---|
| `onnxruntime.dll` (win-x64) | 20,6 Mo | 17,3 Mo (aucun téléchargement supplémentaire sous Windows 11) |
| Modèle int8 sur le CPU | 50–55 fragments/s | 46–50 fragments/s |
| Modèle fp16 sur le CPU | 25–32 fragments/s | 25–26 fragments/s |
| Modèle int8 sur la RTX 5080 | – | 146–160 fragments/s (sélectionnable, avec un avertissement) |
| Modèle fp16 sur la RTX 5080 | – | 320–470 fragments/s |
| Modèle int8 sur la Radeon 890M | – | 12–13 fragments/s (sélectionnable, avec un avertissement) |
| Modèle fp16 sur la Radeon 890M | – | le GPU se réinitialise (`887A0006`) ; **désactivé** : les modèles en demi-précision ne sont jamais affectés à un GPU intégré utilisé via DirectML |

Les contraintes restantes : ONNX Runtime 1.24.4 est la dernière version DirectML, Windows reste donc sur cette version tandis que les autres plateformes passent aux suivantes (la CI exécute
les tests Windows sur la version DirectML et y compile la version CPU seule) ; et CoreML n'a pas été testé (proposé comme un seul périphérique, jamais choisi
automatiquement, marqué `coreml-unverified` dans l'interface et l'API, avec repli sur le CPU à chaque échec).

**Vérification locale de la version DirectML** (Windows, où c'est la version par défaut) :

```bash
dotnet build ContextIndex.sln -c Release                                          # the DirectML build on Windows; 0 warnings expected
export CONTEXTINDEX_TEST_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small"
export CONTEXTINDEX_TEST_FP16_MODEL_DIR="$LOCALAPPDATA/ContextIndex/models/multilingual-e5-small-fp16"
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build      # GPU equivalence and fallback tests run on a real GPU
CONTEXTINDEX_TEST_DIRECTML_REDIST=1 dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build \
  -- --filter-class "*DirectMlRedistributableHardwareTests"                         # alone: the redistributable from the NuGet cache
CONTEXTINDEX_DIRECTML=auto scripts/release/build-artifact.sh dev win-x64 dist     # the archive as released (checks onnxruntime.dll)
dotnet build ContextIndex.sln -c Release -p:ContextIndexDirectML=false       # the CPU-only build (what Linux and macOS get), 0 warnings
```

Autres solutions examinées : le fournisseur d'exécution du plugin WebGPU (en préversion ; sur la machine utilisée pour les mesures, il a arrêté le processus pendant la création d'une session
pour le modèle fp16 ; à tester de nouveau à sa sortie de préversion, il permettrait aussi d'utiliser un GPU sous Linux sans CUDA), CUDA/TensorRT (plusieurs centaines de
Mo et CUDA/cuDNN installés par l'utilisateur) et Windows ML (nécessite Windows 11 24H2 et le Windows App SDK).

### Sécurité du pipeline {#security-of-the-pipeline}

- **Les pull requests provenant de forks n'atteignent jamais la publication.** `release.yml` n'a aucun déclencheur `pull_request` ; `ci.yml` exécute les pull requests avec un jeton en lecture seule
  et sans secrets. `scripts/ci/check-workflows.py` (CI) impose ces règles et refuse les actions non épinglées, l'absence de `permissions` au niveau supérieur,
  les autorisations d'écriture en dehors des tâches protégées de `release.yml`, les exécuteurs auto-hébergés et les déclencheurs `pull_request_target` / `workflow_run`,
  à une exception près, décrite ci-dessous.
- **La vérification de l'accord de contribution est le seul workflow `pull_request_target`.** `cla.yml` en a besoin pour commenter les pull requests provenant de
  forks et définir un statut, ce que le jeton `pull_request` en lecture seule ne permet pas. Comme `pull_request_target` s'exécute avec le jeton du
  dépôt de base, `scripts/ci/check-workflows.py` ne l'autorise que tant que `cla.yml` ne peut pas exécuter de code de la pull request : déclencheurs
  `issue_comment` et `pull_request_target` uniquement (jamais `workflow_run`) ; une seule tâche sur `ubuntu-latest` avec exactement une étape,
  `contributor-assistant/github-action` épinglée à un SHA de commit ; aucun `actions/checkout`, aucune étape `run:`, aucune référence à la tête de la pull
  request (`github.event.pull_request.head`, `head_ref`, `merge_commit_sha`) ; aucun `contents: write` (les signatures sont enregistrées dans le
  dépôt privé de signatures avec `PERSONAL_ACCESS_TOKEN`). Tout autre workflow utilisant `pull_request_target` échoue à la vérification.
  `scripts/ci/test-check-workflows.py` (CI) prouve que le véritable `cla.yml` réussit la vérification et que chaque modification interdite la fait échouer.
- **Les identifiants sont limités à chaque tâche** : le jeton de niveau supérieur dispose de `contents: read` ; seules les tâches de prépublication et de publication, dans des
  environnements protégés, obtiennent des autorisations d'écriture. Une tâche de la phase de test, *Test · SHA256SUMS.txt et sa signature sans clé*, obtient `id-token: write` et
  rien d'autre : le jeton OIDC suffit pour une signature sans clé, et signer pendant la phase de test permet aussi de signer et de vérifier lors d'une simulation. Elle s'exécute
  dans l'environnement `test` (dont les règles de déploiement n'autorisent que `main`, `release/*` et `v*`), n'utilise aucun secret stocké et ne publie rien ;
  elle refuse de signer si l'identité de l'exécution ne correspond pas à celle documentée. `scripts/ci/check-workflows.py` n'autorise
  `id-token: write` en dehors des environnements protégés que pour une telle tâche (aucune autre autorisation d'écriture, environnement `test`, aucun secret,
  `cosign sign-blob` et `cosign verify-blob`), et `scripts/ci/test-check-workflows.py` prouve que tout élargissement de ces conditions échoue. Le pipeline
  de publication n'utilise aucun secret stocké : GHCR, les attestations et cosign utilisent `GITHUB_TOKEN` et
  l'identité OIDC du workflow (le seul secret, `PERSONAL_ACCESS_TOKEN`, appartient à la vérification de l'accord de contribution).
- **Aucun secret dans les journaux**, aucune injection de script (les entrées sont transmises aux scripts sous forme de variables d'environnement validées), extractions du code sans conservation
  des identifiants, actions tierces épinglées à des SHA de commit complets avec la version en commentaire.
- **Ce qui a été testé est publié** : les fichiers publiés sont ceux qui ont été compilés et testés plus tôt au cours de la même exécution ; l'image est poussée depuis le cache de
  compilation de la phase de test et vérifiée à nouveau avant de recevoir une attestation et une signature.
- **Chaîne d'approvisionnement** : les images de base et l'image PostgreSQL de `compose.release.postgres.yaml` sont épinglées par empreinte ;
  `scripts/ci/check-vulnerable-packages.sh` fait échouer la CI en présence d'avis de sécurité NuGet de gravité élevée ou critique ; PDFsharp-MigraDoc reste sur la branche MIT 6.2.x
  (les versions 6.5 et suivantes sont sous AGPL), et Dependabot ignore les versions plus récentes.

| Workflow | Déclencheur | Objectif |
|---|---|---|
| `ci.yml` | push vers `main` / `feature/**`, pull requests, manuel, `workflow_call` | Compilation et toutes les suites de tests sur quatre plateformes, image Docker et Compose, politique des workflows, paquets vulnérables, autotest des scripts de publication, création du paquet SDK, paquets de l'outil CLI (création, vérification, installation à partir des paquets et exécution ; dans la tâche *Dépendances, scripts de publication, paquet SDK de plugins*). Sert aussi de contrôle CI pour la phase de test. |
| `codeql.yml` | push et pull requests vers `main`, chaque semaine | CodeQL C# ; les résultats sont envoyés à l'analyse du code uniquement lorsque `CODE_SCANNING_ENABLED` vaut `true`, sinon ils sont conservés dans l'artefact `codeql-csharp-sarif`. |
| `release.yml` | *Exécuter le workflow*, push d'un tag de préversion | Le pipeline de publication. |
| `cla.yml` | pull requests, commentaires | La [vérification du CCA](#the-cca-check). |
| `rerun-capacity.yml` | toutes les 15 minutes (sur `main`), manuel | Relance les jobs de CI et de publication que GitHub a annulés faute de runner hébergé disponible (*The job was not acquired by Runner…*) : uniquement les exécutions de push, de tag et manuelles de ce dépôt, uniquement si chaque job en échec est une telle annulation, au plus trois fois par exécution ; ne détient que `actions: write` et aucun secret. |
| Dependabot | chaque semaine | NuGet, GitHub Actions, empreintes du Dockerfile et de Compose (pull requests uniquement). |

Il n'existe aucun workflow de compilation nocturne ni aucune autre compilation planifiée, et aucun n'est prévu.

## Configuration initiale du dépôt {#one-time-setup}

Pour le propriétaire du dépôt, dans l'interface web de GitHub (*Paramètres* nécessite le rôle d'administrateur). Jusqu'à l'étape 7, chaque exécution du pipeline de publication reste
une simulation.

1. **Ensemble de règles de branches** `all-branches-pull-requests-only` (*Paramètres → Règles → Ensembles de règles → Nouvel ensemble de règles de branches*), *Actif*, liste de contournement
   vide, cibles *Inclure toutes les branches* et *Exclure par motif* `dependabot/**`, `docs-screenshots` (les images du générateur de captures d'écran,
   remplacées à chaque régénération) et `maintainer/**` (les branches de travail des mainteneurs ; elles n'atteignent tout de même `main`
   que par une pull request avec toutes les vérifications requises).
   Règles : *Restreindre les suppressions* ; *Exiger une pull request
   avant la fusion* avec *Approbations requises* à **0 tant qu'il n'y a qu'un seul mainteneur** (GitHub ne permet jamais aux auteurs d'approuver leur propre pull
   request), puis **1** dès qu'il y en a un deuxième (activez alors aussi *Révoquer les approbations obsolètes*, *Exiger l'approbation du push révisable le plus récent*,
   *Exiger la résolution des conversations*) ; *Exiger la réussite des vérifications de statut* avec *Exiger que les branches soient à jour* et les vérifications
   `Build & test (ubuntu-latest)`, `Build & test (windows-latest)`, `Build & test (ubuntu-24.04-arm)`,
   `Integration tests (windows-latest, part 2 of 3)`, `Integration tests (windows-latest, part 3 of 3)`,
   `Dependencies, release scripts, plugin SDK package`, `Docker image + Compose (SQLite and PostgreSQL)`, `Aspire AppHost (PostgreSQL
   profile)` et `cca` (la [vérification du CCA](#the-cca-check)), chacune provenant de GitHub Actions ; *Bloquer les push forcés*.
   N'exigez pas `Build & test (macos-latest)` (macOS ne s'exécute que pour les push vers `main`, le contrôle préalable à la publication
   et les exécutions manuelles, jamais pour une pull request ; une vérification macOS requise bloquerait donc toutes les pull requests)
   ni `CodeQL (C#)` (il ne s'exécute que pour les pull requests vers `main`).
   Une liste de contournement vide signifie que les règles s'appliquent à tout le monde, y compris au propriétaire. Si un mainteneur seul est bloqué, ajoutez le propriétaire *pour les pull
   requests uniquement*, jamais *Toujours*.
2. **Ensemble de règles de tags** `release-tags` pour `v*` : *Restreindre les mises à jour*, *Restreindre les suppressions*, *Bloquer les push forcés* ; laissez *Restreindre les créations*
   décoché (le pipeline crée des tags avec `GITHUB_TOKEN`). Contournement : le propriétaire, *Toujours*, uniquement pour supprimer un tag erroné qui n'a jamais fait l'objet
   d'une publication.
3. **Paramètres d'Actions** : *Autorisations des workflows* sur **Autorisations de lecture du contenu et des paquets du dépôt** ; *Autoriser GitHub Actions à créer et
   approuver des pull requests* décoché ; approbation la plus stricte pour les workflows de pull requests provenant de forks de contributeurs externes ; exécuteurs hébergés par GitHub
   uniquement. Un exécuteur auto-hébergé conserve son état entre les tâches : une seule pull request malveillante pourrait donc laisser un élément destiné à une tâche de publication
   ultérieure ; les exécuteurs hébergés par GitHub sont supprimés après chaque tâche.
   GitHub bloque `pull_request_target` dans les dépôts publics sauf si une politique d'événements Actions l'autorise : ajoutez la
   politique de dépôt *Allow pull_request_target for the CCA check only* (REST : `POST /repos/{owner}/{repo}/actions/policies`) avec le
   chemin du workflow `.github/workflows/cla.yml` et les événements autorisés `issue_comment` et `pull_request_target`. Aucun autre
   workflow ne peut utiliser `pull_request_target` (`scripts/ci/check-workflows.py`), et sans cette politique la vérification du CCA ne
   démarre jamais.
4. **Sécurité du code** : alertes et mises à jour de sécurité Dependabot, détection des secrets avec protection des push, analyse du code ; puis définissez la variable
   du dépôt `CODE_SCANNING_ENABLED` = `true`.
5. **Environnements** `test` (aucun réviseur), `prerelease` et `release` (réviseurs requis : le propriétaire, puis les mainteneurs ; *Empêcher
   l'auto-approbation* désactivé tant qu'il n'y a qu'un seul mainteneur ; les administrateurs ne peuvent **pas** contourner les règles), chacun limité aux branches `main` et
   `release/*` et au tag `v*`. Créez-les **avant** l'étape 7 : GitHub crée silencieusement un environnement non protégé lorsqu'un workflow fait référence à
   un environnement inexistant.
6. **Simulation** : *Exécuter le workflow*, `prerelease`, la prochaine version bêta, *Simulation* coché ; la phase de test doit être au vert.
7. **Activation de la publication** : définissez la variable du dépôt `RELEASE_PUBLISHING_ENABLED` = `true`.
8. **Première bêta** ([Publication d'une bêta](#publishing-a-beta)) : `v0.9.0-beta.1`.
9. **GHCR** après la première bêta : rendez le paquet `ghcr.io/<owner>/contextindex` public, associez-le au dépôt et accordez au
   dépôt l'autorisation *Écriture* sous *Gérer l'accès d'Actions*.
10. Facultatif : **Publications immuables** (*Paramètres → Général → Publications*, lorsque l'option est proposée).
11. **Vérification du CCA** : le secret `PERSONAL_ACCESS_TOKEN` pour `cla.yml` ([ci-dessus](#the-cca-check)).

## Signalement des vulnérabilités {#reporting-vulnerabilities}

Signalez les vulnérabilités en privé aux mainteneurs (voir la politique de sécurité du dépôt) au lieu d'ouvrir un ticket public.

## Pages connexes {#related-pages}

- [Tests](./testing.md)
- [Migrations de base de données](./database-migrations.md)
- [Mise à niveau](../installation/upgrading.md)
- [Mises à jour](../administration/updates.mdx)
