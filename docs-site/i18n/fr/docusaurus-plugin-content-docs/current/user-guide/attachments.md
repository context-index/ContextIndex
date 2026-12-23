---
title: Pièces jointes
description: "Fichiers PDF, Word, PowerPoint, Excel et images dans ta documentation : comment ContextIndex les indexe avec des ancres de page, de diapositive et de feuille, les affiche dans les résultats de recherche et les réponses du chat, et te permet de les prévisualiser et de les télécharger."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

import Screenshot from '@site/src/components/Screenshot';

# Pièces jointes

Les dossiers de documentation contiennent rarement du Markdown seul : on y trouve des manuels PDF, des présentations, des feuilles de calcul et des
captures d'écran, et les pages Markdown affichent des images et renvoient vers des fichiers. ContextIndex indexe aussi ces **pièces jointes** :

- le **texte** des fichiers PDF (page par page), des fichiers Word (paragraphes, titres et tableaux), des fichiers PowerPoint (texte des diapositives et
  notes de l'orateur) et des fichiers Excel (les lignes de chaque feuille) est consultable par la recherche comme n'importe quel document, et chaque passage
  connaît sa **page, sa diapositive ou sa feuille** ;
- les **images** (PNG, JPEG, GIF, WebP, BMP) sont enregistrées avec leur nom de fichier, leur taille et leurs dimensions, ainsi qu'avec les
  **textes alternatifs** des pages qui les affichent ;
- une page Markdown ou HTML qui affiche une image (`![Order flow](img/flow.png)`, `<img>`) ou renvoie vers un fichier (`[slides](deck.pptx)`,
  `[handbook](manual.pdf#page=3)`) est reliée à cette pièce jointe dans le graphe de connaissances.

Ainsi, lorsque tu demandes au chat *« montre-moi le diagramme du flux de commande »* ou que tu recherches une phrase d'un manuel PDF, la réponse
apporte la pièce jointe avec elle ; tu peux l'ouvrir dans le navigateur ou la télécharger.

La reconnaissance de texte dans les images et les pages PDF numérisées (OCR) n'en fait pas partie : un
PDF numérisé est indexé uniquement avec son nom et sa structure de pages (son exécution le signale avec la mention qu'il n'a pas de couche de texte).

Le texte arabe, hébreu, persan et ourdou des fichiers PDF est indexé dans l'ordre de lecture. Un PDF enregistre généralement une telle ligne telle
qu'elle est dessinée, de gauche à droite ; ContextIndex rétablit l'ordre et convertit les formes de présentation arabes en lettres ordinaires, pour
qu'une recherche trouve ses mots.

## Comment les fichiers PDF sont lus {#pdf-reader}

ContextIndex lit chaque fichier PDF avec le lecteur PDF de ContextIndex Engine, dans un processus propre de courte durée avec des limites de
mémoire (1 Go), de temps (la limite de temps par fichier), de pages (10 000) et de texte (8 millions de caractères). Un fichier endommagé ou
malveillant ne peut donc pas arrêter le serveur : le fichier est listé comme
<span class="ci-ui" data-key="FileLimitReason_unreadable">Illisible</span> avec la limite ou le problème (par exemple une arborescence de
pages ou des dessins imbriqués plus profondément que le lecteur ne les suit), et le fichier suivant est lu. Les fichiers joints dans le chat
sont toujours lus de cette façon.

Les dossiers indexés partagent ces processus : un processus lit jusqu'à 100 fichiers l'un après l'autre et se termine ensuite, au plus tard
après 5 minutes, si bien que, dans nos mesures, un dossier contenant beaucoup de petits fichiers PDF est indexé au moins aussi vite qu'avec
l'ancien lecteur intégré au processus du serveur. Un fichier joint dans le chat reçoit toujours un nouveau processus propre, qui ne lit
aucun autre fichier. Par rapport à ce lecteur :

- Un fichier PDF de plus de 10 000 pages ou de 8 millions de caractères de texte n'est pas indexé (l'ancien lecteur en indexait la première
  partie).
- Les pages sans texte (pages numérisées) ne forment pas de partie propre ; le nombre de pages de la pièce jointe est celui de sa dernière
  page avec du texte. L'auteur, le sujet et la version PDF du fichier ne sont pas enregistrés.
- Un fichier comportant une page endommagée est ignoré comme illisible (l'ancien lecteur omettait seulement cette page).

Désactiver <span class="ci-ui" data-key="AttachmentPdfEngineReader">Lire les fichiers PDF dans un processus séparé</span> rétablit l'ancien
lecteur pour les dossiers indexés, sans cette protection ; il reste disponible dans cette version, puis il est supprimé. Un changement relit
une fois tous les fichiers PDF indexés.

## Comment les fichiers Word, PowerPoint et Excel sont lus {#office-reader}

ContextIndex lit ces fichiers avec les lecteurs de ContextIndex Engine. Ils parcourent un fichier morceau par morceau et le refusent si son contenu est
imbriqué sur plus de 256 niveaux ou dépasse une limite : le fichier est listé comme
<span class="ci-ui" data-key="FileLimitReason_unreadable">Illisible</span> avec la limite, et le fichier suivant est lu. Les fichiers joints dans
le chat sont toujours lus de cette façon. Par rapport aux anciens lecteurs :

- **Word :** le texte des notes de bas de page (après le paragraphe qui y renvoie), des contrôles de contenu et des tableaux placés dans des
  tableaux est aussi indexé. Les commentaires et le texte supprimé ne sont pas indexés, comme auparavant.
- **PowerPoint :** une ligne de tableau forme une seule ligne, avec les valeurs de ses cellules séparées par ` | `. Les notes de l'orateur suivent
  le texte de la diapositive sans l'étiquette `Notes:`. Les diapositives sans texte ne forment pas de partie propre.
- **Excel :** les feuilles masquées sont indexées, comme auparavant. Les feuilles de graphique ne forment pas de partie propre et ne sont pas
  comptées.
- Un fichier de plus de 8 millions de caractères de texte ou de 2 millions de cellules n'est pas indexé (les anciens lecteurs en indexaient la
  première partie). L'auteur et le sujet du fichier ne sont pas enregistrés.

Désactiver <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Lire les fichiers Office avec ContextIndex Engine</span> rétablit les anciens
lecteurs pour les dossiers indexés ; ils restent disponibles dans cette version, puis ils sont supprimés. Un changement relit une fois tous les
fichiers Word, PowerPoint et Excel indexés.

## Ce qui est indexé {#what-is-indexed}

| Type | Fichiers | Indexé | Ancre d'un passage | Taille maximale par défaut |
|---|---|---|---|---|
| PDF | `.pdf` | Le texte de chaque page dans l'ordre de lecture | `Page 3` | 100 Mo |
| Word | `.docx` | Paragraphes, titres (comme sections), tableaux et notes de bas de page | le chemin des titres (`Installation > Requirements`) | 50 Mo |
| PowerPoint | `.pptx` | Titre, texte et notes de l'orateur de chaque diapositive | `Slide 4 › Title` | 200 Mo |
| Excel | `.xlsx` | Les lignes de chaque feuille (valeurs des cellules séparées par ` \| `) | `Sheet Revenue` | 50 Mo |
| Images | `.png` `.jpg` `.jpeg` `.gif` `.webp` `.bmp` | Nom, format, taille, dimensions ; les textes alternatifs des pages qui les affichent | – | 25 Mo |

Les pièces jointes sont indexées dans les dossiers de **documentation** et **mixtes**. Les dossiers de code ne les indexent pas, sauf si un
administrateur active *Aussi dans les dossiers de code* (les dossiers de code contiennent les icônes et les ressources des applications). Un dossier
doté de sa propre liste d'extensions indexe exactement ces extensions, pièces jointes comprises.

Le texte extrait est le document de la pièce jointe ; ouvre-le depuis un résultat de recherche pour le lire page par page. Chaque page, diapositive ou
feuille commence par une ligne telle que `Page 3`, `Slide 4 › Title` ou `Sheet Revenue`, de sorte que tu vois toujours, comme les agents IA, où se trouve
un passage.

## Dans les résultats de recherche et les réponses du chat {#in-search-and-chat}

- Un **résultat de recherche** qui est un passage d'une pièce jointe affiche la pièce jointe : son icône (ou l'image elle-même), son nom, la page, la
  diapositive ou la feuille, sa taille et les actions <span class="ci-ui" data-key="AttachmentOpen">Ouvrir</span> (images, et fichiers PDF à la page du
  passage) et <span class="ci-ui" data-key="AttachmentDownload">Télécharger</span>.
- Un résultat d'une page Markdown ou HTML liste <span class="ci-ui" data-key="AttachmentReferences" data-quote="partial">Images et fichiers de ce passage</span> :
  les images que le passage affiche et les fichiers vers lesquels il renvoie, chacun avec un aperçu et un téléchargement. Un fichier qui n'est pas indexé
  (absent, son type désactivé, hors des dossiers indexés) est listé par son chemin.
- Dans le **chat IA**, les sources d'une réponse portent les mêmes cartes, et sous la réponse
  <span class="ci-ui" data-key="ChatAnswerAttachments">Pièces jointes des sources</span> rassemble les pièces jointes des sources citées : les pages PDF
  et les diapositives sur lesquelles repose la réponse, et les images que les pages citées affichent.

Les téléchargements et les aperçus utilisent ta propre session et sont vérifiés par projet comme toute source ; tu ne vois que les pièces jointes
des projets que tu peux lire.

## La page de document d'une pièce jointe {#document-page}

L'ouverture d'une pièce jointe affiche la section <span class="ci-ui" data-key="AttachmentSection">Pièce jointe</span> au-dessus de son texte ; l'image
elle-même pour les images, la carte du fichier avec ouverture et téléchargement, et
<span class="ci-ui" data-key="AttachmentIssueLink">Créer un lien de téléchargement</span>. Le panneau latéral liste les pages qui l'affichent ou y
renvoient (<span class="ci-ui" data-key="AttachmentReferencedBy">Affiché ou lié dans</span>) avec le texte alternatif ou le texte de lien qu'elles
utilisent.

<Screenshot
  name="search/attachment"
  pending
  alt="La page de document d'une image de la documentation FastAPI : l'image, la carte du fichier avec ouverture et téléchargement, et les pages qui l'affichent"
  marks={[
    {n: 1, region: 'preview'},
    {n: 2, region: 'card'},
    {n: 3, region: 'referenced-by'},
  ]}
/>

1. L'image elle-même (images uniquement) ; sélectionne-la pour l'ouvrir dans un nouvel onglet.
2. La carte du fichier : nom, type et taille, <span class="ci-ui" data-key="AttachmentOpen">Ouvrir</span> et
   <span class="ci-ui" data-key="AttachmentDownload">Télécharger</span>.
3. <span class="ci-ui" data-key="AttachmentReferencedBy">Affiché ou lié dans</span> : chaque page qui affiche l'image ou renvoie au fichier, avec
   la ligne et le texte alternatif ou le texte de lien.

## Liens de téléchargement {#download-links}

Un lien de téléchargement ouvre le fichier sans connexion, par exemple pour le transmettre au navigateur d'un collègue ou à un agent IA ;

- il est valable quelques minutes (paramètres : 10 par défaut, de 1 à 60) ;
- il est lié à l'utilisateur qui l'a émis — il cesse de fonctionner lorsque cet utilisateur ne peut plus lire le projet — et à la version indexée du
  fichier : si le fichier a été réindexé avec un autre contenu, demande un nouveau lien ;
- chaque lien émis est audité (`attachment.download-link-issued`), de même que chaque téléchargement (`attachment.downloaded`) ; les aperçus en ligne
  des images et des fichiers PDF ne sont pas audités, comme l'ouverture d'un document.

Sur la page du document, <span class="ci-ui" data-key="AttachmentIssueLink">Créer un lien de téléchargement</span> affiche le nouveau lien avec son heure d'expiration, et <span class="ci-ui" data-key="AttachmentCopyLink">Copier le lien</span> copie l'adresse complète.

<Screenshot
  name="search/attachment-link"
  pending
  alt="Un nouveau lien de téléchargement avec son expiration et le bouton pour le copier"
/>

Les mêmes actions sont disponibles en dehors de l'interface utilisateur ;

| | API HTTP | CLI | MCP |
|---|---|---|---|
| Détails (format, pages, pages qui y renvoient) | `GET /api/v1/documents/{id}/attachment` | `contextindex documents attachment <id>` | `get_document` (`attachment`) |
| Le fichier original | `GET /api/v1/documents/{id}/file` (`?inline=true` pour l'aperçu) | `contextindex documents download <id> [--output file]` | – |
| Un lien de téléchargement | `POST /api/v1/documents/{id}/download-link` | `contextindex documents download-link <id>` | `get_document` (`downloadLink`) |
| Téléchargement avec un lien | `GET /api/v1/attachments/download?token=…` (sans identifiants) | – | – |

MCP ne renvoie jamais les octets bruts d'un fichier : `get_document` d'une pièce jointe renvoie son texte extrait, ce qu'elle est (`attachment` :
format, type de média, taille, pages ou diapositives, dimensions de l'image) et un `downloadLink` de courte durée. Le lien est absolu lorsque le serveur
connaît son adresse (`ContextIndex:PublicBaseUrl`, ou la requête de la session MCP distante) ; avec le serveur MCP stdio local, il est relatif au serveur
web.

## Paramètres {#settings}

Administration → Paramètres → <span class="ci-ui" data-key="Attachments">Pièces jointes</span> ;

| Paramètre | Par défaut | Plage |
|---|---|---|
| <span class="ci-ui" data-key="AttachmentsEnabled">Indexer les pièces jointes</span> | activé | désactivé supprime les pièces jointes indexées lors de la prochaine exécution |
| Fichiers PDF, Word, PowerPoint, Excel, images : activé/désactivé et <span class="ci-ui" data-key="AttachmentMaxSize">Taille maximale</span> | activé : 100, 50, 200, 50, 25 Mo | de 1 Mo à 4 Go |
| <span class="ci-ui" data-key="AttachmentsInCodeFolders">Aussi dans les dossiers de code</span> | désactivé | |
| <span class="ci-ui" data-key="AttachmentPdfEngineReader">Lire les fichiers PDF dans un processus séparé</span> | activé | |
| <span class="ci-ui" data-key="AttachmentOfficeEngineReader">Lire les fichiers Office avec ContextIndex Engine</span> | activé | |
| <span class="ci-ui" data-key="AttachmentTimeout">Délai maximal par fichier</span> | 120 s | de 10 à 1800 s |
| <span class="ci-ui" data-key="AttachmentLinkMinutes">Validité des liens de téléchargement</span> | 10 min | de 1 à 60 min |

La taille de fichier maximale du serveur, du projet et du dossier ([Fichiers volumineux](large-files.md)) s'applique également : une pièce jointe est
indexée lorsqu'elle est sous les deux limites. Chaque modification des paramètres est auditée (`settings.updated`). En ligne de commande :
`contextindex settings set --set attachmentPdfMaxMb=200 --set attachmentExcelEnabled=false`.

## Fichiers non indexés {#skipped-files}

Une pièce jointe n'est jamais ignorée silencieusement. Chacune est listée sur la page de l'exécution et dans l'onglet qualité du projet avec sa raison ;

| Raison | Signification |
|---|---|
| <span class="ci-ui" data-key="FileLimitReason_encrypted">Protégé par mot de passe</span> | Un fichier PDF ou Office qui nécessite un mot de passe (son contenu est chiffré). |
| <span class="ci-ui" data-key="FileLimitReason_unreadable">Illisible</span> | Un fichier endommagé ou tronqué, un fichier qui n'est pas ce qu'indique son extension, un conteneur suspect (un fichier Office qui se décompresserait en plus de 1 Go, ou avec un taux de compression extrême ; une *bombe zip*), ou une extraction qui a duré plus longtemps que le délai maximal. |
| <span class="ci-ui" data-key="FileLimitReason_attachment-size">Pièce jointe trop volumineuse</span> | Plus grande que la taille maximale de son type. |

Les pièces jointes très longues sont indexées en partie : au plus 5 000 pages, diapositives ou feuilles par fichier ; l'exécution liste ces
fichiers avec la limite appliquée. Un fichier de plus de 8 millions de caractères de texte ou de 2 millions de cellules de feuille de calcul
n'est pas indexé (les anciens lecteurs en indexent la première partie). Les fichiers sont lus en flux (une copie dans
un fichier temporaire lorsque la source ne permet pas l'accès direct, par exemple un gros blob Git), de sorte que la mémoire reste bornée quelle que soit
leur taille.
