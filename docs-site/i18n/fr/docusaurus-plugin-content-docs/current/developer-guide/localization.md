---
title: "Localisation"
description: "Les neuf langues de l'interface : fichiers de ressources, choix de la langue, arabe de droite à gauche, formats, polices, ajout de textes et de langues, et tests qui les vérifient."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

L'interface web est disponible en neuf langues. Cette page explique où se trouvent les textes, comment la langue d'une requête est déterminée,
ce qu'implique une disposition de droite à gauche pour le balisage et les styles, et comment ajouter un texte ou une langue entière sans faire échouer les tests.

L'API HTTP, les outils MCP et les journaux restent volontairement **en anglais** : leurs messages sont stables et faciles à rechercher. L'interface affiche
ces mêmes messages de service traduits (voir [Messages de service](#service-messages)).

## Les neuf langues {#the-nine-languages}

La liste est définie dans `UiLanguages.All`, dans `src/ContextIndex.Web/UiLanguages.cs`, dans l'ordre du sélecteur de langue. Le middleware de
localisation des requêtes, le point de terminaison `/culture/set` et le sélecteur la consultent tous.

| Code | Langue (nom natif) | Drapeau dans le sélecteur | Sens d'écriture | Remarques |
|---|---|---|---|---|
| `en` | English | États-Unis (`us.svg`) | de gauche à droite | Langue par défaut et de repli (ressources neutres) |
| `de` | Deutsch | Suisse (`ch.svg`) | de gauche à droite | Tutoiement « du », orthographe de l'allemand standard suisse |
| `ar` | العربية | Syrie (`sy.svg`, drapeau actuel adopté en 2025) | **de droite à gauche** | Arabe standard moderne |
| `tr` | Türkçe | Turquie (`tr.svg`) | de gauche à droite | |
| `fr` | Français | France (`fr.svg`) | de gauche à droite | |
| `es` | Español | Espagne (`es.svg`) | de gauche à droite | Espagne |
| `it` | Italiano | Italie (`it.svg`) | de gauche à droite | |
| `pt` | Português | Portugal (`pt.svg`) | de gauche à droite | Portugais européen |
| `el` | Ελληνικά | Grèce (`gr.svg`) | de gauche à droite | |

:::note[Traductions assistées par machine]

Les versions anglaise et allemande sont maintenues par le projet. Les autres langues ont été traduites avec l'aide de l'IA et sont vérifiées
automatiquement (ensemble complet de clés, paramètres de substitution, absence de valeurs vides) et par examen de l'interface, mais pas encore par des locuteurs natifs.
Les corrections de locuteurs natifs sont les bienvenues : modifie `SharedResource.<code>.resx` dans une pull request (voir
[Contribuer](./contributing.md)).

:::

## Où se trouvent les textes {#where-the-texts-live}

Tous les fichiers de ressources se trouvent dans `src/ContextIndex.Web/Resources/`. L'anglais est le fichier de ressources neutre (sans suffixe de langue) ; chaque autre
langue possède un fichier par ensemble de ressources.

| Ensemble de ressources | Fichiers | Accès via | Contenu |
|---|---|---|---|
| `SharedResource` | `SharedResource.resx` et `SharedResource.<code>.resx` (huit fichiers) | `IStringLocalizer<SharedResource>` (le `L[...]` des composants) | Tous les textes de l'interface et les traductions `Svc_<Code>` des messages de service |
| `ApiDocs` | `ApiDocs.resx` et `ApiDocs.<code>.resx` (huit fichiers) | `ApiDocsLocalizer` | Les textes destinés aux lecteurs du document OpenAPI pour la référence de l'API à l'adresse `/api/docs` |
| `ScalarUi` | `ScalarUi.resx`, `ScalarUi.it.resx`, `ScalarUi.tr.resx`, `ScalarUi.el.resx` | `ApiReferenceLocalization` | Les textes de l'interface de la référence de l'API (Scalar) pour les langues que Scalar ne fournit pas |

Lorsqu'une clé manque dans une langue, le texte anglais est utilisé, dans chaque culture de la langue (`pt-PT` et `pt-BR` utilisent `pt`,
`de-CH` utilise `de`).
Chaque modification ajoute ses textes dans les neuf langues dans la même modification. Une clé que seul l'anglais possède est une **traduction en
attente** : par défaut, les tests signalent les clés en attente (leur nombre et les premières) au lieu d'échouer. La CI les exécute avec
`CONTEXTINDEX_STRICT_TRANSLATIONS=1`, où une traduction en attente échoue, si bien qu'aucune n'atteint `main` ni une version publiée (voir [Tests](#tests)).

### Noms des clés {#key-names}

Les clés sont en PascalCase et commencent généralement par le préfixe de leur domaine, afin de regrouper les textes apparentés lors du tri. Les préfixes les plus courants :
`Ai` (modèles d'IA locaux), `Chat`, `Ntf` (notifications), `Plugin`, `Mon` (supervision), `Gx` (explorateur de graphes), `Model`, `Project`,
`Upd` (mises à jour), `Diag` (diagnostics), `Db`, `Database` et `Storage`, `Rn` (notes de version), `Gs` (recherche globale), `Nav`
(navigation), `Setup` et `Svc_` pour les messages de service. Choisis le préfixe de la page ou du composant auquel le texte appartient.

### Comptages et pluriels {#counts-and-plurals}

Un texte contenant un nombre utilise un argument de pluriel de style ICU, pour afficher « 1 projet » et « 2 projets », et fournir à l'arabe ses six formes :

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>` est `PluralStringLocalizer` (`AddUiLocalization()`) : `L["ProjectCount", n]` choisit la forme selon
  les règles de pluriel de la langue de l'interface (`Localization/PluralFormat.cs`, CLDR). L'anglais, l'allemand, le turc, l'espagnol, l'italien, le portugais
  européen et le grec ont `one` (exactement 1) et `other` ; le français a `one` (0 et 1) et `other` ; l'arabe a `zero`, `one`, `two`,
  `few` (3–10), `many` (11–99) et `other`. Une forme exacte `=0 {…}` prime sur les catégories.
- `#` est le nombre tel qu'il a été transmis (formaté comme `{0}`) ; une forme peut contenir d'autres paramètres de substitution (`{1}`). Utilise un argument par
  nom dénombré : `{0, plural, …} · {1, plural, …}`. L'argument peut être un nombre ou un nombre déjà formaté (« 1 234 »).
- Chaque langue fournit exactement ses catégories, et chaque forme affiche `#` (l'arabe peut écrire zéro, un et deux en toutes lettres : « مشروع واحد »,
  « مشروعان »). Accorde les verbes et les adjectifs à l'intérieur de la forme (« 1 fichier a échoué » / « 2 fichiers ont échoué »). N'écris jamais « (s) ».
- Les notifications utilisent les mêmes règles dans la langue du destinataire (`ResxNotificationTextLocalizer`). Les messages de service (`Svc_*`) conservent
  exactement le texte anglais du serveur, car il sert à retrouver la traduction par correspondance. Les textes qu'un autre module formate lui-même
  (le rapport de diagnostic, `DiagRpt*`) restent de simples chaînes de format.

### Messages de service {#service-messages}

Les erreurs de validation et les erreurs métier des services sont des modèles de message en anglais dans `ContextIndex.Core.Text.ServiceMessages`, par exemple
`A project with id '{0}' already exists.` L'API HTTP les renvoie en anglais. L'interface les traduit avec
`ServiceMessageLocalizer` : le message est comparé aux modèles anglais, puis la ressource `Svc_<Code>` (ici
`Svc_ProjectIdExists`) est formatée avec les arguments extraits. Un message sans modèle ou sans ressource est affiché
tel quel. Tout nouveau modèle dans `ServiceMessages` nécessite donc une clé `Svc_<Code>` dans les neuf fichiers `SharedResource`.

## Comment la langue d'une requête est déterminée {#how-a-request-gets-its-language}

`ContextIndexWebHost` appelle `UseRequestLocalization` avec l'anglais comme culture par défaut et les neuf langues comme cultures
prises en charge, et avec un seul fournisseur de culture de requête : le cookie de culture `.AspNetCore.Culture` défini par le sélecteur de langue. Sans
ce cookie, l'interface est en anglais. Ni l'en-tête `Accept-Language` du navigateur ni `?culture=` / `?ui-culture=` dans la chaîne de
requête ne changent la langue : un navigateur configuré en allemand affiche donc l'anglais jusqu'à ce que l'utilisateur choisisse une langue. Le paquet de diagnostic
suit lui aussi le cookie ; il ne comporte aucun paramètre de culture.

Une culture qui ne fait pas partie des neuf (par exemple `ja`) utilise l'anglais par défaut ; une culture régionale utilise sa langue (`de-CH` utilise
`de`, `ar-SY` utilise `ar`).

### Le sélecteur de langue {#the-language-picker}

Le sélecteur (`Components/UI/LanguageSwitch.razor`) se trouve dans la barre supérieure et sur les pages de connexion, de configuration et de consentement. Chaque langue est un
lien vers `/culture/set?culture=<code>&returnUrl=…` (`Security/AccountEndpoints.cs`), qui :

- enregistre le cookie de culture `.AspNetCore.Culture` pour **un an** (HttpOnly, `SameSite=Lax`, marqué comme essentiel) ;
- pour un utilisateur connecté, enregistre aussi la langue comme **langue de notification** de l'utilisateur : les notifications par e-mail, Telegram et webhook
  sont rédigées dans la dernière langue choisie par l'utilisateur ;
- revient à `returnUrl` (adresses locales uniquement). Un code inconnu ne change rien.

Le sélecteur est un élément dépliable `<details>` : le bouton affiche le drapeau actuel et le code court (`EN`, `AR` …), et porte le nom
« Langue : Français » (`LanguagePickerLabel`) pour les lecteurs d'écran ; la liste affiche le drapeau et le nom natif de chaque langue. Il fonctionne
sans script ; `wwwroot/js/ci.js` ajoute la prise en charge des touches fléchées, Home/End, Escape et la fermeture par clic à l'extérieur. Les drapeaux sont des
SVG décoratifs (`alt=""`), auto-hébergés, provenant de [flag-icons](https://github.com/lipis/flag-icons) (MIT, `wwwroot/lib/flag-icons`, répertoriés dans
`THIRD-PARTY-NOTICES.md`), car Windows n'affiche pas les émojis de drapeau.

### Les mises à jour en direct conservent la culture de l'utilisateur {#live-updates-keep-the-users-culture}

La culture se propage avec le contexte d'exécution. Sans cela, un événement déclenché par un thread d'arrière-plan (progression de l'indexeur, échantillonneur système,
téléchargement, minuteur, modification par un autre utilisateur) provoquerait le rendu d'une page avec la culture de ce thread : la langue et le format horaire du
serveur au lieu de ceux de l'utilisateur. `CircuitCulture` capture les cultures du circuit à la création d'un composant, et
`CultureAwareComponentBase` et `CultureAwareLayoutComponentBase` (dans `Components/UI`) les appliquent à chaque `InvokeAsync`. Les pages bénéficient de
ce comportement via `AppComponentBase`. Fais dériver les nouveaux composants qui affichent des événements d'arrière-plan de l'une de ces classes de base
(`CircuitCultureTests`).

## Formats {#formats}

Les dates et les nombres utilisent la culture de formatage de la langue de l'interface (`UiLanguages.FormattingCulture`). L'arabe fait exception pour
les données techniques : chiffres latins (0-9), `.` comme séparateur décimal et `,` comme séparateur de groupes, calendrier grégorien, dates numériques
`dd/MM/yyyy` (`20/11/2026`) et heures au format 24 heures (`HH:mm`, `HH:mm:ss`), sans caractères de contrôle bidirectionnel. L'interface
affiche principalement des tailles, des latences, des versions, des numéros de ligne et des horodatages que les utilisateurs comparent aux journaux, au code et à d'autres outils.

## De droite à gauche (arabe) {#right-to-left-arabic}

`Components/App.razor` génère `<html lang="@UiLanguages.Current.Code" dir="@UiLanguages.Current.Direction">` : les pages en arabe ont donc
`dir="rtl"`. La disposition s'inverse automatiquement tant que les styles respectent ces règles :

- **Uniquement des propriétés logiques.** `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`, `border-inline-start/end`,
  `text-align: start/end`, `float: inline-end`, jamais `left`/`right` pour la disposition. La grille de la structure générale place alors la barre latérale à droite,
  et les panneaux coulissants, menus, notifications toast et listes déroulantes s'ouvrent du côté opposé. Les valeurs physiques sont conservées uniquement lorsque la géométrie ne doit pas
  s'inverser (numéros de ligne du code, zone du graphe, tracés des graphiques, infobulle centrée).
- **Les icônes directionnelles s'inversent.** `Icon` ajoute `ci-icon-flip` aux flèches, aux chevrons et aux icônes de réduction/développement, d'envoi et de déconnexion
  (`Icons.IsDirectional`), et `css/rtl.css` les inverse. Utilise `ci-flip-rtl` pour les flèches textuelles qui pointent « vers l'avant ». Le séparateur
  du fil d'Ariane s'inverse lui aussi.
- **Des îlots de gauche à droite.** Le code (`code`, `pre`, `kbd`, `samp`, blocs de code et visionneuse de code source), les valeurs à chasse fixe (`ci-mono` :
  chemins, identifiants, clés, versions), les nombres dans les tableaux (`ci-num`), l'indicateur de ressources, le canevas du graphe et les tracés des graphiques restent
  de gauche à droite (`direction: ltr; unicode-bidi: isolate`). Ajoute `ci-ltr` aux autres éléments qui ne doivent pas être réordonnés. Les extraits
  de recherche et les lignes des documents utilisent `unicode-bidi: plaintext`, pour que chaque ligne adopte le sens de son propre texte.
- **Aucun espacement entre les lettres** dans le texte arabe : il séparerait les lettres liées. `css/rtl.css` définit `letter-spacing: 0` pour
  tout sauf le code et `ci-mono`, et augmente légèrement la hauteur des lignes. Le logotype « ContextIndex » reste en caractères latins et conserve son espacement.
- **Les graphiques et les graphes** conservent leurs axes et leur disposition de gauche à droite ; les légendes, les barres d'outils et les libellés suivent le sens de la page.

`css/rtl.css` contient uniquement ce que les propriétés logiques ne peuvent pas exprimer. Il est chargé après les styles propres aux composants.

## Polices {#fonts}

Les polices sont auto-hébergées dans `src/ContextIndex.Web/wwwroot/fonts` (SIL Open Font License 1.1, fichiers de licence `OFL-*.txt`) ;
l'interface ne charge rien depuis un service de polices. `css/fonts.css` les déclare avec un `unicode-range`, pour que le navigateur ne télécharge un sous-ensemble
que lorsqu'une page contient ses caractères.

| Police | Sous-ensembles | Utilisation |
|---|---|---|
| Inter | Latin, latin étendu (turc), grec | Texte de l'interface (`--ci-font-ui`) |
| JetBrains Mono | Latin, latin étendu, grec | Code et valeurs à chasse fixe (`--ci-font-mono`) ; la pile place Noto Sans Arabic juste après, pour que le texte arabe dans un élément à chasse fixe conserve ses lettres liées tandis que les lettres latines et les chiffres restent à chasse fixe |
| Noto Sans Arabic | Arabe | Texte arabe |
| Space Grotesk | Latin, latin étendu | Logotype et texte d'affichage (`--ci-font-display`) |

Les autres écritures utilisent les polices du système en repli. Les textes qui ne sont ni du code ni des identifiants (comptages, libellés) utilisent la police de l'interface ; utilise
`font-variant-numeric: tabular-nums` lorsque les chiffres doivent être alignés.

## Règles de traduction {#translation-rules}

- Conserve exactement les paramètres de substitution `{0}`, `{1}` … (réordonne-les pour obtenir un ordre naturel des mots), les noms de produits et de protocoles, les identifiants de code,
  les clés de configuration, les noms de fichiers, les URL, les `<tokens>` et les touches du clavier (`Ctrl+K`, `Enter`).
- **Allemand** : utilise le tutoiement (« du », « dein », « dir » ; des impératifs comme « Wähle », « Speichere » ; « du » en minuscules) et l'orthographe
  suisse : jamais de « ß » (« Grösse », « schliessen »). Les formes avec majuscule « Sie », « Ihr » et « Ihnen » sont interdites partout : une phrase qui commence
  par « Sie » au sens de « ils/elles » nomme son sujet à la place (« Diese Ordner werden … »), pour éviter toute lecture comme vouvoiement.
- **Toutes les langues s'adressent à l'utilisateur de manière informelle**, dans le tableau de bord, la référence de l'API et de la CLI, la
  documentation, le site web, la boutique et les e-mails : allemand « du », italien « tu », français « tu », espagnol « tú », portugais « tu », grec « εσύ »,
  turc « sen » ; l'arabe reste l'arabe standard moderne à la deuxième personne du masculin singulier. Les formes approuvées figurent dans l'entrée `you`
  du glossaire :
  - **Italien** : « tu » (des impératifs comme « Seleziona », « puoi », « tuo ») ; les libellés et les instructions des pages d'administration peuvent
    employer l'infinitif impersonnel. Jamais « Lei », « Suo » ni l'impératif de politesse (« Selezioni »).
  - **Espagnol** : « tú » (impératifs « Elige », « Introduce », « Haz clic », « Consulta » ; « puedes », « tu proyecto » ; à la forme négative « No cierres » ;
    « ¿Quieres…? », « Asegúrate », « Inténtalo »). Jamais « usted », « Elija », « Haga clic », « ¿Desea…? », « Asegúrese ». « Su » reste là où il signifie
    « son », « sa » ou « leur ».
  - **Français** : « tu » (« Sélectionne », « tu peux », « ton projet »), jamais « vous », « votre » ni d'impératifs en « -ez ».
  - **Portugais** (européen) : « tu » (« Seleciona », « podes », « o teu projeto », « Tens a certeza? »), jamais « você », « o seu »
    au sens de « votre » ni l'impératif à la troisième personne (« Selecione »).
  - **Grec** : « εσύ » (« Επίλεξε », « μπορείς », « το έργο σου »), jamais « εσείς », « σας » ni « Επιλέξτε ».
  - **Turc** : « sen » (« Seç », « seçebilirsin », « projen »), jamais « siz », « -iniz » ni d'impératifs en « -in ». N'ajoute
    jamais de suffixe de cas à un paramètre de substitution ; reformule.
  - **Arabe** : boutons sous forme de noms verbaux (حذف، حفظ). `pt` utilise le vocabulaire du portugais européen.

  Toutes les langues sont converties et utilisent un seul registre dans tous les textes, afin qu'aucune page ne mélange les deux.
  `FormOfAddressTests` échoue en présence d'un marqueur formel dans tout texte de l'interface, tout texte de la référence de l'API et de la CLI
  et toute page de documentation de chaque langue de la liste `FormOfAddressTests.Converted` (de, it, es, fr, el, pt, tr ; une nouvelle langue
  y entre avec sa conversion, et `CONTEXTINDEX_ADDRESS_LANGUAGES=<code>` la vérifie pendant sa conversion) et compte les marqueurs restants
  par langue (`Formal_markers_left_per_language`, également écrit dans le fichier indiqué par `CONTEXTINDEX_ADDRESS_REPORT`).
  Il lit aussi les textes situés hors de ces fichiers : l'explorateur d'API (`ScalarUi`), le menu de la zone de notification (`tray-strings.json`) et les textes de stratégie de groupe (`.adml`) de l'agent client, ainsi que les README comportant un paragraphe par langue. Les mots qui
  sont aussi des formes de la troisième personne (« puede », « su », « pode ») ne sont pas des marqueurs : vérifie-les en lisant la phrase.
- Les textes que l'utilisateur envoie à un assistant IA (suggestions de prompts de chat, prompt pgvector généré) peuvent s'adresser à l'assistant
  de manière informelle.
- Respecte la ponctuation de la langue : espagnol `¿…?`, grec `;` comme point d'interrogation, arabe `؟ ؛ ،`, espace insécable en français avant
  `: ; ? !` dans les textes de l'interface, « … » là où l'anglais l'utilise.
- Conserve la terminologie des traductions existantes (projet, dossier source, exécution d'indexation, entité, preuve, fragment, embedding …).
  **L'arabe** a ses propres règles de style, ci-dessous.

### Style arabe {#arabic-style}

L'interface arabe doit se lire comme si elle avait été écrite en arabe, et non traduite mot à mot depuis l'anglais :

- **« Code »** se dit « الكود البرمجي » à sa première mention dans un texte, puis « الكود » ; **« code source »** se dit « الكود المصدري ».
  Jamais « شيفرة », sous aucune forme (الشيفرة، الشيفرة البرمجية، الشيفرة المصدرية، شيفرته) : `TranslationStyleTests` échoue dans ce cas. Les
  libellés très courts, où la place manque, peuvent utiliser « الكود » ou « كود » seul (la pastille de type « كود », le bouton « نسخ الكود », `{0} كود`).
  « الكود » est masculin : les adjectifs, les verbes et les pronoms s'accordent avec lui (« الكود المصدري متاح »، « الكود البرمجي والتوثيق
  المفهرسَين »، « كوده المصدري »).
- **Pas de possessifs littéraux.** Ne traduis pas « your » mécaniquement : pas de « الخاص بك / الخاصة بك », pas de « كودك », « شيفرتك »,
  « وكيلك ». Supprime le possessif lorsque le contexte est clair (« ربط وكلاء البرمجة »، « أضف أول مشروع »، « اسم المستخدم ») ; ne garde un pronom
  suffixe que là où la propriété compte (tes projets par opposition à ceux des autres utilisateurs : « مشاريعك »، « محادثاتك »، « كلمة مرورك »).
- **Phrases verbales.** Dans les messages, préfère un verbe à « تم + nom verbal » : « حُفظت الإعدادات »، « أُنشئ المشروع »، « أُبطل المفتاح »
  plutôt que « تم حفظ / تم إنشاء / تم إبطال ». Préfère un verbe ou une relative à « بواسطة » (« يستخدمه » pour « Used by »,
  « طلبه » pour « Requested by »).
- **Connecteurs naturels.** Relie les énoncés liés avec « و » « ف » « لذا » « إذ » « لكن » au lieu de les aligner avec des deux-points et des
  points-virgules ; évite « كـ » pour « as » (« بوصفه »، « في صورة »), « بشكل + adjectif » (utilise l'adverbe : « تطابقًا تامًا »، « على نحو سليم »)
  et « بدون » (utilise « دون »).
- **Libellés courts.** Les boutons et les éléments de menu sont des noms verbaux (« حذف »، « حفظ »، « تعيينه افتراضيًا ») ; les pastilles d'état sont des adjectifs
  qui s'accordent avec ce qu'ils décrivent (« ناجح »، « فاشل »، « ملغى » ; une tâche ou une base de données : « مكتملة »، « فاشلة »). N'ajoute pas de mots dont un
  bouton n'a pas besoin.
- **Arabe standard moderne** uniquement, sans formes dialectales ; la deuxième personne du masculin singulier lorsqu'on s'adresse à l'utilisateur.
- **Termes cohérents** : « الرسم البياني للمعرفة / للملفات » (et non « رسم المعرفة البياني »)، « الملف التعريفي » pour chaque profil, y compris celui de
  l'utilisateur (jamais « الملف الشخصي » ni « ملفك الشخصي »)، « دلو الرموز (token bucket) » à la première mention de la limite de débit puis « دلو الرموز »
  ensuite، « حلقة المفاتيح » pour le trousseau de clés de Data Protection، « عن بُعد » pour l'accès MCP et HTTP à distance (« MCP عن بُعد »، « عن بُعد · HTTP »)، « تشغيل الفهرسة » / « تشغيلات الفهرسة » pour les exécutions d'indexation، « متقاعدة » pour une base de données
  retirée، « الوحدات النصية » pour les jetons des LLM et des embeddings (les nombres sont des textes au pluriel, « وحدة نصية/ث » pour les débits ; « الرموز » reste réservé aux
  symboles du code, « رمز الوصول » / « رمز الإعداد » aux jetons de sécurité)، « البناء » pour un build et « الإصدار » pour une version publiée، « عوامل التصفية » pour les filtres، « الإحصاءات »، « المعلمات » pour les paramètres.
- Garde chaque forme de pluriel grammaticale (un et deux en toutes lettres, le nom compté au cas que la phrase exige) et réordonne les
  paramètres de substitution pour un ordre des mots naturel. Un nombre dans un message de service (`Svc_…`) ou dans le rapport de diagnostic (`DiagRpt…`) ne peut pas être un
  texte au pluriel : formule-le de sorte que n'importe quel nombre se lise correctement (« المهلة المحددة (بالثواني: {0}) »، « إجابات قيد الكتابة عددها {0} »).

## Ajouter ou modifier un texte {#adding-or-changing-a-text}

1. Ajoute ou modifie le texte anglais dans `SharedResource.resx`, avec une clé portant le préfixe de son domaine.
2. Traduis-le dans la même modification dans chaque `SharedResource.<code>.resx` (lis d'abord `media translations context <key>` et respecte le
   glossaire, `tools/media/README.md`). Les tests échouent lorsqu'une langue n'a pas la clé (la CI les exécute avec `CONTEXTINDEX_STRICT_TRANSLATIONS=1`)
   ou présente une clé supplémentaire, une valeur vide ou des paramètres de substitution différents. Un test qui vérifie le texte dans chaque langue
   ignore les langues où une clé plus ancienne est encore en attente :
   `PendingTranslations.SkipIfUiTextPending(code, "Key")` (`tests/Shared/PendingTranslations.cs`).
3. Utilise le texte dans le composant via `L["Key"]` ou `L["Key", argument]` (`@inject IStringLocalizer<SharedResource> L`). N'écris jamais
   de texte anglais dans le balisage : `LocalizationTests` échoue dans ce cas (les noms de produits et de protocoles figurent dans une courte liste d'autorisation). `TranslationStyleTests`
   échoue lorsqu'une traduction conserve de la prose anglaise, qu'une langue mélange tutoiement et vouvoiement (`FormOfAddressTests` : une langue convertie
   emploie une forme de politesse), que l'espagnol, le grec ou l'arabe n'utilisent pas leurs propres
   points d'interrogation (ainsi que la virgule et le point-virgule pour l'arabe) ou que l'arabe utilise « شيفرة » au lieu de « الكود » (voir
   [Style arabe](#arabic-style)).
4. Exécute les vérifications des ressources :

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

Un texte de la **référence de l'API** (résumé ou description d'un point de terminaison, description d'un paramètre ou d'un schéma) reste en anglais dans le code
(résumés des points de terminaison, `ApiParameterCatalog`, `ApiRequestExamples`, `OpenApiDocumentation`, `OpenApiSecurity`). Sa clé dans
`ApiDocs.resx` est dérivée du texte anglais (ses premiers mots et un hachage, `ApiDocsLocalizer.KeyOf`) : modifier le texte anglais
change donc la clé ; `ApiDocs.resx` répertorie chaque texte anglais sous sa clé, et `ApiDocsLocalizationTests` indique les textes qui nécessitent une
traduction. Voir [La référence de l'API](#the-api-reference).

## Ajouter une langue {#adding-a-language}

1. Copie `SharedResource.resx` vers `SharedResource.<code>.resx` (code à deux lettres) et traduis chaque valeur. Fais de même pour
   `ApiDocs.resx`, et pour `ScalarUi.resx` si Scalar ne fournit pas la langue.
2. Ajoute la langue à `UiLanguages.All` (code, nom natif, fichier du drapeau, sens de droite à gauche), puis copie son drapeau SVG sans modification depuis
   flag-icons dans `wwwroot/lib/flag-icons/flags/4x3/` (consigne son SHA-256 dans `THIRD-PARTY-NOTICES.md`).
3. Si l'écriture n'est pas couverte par les polices auto-hébergées (latin, grec, arabe), ajoute un sous-ensemble de police web sous licence OFL dans `wwwroot/fonts`, une
   déclaration `@font-face` avec son `unicode-range` dans `css/fonts.css` et la famille aux piles de polices dans `css/tokens.css` ; consigne la
   licence.
4. Pour une langue de droite à gauche, vérifie les [règles de droite à gauche](#right-to-left-arabic) et complète `css/rtl.css` si nécessaire.
   Les exceptions de formatage (chiffres, calendrier) vont dans `UiLanguages.FormattingCulture`.
5. Mets à jour les attentes de `LanguageTests` (liste des langues, noms natifs et drapeaux) et exécute les tests Web et E2E.
6. Le site de documentation possède sa propre liste de langues (`LOCALES` dans `docs-site/docusaurus.config.ts`) ; voir
   [Traduire des pages](./documentation.md#translating-pages).

## La référence de l'API {#the-api-reference}

La référence de l'API à l'adresse `/api/docs` (Scalar) suit la langue de l'interface de la requête (`ApiReferenceLocalization`) :

- **Le contenu** : la page charge le document OpenAPI via `/openapi/v1.json?lang=<code>`. `ApiDocsLocalizer` traduit les
  textes destinés aux lecteurs (introduction, noms d'affichage des tags, résumés et descriptions des opérations, descriptions des paramètres et des schémas,
  résumés des exemples, descriptions des réponses et des schémas de sécurité). Les parties destinées aux machines (chemins, identifiants d'opération, noms des tags, noms
  des schémas, valeurs d'énumération, noms des paramètres, exemples JSON) ne changent jamais ; les tags conservent leur nom et reçoivent un `x-displayName`.
- **Le document sans paramètre de langue reste en anglais** : `/openapi/v1.json` sans `lang` (ou avec `lang=en` ou un code non pris en charge) est en anglais, et
  ni le cookie de culture ni `Accept-Language` ne le modifient, pour que les générateurs de code disposent d'un document stable.
- **L'interface propre à Scalar** : Scalar fournit lui-même l'anglais, l'allemand, le français, l'espagnol, le portugais et l'arabe (de droite à gauche). Pour
  l'italien, le turc et le grec, tous les textes de l'interface proviennent de `ScalarUi.<code>.resx` (les clés sont les chemins de traduction de Scalar ;
  `ScalarUi.resx` répertorie les textes anglais de la version de Scalar intégrée). Les textes ajoutés par une version plus récente de Scalar utilisent l'anglais en repli
  jusqu'à leur traduction.

## Tests {#tests}

| Classe de test | Suite | Vérifications |
|---|---|---|
| `LanguageTests` | Web (bUnit) | Neuf langues avec drapeaux, noms natifs et un fichier de ressources chacune ; pour chaque langue, aucune clé absente de l'anglais (une clé qui manque à la langue est en attente), aucune valeur vide et mêmes paramètres de substitution ; chaque chaîne de format s'affiche avec des arguments d'exemple (aucune `FormatException` ; les textes au pluriel sont aussi testés avec les nombres 0, 1, 2, 3, 11, 100 et 1234) ; chaque texte au pluriel fournit exactement les catégories de sa langue ; chaque message de service est traduit ; l'allemand utilise « du » et l'orthographe suisse ; les clés manquantes utilisent l'anglais en repli ; l'arabe utilise des chiffres latins et le calendrier grégorien pour le formatage ; le sélecteur répertorie toutes les langues et affiche la langue actuelle ; `<html>` indique la langue et le sens d'écriture ; les icônes directionnelles s'inversent ; les polices couvrent le grec et l'arabe |
| `FormOfAddressTests` | Web (bUnit) | Chaque langue convertie (`Converted`, plus `CONTEXTINDEX_ADDRESS_LANGUAGES`) n'utilise aucun marqueur formel dans ses textes d'interface, ses textes de la référence de l'API et de la CLI et ses pages de documentation ; les marqueurs de chaque langue trouvent les formes formelles et laissent les formes informelles ; les marqueurs restants par langue sont comptés |
| `LocalizationTests` | Web (bUnit) | Les messages de service disposent de ressources avec les mêmes paramètres de substitution et s'affichent dans la culture de l'interface ; le balisage des composants ne contient aucun texte anglais codé en dur |
| `PageAndResourceTests` | Web (bUnit) | Chaque clé utilisée dans un composant existe en anglais (dans une autre langue, une clé manquante est en attente) |
| `ApiDocsResourceTests` | Web (bUnit) | Fichiers `ApiDocs.*.resx` dans les neuf langues sans clés résiduelles (une clé manquante est en attente), avec des passages de code, paramètres de substitution et lignes Markdown correspondants ; orthographe suisse en allemand ; interface de Scalar intégrée ou fournie pour chaque langue |
| `CircuitCultureTests` | Web (bUnit) | Les mises à jour en direct provenant de threads d'arrière-plan s'affichent avec les cultures du circuit |
| `PendingTranslationTests` | Web (bUnit) | Une clé que seul l'anglais possède (une donnée de test) s'affiche en anglais dans chaque culture (y compris les cultures régionales comme `pt-PT` et les cultures non prises en charge), aussi comme texte au pluriel, jamais comme sa clé ; les tests la signalent, et le mode strict (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`) échoue dans ce cas |
| `ApiDocsLocalizationTests` | Intégration | Document OpenAPI traduit pour chaque langue ; le document sans paramètre de langue reste en anglais |
| `LanguageE2ETests` (fichier `Tests/LanguageTests.cs`) | E2E (Playwright) | Chaque langue peut être choisie et ce choix est mémorisé ; le sélecteur fonctionne au clavier et sur la page de connexion ; l'arabe s'affiche de droite à gauche à 1440 px et 390 px (barre latérale à droite, panneau coulissant depuis la droite sur les téléphones, aucun défilement horizontal, contenu à chasse fixe de gauche à droite) ; le grec, le turc et l'arabe utilisent les polices auto-hébergées |

## Pages connexes {#related-pages}

- [Système de conception](./design-system.md) : tokens, composants et règles de l'interface.
- [Documentation et captures d'écran](./documentation.md) : le site de documentation et ses traductions.
- [Tests](./testing.md) : exécuter les suites.
- [Contributions et versions](./contributing.md).
