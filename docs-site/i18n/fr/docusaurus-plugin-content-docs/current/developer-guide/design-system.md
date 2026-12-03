---
title: "Système de conception"
description: "Les éléments constitutifs de l'interface web : feuilles de style, thèmes, tokens, contraste, bibliothèque de composants, recherche globale, actions et libellés, validation, Content-Security-Policy et règles de l'interface."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

L'interface web (`src/ContextIndex.Web`) est une console de développement construite avec du CSS standard et des composants Razor, sans framework
d'interface utilisateur. Cette page décrit ses éléments constitutifs et ses règles. La référence interactive est la page **`/ui-kit`**, réservée aux administrateurs, qui
affiche chaque composant dans le thème en vigueur (le thème clair, ou le thème de plugin choisi dans le sélecteur de thème).

## Fichiers {#files}

| Fichier | Rôle |
|---|---|
| `wwwroot/css/tokens.css` | Tokens de conception (propriétés personnalisées `--ci-*`) du thème clair, l'unique thème de ContextIndex (`:root`, `[data-theme="light"]`) |
| `wwwroot/css/fonts.css` | Règles `@font-face` des polices auto-hébergées dans `wwwroot/fonts` (SIL OFL 1.1, voir [Localisation : polices](./localization.md#fonts)) |
| `wwwroot/css/base.css` | Styles par défaut des éléments, contour de focus, sélection, barres de défilement, animations réduites (les animations se terminent immédiatement, les transitions sont désactivées), lien d'évitement |
| `wwwroot/css/layout.css` | Structure de l'application (barre latérale, panneau coulissant, barre supérieure), conteneur de page, grilles de page, carte de connexion, règles d'impression |
| `wwwroot/css/forms.css` | Champs, libellés, zones de saisie, listes déroulantes, cases à cocher et interrupteurs, boutons radio, groupes de champs, grilles de formulaire |
| `wwwroot/css/utilities.css` | Petits utilitaires de mise en page et de texte (`ci-stack`, `ci-cluster`, `ci-grid`, `ci-mono`, `ci-muted` …) et règle Cytoscape de l'explorateur de graphes |
| `wwwroot/css/tables.css` | [Tableaux adaptatifs](#responsive-tables) : priorités des colonnes (`ci-col-*`), valeurs fusionnées (`ci-merge-*`), valeurs tronquées (`Truncated`) et actions de ligne (`RowActions`), selon la largeur du conteneur du tableau |
| `wwwroot/css/rtl.css` | Ce que les propriétés logiques ne peuvent pas exprimer pour les pages de droite à gauche (voir [Localisation : de droite à gauche](./localization.md#right-to-left-arabic)) |
| `wwwroot/css/motion.css` | Le [catalogue d'animations](#motion) : les quinze animations de chargement, leurs versions à animations réduites et la mise en pause hors écran |
| `wwwroot/js/theme-init.js` | Applique le thème avant le premier rendu (`data-theme`, `data-ci-theme` sur `<html>` : le choix enregistré, le thème de plugin sombre sur un système d'exploitation sombre, sinon le thème clair ; la migration de l'ancien choix sombre), ainsi que `ci-rm` sous `prefers-reduced-motion` |
| `wwwroot/js/motion.js` | Maintient `ci-rm` à jour, met en pause les animations hors écran (`data-offscreen`) ou dans un onglet masqué (`ci-tab-hidden`), y compris SMIL |
| `wwwroot/js/ci.js` | Module ES : thème, presse-papiers, utilitaires pour `<dialog>`, raccourcis clavier, focus itinérant, utilitaires pour les listes de sélection et la palette, déplacement du graphe |
| `wwwroot/js/graph-explorer.js` | L'explorateur de graphes |
| `wwwroot/js/api-docs-csp.js` | Attribue le nonce de la page aux éléments de style créés par la référence de l'API (voir [Content-Security-Policy](#content-security-policy)) |
| `Components/UI/*` | La bibliothèque de composants (espace de noms `ContextIndex.Web.Components.UI`) |
| `*.razor.css` | Styles propres à chaque composant (isolation CSS). Les pages enveloppent leur balisage dans `<div class="ci-page">` pour que `::deep` fonctionne. |

`Components/App.razor` charge `tokens.css`, `fonts.css`, `base.css`, `layout.css`, `forms.css` et `utilities.css` dans cet ordre, puis
les styles isolés regroupés (`ContextIndex.Web.styles.css`) et enfin `rtl.css`.

## Thèmes {#themes}

ContextIndex possède un seul thème qui lui est propre, le **thème clair** (`tokens.css`). Tout autre thème provient d'un plugin
([Extensions](../administration/plugins), type `theme`), par exemple le plugin
[Dark Mode](../plugins/dark-mode.mdx) : ses tokens de couleur remplacent ceux du thème clair sur
`<html data-ci-theme="<plugin id>/<theme id>">` (`/plugin-themes.css`, écrit par l'hôte), et `data-theme` est sa base (`light` ou `dark`).
Ainsi, chaque couleur qui diffère d'un thème à l'autre est un token de couleur, y compris les composantes des tokens composites (`glow-1`,
`glow-2` de `--ci-glow`, `shadow-color` de `--ci-shadow-overlay`).

`App.razor` écrit sur `<html>` les thèmes de plugin proposés à ce moment (`data-ci-themes="<id>=<base> …"`, `data-ci-dark-theme` : le premier
avec une base sombre) et le schéma de couleurs meta (`light`, ou `light dark` avec un thème de plugin sombre). `theme-init.js` applique, avant
le premier rendu : le thème de plugin enregistré (`localStorage` `ci-theme-plugin`, sa base dans `ci-theme`) tant qu'il est proposé ; sinon,
sans choix explicite, le thème de plugin sombre sur un système d'exploitation sombre ; sinon le thème clair, y compris sur un système
d'exploitation sombre (pas de contrôles de formulaire ni de barres de défilement sombres sur des pages claires). Un thème enregistré qui n'est
pas proposé reste enregistré. Le thème sombre des versions précédentes (`ci-theme` `dark` sans thème de plugin) passe au thème de plugin
sombre, ou au thème clair avec un avis unique (`ci-theme-notice`, le composant `ThemeNotice`). Le sélecteur de thème (`ThemeToggle`) liste le
thème clair et les thèmes de plugin et, sans thème de plugin sombre, *Thème sombre*, qui ouvre `DarkModePluginDialog` (l'entrée du plugin
dans le catalogue de plugins pour les administrateurs) ; le bouton des pages de connexion (`StaticThemeToggle`) n'existe qu'avec un thème
de plugin sombre.

Le mouvement réduit (`prefers-reduced-motion`, `ci-rm`) et les couleurs forcées (`forced-colors: active`) s'appliquent dans chaque thème.

## Tokens {#tokens}

| Groupe | Tokens |
|---|---|
| Surfaces | `bg`, `sidebar`, `surface`, `surface-2`, `surface-3`, `inset`, `hover`, `selected` ; bordures `border`, `border-subtle`, `border-strong`, `border-focus` ; `control-border` pour les contrôles de formulaire |
| Texte | `text`, `text-strong`, `text-2`, `text-muted`, `text-dim` |
| Accent | `accent` (bleu-vert), `accent-2` (violet, utilisé avec parcimonie), `on-accent`, variantes atténuées et de bordure, `inverse-*` |
| Marque | `brand-frame`, `brand-lines`, `brand-dot`, `brand-word`, `brand-word-accent` adaptés au thème (variante claire du symbole et du logotype ; un thème sombre définit les couleurs de la variante sombre) et palette fixe `brand-mint`, `brand-paper`, `brand-violet`, `brand-teal`, `brand-ink`, `brand-violet-deep`. Seuls les composants de marque les utilisent. |
| Statut | `success`, `info`, `warning`, `error`, chacun avec `-text`, `-soft` et `-border` |
| Code et preuves | `code-bg`, `code-text`, `line-number`, `line-highlight`, `evidence-line`, `mark-*` |
| Graphiques | `chart-1` … `chart-4`, `chart-error`, `chart-grid`, `chart-axis` |
| Typographie | `font-ui` (Inter), `font-mono` (JetBrains Mono), `font-display` (Space Grotesk) ; tailles `text-xs` … `text-xl` |
| Effets | `grid-line`, `glow-1` et `glow-2` (les couleurs de `glow`), `hero-bg`, `hero-border`, `scrim`, `shadow-color` (de `shadow-overlay`), `scrollbar` |
| Espacement, rayon, animation | `space-1` … `space-8`, `radius-sm` … `radius-xl`, `radius-pill`, `duration`, `ease` ; `motion-shine` (le reflet du squelette de chargement, adapté au thème) et `motion-glow` (l'intensité de la lueur de l'aura des tâches longues) |
| Mise en page | `sidebar-w`, `sidebar-w-collapsed`, `topbar-h`, `content-max`, `control-h` (`-sm`, `-lg`) |

Utilisez des tokens, jamais des couleurs littérales, dans les styles des composants.

### Contraste (WCAG 2.2 AA) {#contrast}

Chaque token de texte est vérifié sur chaque token de surface (4.5:1), et les éléments non textuels (bordures des contrôles, contour de focus, indicateurs de statut et repères des
graphiques) sur les surfaces qui les portent (3:1) : 122 paires, aucun échec. Les valeurs les plus basses :

| Thème | Texte (au moins 4.5) | Éléments non textuels (au moins 3) |
|---|---|---|
| Clair | `text-dim` / `line-number` sur `surface-3` : 4.77 | `chart-1` sur `surface` : 3.30 |

Lorsqu'un token change, vérifiez à nouveau les paires. Un thème de plugin est vérifié par son plugin (le plugin Dark Mode vérifie les mêmes
paires).

## Marque {#brand}

Le symbole, les compositions du logo et les icônes se trouvent dans `docs/brand` (son `README.md` constitue le guide de marque : fichiers, couleurs, logotype, zone de protection et
tailles minimales). Utilisez les fichiers tels quels ; ne les redessinez pas, ne changez pas leurs couleurs ni leurs proportions. Dans l'interface, les couleurs de marque correspondent aux
tokens `--ci-brand-*` : le symbole utilise donc la variante claire dans le thème clair et la variante sombre dans un thème de plugin sombre. Le
logotype est en
Space Grotesk SemiBold, toujours en caractères latins, y compris sur les pages en arabe.

Les images matricielles servies par l'application web (`favicon.ico`, `favicon-*.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`,
`site.webmanifest` dans `wwwroot`) sont générées à partir de `favicon.svg` et `app-icon.svg` : lorsqu'une source change, générez-les à nouveau à leurs
dimensions exactes en pixels. Le site de documentation utilise des copies des compositions du logo dans `docs-site/static/img/brand`.

## Composants {#components}

| Groupe | Composants |
|---|---|
| Structure | `AppShell`, `SideNav` (`NavCatalog`), `TopBar` (avec `GlobalSearch`), `Breadcrumbs` (`ShellState`), `ProjectSwitcher`, `UserMenu` (`HasNews` : un point sur l'avatar et *Nouveau* à côté de *Notes de version* après une mise à niveau), `ThemeToggle`, `StaticThemeToggle`, `LanguageSwitch`, `MadeInSwitzerland` ; `WhatsNewNotice` (`Components/Shared`, l'avis unique « ContextIndex a été mis à jour » au-dessus des notifications temporaires) |
| Marque | `BrandMark` (variantes `Auto`, `Dark`, `Light`, `Mono` via `BrandTheme`), `BrandWordmark`, `BrandLogo` (la composition horizontale du logo), `AssistantMark` (le symbole de l'assistant IA : le symbole de marque avec une étincelle à la place du point ; `Simplified` pour 20 px et moins, `Active` fait pulser l'étincelle, sauf lorsque les animations sont réduites ; l'icône au trait `Icons.Assistant` pour la navigation) |
| Primitives | `Button`, `Icon` (`Icons`), `Badge`, `StatusChip`, `CertaintyBadge`, `Callout`, `Kbd`, `Avatar`, `Card`, `Section`, `PageHeader`, `StatTile`, `ProgressBar` (jauges : utilisation, qualité, mémoire), `Tooltip`, `InfoHint` (un bouton (i) avec une fenêtre contextuelle : les raisons et explications qui seraient sinon un paragraphe par ligne), `Disclosure` (une section fermée jusqu'à ce qu'on la demande : détails d'une carte, « Afficher tous les appareils »), `Highlight` |
| Animations | `IndexScan`, `FrameSweep`, `Breathe`, `Orbit`, `SparkMorph`, `Assemble`, `ThinkingShimmer`, `SourcesFlyIn`, `Constellation`, `StreamCaret` (`StreamText`), `Skeleton`, `TypingIndicator`, `ModelWarmupMeter`, `LogoProgress`, `AuraBorder` - voir [Animations](#motion) |
| Saisie | `TextField`, `NumberField`, `Select`/`SelectOption`, `Checkbox` (également comme interrupteur), `RadioCards`, `SegmentedControl`, `TabBar`, `Tabs`/`TabPanel`, `FilterChip`, `SearchField`, `PathInput` |
| Données | `DataTable` avec `SortHeader` et `Pagination` (10/25/50), `RowActions`/`RowAction` et `Truncated` ([tableaux adaptatifs](#responsive-tables)), `BarChart`, `LineChart` (`ChartSeries`, `ChartPoint`), `StackedBar` (`StackSegment`), `Sparkline`, `ActivityList` |
| Code et preuves | `CodeBlock`, `CopyButton`, `SourceRef`, `SearchResultCard`, `EvidencePanel`, `TokenBudgetMeter`, `Stepper` |
| Graphe | `DependencyGraph` : boutons de nœuds sur des arêtes SVG, styles de certitude (vérifié, documenté, déduit, inconnu), zoom, ajustement et déplacement, affichage de remplacement sous forme de liste en dessous de 720 px |
| Superpositions et retours | `Dialog` (`<dialog>` natif ; tailles `Small`, `Medium`, `Large` et `Wide`, une boîte de dialogue maître-détail qui occupe presque toute la fenêtre et dont les volets défilent indépendamment, en plein écran en dessous de 900 px), `ConfirmService` avec `ConfirmHost`, `ToastService` avec `ToastHost`, `Drawer`, `Menu`/`MenuItem` |
| Validation | `ErrorSummary` (`ValidationIssue`, `ValidationField`), `Section ErrorCount`, `Stepper Invalid`, `Error` de champ avec `Id` |
| Chat IA (`Components/Shared/Chat`) | `ChatAnswer`, `ChatSources`, `ChatOptionRow`, `ChatUsageView`, `ChatMemoryEditor`, `DownloadRow`, `ModelCapabilityBadges`, `ChatThinkToggle`, `ChatThinkHint`, `ChatModelChip`, `ChatModelPicker` (une liste de sélection ARIA avec flèches, Début/Fin, recherche par saisie et `aria-activedescendant`, un panneau inférieur en dessous de 720 px), `ModelCapabilityIcons`, `HfHitCard`, `HfDetailsPane` |
| États | `EmptyState`, `ErrorState`, `AccessDenied`, `StaleIndexNotice`, `DegradedModeNotice` |
| Données en direct | `PageVisibility` (l'API Page Visibility via `ci.visibility`) et `Poller` (actualisation périodique qui se met en pause lorsque l'onglet est masqué et s'exécute une fois lorsqu'il redevient visible) |

N'ouvrez jamais une boîte de dialogue par-dessus une autre : affichez l'étape suivante à l'intérieur.

### Graphiques {#charts}

- `LineChart` trace jusqu'à quatre séries temporelles en SVG standard : couleurs de graphique 1-4 et motifs de tirets distincts (jamais la couleur seule), une
  ligne de seuil facultative, une légende avec les dernières valeurs, `role="img"` avec un résumé (minimum, moyenne, maximum et dernière valeur
  par série) et un tableau de données masqué visuellement (au plus 48 lignes régulièrement espacées, incluant toujours le dernier échantillon). Les échantillons espacés
  de plus de `MaxGap` ne sont pas reliés : les données manquantes apparaissent donc sous forme d'interruption. `Fill` colore la zone sous chaque courbe, `Stacked` trace chaque
  série au-dessus des précédentes, et `ShowTable` affiche les données dans un tableau visible et défilable à la place du tracé. `Resolution`
  indique ce que représente un point (« Moyennes horaires »). Les colonnes de survol (60 par graphique) affichent les valeurs de leur tranche de temps, avec le minimum, le maximum
  et le 95e percentile lorsque `ChartPoint` les contient ; les séries de plus de 1 200 points sont réduites par colonne de pixels (les premier, plus bas, plus haut
  et dernier points sont conservés).
- Les tableaux masqués des graphiques se trouvent dans un conteneur `visually-hidden` : les tableaux ignorent la largeur et le débordement et élargiraient sinon la page sur
  les téléphones.
- `StackedBar` représente les parties d'un tout sur une seule barre, avec une légende qui reprend chaque partie sous forme de texte (les tons 2 et 4 sont hachurés).
- `TimeRangePicker` (`Components/Shared`) est le filtre temporel de chaque page de supervision : périodes prédéfinies de 1 heure à 1 an (les périodes supérieures
  à `MaxDays`, la rétention des données de la page, sont désactivées avec la raison comme titre ; éventuellement *Direct*) et *Personnalisé*
  avec deux champs `datetime-local` limités à la période de rétention. Les pages conservent `TimeRangeSelection` dans les paramètres de requête de l'URL et naviguent avec
  `replace: true`.

Les composants de supervision se trouvent dans `Components/Shared` : `SystemIndicator` et `NotificationBell` (barre supérieure), `RequestAnalyticsView`,
les panneaux du Moniteur système dans `Components/Shared/SystemMonitor` et les utilitaires de mise en forme `MonitoringUi`.

## Recherche globale {#global-search}

Le champ de la barre supérieure (`Components/Shared/GlobalSearch`) recherche tout ce que l'utilisateur connecté est autorisé à voir. Ctrl+K ou ⌘K (ou `/` sur les
pages sans champ de recherche propre) lui donne le focus.

- **Modèle d'interaction.** Une zone de liste modifiable ARIA (`role="combobox"`, `aria-expanded`, `aria-controls`, `aria-autocomplete="list"`,
  `aria-activedescendant`) avec une liste de sélection composée de sections `role="group"` et de lignes `role="option"`. Le focus reste dans le champ : ↑ et ↓
  déplacent l'option active (en boucle), Entrée l'ouvre, Tab et Maj+Tab passent à la première option du groupe suivant ou précédent, Échap
  ferme la liste (ou revient d'un seul groupe à tous les résultats). Entrée sans option active, ainsi que la dernière option *Voir tous les résultats pour
  « … »*, ouvrent la page de recherche avec la requête. Une région dynamique non interruptive annonce le nombre de résultats une fois que tous les groupes ont répondu.
  `ci.js` (`ci.palette`) empêche les actions par défaut du navigateur pour ces touches, ferme la liste lors d'un clic ou d'un déplacement du focus à l'extérieur, fait défiler
  l'option active dans la zone visible et enregistre les recherches récentes et les éléments ouverts par utilisateur dans `localStorage` (`ci-gs-recent:<user>`, six de chaque).
- **Groupes** (`ContextIndex.Web.QuickSearch`), chacun soumis aux mêmes autorisations que la page qu'il ouvre : *Pages et paramètres* (libellés recherchés dans la langue de
  l'interface et en anglais ; entrées d'administration réservées aux administrateurs), *Actions*, *Projets*, *Code et documentation* (recherche par mots-clés
  dans les projets accessibles en lecture), *Entités et symboles*, *Conversations du chat* (celles de l'utilisateur, par titre et questions, jamais par réponses),
  *Journaux* (entrées du journal d'indexation des projets accessibles en lecture : diagnostics des 5 000 entrées les plus récentes et erreurs des 500
  exécutions les plus récentes, par message, fichier, étape ou composant ; chemins du serveur masqués et non recherchables pour les projets que l'utilisateur ne peut pas gérer ; une
  entrée ouvre le journal de son exécution filtré sur son fichier), *Clés d'API*, *Modèles* (administrateurs : tous les modèles de chat et d'embedding installés ;
  autres utilisateurs connectés : uniquement les modèles de chat qu'ils peuvent choisir dans le chat, par nom d'affichage, lorsque le chat est activé), et pour les
  administrateurs *Plugins* (uniquement les plugins en vigueur provenant d'un paquet approuvé et inchangé), *Utilisateurs*, *Clients OAuth* et *Journal d'audit* (les
  5 000 entrées les plus récentes). Toutes les règles sont vérifiées par `QuickSearchService` sur le serveur, et non par le composant. Au plus cinq éléments
  par groupe ; *Tout afficher dans …* affiche un seul groupe avec jusqu'à 25 éléments.
- **Performances.** Les pages, paramètres et actions sont recherchés immédiatement en mémoire. Après une pause de 150 ms, les groupes qui interrogent la base de données s'exécutent en dehors du
  circuit (`CircuitWork`) et apparaissent à mesure qu'ils répondent ; chaque frappe annule la requête précédente. `QuickSearchPerformanceTests`
  mesure chaque groupe.
- **Mise en page.** Les résultats s'ouvrent sous le champ, sur une largeur d'au moins 600 px ; en dessous de 720 px, le champ et les résultats deviennent un panneau en plein
  écran. Les titres suivent le sens de leur texte (`dir="auto"`) ; les chemins et les lignes de code restent de gauche à droite en arabe. Les correspondances sont signalées
  par `Highlight`.

## Animations {#motion}

Quinze animations, chacune avec **une seule signification fixe** : une même chose s'anime toujours de la même manière, et rien d'autre ne bouge. Elles sont construites à partir de
la géométrie réelle du symbole (`docs/brand/README.md` dans le dépôt : la grille de 64 unités, la géométrie simplifiée du favicon à 32 px et moins) et des tokens,
en CSS et SVG standard (SMIL uniquement pour `Orbit` et `SparkMorph`), dans `wwwroot/css/motion.css`, et sont utilisées uniquement via leurs composants
(`Components/UI`). La page d'administration `/ui-kit` les présente toutes, animées et en version réduite, dans le thème en vigueur.

| # | Composant | Signification | Emplacement |
|---|---|---|---|
| A1 | `IndexScan` | Chargement générique : les lignes de l'index se dessinent | Chargement des pages et des sections (`Block`), premier chargement après la connexion (`Routes` *Autorisation en cours*), lignes supplémentaires d'un document, vérification d'un téléchargement |
| A2 | `FrameSweep` | Bouton occupé / courte attente dans le flux | `Button Loading` (monochrome, dans la couleur du bouton ; également pour l'envoi du journal par e-mail, les exports et les méthodes de connexion), bouton d'envoi des pages statiques du compte après une soumission (connexion, second facteur, lien de connexion, récupération, configuration : `js/motion.js` copie le `#ci-busy-mark` de la mise en page), vérifications de chemin, *Recherche en cours* de la recherche globale, file d'attente du chat, chargement du modèle et recherches d'outils, la boîte de dialogue de reconnexion |
| A3 | `Breathe` | En direct / sain | Vue en direct du Moniteur système, suivi en direct des Journaux, *Export en cours* dans Observabilité, projet en mode surveillance (*Surveillance des modifications*), point de terminaison MCP distant (*À l'écoute des clients MCP*) |
| A4 | `Orbit` | Activité en arrière-plan | `StatusChip Running` (exécutions d'indexation, y compris planifiées ; instances de modèles en cours de chargement) |
| A5 | `SparkMorph` | Début d'une réponse | Avatar de la réponse en cours de rédaction : le point de la marque se transforme en étincelle de l'assistant, puis pulse |
| A6 | `Assemble` | Démarrage de l'application | Configuration au premier démarrage pendant que le serveur redémarre avec la base de données choisie |
| B1 | `ThinkingShimmer` | Le modèle raisonne | Phase *Réflexion* du chat et panneau de raisonnement ouvert ; étape actuelle du chargement d'un modèle |
| B2 | `SourcesFlyIn` | Récupération | Phases de recherche du chat (*Recherche dans les sources indexées*, *Recherche sur le web*, *Lecture de n sources*) : une carte par source récupérée, animation jouée une seule fois |
| B3 | `Constellation` | Calcul d'un graphe | Recherche dans l'Explorateur de connaissances, analyse d'impact, trace, impact et diagramme d'une entité, explorateur de graphes |
| B4 | `StreamCaret` + `StreamText` | Diffusion en continu | Réponse en cours de rédaction : un curseur lumineux, et les mots ajoutés depuis la dernière mise à jour apparaissent en fondu |
| B5 | `Skeleton` | Chargement des données | Tableaux (`DataTable`), rapports, pages d'analyse et de supervision, utilisation et statistiques, journal d'audit |
| B6 | `TypingIndicator` | Le modèle écrit | Ligne de phase du chat avant les premiers mots, liste des conversations (*Réponse en cours…*), pastille du modèle sous la zone de saisie, étape actuelle d'un chargement |
| B7 | `ModelWarmupMeter` | Chargement d'un modèle local | Réponse en attente et carte du modèle (ligne compacte) : une cellule par couche, GPU ou CPU, selon le placement réel du chargement |
| B8 | `LogoProgress` | Progression déterminée | Téléchargements de modèles et de mises à jour, téléversements de plugins, exécutions d'indexation, embeddings, chargement d'un modèle jusqu'à ce que son placement soit connu |
| B9 | `AuraBorder` | Tâche longue | Réponse qui utilise des outils de projet, après 8 s ; une seule à la fois (la plus coûteuse) |

- **Des mots, jamais une animation seule.** Les états de chargement sont des régions de statut accompagnées de leur texte (visible ou destiné aux lecteurs d'écran : `IndexScan`,
  `Constellation`, `Assemble`, `Skeleton`, la ligne de statut de `SourcesFlyIn`) ; la progression utilise `role="progressbar"` avec `aria-valuenow` et un
  `aria-valuetext` reprenant les mêmes mots (`LogoProgress`, `ModelWarmupMeter`) ; `ThinkingShimmer` est du véritable texte ; les symboles eux-mêmes sont
  `aria-hidden`. Un `Button` occupé conserve `aria-busy` et `disabled` ; une réponse diffusée en continu conserve `aria-busy`. Les cellules CPU de la jauge de préchauffage
  sont hachurées et la légende nomme les deux périphériques.
- **Animations réduites.** Sous `prefers-reduced-motion` (`html.ci-rm`, défini avant le premier rendu) et à l'intérieur de tout `.is-reduced` (chaque
  composant possède `Reduced`) : A1 une lente vague de luminosité, A2 le symbole statique, A3 le point s'atténue puis retrouve sa luminosité, A4 le point reste à sa place, A5 et A6
  le symbole terminé, B1 du texte simple, B2 les cartes apparaissent simplement, B3 le graphe entièrement dessiné, B4 un curseur immobile, B5 et B6 des lignes immobiles, B7 aucun
  flash, B8 aucun lissage (la progression continue de se mettre à jour), B9 un anneau immobile sans lueur. Sans scripts, `base.css` arrête toutes les animations lorsque
  la requête média s'applique (les animations se terminent immédiatement et les transitions sont désactivées : `transition-duration: 0s`, et non une durée très courte,
  afin qu'un changement de style apparaisse dans la même image).
- **Performances.** Transformation et opacité lorsque l'effet le permet (le reflet, les cartes, le point) ; les animations de trait redessinent quelques tracés
  SVG ; B9 redessine un anneau et une lueur floue à chaque image et se limite à une seule tâche longue. Aucune animation ne modifie la mise en page (l'aura est dessinée
  à l'extérieur de la boîte de contenu, la ligne de la carte du modèle conserve sa hauteur). `js/motion.js` signale les racines `.ci-motion` hors écran (IntersectionObserver)
  et l'onglet masqué : leurs animations CSS et leurs chronologies SMIL sont mises en pause. Les parties répétitives d'une même animation partagent une seule période (avec des
  délais décalés dans cette même période), ce qui les empêche de se désynchroniser ; la progression suit les valeurs réelles, jamais une boucle de démonstration.
- **De droite à gauche.** Les symboles ne sont jamais inversés ; le scintillement et le reflet du squelette de chargement suivent le sens de lecture, la constellation est
  inversée, les plages de lignes sources restent de gauche à droite.
- **Marque.** L'animation de certaines parties du symbole est une exception admise uniquement pour les états de chargement (`docs/brand/README.md`, « Animations de chargement ») ;
  le logo statique ne s'anime jamais.

## Actions et libellés {#actions-and-labels}

Les actions et les informations ne doivent jamais se ressembler :

- **Les actions sont des boutons.** Tout élément qui effectue une action (enregistre, définit une valeur par défaut, ouvre un panneau, déclenche une navigation en tant qu'appel à l'action) est un
  `Button` (avec `Href` lorsqu'il déclenche une navigation). `Variant` définit son importance : primary pour l'action principale, secondary pour les actions courantes,
  ghost pour les actions peu mises en avant, danger pour les actions destructrices. Les boutons à bascule définissent `Pressed` (`aria-pressed`, avec une coche ou une
  icône modifiée à l'état activé, jamais la couleur seule).
- **Les informations sont des badges.** `Badge` et `StatusChip` ne sont jamais interactifs : aucun gestionnaire de clic, aucun lien, aucun arrêt dans l'ordre de tabulation. Ils indiquent l'état
  à côté des actions qui le modifient (le modèle par défaut affiche un badge « Par défaut », chaque autre modèle un bouton « Définir par défaut »). À côté des
  boutons, les badges utilisent les variantes atténuées ou à contour.
- **Les pastilles de filtre servent uniquement à filtrer.** `FilterChip` est soit une bascule de filtre (`Pressed`), soit un filtre appliqué avec un bouton de retrait
  (`OnRemove`) ; une pastille sans l'un ni l'autre lève une exception. Ne donnez pas aux liens ou aux boutons l'apparence de pastilles ou d'étiquettes.
- Les libellés d'origine des paragraphes du chat IA (`.ci-origin`) sont des informations et ne peuvent jamais recevoir le focus ; les marqueurs de citation dans le texte (`P1`,
  `W1`) sont les liens.

## Validation {#validation}

Chaque problème de validation est signalé à l'endroit où il se trouve, et rien ne repose uniquement sur la couleur :

- **Champ :** `TextField`, `NumberField`, `Select` et `PathInput` acceptent `Error` (ou un `State` d'erreur) : bordure d'erreur, message sous le
  champ avec une icône, `aria-invalid="true"` et `aria-describedby` pointant vers le message. Attribuez aux champs validés un `Id` stable.
- **Section :** `Section ErrorCount="n"` affiche la bordure d'erreur et un repère sur le bord de début (à droite en arabe) et ajoute le libellé « n
  problèmes » au titre (voir [Localisation : nombres et pluriels](./localization.md#counts-and-plurals)).
- **Assistant :** `Stepper Invalid` signale les étapes présentant des problèmes (« ! » et « À vérifier » à la place de la coche).
- **Récapitulatif :** `ErrorSummary Issues=… Attempt=…` est un encadré d'alerte qui présente chaque problème sous la forme d'un bouton « Libellé : message » qui fait défiler la page jusqu'au
  champ et lui donne le focus (`ci.form.focusField`). Lorsque `Attempt` change (après l'échec d'une soumission), le champ du premier problème reçoit le
  focus une seule fois.
- Les **pages** dérivées de `AppComponentBase` disposent de `ValidationAttempt`, de `IssuesFor(new ValidationField(key, label, id), …)` (qui transforme les
  clés de validation du service en entrées du récapitulatif dans l'ordre du formulaire), de `IssuesOnlyFor` et de `ErrorCountFor(keys)`.
- **Les boutons de soumission restent activés.** Lors de la soumission, le formulaire indique les éléments manquants, les signale
  et y déplace le focus, au lieu de désactiver le bouton en affichant la raison ailleurs. Les valeurs obligatoires sont signalées après la première tentative ; les valeurs invalides, pendant la saisie.
- Couleurs : `error` pour les bordures et les repères (contraste non textuel 3:1 : 8.3 en thème sombre, 4.7 en thème clair sur `surface`), `error-text` pour les messages (9.4 en thème sombre, 5.9
  en thème clair sur `error-soft`).

## Reconnexion {#reconnection}

Quand la connexion en direct avec le serveur (le circuit Blazor) est interrompue, `Components/Layout/ReconnectModal.razor` affiche une
boîte de dialogue modale à la place de celle du framework, qui ignorait le thème (une boîte blanche avec le texte clair du thème
sombre).

- **Fonctionne sans le serveur.** `App.razor` la rend de façon statique dans chaque page, hors de l'arbre interactif : les textes de
  tous les états sont dans le balisage dans la langue de l'interface, le compte à rebours sous la forme d'un modèle par catégorie de
  pluriel (`data-retrying`), et les couleurs sont des jetons du thème. Elle suit donc `data-theme`, y compris après un changement de
  thème pendant que le serveur est injoignable.
- **États.** `wwwroot/js/reconnect.js` suit les événements `components-reconnect-state-changed` de `blazor.web.js` : reconnexion (A2
  `FrameSweep`), compte à rebours jusqu'à la tentative suivante (les règles de pluriel de `PluralRules`, reproduites dans le script),
  *Serveur indisponible* avec **Réessayer** et **Recharger la page** quand le framework abandonne, *Session suspendue* avec
  **Reprendre** ; un circuit que le serveur ne connaît plus recharge la page.
- **Accessibilité.** Un `<dialog>` natif ouvert avec `showModal()` (la page derrière est inerte), nommé par son titre et décrit par son
  message. Chaque état est annoncé une fois dans une zone dynamique polie (pas le compte à rebours), le focus passe à l'action
  principale, Échap ne la ferme pas tant que la connexion manque, et les propriétés logiques la mettent en miroir en arabe.
- **Tests.** `ReconnectModalTests` (bUnit : les textes dans les neuf langues, les formes du compte à rebours comparées au formatage
  des pluriels du serveur) et `ReconnectDialogTests` (E2E : le navigateur refuse les connexions du circuit ; contraste dans le thème
  clair, anglais et arabe, l'état d'échec et le rétablissement).

## Content-Security-Policy {#content-security-policy}

Chaque page de l'application est servie avec une Content-Security-Policy et un nonce propre à chaque réponse
(`src/ContextIndex.Web/Security/ContentSecurityPolicy.cs`) :

```text
default-src 'self'; script-src 'self' 'nonce-…';
style-src 'self' 'unsafe-inline'; style-src-elem 'self' 'nonce-…'; style-src-attr 'unsafe-inline';
img-src 'self' data:; font-src 'self' data:; connect-src 'self' ws://<host> wss://<host>; frame-ancestors 'none'; base-uri 'self';
form-action 'self' <form targets>; object-src 'none'
```

Conséquences pour les composants :

- **Scripts** : fichiers sous `wwwroot/js`, ou scripts intégrés portant le nonce (`ContentSecurityPolicy.Nonce(HttpContext)`) : c'est le cas de la
  table d'importation de Blazor, de la page de référence de l'API et de la page de configuration. Les scripts ne disposent pas de `'unsafe-inline'` ; tout autre script intégré ou
  attribut de gestionnaire d'événement est bloqué.
- **Éléments de style** : feuilles de style de cette origine, éléments `<style>` intégrés **avec le nonce**, et rien d'autre. La boîte de dialogue de reconnexion est celle de l'application ([Reconnexion](#reconnection)) :
  Blazor n'insère donc jamais la feuille de style intégrée de sa boîte de dialogue par défaut. La référence de l'API (Scalar) transmet le nonce aux éléments de style
  qu'elle crée au moyen de `<meta property="csp-nonce">` et de `js/api-docs-csp.js`. Les éléments `<style>` injectés sans
  nonce sont bloqués.
- Les **attributs de style** restent autorisés (`style-src-attr 'unsafe-inline'`) : les composants définissent des largeurs, hauteurs, couleurs et positions dynamiques
  (barres de progression, jauges, graphiques, explorateur de graphes) avec `style="…"`. Le balisage fourni par les utilisateurs ou les documents est assaini avant
  son rendu (aucun attribut de style ; `SafeMarkdown`, `ChatMarkdown`).
- `style-src 'self' 'unsafe-inline'` sert uniquement de solution de repli pour les navigateurs sans `style-src-elem` ni `style-src-attr` (Chromium avant
  75, Firefox avant 108, Safari avant 15.4).
- `form-action` répertorie également l'autorité OIDC et l'origine de redirection d'un client OAuth lorsque c'est nécessaire ; `connect-src` autorise le
  WebSocket du circuit sur l'hôte de la requête.

Les rapports HTML ont leurs propres politiques, plus strictes : le rapport de synthèse (`ReportService.HtmlContentSecurityPolicy`) et le rapport de diagnostics
(`DiagnosticsHtmlReport.ContentSecurityPolicy`) autorisent uniquement leur propre feuille de style au moyen de son empreinte
(`ContentSecurityPolicyHash.Sha256`, calculée sur le texte avec des fins de ligne LF), `img-src data:` et rien d'autre, et sont servis
avec `sandbox` (aucun script, aucun accès de même origine).

## Règles {#rules}

- **Uniquement des données réelles.** Les composants n'affichent jamais de valeurs d'exemple ; les fonctionnalités dont le backend ne dispose pas sont masquées ou désactivées avec une
  explication.
- **Jamais la couleur seule.** Les statuts, les niveaux de certitude et la validation utilisent une icône et du texte en plus de la couleur.
- **Clavier.** Chaque action est accessible au clavier ; les widgets composites (commandes segmentées, onglets, menus) déplacent le focus avec les
  touches fléchées ; Ctrl/⌘+K ouvre la recherche globale, `/` donne le focus au champ de recherche propre à la page (ou, à défaut, à la recherche globale) ; les boîtes de dialogue retiennent le focus
  et le restituent à leur fermeture.
- **Noms.** Les boutons composés uniquement d'une icône exigent `AriaLabel` (sinon, le composant lève une exception) ; les boutons de copie précisent ce qu'ils copient.
- **Régions dynamiques.** Les notifications éphémères utilisent une région de statut polie (pour les erreurs : une région d'alerte assertive, conservée jusqu'à sa fermeture) ; les opérations longues affichent
  une progression déterminée lorsqu'elle est mesurable (`LogoProgress`), et les états de chargement décrivent leur animation avec des mots ([Mouvement](#motion)).
- **Titres de page.** Une page définit le titre de son onglet avec `<BrandedPageTitle>…</BrandedPageTitle>`, jamais directement avec
  `PageTitle` : le composant ajoute `· ContextIndex`, ou le nom de produit d'un plugin d'image de marque (marque blanche). Un test échoue
  pour tout autre `PageTitle`.
- **Secrets et chemins.** Les secrets sont affichés une seule fois (lors de la création d'une clé d'API), puis jamais plus ; les chemins du serveur sont affichés uniquement aux administrateurs.
- **Localisation.** Tout le texte provient des fichiers de ressources ; le test d'exhaustivité échoue si le balisage contient de l'anglais codé en dur (voir
  [Localisation](./localization.md)).
- **De droite à gauche.** Utilisez uniquement des propriétés logiques ; les icônes directionnelles s'inversent automatiquement ; le code, les chemins, les identifiants et les nombres des tableaux restent
  de gauche à droite (voir [Localisation : de droite à gauche](./localization.md#right-to-left-arabic)).
- **Adaptation aux écrans.** La barre latérale devient un panneau escamotable en dessous de 1024 px ; les pages ne doivent pas défiler horizontalement à 390 px. Les tableaux tiennent dans le conteneur où ils
  se trouvent à partir de 1200 px ([tableaux adaptatifs](#responsive-tables)) ; le défilement à l'intérieur de la région propre au tableau est le dernier recours sur
  téléphone.
- **Pages sans marges.** Une page dont la racine porte `ci-page-fullbleed` (le chat IA) remplit la zone de contenu sous la barre supérieure sans
  marge intérieure et défile dans ses propres régions ; attribuez `position: relative` aux conteneurs de défilement pour que les textes visuellement masqués restent à
  l'intérieur.

## Tableaux adaptatifs {#responsive-tables}

Un `DataTable` s'adapte au conteneur dans lequel il se trouve : sa région de défilement est un conteneur de taille (`css/tables.css`), de sorte que les colonnes, les valeurs longues et les actions
des lignes s'adaptent à la largeur du conteneur du tableau, et non à celle de la fenêtre : le même tableau tient dans une section pleine largeur à 1200 px, une carte occupant la moitié de la largeur
à 1440 px et sur un téléphone. `ResponsiveTableTests` (E2E) vérifie chaque page contenant des tableaux à 1200 et 1440 px.

- **Priorité des colonnes.** Marquez les colonnes moins importantes dans l'en-tête et dans la cellule de la ligne avec `ci-col-{tier}` : la colonne n'est affichée
  que si le conteneur atteint au moins la largeur correspondante : `sm` 480 px, `md` 640 px, `lg` 860 px (un tableau pleine largeur à 1200 px), `xl` 1060 px (un
  tableau pleine largeur à 1440 px), `xxl` 1240 px. Les colonnes non marquées restent toujours affichées.
- **Valeurs fusionnées.** `ci-merge-{tier}` affiche un élément uniquement lorsque les colonnes `ci-col-{tier}` sont masquées, de sorte que la valeur d'une colonne masquée
  se déplace sous une autre (`<div class="ci-cell-sub ci-merge-lg">…</div>`) au lieu de disparaître.
- **Valeurs longues.** `<Truncated Text="…" />` conserve une valeur sur une seule ligne, la tronque avec des points de suspension et affiche le texte complet dans une
  infobulle ; la colonne se rétrécit avant que le tableau ne s'élargisse. Les en-têtes passent à la ligne entre les mots lorsque la colonne est comprimée.
- **Actions des lignes.** `<RowActions>` avec `<RowAction Icon Label AriaLabel OnClick|Href />` : boutons dans la ligne, uniquement leurs icônes en dessous de
  `LabelsFrom` (le libellé reste le nom accessible et devient l'infobulle ; `Labels="false"` : toujours des icônes), un seul menu *Actions*
  en dessous de `MenuBelow`. Les attributs supplémentaires (`data-testid`) s'appliquent uniquement au bouton dans la ligne.
- **MinWidth.** `DataTable MinWidth` est la solution de repli pour les téléphones (le tableau défile dans sa région en dessous de cette largeur), et non la largeur sur ordinateur :
  gardez une valeur faible (320 px) et laissez les priorités adapter le tableau.

## Tests {#tests}

- bUnit (`tests/ContextIndex.Web.Tests`) : comportement des composants (`UiComponentTests`, `SharedComponentTests`, le catalogue des mouvements dans
  `MotionComponentTests`), validation des formulaires
  (`FormValidationUiTests`), pages, recherche globale (`GlobalSearchUiTests`), localisation.
- Playwright (`tests/ContextIndex.E2ETests`) : localisateurs par rôle et par libellé, et attributs `data-testid` ; `MotionTests` consigne
  l'animation affichée par chaque état (l'attribut `data-motion` de chaque composant) et vérifie les versions réduites ainsi que la mise en pause hors écran ;
  `ResponsiveAndAccessibilityTests`
  vérifie l'absence de débordement horizontal dans une fenêtre d'affichage de 390 px et effectue des contrôles structurels d'accessibilité (noms, libellés, repères, références ARIA,
  identifiants en double) sur les pages principales ; `ContentSecurityPolicyTests` vérifie la politique dans un navigateur réel.

## Les sections de la page des composants {#ui-kit-sections}

La page `/ui-kit` (administrateurs) est divisée en ces sections : <span class="ci-ui" data-key="KitButtons">Boutons et identité</span>, <span class="ci-ui" data-key="KitInputs">Champs de saisie</span>, <span class="ci-ui" data-key="KitStatus">Statut, certitude et badges</span>, <span class="ci-ui" data-key="KitFeedback">Retours et superpositions</span>, <span class="ci-ui" data-key="KitData">Tableau de données</span>, <span class="ci-ui" data-key="KitStates">États vide, erreur et accès refusé</span>, <span class="ci-ui" data-key="KitCharts">Métriques et graphiques</span>, <span class="ci-ui" data-key="KitEvidence">Code, preuves et graphe</span>, <span class="ci-ui" data-key="KitMotion">Animations</span>.

## Pages connexes {#related-pages}

- [Localisation](./localization.md).
- [Documentation et captures d'écran](./documentation.md) : le site de documentation utilise les mêmes jetons de couleur et les mêmes polices.
- [Architecture](./architecture.md).
- [Tests](./testing.md).
