---
title: Déclaration d'accessibilité
description: Le niveau d'accessibilité de l'interface web de ContextIndex. La norme (WCAG 2.2 niveau AA, qui inclut le niveau AA des WCAG 2.1 qu'exige eCH-0059), la conformité atteinte, les lacunes connues et leurs corrections prévues, la méthode de l'audit et la façon de signaler un obstacle.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex doit fonctionner pour toutes les personnes qui l'administrent ou l'utilisent, y compris au clavier seul, avec un lecteur
d'écran, une loupe ou dans une langue qui s'écrit de droite à gauche. Cette déclaration indique jusqu'où l'interface web y parvient
aujourd'hui, sans rien embellir.

## Norme et périmètre {#scope}

L'objectif est le **niveau AA des WCAG 2.2**. Il inclut tous les critères du niveau AA des WCAG 2.1, le niveau auquel renvoient la norme
suisse d'accessibilité **eCH-0059** (version 3) et la norme européenne EN 301 549, et ajoute six critères aux niveaux A et AA.

La déclaration couvre l'interface web de ContextIndex telle qu'elle est décrite dans cette version de la documentation : les pages de
l'application (espace de travail, surveillance, IA, développeurs et administration) avec leurs onglets, boîtes de dialogue et panneaux
latéraux, les pages de connexion et la configuration initiale, dans le thème clair de ContextIndex et dans le thème sombre de
l'extension [Dark Mode](../plugins/dark-mode.mdx). L'interface a été testée en anglais et en arabe (de droite à gauche) ; les sept
autres langues utilisent les mêmes pages et la même mise en page et n'ont pas été testées une par une. Ne sont pas couverts :

- les pages et réglages que les [extensions](../administration/plugins) ajoutent à l'interface (seul le cadre qui les entoure a été
  vérifié, avec une extension d'exemple) ;
- la référence d'API interactive sous `/api/docs`, un composant tiers ;
- ce site de documentation, la ligne de commande et les interfaces MCP et HTTP.

## État de conformité {#conformance-status}

**ContextIndex est partiellement conforme au niveau AA des WCAG 2.2.** *Partiellement conforme* signifie que certaines parties de
l'interface ne sont pas encore entièrement conformes. Celles que nous connaissons sont listées sous [Lacunes connues](#known-gaps).
Tous les critères n'ont pas été testés (voir [Comment les tests ont été faits](#how-it-was-tested)) : nous n'affirmons donc pas que
tout le reste est conforme.

Ce que l'audit a vérifié et trouvé fonctionnel :

- **Clavier :** les parcours principaux fonctionnent au clavier seul : la navigation dans la barre latérale, le menu des fenêtres
  étroites, l'enregistrement et l'abandon des réglages, les boîtes de dialogue et panneaux latéraux, la recherche globale, le menu
  utilisateur et la boutique d'extensions. La première pression sur <kbd>Tab</kbd> en haut d'une page atteint <span class="ci-ui" data-key="SkipToContent">Aller au contenu</span>. Après un
  changement de page, le focus passe au titre de la nouvelle page ou reste sur l'entrée de menu utilisée. <kbd>Esc</kbd> ferme les
  boîtes de dialogue, les panneaux latéraux, les menus et la recherche globale, et le focus revient au contrôle qui les a ouverts. Tant
  que le menu d'une fenêtre étroite est ouvert, la page derrière lui est inaccessible. Après l'enregistrement ou l'abandon des
  réglages, le focus revient là où vous étiez. Les touches sont décrites sous [Clavier](../user-guide/interface#keyboard).
- **Structure :** chaque page a un titre principal, des repères pour la navigation, la barre supérieure et le contenu principal, ainsi
  que la langue et le sens d'écriture de la langue d'interface choisie (`lang`, et `dir="rtl"` en arabe).
- **Noms et états :** les boutons qui n'affichent qu'une icône ont un nom accessible, les champs de formulaire ont des libellés, et les
  indications et messages d'erreur sont liés à leurs champs. Les notifications, la progression et les résultats de recherche sont
  annoncés par des zones actives.
- **Couleur :** le texte atteint le contraste exigé dans les deux thèmes, et les bordures des contrôles et les indicateurs de focus
  atteignent au moins 3:1 sur toutes les surfaces dans les deux thèmes. Un état n'est jamais indiqué par la couleur seule, et les liens
  dans le texte courant sont soulignés.
- **Zoom et petits écrans :** les pages se réorganisent à 640 et 320 pixels CSS (une fenêtre de 1280 pixels à 200 % et 400 % de zoom)
  sans défilement horizontal ; les larges tableaux et le code défilent dans leur propre cadre.
- **Mouvement :** les animations suivent le réglage *réduire les animations* du système d'exploitation ; avec lui, rien ne bouge en
  continu ([Animations et réduction du mouvement](../user-guide/interface#reduced-motion)).
- **De droite à gauche :** en arabe, la mise en page est en miroir (barre latérale à droite, flèches inversées), tandis que le code,
  les chemins et les nombres restent de gauche à droite.
- **Les critères ajoutés par les WCAG 2.2 :**
  - *2.4.11 Focus non masqué :* la barre supérieure fixe et la barre d'enregistrement fixe ne recouvrent jamais le contrôle qui a le
    focus ; la page garde de la place pour les deux quand elle défile jusqu'à lui.
  - *2.5.7 Mouvements de glissement :* rien n'exige de faire glisser. Le canevas du graphe peut aussi être déplacé sans glisser :
    cliquez sur un nœud et utilisez les boutons de zoom, qui amènent le nœud sélectionné au centre ; <span class="ci-ui" data-key="FitToView">Ajuster à la vue</span> affiche le graphe entier.
  - *2.5.8 Taille de la cible :* les boutons et les champs ont au moins 32 pixels de haut ; les liens plus petits et le (i) d'une
    explication font au moins 24 pixels ou gardent cette distance avec leurs voisins.
  - *3.2.6 Aide cohérente :* l'aide et la documentation sont toujours au même endroit, dans la barre supérieure et le menu utilisateur.
  - *3.3.7 Saisie redondante :* la configuration initiale et les étapes de création d'un projet conservent ce que vous avez saisi quand
    vous revenez en arrière ; seul le nouveau mot de passe est demandé deux fois, pour le confirmer.
  - *3.3.8 Authentification accessible :* la connexion n'exige ni énigme ni test de mémoire. Les gestionnaires de mots de passe peuvent
    remplir le nom d'utilisateur, le mot de passe et le code à usage unique, le collage est autorisé, et les clés d'accès et les liens de
    connexion par e-mail ne demandent aucun mot de passe.

## Lacunes connues {#known-gaps}

| Obstacle | Critère WCAG | Correction prévue |
|---|---|---|
| Aucune personne n'a encore parcouru l'interface avec des lecteurs d'écran (NVDA, JAWS, VoiceOver, TalkBack) ou d'autres technologies d'assistance, et des personnes en situation de handicap ne l'ont pas testée. Les vérifications automatisées et la revue du code source ne trouvent pas tous les obstacles. | Tous | Un test avec des lecteurs d'écran et avec des utilisateurs avant la première version publique. |
| Non testés de manière systématique : l'espacement du texte, les contenus qui apparaissent au survol ou au focus, les limites de temps, la formulation des alternatives textuelles, des titres et des suggestions d'erreur, l'agrandissement du texte seul, ainsi que l'utilisation au clavier hors des parcours principaux (par exemple dans le graphe interactif). | Entre autres 1.4.12, 1.4.13, 2.2.1, 2.1.1 | Inclus dans le test avec des lecteurs d'écran et avec des utilisateurs. |

La partie « Index » du logotype ContextIndex dans la barre latérale est dans la couleur de la marque, sous 4,5:1 dans le thème clair.
Ce n'est pas une lacune : les WCAG exemptent le texte qui fait partie d'un logo, et le lien autour du logotype a son propre nom
accessible.

## Comment les tests ont été faits {#how-it-was-tested}

L'audit a été fait une première fois le 28 novembre 2026, étendu et répété le 3 décembre 2026, puis étendu aux critères des WCAG 2.2 le
**11 décembre 2026** sur la version de développement de ContextIndex. Il se compose entièrement de tests automatisés dans un vrai navigateur et d'une revue du code source ; il ne comprend
aucun test manuel fait par une personne.

- **Règles :** [axe-core](https://github.com/dequelabs/axe-core) 4.13 avec les règles des niveaux A et AA des WCAG 2.0, 2.1 et 2.2,
  exécuté dans Chromium via Playwright sur 78 adresses de page (69 après connexion en tant qu'administrateur, 9 sans connexion) et sur
  chaque autre onglet des pages à onglets, la configuration initiale, la seconde étape de connexion avec une application
  d'authentification, la page de consentement pour les applications, une conversation avec une réponse, la boutique d'extensions avec
  des extensions et sa fiche détaillée, deux boîtes de dialogue, le panneau des notifications, la recherche globale et le menu
  utilisateur. Chaque fois en anglais et en arabe (quelques étapes intermédiaires en anglais seulement), dans le thème clair et dans le
  thème sombre. Le thème sombre a été testé avec un substitut qui reprend les valeurs de couleur de l'extension Dark Mode.
- **Vérifications dans le navigateur** de ce qu'axe ne peut pas décider : la langue et le sens des pages, le lien d'évitement et les
  repères, un focus visible sur les 40 premiers contrôles atteints au clavier sur trois pages, sans piège au clavier, <kbd>Esc</kbd>
  et le retour du focus pour les boîtes de dialogue et les fenêtres surgissantes, les parcours au clavier cités plus haut, aucun
  défilement horizontal à 640 et 320 pixels CSS sur chaque page et onglet, et aucun mouvement continu avec la réduction des animations.
- **Revue du code source** des composants partagés (dialogues, menus, champs, notifications, barres de progression, graphiques,
  tableaux) et de la feuille de style de droite à gauche, et calcul du contraste des jetons de couleur. Les critères des WCAG 2.2
  qu'axe ne peut pas décider (focus non masqué, glissement, aide cohérente, saisie redondante, authentification accessible) ont été
  vérifiés dans le code source : les barres fixes, chaque interaction de glissement, les liens d'aide du cadre de l'application, les
  étapes des formulaires en plusieurs étapes et les pages de connexion.

Les constats se trouvent dans le document d'audit du dépôt (`docs/ACCESSIBILITY-AUDIT.md`).

## Vérifier l'accessibilité vous-même {#check-yourself}

Les **WCAG** (Web Content Accessibility Guidelines du W3C) sont la norme internationale qui rend les logiciels web utilisables par les
personnes malvoyantes, les personnes qui n'utilisent que le clavier, les personnes daltoniennes et les utilisateurs de lecteurs d'écran.
La norme suisse eCH-0059 s'appuie sur elles. La plupart des obstacles se trouvent sans outil particulier :

1. **Clavier seul :** mettez la souris de côté. <kbd>Tab</kbd> et <kbd>Maj</kbd>+<kbd>Tab</kbd> passent d'un contrôle à l'autre,
   <kbd>Entrée</kbd> ouvre ou active, <kbd>Échap</kbd> ferme les boîtes de dialogue et les menus. Un cadre de focus visible doit toujours
   montrer où vous êtes, et vous ne devez jamais rester bloqué.
2. **Lecteur d'écran :** sous Windows, lancez le Narrateur avec <kbd>Ctrl</kbd>+<kbd>Win</kbd>+<kbd>Entrée</kbd> ; sous macOS, VoiceOver
   avec <kbd>Cmd</kbd>+<kbd>F5</kbd> ; sous Linux, Orca. Chaque bouton, champ et message doit être lu avec un nom qui a du sens.
3. **Zoom et fenêtres étroites :** zoomez à 200 % (<kbd>Ctrl</kbd> ou <kbd>Cmd</kbd> et <kbd>+</kbd>) ou rendez la fenêtre très étroite
   (320 pixels). Rien ne doit disparaître, être coupé ou se chevaucher.
4. **Analyse automatique :** installez l'extension de navigateur gratuite *axe DevTools*, ouvrez son onglet dans les outils de
   développement du navigateur et choisissez *Scan all of my page*. Elle trouve les noms manquants, le contraste insuffisant et l'ARIA
   invalide.

**Pour les développeurs :** l'audit automatique s'exécute avec les tests de bout en bout :

```bash
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
```

Une nouvelle violation sérieuse ou critique d'axe-core fait échouer les tests, tout comme une page qui défile horizontalement à
200 % ou 400 % de zoom ou qui continue de bouger quand les animations sont réduites. Les violations axe connues, examinées et acceptées
pour l'instant, sont listées dans `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json`, chacune avec la règle, la page,
l'élément, la raison et la correction prévue ; la modification qui en corrige une supprime son entrée, la liste ne peut donc que
raccourcir.

Si vous trouvez un obstacle, signalez-le comme décrit sous [Retours et contact](#feedback).

## Retours et contact {#feedback}

Si quelque chose dans ContextIndex vous est difficile ou impossible à utiliser, dites-le-nous. Ouvrez une issue dans le
[dépôt ContextIndex](https://github.com/context-index/ContextIndex/issues) et ajoutez le libellé `accessibility`. Décrivez la page, ce
que vous vouliez faire, ce qui s'est passé, ainsi que votre navigateur et votre technologie d'assistance (par exemple *Firefox avec
NVDA*). Un obstacle qui empêche une tâche est corrigé comme tout autre bogue qui empêche une tâche.

## Pages associées {#related}

- [L'interface](../user-guide/interface) : les éléments communs à toutes les pages, le clavier et la mise en page sur téléphone
- [Localisation](../developer-guide/localization) : les neuf langues et la mise en page de droite à gauche
- [Système de design](../developer-guide/design-system) : les jetons de couleur et les composants
