---
title: "Localization"
description: "The nine UI languages: resource files, how the language is chosen, right-to-left Arabic, formats, fonts, adding texts and languages, and the tests that guard them."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-CISAL-1.1 */}

The web interface is available in nine languages. This page explains where the texts live, how a request gets its language, what
right-to-left layout means for markup and styles, and how to add a text or a whole language without breaking the tests.

The HTTP API, the MCP tools and the logs stay **English** on purpose: their messages are stable and searchable. The interface shows
the same service messages translated (see [Service messages](#service-messages)).

## The nine languages {#the-nine-languages}

The list is `UiLanguages.All` in `src/ContextIndex.Web/UiLanguages.cs`, in the order of the language picker. The request
localization middleware, the `/culture/set` endpoint and the picker all read it.

| Code | Language (native name) | Flag in the picker | Direction | Notes |
|---|---|---|---|---|
| `en` | English | United States (`us.svg`) | left-to-right | Default and fallback (the neutral resources) |
| `de` | Deutsch | Switzerland (`ch.svg`) | left-to-right | Informal "du", Swiss Standard German spelling |
| `ar` | العربية | Syria (`sy.svg`, the current flag adopted in 2025) | **right-to-left** | Modern Standard Arabic |
| `tr` | Türkçe | Turkey (`tr.svg`) | left-to-right | |
| `fr` | Français | France (`fr.svg`) | left-to-right | |
| `es` | Español | Spain (`es.svg`) | left-to-right | Spain |
| `it` | Italiano | Italy (`it.svg`) | left-to-right | |
| `pt` | Português | Portugal (`pt.svg`) | left-to-right | European Portuguese |
| `el` | Ελληνικά | Greece (`gr.svg`) | left-to-right | |

:::note[Machine-assisted translations]

English and German are maintained by the project. The other languages were translated with AI assistance and are checked
automatically (complete key set, placeholders, no empty values) and by reviewing the UI, but not yet by native speakers.
Corrections by native speakers are welcome: change `SharedResource.<code>.resx` in a pull request (see
[Contributing](./contributing.md)).

:::

## Where the texts live {#where-the-texts-live}

All resource files are in `src/ContextIndex.Web/Resources/`. English is the neutral resource file (no language suffix); every other
language has one file per resource set.

| Resource set | Files | Read through | Contains |
|---|---|---|---|
| `SharedResource` | `SharedResource.resx` and `SharedResource.<code>.resx` (eight files) | `IStringLocalizer<SharedResource>` (the `L[...]` of the components) | Every text of the interface, and the `Svc_<Code>` translations of the service messages |
| `ApiDocs` | `ApiDocs.resx` and `ApiDocs.<code>.resx` (eight files) | `ApiDocsLocalizer` | The human-readable text of the OpenAPI document for the API reference at `/api/docs` |
| `ScalarUi` | `ScalarUi.resx`, `ScalarUi.it.resx`, `ScalarUi.tr.resx`, `ScalarUi.el.resx` | `ApiReferenceLocalization` | The interface texts of the API reference (Scalar) for the languages Scalar does not ship |

A key that is missing in a language falls back to the English text, in every culture of the language (`pt-PT` and `pt-BR` use `pt`,
`de-CH` uses `de`).
Every change adds its texts in all nine languages in the same change. A key that only English has is a **pending translation**: by
default the tests report the pending keys (their number and the first ones) instead of failing. CI runs them with
`CONTEXTINDEX_STRICT_TRANSLATIONS=1`, where a pending translation fails, so none reaches `main` or a release (see [Tests](#tests)).

### Key names {#key-names}

Keys are PascalCase and usually start with the prefix of their area, so that related texts sort together. The most common prefixes:
`Ai` (local AI models), `Chat`, `Ntf` (notifications), `Plugin`, `Mon` (monitoring), `Gx` (graph explorer), `Model`, `Project`,
`Upd` (updates), `Diag` (diagnostics), `Db`, `Database` and `Storage`, `Rn` (release notes), `Gs` (global search), `Nav`
(navigation), `Setup`, and `Svc_` for the service messages. Choose the prefix of the page or component the text belongs to.

### Counts and plurals {#counts-and-plurals}

A text with a count uses an ICU-style plural argument, so it reads "1 project" and "2 projects", and Arabic gets its six forms:

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>` is `PluralStringLocalizer` (`AddUiLocalization()`): `L["ProjectCount", n]` picks the form with
  the plural rules of the UI language (`Localization/PluralFormat.cs`, CLDR). English, German, Turkish, Spanish, Italian, European
  Portuguese and Greek have `one` (exactly 1) and `other`; French has `one` (0 and 1) and `other`; Arabic has `zero`, `one`, `two`,
  `few` (3–10), `many` (11–99) and `other`. An exact form `=0 {…}` wins over the categories.
- `#` is the count as it was passed (formatted like `{0}`); a form may contain other placeholders (`{1}`). Use one argument per
  counted noun: `{0, plural, …} · {1, plural, …}`. The argument may be a number or an already formatted number ("1,234").
- Every language gives exactly its categories, and every form shows `#` (Arabic may write zero, one and two as words: "مشروع واحد",
  "مشروعان"). Make verbs and adjectives agree inside the form ("1 file failed" / "2 files failed"). Never write "(s)".
- Notifications use the same rules in the recipient's language (`ResxNotificationTextLocalizer`). Service messages (`Svc_*`) keep
  the English text of the server exactly, because it is matched to find the translation. Texts that another module formats itself
  (the diagnostics report, `DiagRpt*`) stay plain format strings.

### Service messages {#service-messages}

Validation and domain errors of the services are English templates in `ContextIndex.Core.Text.ServiceMessages`, for example
`A project with id '{0}' already exists.` The HTTP API returns them in English. The interface translates them with
`ServiceMessageLocalizer`: the message is matched against the English templates, and the resource `Svc_<Code>` (here
`Svc_ProjectIdExists`) is formatted with the captured arguments. A message without a template or without a resource is shown
unchanged. A new template in `ServiceMessages` therefore needs `Svc_<Code>` in all nine `SharedResource` files.

## How a request gets its language {#how-a-request-gets-its-language}

`ContextIndexWebHost` calls `UseRequestLocalization` with English as the default culture and the nine languages as the supported
cultures, and with a single request culture provider: the culture cookie `.AspNetCore.Culture` that the language picker sets. Without
the cookie the interface is English. Neither the browser's `Accept-Language` header nor `?culture=` / `?ui-culture=` in the query
string change the language, so a browser set to German shows English until the user chooses a language. The diagnostics package
follows the cookie too; it has no culture parameters.

A culture that is not one of the nine (for example `ja`) falls back to English; a regional culture uses its language (`de-CH` uses
`de`, `ar-SY` uses `ar`).

### The language picker {#the-language-picker}

The picker (`Components/UI/LanguageSwitch.razor`) is in the top bar and on the sign-in, setup and consent pages. Each language is a
link to `/culture/set?culture=<code>&returnUrl=…` (`Security/AccountEndpoints.cs`), which:

- stores the culture cookie `.AspNetCore.Culture` for **one year** (HttpOnly, `SameSite=Lax`, marked essential);
- for a signed-in user, also stores the language as the user's **notification language**: e-mail, Telegram and webhook notifications
  are written in the language the user chose last;
- returns to `returnUrl` (local addresses only). An unknown code changes nothing.

The picker is a `<details>` disclosure: the button shows the current flag and the short code (`EN`, `AR` …) and is named
"Language: English" (`LanguagePickerLabel`) for screen readers; the list shows the flag and native name of every language. It works
without script; `wwwroot/js/ci.js` adds the arrow keys, Home/End, Escape and closing on a click outside. The flags are decorative
(`alt=""`), self-hosted SVGs from [flag-icons](https://github.com/lipis/flag-icons) (MIT, `wwwroot/lib/flag-icons`, listed in
`THIRD-PARTY-NOTICES.md`), because Windows does not render flag emoji.

### Live updates keep the user's culture {#live-updates-keep-the-users-culture}

Culture flows with the execution context. An event raised by a background thread (the indexer's progress, the system sampler, a
download, a timer, another user's change) would otherwise render a page with that thread's culture: the server's language and time
format instead of the user's. `CircuitCulture` captures the cultures of the circuit when a component is created, and
`CultureAwareComponentBase` and `CultureAwareLayoutComponentBase` (in `Components/UI`) apply them in every `InvokeAsync`. Pages get
this through `AppComponentBase`. Derive new components that render background events from one of these bases
(`CircuitCultureTests`).

## Formats {#formats}

Dates and numbers use the formatting culture of the UI language (`UiLanguages.FormattingCulture`). Arabic is the exception for
technical data: Latin digits (0-9), `.` as the decimal and `,` as the group separator, the Gregorian calendar, numeric dates
`dd/MM/yyyy` (`20/11/2026`) and 24-hour times (`HH:mm`, `HH:mm:ss`) without bidirectional control characters. The interface mostly
shows sizes, latencies, versions, line numbers and timestamps that users compare with logs, code and other tools.

## Right-to-left (Arabic) {#right-to-left-arabic}

`Components/App.razor` renders `<html lang="@UiLanguages.Current.Code" dir="@UiLanguages.Current.Direction">`, so Arabic pages have
`dir="rtl"`. The layout mirrors by itself as long as styles follow these rules:

- **Logical properties only.** `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`, `border-inline-start/end`,
  `text-align: start/end`, `float: inline-end`, never `left`/`right` for layout. The shell grid then puts the sidebar on the right,
  and drawers, menus, toasts and dropdowns open from the mirrored side. Physical values are kept only where the geometry must not
  mirror (code line numbers, the graph stage, chart plots, a centred tooltip).
- **Directional icons mirror.** `Icon` adds `ci-icon-flip` to arrows, chevrons, collapse/expand, send and sign-out
  (`Icons.IsDirectional`), and `css/rtl.css` mirrors them. Use `ci-flip-rtl` for text arrows that point "forward". The breadcrumb
  separator mirrors too.
- **Left-to-right islands.** Code (`code`, `pre`, `kbd`, `samp`, code blocks and the source viewer), monospace values (`ci-mono`:
  paths, identifiers, keys, versions), numbers in tables (`ci-num`), the resource indicator, the graph canvas and chart plots stay
  left-to-right (`direction: ltr; unicode-bidi: isolate`). Add `ci-ltr` to other elements that must not be reordered. Search
  excerpts and document lines use `unicode-bidi: plaintext`, so each line takes the direction of its own text.
- **No letter spacing** in Arabic text: it would tear the joined letters apart. `css/rtl.css` sets `letter-spacing: 0` for
  everything except code and `ci-mono`, and slightly taller lines. The wordmark "ContextIndex" stays Latin and keeps its spacing.
- **Charts and graphs** keep their left-to-right axes and layout; legends, toolbars and labels follow the page.

`css/rtl.css` holds only what logical properties cannot express. It is loaded after the scoped component styles.

## Fonts {#fonts}

The fonts are self-hosted in `src/ContextIndex.Web/wwwroot/fonts` (SIL Open Font License 1.1, licence files `OFL-*.txt`); the
interface loads nothing from a font service. `css/fonts.css` declares them with a `unicode-range`, so the browser downloads a subset
only when a page contains its characters.

| Font | Subsets | Used for |
|---|---|---|
| Inter | Latin, Latin Extended (Turkish), Greek | Interface text (`--ci-font-ui`) |
| JetBrains Mono | Latin, Latin Extended, Greek | Code and monospace values (`--ci-font-mono`); the stack lists Noto Sans Arabic right after it, so Arabic text inside a monospace element keeps its joined letters while Latin letters and digits stay monospace |
| Noto Sans Arabic | Arabic | Arabic text |
| Space Grotesk | Latin, Latin Extended | The wordmark and display text (`--ci-font-display`) |

Other scripts fall back to the system fonts. Text that is not code or an identifier (counts, labels) uses the interface font; use
`font-variant-numeric: tabular-nums` where digits must line up.

## Translation rules {#translation-rules}

- Keep the placeholders `{0}`, `{1}` … (reorder them for natural word order), product and protocol names, code identifiers,
  configuration keys, file names, URLs, `<tokens>` and keyboard keys (`Ctrl+K`, `Enter`) exactly.
- **German**: the informal address ("du", "dein", "dir"; imperatives such as "Wähle", "Speichere"; "du" in lower case) and Swiss
  spelling: never "ß" ("Grösse", "schliessen"). Capitalised "Sie", "Ihr" and "Ihnen" are not allowed anywhere: a sentence that starts
  with "Sie" meaning "they" names its subject instead ("Diese Ordner werden …"), so it cannot read as formal.
- **Every language addresses the user informally**, in the dashboard, the API and CLI reference, the documentation, the website,
  the store and the e-mails: German "du", Italian "tu", French "tu", Spanish "tú", Portuguese "tu", Greek "εσύ", Turkish "sen"; Arabic
  stays Modern Standard Arabic in the masculine singular second person. The approved forms are in the glossary entry `you`:
  - **Italian**: "tu" (imperatives such as "Seleziona", "puoi", "tuo"); labels and instructions on administration pages may use the
    impersonal infinitive. Never "Lei", "Suo" or the formal imperative ("Selezioni").
  - **Spanish**: "tú" (imperatives "Elige", "Introduce", "Haz clic", "Consulta"; "puedes", "tu proyecto"; negative "No cierres";
    "¿Quieres…?", "Asegúrate", "Inténtalo"). Never "usted", "Elija", "Haga clic", "¿Desea…?", "Asegúrese". "Su" stays where it means
    "its", "his" or "their".
  - **French**: "tu" ("Sélectionne", "tu peux", "ton projet"), never "vous", "votre" or "-ez" imperatives.
  - **Portuguese** (European): "tu" ("Seleciona", "podes", "o teu projeto", "Tens a certeza?"), never "você", "o seu"
    meaning "your" or the third-person imperative ("Selecione").
  - **Greek**: "εσύ" ("Επίλεξε", "μπορείς", "το έργο σου"), never "εσείς", "σας" or "Επιλέξτε".
  - **Turkish**: "sen" ("Seç", "seçebilirsin", "projen"), never "siz", "-iniz" or "-in" imperatives. Never attach a
    case suffix to a placeholder; rephrase instead.
  - **Arabic**: buttons as verbal nouns (حذف، حفظ). `pt` uses European Portuguese vocabulary.

  Every language is converted and uses one register in every text, so that no page mixes both. `FormOfAddressTests` fails on a formal
  marker in every UI text, API and CLI reference text and documentation page of every language in `FormOfAddressTests.Converted` (de, it,
  es, fr, el, pt, tr; a new language joins the list with its conversion, and `CONTEXTINDEX_ADDRESS_LANGUAGES=<code>` checks it while it is
  being converted) and counts the markers left per language (`Formal_markers_left_per_language`, also written to the file named by
  `CONTEXTINDEX_ADDRESS_REPORT`).
  It also reads the texts outside those files: the API explorer (`ScalarUi`), the tray menu (`tray-strings.json`) and the Group Policy texts (`.adml`) of the client agent, and the READMEs with one paragraph per language. Words that are also the third person ("puede", "su", "pode") are not markers: check them by reading
  the sentence.
- Texts the user sends to an AI assistant (suggested chat prompts, the generated pgvector prompt) may address the assistant
  informally.
- Punctuation of the language: Spanish `¿…?`, Greek `;` as question mark, Arabic `؟ ؛ ،`, French non-breaking space before
  `: ; ? !` in the UI texts, "…" where English has it.
- Keep the terminology of the existing translations (project, source folder, index run, entity, evidence, chunk, embedding …).
  **Arabic** has its own style rules below.

### Arabic style {#arabic-style}

The Arabic interface must read as if it was written in Arabic, not translated word by word from English:

- **"Code"** is "الكود البرمجي" at its first mention in a text and "الكود" after that; **"source code"** is "الكود المصدري".
  Never "شيفرة" in any form (الشيفرة، الشيفرة البرمجية، الشيفرة المصدرية، شيفرته): `TranslationStyleTests` fails on it. Very
  short labels where space is tight may use "الكود" or "كود" alone (the kind chip "كود", the button "نسخ الكود", `{0} كود`).
  "الكود" is masculine: adjectives, verbs and pronouns agree with it ("الكود المصدري متاح"، "الكود البرمجي والتوثيق
  المفهرسَين"، "كوده المصدري").
- **No literal possessives.** Do not translate "your" mechanically: no "الخاص بك / الخاصة بك", no "كودك", "شيفرتك",
  "وكيلك". Drop the possessive when the context is clear ("ربط وكلاء البرمجة"، "أضف أول مشروع"، "اسم المستخدم"); keep an attached
  pronoun only where ownership matters (your projects as opposed to other users' projects: "مشاريعك"، "محادثاتك"، "كلمة مرورك").
- **Verbal sentences.** Prefer a verb over "تم + verbal noun" in messages: "حُفظت الإعدادات"، "أُنشئ المشروع"، "أُبطل المفتاح"
  instead of "تم حفظ / تم إنشاء / تم إبطال". Prefer a verb or a relative clause over "بواسطة" ("يستخدمه" for "Used by",
  "طلبه" for "Requested by").
- **Natural connectors.** Join related statements with "و" "ف" "لذا" "إذ" "لكن" instead of lining them up with colons and
  semicolons; avoid "كـ" for "as" ("بوصفه"، "في صورة"), "بشكل + adjective" (use the adverb: "تطابقًا تامًا"، "على نحو سليم")
  and "بدون" (use "دون").
- **Labels are short.** Buttons and menu items are verbal nouns ("حذف"، "حفظ"، "تعيينه افتراضيًا"); status chips are adjectives
  that agree with what they describe ("ناجح"، "فاشل"، "ملغى"; a job or a database: "مكتملة"، "فاشلة"). Do not add words a
  button does not need.
- **Modern Standard Arabic** only, no colloquial forms; the masculine singular second person when the user is addressed.
- **Consistent terms**: "الرسم البياني للمعرفة / للملفات" (not "رسم المعرفة البياني")، "الملف التعريفي" for every profile, the user's own
  included (never "الملف الشخصي" or "ملفك الشخصي")، "دلو الرموز (token bucket)" at the first mention of the rate limit and "دلو الرموز"
  after it، "حلقة المفاتيح" for the Data Protection key ring، "عن بُعد" for remote MCP and HTTP access ("MCP عن بُعد"، "عن بُعد · HTTP")، "تشغيل الفهرسة" / "تشغيلات الفهرسة" for index runs، "متقاعدة" for a retired
  database، "الوحدات النصية" for LLM and embedding tokens (counts are plural texts, "وحدة نصية/ث" for rates; "الرموز" stays for code
  symbols, "رمز الوصول" / "رمز الإعداد" for security tokens)، "البناء" for a build and "الإصدار" for a release، "عوامل التصفية" for filters، "الإحصاءات"، "المعلمات" for parameters.
- Keep every plural form grammatical (one and two as words, the counted noun in the case the sentence needs) and reorder the
  placeholders for natural word order. A count in a service message (`Svc_…`) or the diagnostics report (`DiagRpt…`) cannot be a
  plural text: phrase it so that any number reads correctly ("المهلة المحددة (بالثواني: {0})"، "إجابات قيد الكتابة عددها {0}").

## Adding or changing a text {#adding-or-changing-a-text}

1. Add or change the English text in `SharedResource.resx`, with a key that has the prefix of its area.
2. Translate it in the same change into every `SharedResource.<code>.resx` (read `media translations context <key>` first and keep the
   glossary, `tools/media/README.md`). The tests fail when a language misses the key (CI runs them with `CONTEXTINDEX_STRICT_TRANSLATIONS=1`),
   has an extra key, an empty value or different placeholders. A test that checks the text in every language skips the languages where an
   older key is still pending:
   `PendingTranslations.SkipIfUiTextPending(code, "Key")` (`tests/Shared/PendingTranslations.cs`).
3. Use the text in the component through `L["Key"]` or `L["Key", argument]` (`@inject IStringLocalizer<SharedResource> L`). Never
   write English text into markup: `LocalizationTests` fails on it (product and protocol names are on a short allow-list). `TranslationStyleTests`
   fails when a translation keeps English prose, a language mixes forms of address (`FormOfAddressTests`: a converted language uses a
   formal form), Spanish, Greek or Arabic miss their own
   question marks (Arabic also its comma and semicolon), or Arabic uses "شيفرة" instead of "الكود" (see
   [Arabic style](#arabic-style)).
4. Run the resource checks:

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

A text of the **API reference** (an endpoint summary or description, a parameter or schema description) stays English in the code
(endpoint summaries, `ApiParameterCatalog`, `ApiRequestExamples`, `OpenApiDocumentation`, `OpenApiSecurity`). Its key in
`ApiDocs.resx` is derived from the English text (its first words plus a hash, `ApiDocsLocalizer.KeyOf`), so changing the English text
changes the key; `ApiDocs.resx` lists every English text under its key, and `ApiDocsLocalizationTests` names the texts that need a
translation. See [The API reference](#the-api-reference).

## Adding a language {#adding-a-language}

1. Copy `SharedResource.resx` to `SharedResource.<code>.resx` (two-letter code) and translate every value. Do the same for
   `ApiDocs.resx`, and for `ScalarUi.resx` if Scalar does not ship the language.
2. Add the language to `UiLanguages.All` (code, native name, flag file, right-to-left), and copy its flag SVG unmodified from
   flag-icons into `wwwroot/lib/flag-icons/flags/4x3/` (record its SHA-256 in `THIRD-PARTY-NOTICES.md`).
3. If the script is not covered by the self-hosted fonts (Latin, Greek, Arabic), add an OFL web-font subset to `wwwroot/fonts`, an
   `@font-face` with its `unicode-range` to `css/fonts.css` and the family to the font stacks in `css/tokens.css`; record the
   licence.
4. For a right-to-left language, check the [right-to-left rules](#right-to-left-arabic) and extend `css/rtl.css` if needed.
   Formatting exceptions (digits, calendar) go into `UiLanguages.FormattingCulture`.
5. Update the expectations of `LanguageTests` (the language list, native names and flags) and run the Web and E2E tests.
6. The documentation site has its own list of languages (`LOCALES` in `docs-site/docusaurus.config.ts`); see
   [Translating pages](./documentation.md#translating-pages).

## The API reference {#the-api-reference}

The API reference at `/api/docs` (Scalar) follows the UI language of the request (`ApiReferenceLocalization`):

- **The content**: the page loads the OpenAPI document as `/openapi/v1.json?lang=<code>`. `ApiDocsLocalizer` translates the
  human-readable text (introduction, tag display names, operation summaries and descriptions, parameter and schema descriptions,
  example summaries, response and security scheme descriptions). Machine-relevant parts (paths, operation ids, tag names, schema
  names, enum values, parameter names, JSON examples) never change; tags keep their names and get an `x-displayName`.
- **The plain document stays English**: `/openapi/v1.json` without `lang` (or with `lang=en` or an unsupported code) is English, and
  neither the culture cookie nor `Accept-Language` changes it, so code generators get a stable document.
- **Scalar's own interface**: Scalar ships English, German, French, Spanish, Portuguese and Arabic (right-to-left) itself. For
  Italian, Turkish and Greek every interface text comes from `ScalarUi.<code>.resx` (keys are Scalar's translation paths;
  `ScalarUi.resx` lists the English texts of the bundled Scalar version). Texts that a newer Scalar version adds fall back to English
  until they are translated.

## Tests {#tests}

| Test class | Suite | Checks |
|---|---|---|
| `LanguageTests` | Web (bUnit) | Nine languages with flags, native names and one resource file each; for every language no key that English lacks (a key the language lacks is pending), no empty values and the same placeholders; every format string renders with sample arguments (no `FormatException`; plural texts also with the counts 0, 1, 2, 3, 11, 100 and 1234); every plural text gives exactly the categories of its language; every service message is translated; German uses "du" and Swiss spelling; missing keys fall back to English; Arabic formats with Latin digits and the Gregorian calendar; the picker lists every language and shows the current one; `<html>` has the language and direction; directional icons mirror; the fonts cover Greek and Arabic |
| `FormOfAddressTests` | Web (bUnit) | Every converted language (`Converted`, plus `CONTEXTINDEX_ADDRESS_LANGUAGES`) uses no formal marker in its UI texts, API and CLI reference texts and documentation pages; the markers of each language find the formal forms and leave the informal ones; the markers left per language are counted |
| `LocalizationTests` | Web (bUnit) | Service messages have resources with the same placeholders and are shown in the UI culture; component markup contains no hard-coded English |
| `PageAndResourceTests` | Web (bUnit) | Every key used in a component exists in English (in another language a missing one is pending) |
| `ApiDocsResourceTests` | Web (bUnit) | `ApiDocs.*.resx` in all nine languages without leftover keys (a missing one is pending), code spans, placeholders and Markdown lines; Swiss spelling in German; Scalar's interface built in or supplied for every language |
| `CircuitCultureTests` | Web (bUnit) | Live updates from background threads render with the circuit's cultures |
| `PendingTranslationTests` | Web (bUnit) | A key only English has (a test fixture) is shown in English in every culture (regional ones such as `pt-PT` and unsupported ones included), also as a plural text, never as its key; the tests report it, and strict mode (`CONTEXTINDEX_STRICT_TRANSLATIONS=1`) fails on it |
| `ApiDocsLocalizationTests` | Integration | The translated OpenAPI document per language; the plain document stays English |
| `LanguageE2ETests` (file `Tests/LanguageTests.cs`) | E2E (Playwright) | Every language can be chosen and is remembered; the picker works with the keyboard and on the sign-in page; Arabic is laid out right-to-left at 1440 px and 390 px (sidebar on the right, drawer from the right on phones, no horizontal scrolling, monospace content left-to-right); Greek, Turkish and Arabic use the self-hosted fonts |

## Related pages {#related-pages}

- [Design system](./design-system.md): tokens, components and the interface rules.
- [Documentation and screenshots](./documentation.md): the documentation site and its translations.
- [Tests](./testing.md): running the suites.
- [Contributing and releases](./contributing.md).
