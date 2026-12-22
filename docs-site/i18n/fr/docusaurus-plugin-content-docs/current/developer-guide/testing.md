---
title: "Tests"
description: "Les quatre suites de tests, leur exécution et leur filtrage, toutes les variables d'environnement d'activation, la politique relative aux tests instables, les conventions pour des tests fiables et l'emplacement des tests de non-régression de sécurité."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

ContextIndex dispose de quatre suites de tests, toutes fondées sur **xUnit v3** avec **Microsoft.Testing.Platform** (`global.json`). Chaque modification est soumise aux quatre suites
avant d'atteindre `main` ([Contribuer](./contributing.md#workflow)). Les premières étapes (compilation, installation de Chromium, variable
PostgreSQL) figurent dans [Exécuter depuis Visual Studio](./visual-studio#tests) ; cette page sert de référence.

## Les quatre suites {#the-four-suites}

| Suite | Ce qu'elle teste | Remarques |
|---|---|---|
| `tests/ContextIndex.UnitTests` | Les analyseurs (C#, SQL, Markdown, Mermaid, HTML, Dart, l'analyseur structurel de code, la configuration, les manifestes), la gestion des versions, les petits utilitaires de sécurité | **Ne doit pas référencer EF Core** : les tests de l'analyseur C# reposent sur l'impossibilité de résoudre les types EF Core. Les tests rapides des modules se trouvent donc dans les tests d'intégration (`Modules/`). |
| `tests/ContextIndex.IntegrationTests` | Les modules, la recherche et la pertinence, les magasins de connaissances sur SQLite et PostgreSQL, MCP (y compris le véritable serveur stdio), Git, les plugins, OAuth, la sécurité, le document OpenAPI, les mises à niveau et les migrations, le chat, les notifications, la supervision, les statistiques d'utilisation | Lance la CLI dans un processus enfant ; l'application web s'exécute dans le même processus (`WebTestFactory`). Les dossiers portent le nom du domaine concerné (`Mcp/`, `Git/`, `Upgrades/`, `Relevance/`, `Performance/`, …). |
| `tests/ContextIndex.Web.Tests` | Les composants Blazor avec bUnit, les fichiers de ressources des neuf langues | Rapide, sans navigateur. |
| `tests/ContextIndex.E2ETests` | La véritable application web dans Chromium sans interface graphique avec Playwright pour .NET | Chaque classe de tests démarre son propre serveur (composition de production sur un port de bouclage libre, répertoire de données temporaire, embeddings de test déterministes sauf si un test nécessite le véritable modèle) ; chaque test dispose d'un nouveau contexte de navigateur. Exécute les collections de tests en parallèle avec au maximum 4 threads (`xunit.runner.json`). |

`tests/ContextIndex.TestIdentityProvider` est un fournisseur OpenID Connect simulé, utilisé par les tests de connexion et pour essayer manuellement
l'authentification unique ([Exécuter depuis Visual Studio](./visual-studio#contextindextestidentityprovider)) ; ce n'est pas une suite de tests.

## Exécuter les tests {#running-the-tests}

```bash
dotnet build ContextIndex.sln -c Release
dotnet test --project tests/ContextIndex.UnitTests -c Release --no-build
dotnet test --project tests/ContextIndex.IntegrationTests -c Release --no-build
dotnet test --project tests/ContextIndex.Web.Tests -c Release --no-build
dotnet test --project tests/ContextIndex.E2ETests -c Release --no-build
```

Pour tout exécuter en une seule fois : `pwsh ./scripts/verify.ps1` (Windows PowerShell 5.1 : `powershell -ExecutionPolicy Bypass -File scripts\verify.ps1`) ou
`bash scripts/verify.sh`. Les scripts restaurent les outils, compilent en configuration Release et exécutent les suites ; ils s'arrêtent en indiquant la marche à suivre si Chromium pour
Playwright n'est pas installé. `CONTEXTINDEX_SKIP_E2E=1` ignore les tests dans le navigateur.

Les filtres sont des options de Microsoft.Testing.Platform, placées après `--` :

```bash
dotnet test --project tests/ContextIndex.E2ETests -- --filter-class "*SearchTests"
dotnet test --project tests/ContextIndex.E2ETests -- --filter-method "*Folders*"
dotnet test --project tests/ContextIndex.IntegrationTests -- --filter-not-trait "Category=Performance"
```

Les tests de performances portent le trait `Category=Performance` ; excluez-les sur une machine très sollicitée.

### Ce que la CI exécute {#what-ci-runs}

`.github/workflows/ci.yml` compile en configuration Release et exécute les quatre suites sur `ubuntu-latest`, `windows-latest`, `macos-latest` (Apple Silicon)
et `ubuntu-24.04-arm`. Sur `ubuntu-latest` uniquement, ce workflow effectue également les opérations suivantes :

- démarre un service `pgvector/pgvector:pg17` et définit `CONTEXTINDEX_TEST_POSTGRES` et `CONTEXTINDEX_TEST_POSTGRES_ADMIN`, afin que les
  tests PostgreSQL s'exécutent ;
- télécharge le modèle d'embedding par défaut avec `contextindex models download` et définit `CONTEXTINDEX_TEST_MODEL_DIR`, afin que les tests utilisant le véritable modèle
  s'exécutent ;
- vérifie qu'aucune donnée d'exécution ni aucun secret ne sont inclus dans les commits.

Lorsqu'un test dans le navigateur échoue, ses captures d'écran et ses traces sont téléversées dans l'artefact `playwright-artifacts-<os>`. GitHub Actions s'exécute une fois le
dépôt public ; jusque-là, la même vérification s'exécute localement ([Contribuer](./contributing.md#workflow)).

## Tests optionnels et variables d'activation {#opt-in-variables}

Les tests qui nécessitent un élément absent de la machine par défaut sont **ignorés avec un motif** lorsque leur variable n'est pas définie (par exemple
<span class="ci-msg">Set CONTEXTINDEX_TEST_POSTGRES to a PostgreSQL (with pgvector) connection string to run this test.</span>). Un
test ignoré n'est pas un test réussi : indiquez dans la pull request quelles suites optionnelles ont été exécutées.

### Tests PostgreSQL {#postgresql-tests}

| Variable | Effet |
|---|---|
| `CONTEXTINDEX_TEST_POSTGRES` | Une chaîne de connexion PostgreSQL (un utilisateur disposant de CREATEDB et pouvant activer pgvector). Exécute également sur PostgreSQL les tests du magasin PostgreSQL, les tests de mise à niveau PostgreSQL et le pipeline complet (`EndToEndIndexingTests`, `CrossProjectImpactTests`, indexation et recherche simultanées) ; dans la suite E2E, le test de sélection de la base de données. Chaque classe de tests crée sa propre base de données `ci_test_<random>` et la supprime ensuite. |
| `CONTEXTINDEX_TEST_POSTGRES_ADMIN` | Une connexion **superutilisateur** à un serveur avec authentification par mot de passe, pour les tests du connecteur et des rôles (qui créent et suppriment leurs propres rôles), ainsi que `DockerInitScriptTests`. |
| `CONTEXTINDEX_TEST_POSTGRES_ROOT_CERT` | Facultatif : le certificat racine pour les vérifications TLS des tests du connecteur. |
| `CONTEXTINDEX_TEST_EVAL_POSTGRES=1` | Exécute également l'évaluation de la qualité de récupération sur PostgreSQL (avec `CONTEXTINDEX_TEST_MODEL_DIR`). |

Pour un serveur local : `docker run -d -p 5432:5432 -e POSTGRES_PASSWORD=<password> pgvector/pgvector:pg17`. Ne faites jamais pointer ces variables vers une
base de données contenant des données réelles.

### Modèles d'embedding et pertinence {#embedding-models-and-relevance}

| Variable | Effet |
|---|---|
| `CONTEXTINDEX_TEST_MODEL_DIR` | Un dossier contenant `model.onnx` et `tokenizer.json` de multilingual-e5-small. Exécute les tests du véritable modèle d'embedding, les vérifications des limites de qualité de récupération et, dans la suite E2E, le test de téléchargement du modèle (servi depuis un miroir local via `ContextIndex:Models:DownloadBaseUrl`, sans Internet). |
| `CONTEXTINDEX_TEST_MODELS_ROOT` | Un dossier contenant un sous-dossier par identifiant de modèle du catalogue : identifiants de référence du tokenizer et vecteurs de référence des autres modèles du catalogue. |
| `CONTEXTINDEX_TEST_COMPARE_MODELS` | Des identifiants de modèles du catalogue séparés par des virgules pour la comparaison des modèles (`EmbeddingModelComparisonTests`) ; nécessite `CONTEXTINDEX_TEST_MODELS_ROOT` et `CONTEXTINDEX_TEST_EFCORE_DIR`. Mesures uniquement, sans seuils ; écrit `eval-<id>.json` et `throughput.txt` dans `CONTEXTINDEX_TEST_EVAL_REPORT_DIR` (par défaut : le répertoire temporaire). Exécutez chaque méthode de test séparément pour obtenir un débit représentatif. |
| `CONTEXTINDEX_TEST_EFCORE_DIR` | Une copie de travail de `https://github.com/dotnet/efcore` (les chiffres ont été relevés au commit `f1dcd5a7bea8d821c39f3784fbd95e4e9a81a98c`) : le corpus du contrôle de qualité de récupération (`RetrievalQualityTests`, avec `CONTEXTINDEX_TEST_MODEL_DIR` ; Recall@10 et MRR@10 doivent rester à un point au maximum des valeurs de `TestData/retrieval-eval/baseline.json`) et de la comparaison des modèles. Son indexation prend quelques minutes. |
| `CONTEXTINDEX_TEST_EVAL_REPORT` | Un fichier pour le rapport par requête de l'évaluation de la qualité de récupération. |
| `CONTEXTINDEX_TEST_COMPARE_PRECISION=1` | Compare les précisions des modèles (avec `CONTEXTINDEX_TEST_FP16_MODEL_DIR` pour le modèle fp16). |
| `CONTEXTINDEX_TEST_EMBEDDINGS_ACCELERATION` | Le matériel utilisé par le fournisseur ONNX intégré dans les tests de pertinence : `Auto` (par défaut), `Cpu` ou `DirectML`. |
| `CONTEXTINDEX_MEASURE_SEARCH_QUALITY=1` | Exécute la mesure de la qualité de la recherche. |

### Modèles de chat IA et GPU {#ai-chat-models-and-gpu}

| Variable | Effet |
|---|---|
| `CONTEXTINDEX_TEST_CHAT_MODEL` | Un fichier GGUF (par exemple `qwen2.5-0.5b-instruct-q4_k_m.gguf` du catalogue) : génération locale réelle dans les tests d'intégration et E2E. `CONTEXTINDEX_TEST_CHAT_TRANSCRIPT` écrit la transcription dans un fichier. |
| `CONTEXTINDEX_TEST_REASONING_MODELS_DIR` | Un dossier contenant des modèles de chat du catalogue pour les tests de l'assistant avec de véritables modèles ; `CONTEXTINDEX_TEST_REASONING_MODEL` sélectionne le modèle (par défaut `qwen3-4b-q4km`, `qwen3-1.7b-q8` pour le test de capture d'écran de l'état du GPU). |
| `CONTEXTINDEX_TEST_GPU=1` | Exécute les tests sur un véritable GPU. `CONTEXTINDEX_TEST_GPU_MODE` (`auto` par défaut, ou `off`), `CONTEXTINDEX_TEST_GPU_LAYERS`, `CONTEXTINDEX_TEST_GPU_FORCE=1` et `CONTEXTINDEX_TEST_GPU_RESULTS` (un fichier pour les résultats JSON) permettent de les affiner. |
| `CONTEXTINDEX_TEST_GPU_PLACEMENT=1` | Exécute les tests de placement des modèles ; `CONTEXTINDEX_TEST_SECOND_MODEL` indique le second modèle (par défaut `qwen3-4b-q4km`). |
| `CONTEXTINDEX_TEST_PINNED_MODELS_DIR` | Un dossier contenant les fichiers Qwen3 4B et Gemma 3 4B du catalogue : affectation fixe à un périphérique pour chaque modèle. |
| `CONTEXTINDEX_TEST_PARALLEL_MODELS_DIR` | Un dossier contenant les fichiers Qwen3 1.7B et Gemma 3 4B du catalogue : deux modèles et des chats en parallèle. |
| `CONTEXTINDEX_TEST_VISION_MODELS_DIR` | Un dossier contenant les fichiers Qwen3-VL 2B du catalogue (modèle et projecteur) ; avec `CONTEXTINDEX_TEST_VISION_IMAGE` (un PNG qui montre le nombre 4417) : un vrai modèle lit une image jointe. `CONTEXTINDEX_TEST_VISION_CPU=1` l'exécute sans le GPU. |
| `CONTEXTINDEX_TEST_LOAD_PROGRESS=1` | Les tests de progression du chargement des modèles (`CONTEXTINDEX_TEST_LOAD_PROGRESS_RESULTS` pour les résultats). |

Ces tests ne téléchargent rien : placez vous-même les fichiers des modèles dans ces dossiers (par exemple avec la CLI, [`contextindex models`](../cli/models.md), ou
la page *Modèles d'IA locaux* d'une installation de test).

### Mesures, benchmarks et captures d'écran {#measurements-benchmarks-and-screenshots}

| Variable | Effet |
|---|---|
| `CONTEXTINDEX_BENCHMARK` | Les nombres de projets pour le benchmark multiprojets, par exemple `1,10,30` ; `CONTEXTINDEX_BENCHMARK_STORAGE`, `…_LAYOUT`, `…_DATABASE`, `…_CONNECTOR` et `…_OUT` sélectionnent la configuration et le fichier de rapport. |
| `CONTEXTINDEX_TEST_VECTOR_DB`, `CONTEXTINDEX_TEST_VECTOR_PROJECT` | Mesure de la mémoire des vecteurs sur une base de données de projet SQLite existante. |
| `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS=1` | Exécute les tests de charge des contextes de chargement des plugins (`PluginLoadContextStressTests` : 200 activations et six hôtes de test dans un seul processus) ; `CONTEXTINDEX_STRESS_PLUGIN_CONTEXTS_ROUNDS` modifie le nombre d'activations. |
| `CONTEXTINDEX_OVERHEAD_REPORT` | Un fichier pour le rapport du surcoût de la supervision. |
| `CONTEXTINDEX_PERF_REPORT` | Un fichier pour le rapport de performances de l'explorateur de graphes. |
| `CONTEXTINDEX_API_EXAMPLES` | Un fichier pour les exemples enregistrés de l'API de stockage. |
| `CONTEXTINDEX_E2E_SCREENSHOTS` | Un dossier : exécute les tests de capture d'écran de la suite E2E. `CONTEXTINDEX_GS_SCREENSHOTS` fait de même pour la recherche globale. |
| `CONTEXTINDEX_E2E_HEADED=1` | Affiche le navigateur pendant l'exécution des tests E2E. |
| `CONTEXTINDEX_RECORD_MIGRATION_HISTORY=1` | Enregistre les empreintes des migrations ([Migrations de base de données](./database-migrations.md#the-recorded-migration-history)). |

Les captures d'écran de la documentation ne sont pas des tests : elles proviennent du générateur dans `tools/showcase` ([Documentation et
captures d'écran](./documentation.md)).

## Écrire des tests fiables {#writing-reliable-tests}

- **Isolation.** Chaque test possède ses propres données : un répertoire de données temporaire, sa propre base de données PostgreSQL (`ci_test_<random>`), son propre serveur
  dans la suite E2E. Ne dépendez jamais de l'ordre des tests ni du répertoire de données du développeur. Supprimez ce que vous créez (bases de données, rôles,
  fichiers), même lorsque le test échoue.
- **Aucun délai fixe.** Dans les tests dans le navigateur, attendez à l'aide des assertions Playwright (`Expect(…).ToHaveTextAsync`), jamais avec `Task.Delay`.
  La méthode `GotoAsync` de l'infrastructure E2E attend que Blazor soit interactif (`#ci-interactive[data-interactive=true]`). Dans les tests d'intégration,
  attendez qu'une condition soit remplie, avec un délai d'expiration, plutôt que d'attendre une durée donnée.
- **Sélecteurs.** Privilégiez les sélecteurs de rôle et de libellé (`GetByRole`, `GetByLabel`) avec les textes anglais de l'interface ; ajoutez des attributs `data-testid` aux
  éléments structurels qui n'ont pas de nom accessible.
- **La suite E2E échoue en cas d'erreurs de console inattendues, de requêtes en échec ou d'affichage de la bannière d'erreur Blazor.** Corrigez la cause au lieu de filtrer
  le message.
- **Embeddings déterministes.** Les tests E2E et la plupart des tests d'intégration utilisent des embeddings de test déterministes ; seuls les tests prévus pour le véritable modèle
  nécessitent `CONTEXTINDEX_TEST_MODEL_DIR`.
- **Les limites des assertions de durée** sont généreuses (machines de CI sollicitées) ; les valeurs mesurées doivent être consignées via une variable de rapport, pas dans
  l'assertion.
- **Les tests des analyseurs** vérifient les numéros de ligne exacts et le degré de certitude ; lorsqu'un analyseur change, incrémentez sa `Version` ([Analyseurs et
  langages](./analyzers.md#where-the-code-is)).
- **En cas d'échec, les tests dans le navigateur** enregistrent une capture d'écran de la page entière et une trace Playwright dans
  `tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright-artifacts/` ; ouvrez une trace avec
  `pwsh tests/ContextIndex.E2ETests/bin/<Configuration>/net11.0/playwright.ps1 show-trace <file>.trace.zip`.

## Tests instables {#flaky-tests}

Un test qui échoue parfois sans modification du code révèle un bogue, dans le test ou dans le produit. La politique est la suivante :

1. **Considérez d'abord chaque échec comme réel.** Lisez les détails de l'échec, examinez la capture d'écran et la trace avant de relancer quoi que ce soit.
2. **Relancez le test en échec seul** (`--filter-class` / `--filter-method`). S'il réussit seul et n'échoue qu'avec d'autres tests ou
   sous charge, il est instable : hypothèse sur les délais, état partagé ou attente manquante.
3. **Signalez-le.** La description de la pull request recense les réexécutions des tests instables connus et leur nombre (le modèle le demande sous
   *Vérification*). Ouvrez une issue pour tout nouveau test instable.
4. **Corrigez la cause** (attente manquante, ressource partagée, condition de concurrence dans le produit). N'ajoutez pas de nouvelles tentatives automatiques, de délais fixes plus longs ni d'exclusions
   systématiques ; un test qui ne peut pas être corrigé immédiatement ne peut être ignoré qu'avec un motif explicite indiquant l'issue.
5. Un échec qui se reproduit lorsque le test est exécuté seul est un véritable échec : il bloque la fusion.

## Tests de non-régression de sécurité {#security-regression-tests}

Tests d'intégration dans `tests/ContextIndex.IntegrationTests`, sauf si la suite est précisée :

| Domaine | Classes de tests |
|---|---|
| Comptes locaux, politique de mots de passe, verrouillage, récupération via la CLI | `AuthenticationSecurityTests`, `CentralModeAuthenticationTests`, `CliAccountRecoveryTests` |
| Configuration au premier démarrage | `SetupSecurityTests` |
| Sessions, cookies, CSRF, protection contre la falsification de requêtes | `SessionSecurityTests`, `HttpHardeningTests`, `CentralModeHardeningTests`, `AuthenticationSecurityTests` |
| Autorisation, isolation des projets, nouvelles vérifications des droits d'administration | `ProjectIsolationTests`, `AuthorizationMatrixTests`, `WebSecurityTests`, `LinkAndPathExposureTests`, `Reports/ReportTests`, UnitTests `Security/AccessScopeTests` |
| Clés d'API | `ApiKeySecurityTests`, `WebSecurityTests` |
| Serveur OAuth, OpenID Connect externe | `OAuth/OAuthAuthorizationServerTests`, `OAuth/OAuthDynamicRegistrationTests`, `OAuth/ExternalOidcSignInTests` |
| En-têtes, CSP, HSTS, filtrage des hôtes, en-têtes de transfert | `HttpHardeningTests`, `CentralModeHardeningTests`, `ExplicitAllowedHostsTests`, `SetupSecurityTests`, E2E `ContentSecurityPolicyTests` |
| Limitation du débit, limites des requêtes | `RateLimitingTests`, `AnonymousRateLimitingTests`, `HttpHardeningTests`, `ProjectIsolationTests` |
| Suppression des informations sensibles dans les erreurs | `ErrorSanitizingTests`, UnitTests `Security/SafeErrorsTests` |
| Politique relative aux sources, durcissement de Git, sources en lecture seule, fichiers ouverts | `SourcePolicyTests`, `Git/GitHardeningTests`, `Git/GitSourceTests`, `IndexingRobustnessTests`, `Indexing/IndexingLeaseAndReadOnlyTests`, UnitTests `Security/OpenedFilesTests` |
| Outils MCP en lecture seule | `Mcp/McpHttpProtocolTests`, `Mcp/McpStdioProtocolTests` |
| Plugins | `PluginLoaderTests`, `PluginIntegrityTests`, `Indexing/SecureDefaultsTests` |
| Protection du trousseau de clés, secrets dans les journaux, audit | `DataProtectionKeyTests`, `OAuth/SecretLoggingTests`, `Audit/AuditCoverageTests`, `Audit/ConfigurationAuditTests` |
| Connexions sortantes (modèles, embeddings) | `OutboundConnectionTests`, `Indexing/SecureDefaultsTests` |
| Chat IA : isolation, autorisation, citations, injection de prompt, masquage des informations sensibles, téléchargements, consentement à l'utilisation d'un point de terminaison distant | `Chat/ChatPipelineTests`, `Chat/ChatDownloadTests`, `Chat/ChatRagUnitTests`, `Chat/ChatConcurrencyTests`, `OpenApi/OpenApiDocumentTests`, Web.Tests `ChatUiTests` |
| Chat IA : modes de réponse, attribution, recherche web, mémoire | `Chat/ChatModesTests`, `Chat/ChatWebSearchTests`, `Chat/ChatAttributionTests`, `OutboundConnectionTests` |
| Scripts de rôles PostgreSQL pour Docker | `PostgreSql/DockerInitScriptTests` |
| Fichiers inclus dans les commits (aucune donnée d'exécution, aucun secret ni aucune note d'IA ; le workflow CCA indique la version et l'empreinte de l'accord) | `RepositoryHygieneTests` |

Toute modification de l'un de ces domaines ajoute ou étend un test dans les classes répertoriées.

## Pages connexes {#related-pages}

- [Exécuter depuis Visual Studio : tests](./visual-studio#tests)
- [Migrations de base de données : tester les mises à niveau](./database-migrations.md#testing-upgrades)
- [Contributions et versions](./contributing.md)
- [Localisation](./localization.md) : les tests des ressources
