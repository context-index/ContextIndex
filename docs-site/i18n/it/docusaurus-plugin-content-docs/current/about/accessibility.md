---
title: Dichiarazione di accessibilità
description: Quanto è accessibile l'interfaccia web di ContextIndex. La norma (WCAG 2.1 livello AA, come richiede eCH-0059), la conformità raggiunta, le lacune note e le correzioni previste, come è stato svolto l'audit e come segnalare una barriera.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

ContextIndex deve funzionare per tutte le persone che lo amministrano o lo usano, anche solo con la tastiera, con uno screen reader,
con un ingranditore o in una lingua che si scrive da destra a sinistra. Questa dichiarazione dice fin dove arriva oggi l'interfaccia
web, senza abbellire nulla.

## Standard e ambito {#scope}

L'obiettivo è il **livello AA delle WCAG 2.1**, il livello a cui rimandano lo standard svizzero di accessibilità **eCH-0059**
(versione 3) e la norma europea EN 301 549.

La dichiarazione riguarda l'interfaccia web di ContextIndex così come è descritta in questa versione della documentazione: le pagine
dell'applicazione (area di lavoro, monitoraggio, IA, sviluppatori e amministrazione) con le loro schede, finestre di dialogo e pannelli
laterali, le pagine di accesso e la configurazione iniziale, nel tema chiaro di ContextIndex e nel tema scuro del plugin
[Dark Mode](../plugins/dark-mode.mdx). L'interfaccia è stata provata in inglese e in arabo (da destra a sinistra); le altre sette
lingue usano le stesse pagine e lo stesso layout e non sono state provate una per una. Non sono inclusi:

- le pagine e le impostazioni che i [plugin](../administration/plugins) aggiungono all'interfaccia (è stata controllata solo la
  cornice intorno, con un plugin di esempio);
- il riferimento API interattivo su `/api/docs`, un componente di terze parti;
- questo sito di documentazione, la riga di comando e le interfacce MCP e HTTP.

## Stato di conformità {#conformance-status}

**ContextIndex è parzialmente conforme al livello AA delle WCAG 2.1.** *Parzialmente conforme* significa che alcune parti
dell'interfaccia non sono ancora pienamente conformi. Quelle che conosciamo sono elencate in [Lacune note](#known-gaps). Non tutti i
criteri sono stati provati (vedi [Come è stata verificata](#how-it-was-tested)), quindi non affermiamo che tutto il resto sia conforme.

Che cosa la verifica ha controllato e trovato funzionante:

- **Tastiera:** i percorsi principali funzionano con la sola tastiera: la navigazione nella barra laterale, il menu delle finestre
  strette, il salvataggio e l'annullamento delle impostazioni, le finestre di dialogo e i pannelli laterali, la ricerca globale, il
  menu utente e lo store dei plugin. Il primo <kbd>Tab</kbd> dall'inizio di una pagina raggiunge <span class="ci-ui" data-key="SkipToContent">Vai al contenuto</span>. Dopo un cambio di pagina il
  focus passa al titolo della nuova pagina o resta sulla voce di menu usata. <kbd>Esc</kbd> chiude finestre di dialogo, pannelli
  laterali, menu e ricerca globale, e il focus torna al controllo che li ha aperti. Finché il menu di una finestra stretta è aperto,
  la pagina dietro non è raggiungibile. Dopo aver salvato o annullato le impostazioni, il focus torna dove eri. I tasti sono descritti
  in [Tastiera](../user-guide/interface#keyboard).
- **Struttura:** ogni pagina ha un titolo principale, punti di riferimento per la navigazione, la barra superiore e il contenuto
  principale, e la lingua e la direzione di scrittura della lingua scelta (`lang`, e `dir="rtl"` in arabo).
- **Nomi e stati:** i pulsanti con la sola icona hanno un nome accessibile, i campi dei moduli hanno etichette, e suggerimenti e
  messaggi di errore sono collegati ai loro campi. Notifiche, avanzamento e risultati di ricerca sono annunciati tramite regioni live.
- **Colore:** il testo raggiunge il contrasto richiesto in entrambi i temi, e i bordi dei controlli e gli indicatori di focus
  raggiungono almeno 3:1 su ogni superficie in entrambi i temi. Uno stato non è mai indicato dal solo colore, e i link nel testo sono
  sottolineati.
- **Zoom e schermi piccoli:** le pagine si ridispongono a 640 e 320 pixel CSS (una finestra di 1280 pixel con zoom al 200 % e al
  400 %) senza scorrimento orizzontale; tabelle larghe e codice scorrono nel proprio riquadro.
- **Movimento:** le animazioni seguono l'impostazione *riduci movimento* del sistema operativo; con essa nulla continua a muoversi
  ([Animazioni e movimento ridotto](../user-guide/interface#reduced-motion)).
- **Da destra a sinistra:** in arabo il layout è speculare (barra laterale a destra, frecce specchiate), mentre codice, percorsi e
  numeri restano da sinistra a destra.

## Lacune note {#known-gaps}

| Barriera | Criterio WCAG | Correzione prevista |
|---|---|---|
| Nessuna persona ha ancora percorso l'interfaccia con screen reader (NVDA, JAWS, VoiceOver, TalkBack) o altre tecnologie assistive, e persone con disabilità non l'hanno provata. I controlli automatici e la revisione del codice sorgente non trovano ogni barriera. | Tutti | Una prova con screen reader e con utenti prima della prima versione pubblica. |
| Non provati in modo sistematico: la spaziatura del testo, i contenuti che appaiono al passaggio del puntatore o al focus, i limiti di tempo, la formulazione delle alternative testuali, dei titoli e dei suggerimenti per gli errori, l'ingrandimento del solo testo e l'uso della tastiera fuori dai percorsi principali (per esempio nel grafo interattivo). | Tra gli altri 1.4.12, 1.4.13, 2.2.1, 2.1.1 | Parte della prova con screen reader e con utenti. |

La parte «Index» del logotipo ContextIndex nella barra laterale è nel colore del marchio, sotto 4,5:1 nel tema chiaro. Non è una
lacuna: le WCAG esentano il testo che fa parte di un logo, e il link intorno al logotipo ha un proprio nome accessibile.

## Come è stata verificata {#how-it-was-tested}

La verifica è stata fatta una prima volta il 28 novembre 2026 ed è stata estesa e ripetuta il **3 dicembre 2026** sulla versione di
sviluppo di ContextIndex. Consiste interamente di test automatici in un vero browser e di una revisione del codice sorgente; non
comprende alcuna prova manuale fatta da una persona.

- **Regole:** [axe-core](https://github.com/dequelabs/axe-core) 4.13 con le regole dei livelli A e AA delle WCAG 2.0 e 2.1, eseguito
  in Chromium tramite Playwright su 78 indirizzi di pagina (69 dopo l'accesso come amministratore, 9 senza accesso) e su ogni altra
  scheda delle pagine a schede, la configurazione iniziale, il secondo passaggio di accesso con un'app di autenticazione, la pagina di
  consenso per le applicazioni, una conversazione con una risposta, lo store dei plugin con plugin e il suo pannello di dettaglio, due
  finestre di dialogo, il pannello delle notifiche, la ricerca globale e il menu utente. Ogni volta in inglese e in arabo (alcuni
  passaggi intermedi solo in inglese), nel tema chiaro e nel tema scuro. Il tema scuro è stato provato con un sostituto che ha i
  valori di colore del plugin Dark Mode.
- **Controlli nel browser** di ciò che axe non può decidere: lingua e direzione delle pagine, il link per saltare al contenuto e i
  punti di riferimento, un focus visibile sui primi 40 controlli raggiunti dalla tastiera in tre pagine, senza trappole per la
  tastiera, <kbd>Esc</kbd> e il ritorno del focus per finestre di dialogo e popup, i percorsi da tastiera citati sopra, nessuno
  scorrimento orizzontale a 640 e 320 pixel CSS in ogni pagina e scheda, e nessun movimento continuo con il movimento ridotto.
- **Revisione del codice sorgente** dei componenti condivisi (finestre di dialogo, menu, campi, notifiche, barre di avanzamento,
  grafici, tabelle) e del foglio di stile da destra a sinistra, e calcolo del contrasto dei token di colore.

I risultati sono nel documento di verifica del repository (`docs/ACCESSIBILITY-AUDIT.md`).

## Verificare l'accessibilità da soli {#check-yourself}

Le **WCAG** (Web Content Accessibility Guidelines del W3C) sono lo standard internazionale che rende il software web utilizzabile da
persone ipovedenti, da chi usa solo la tastiera, da persone daltoniche e da chi usa uno screen reader. Lo standard svizzero eCH-0059 si
basa su di esse. La maggior parte delle barriere si trova senza strumenti particolari:

1. **Solo la tastiera:** metti da parte il mouse. <kbd>Tab</kbd> e <kbd>Maiusc</kbd>+<kbd>Tab</kbd> passano da un controllo all'altro,
   <kbd>Invio</kbd> apre o attiva, <kbd>Esc</kbd> chiude finestre di dialogo e menu. Una cornice di focus visibile deve mostrare sempre
   dove ti trovi, e non devi mai restare bloccato.
2. **Screen reader:** su Windows avvia l'Assistente vocale con <kbd>Ctrl</kbd>+<kbd>Win</kbd>+<kbd>Invio</kbd>; su macOS VoiceOver con
   <kbd>Cmd</kbd>+<kbd>F5</kbd>; su Linux Orca. Ogni pulsante, campo e messaggio deve essere letto con un nome sensato.
3. **Zoom e finestre strette:** ingrandisci al 200 % (<kbd>Ctrl</kbd> o <kbd>Cmd</kbd> e <kbd>+</kbd>) o rendi la finestra molto stretta
   (320 pixel). Niente deve sparire, essere tagliato o sovrapporsi.
4. **Analisi automatica:** installa l'estensione gratuita per il browser *axe DevTools*, apri la sua scheda negli strumenti per
   sviluppatori del browser e scegli *Scan all of my page*. Trova nomi mancanti, contrasto insufficiente e ARIA non valido.

**Per chi sviluppa:** l'audit automatico gira con i test end-to-end:

```bash
dotnet test --project tests/ContextIndex.E2ETests -c Release --filter-class "ContextIndex.E2ETests.Tests.Accessibility*"
```

Una nuova violazione seria o critica di axe-core fa fallire i test, così come una pagina che scorre in orizzontale con zoom al
200 % o al 400 % o che continua a muoversi con il movimento ridotto. Le violazioni axe note, esaminate e per ora accettate, sono
elencate in `tests/ContextIndex.E2ETests/Accessibility/axe-baseline.json`, ciascuna con la regola, la pagina, l'elemento, il motivo e
la correzione prevista; la modifica che ne corregge una ne rimuove la voce, quindi l'elenco può solo accorciarsi.

Se trovi una barriera, segnalala come descritto in [Segnalazioni e contatti](#feedback).

## Segnalazioni e contatti {#feedback}

Se qualcosa in ContextIndex ti risulta difficile o impossibile da usare, faccelo sapere. Apri una issue nel
[repository di ContextIndex](https://github.com/context-index/ContextIndex/issues) e aggiungi l'etichetta `accessibility`. Descrivi la
pagina, che cosa volevi fare, che cosa è successo, e il tuo browser e la tua tecnologia assistiva (per esempio *Firefox con NVDA*). Una
barriera che impedisce un'attività viene corretta come qualsiasi altro errore che impedisce un'attività.

## Pagine correlate {#related}

- [L'interfaccia](../user-guide/interface): le parti comuni a tutte le pagine, la tastiera e il layout sul telefono
- [Localizzazione](../developer-guide/localization): le nove lingue e il layout da destra a sinistra
- [Design system](../developer-guide/design-system): i token di colore e i componenti
