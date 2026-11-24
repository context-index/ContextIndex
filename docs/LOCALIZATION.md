# Localization

The web UI is available in nine languages. The HTTP API, MCP tools and logs stay English (stable, searchable messages);
the UI shows the same service messages translated (see [API](API.md)).

| Code | Language | Flag in the picker | Direction |
|---|---|---|---|
| `en` | English (default and fallback) | United States | left-to-right |
| `de` | Deutsch (informal "du", Swiss Standard German spelling) | Switzerland | left-to-right |
| `ar` | العربية (Modern Standard Arabic) | Syria (current flag, adopted 2025) | **right-to-left** |
| `tr` | Türkçe | Turkey | left-to-right |
| `fr` | Français | France | left-to-right |
| `es` | Español (Spain) | Spain | left-to-right |
| `it` | Italiano | Italy | left-to-right |
| `pt` | Português (European Portuguese) | Portugal | left-to-right |
| `el` | Ελληνικά | Greece | left-to-right |

> **Translations are machine-assisted.** English and German are maintained by the project; the other languages were
> translated with AI assistance and checked automatically (complete key set, placeholders, no empty values) and by
> reviewing the UI, but not yet by native speakers. Corrections and reviews by native speakers are very welcome — open a
> pull request that changes `SharedResource.<code>.resx`.

## How it works

- **Resources.** All UI text lives in `src/ContextIndex.Web/Resources/SharedResource.resx` (English, the neutral
  resources) and one `SharedResource.<code>.resx` per language, read through `IStringLocalizer<SharedResource>`.
  Server error messages are templates in `ContextIndex.Core.Text.ServiceMessages`; their translations are the
  `Svc_<Code>` resources (`ServiceMessageLocalizer`). A key missing in a language falls back to English.
- **Languages.** `src/ContextIndex.Web/UiLanguages.cs` lists the languages (code, native name, flag, direction). The
  request localization middleware, the culture endpoint and the language picker all use this list.
- **Choosing a language.** The language picker in the top bar (and on the sign-in, setup and consent pages) links to
  `/culture/set?culture=<code>&returnUrl=…`, which stores the standard ASP.NET Core culture cookie (`.AspNetCore.Culture`,
  one year) and returns to the page. Unknown codes are ignored. Without the cookie the UI is English: the cookie is the only
  source of the request culture (neither the browser's `Accept-Language` nor `?culture=` / `?ui-culture=` change it).
- **Picker.** A `<details>` disclosure: the button shows the current flag and short code (`EN`, `AR` …) and is named
  "Language: English" for screen readers; the list shows flag and native name of every language as links. It works
  without script; `wwwroot/js/ci.js` adds arrow keys, Home/End, Escape and closing on outside clicks. Flags are
  decorative (`alt=""`) and self-hosted SVGs from [flag-icons](https://github.com/lipis/flag-icons) (MIT,
  `wwwroot/lib/flag-icons`, see THIRD-PARTY-NOTICES.md) — Windows does not render flag emoji.
- **Formats.** Dates and numbers use the culture of the UI language (`CultureInfo`). Arabic is the exception for
  technical data: Latin digits (0–9), `.` as decimal and `,` as group separator, Gregorian calendar, numeric dates
  (`20/11/2026`) and 24-hour times without bidirectional control characters, because the UI mostly shows sizes,
  latencies, versions, line numbers and timestamps that users compare with logs, code and other tools.
- **Fonts.** Self-hosted, no network access: Inter and JetBrains Mono with the Latin, Latin Extended (Turkish) and Greek
  subsets, Noto Sans Arabic for Arabic (all SIL OFL 1.1, `wwwroot/fonts`). The browser downloads a subset only when the
  page contains characters of its `unicode-range`. The monospace stack (`--ci-font-mono`) also lists Noto Sans Arabic right
  after JetBrains Mono: Arabic text inside a monospace element keeps its joined letters (monospace fallback fonts break the
  joining), while Latin letters and digits stay monospace. Text that is not code or an identifier (counts, labels) uses the UI
  font; use `font-variant-numeric: tabular-nums` where digits must line up.

## Counts and plurals

A text with a count uses an ICU-style plural argument, so it reads "1 project" and "2 projects", and Arabic gets its six forms:

```xml
<value>{0, plural, one {# project} other {# projects}}</value>                         <!-- en -->
<value>{0, plural, zero {# مشروع} one {مشروع واحد} two {مشروعان} few {# مشاريع} many {# مشروعًا} other {# مشروع}}</value>  <!-- ar -->
```

- `IStringLocalizer<SharedResource>` is `PluralStringLocalizer` (`AddUiLocalization()`): `L["ProjectCount", n]` picks the form with
  the plural rules of the UI language (`Localization/PluralFormat.cs`, CLDR): English, German, Turkish, Spanish, Italian, European
  Portuguese and Greek have `one` (exactly 1) and `other`; French `one` (0 and 1) and `other`; Arabic `zero`, `one`, `two`, `few`
  (3–10), `many` (11–99) and `other`. An exact form `=0 {…}` wins over the categories.
- `#` is the count as it was passed (formatted like `{0}`); forms may contain other placeholders (`{1}`). One argument per counted
  noun: `{0, plural, …} · {1, plural, …}`. The argument may be a number or an already formatted number ("1,234").
- Every language gives exactly its categories, and every form shows `#` (Arabic may write zero, one and two as words: "مشروع واحد",
  "مشروعان"). Agree verbs and adjectives inside the form ("1 file failed" / "2 files failed"). Never write "(s)".
- Notifications use the same rules in the recipient's language (`ResxNotificationTextLocalizer`). Service messages (`Svc_*`) keep
  the English text of the server exactly (it is matched to find the translation). Texts that another module formats itself (the
  diagnostics report, `DiagRpt*`) stay plain format strings.

## Right-to-left (Arabic)

`App.razor` renders `<html lang="ar" dir="rtl">`. Rules for styles and markup:

- **Logical properties only.** Use `margin-inline-start/end`, `padding-inline`, `inset-inline-start/end`,
  `border-inline-start/end`, `text-align: start/end`, `float: inline-end` — never `left`/`right` for layout. The shell
  grid then puts the sidebar on the right, and drawers, menus, toasts and dropdowns open from the mirrored side.
  Physical values are kept only where the geometry must not mirror (code line numbers, graph stage, chart plots, a
  centered tooltip).
- **Directional icons mirror.** `Icon` adds `ci-icon-flip` to arrows, chevrons, collapse/expand, send and sign-out
  (`Icons.IsDirectional`); `css/rtl.css` mirrors them. Use `ci-flip-rtl` for text arrows that point "forward"; the
  breadcrumb separator mirrors too.
- **Left-to-right islands.** Code (`code`, `pre`, `kbd`, `samp`, code blocks and the source viewer), monospace values
  (`ci-mono`: paths, identifiers, keys, versions), numbers in tables (`ci-num`), the resource indicator, the graph
  canvas and chart plots stay left-to-right (`direction: ltr; unicode-bidi: isolate`). Add `ci-ltr` to other elements
  that must not be reordered. Search excerpts and document lines use `unicode-bidi: plaintext` (each line takes the
  direction of its own text).
- **Letter spacing** is disabled for Arabic (it would tear the joined letters apart).
- **Charts and graphs** keep their left-to-right axes and layout; legends, toolbars and labels follow the page.
- **Checks.** The E2E suite (`LanguageE2ETests`) opens Arabic pages at 1440 px and 390 px: `dir="rtl"`, sidebar on
  the right (drawer from the right on phones), no horizontal scrolling, monospace content left-to-right.

## Adding or updating translations

1. Add or change the English text in `SharedResource.resx` (new keys in the same pull request in **every**
   `SharedResource.<code>.resx`; the tests fail otherwise).
2. Translation rules: keep placeholders `{0}`, `{1}` … (reorder them for natural word order), product and protocol
   names, code identifiers, configuration keys, file names, URLs, `<tokens>` and keyboard keys (`Ctrl+K`, `Enter`)
   exactly; German uses the informal address ("du", "dein", "dir"; imperatives such as "Wähle", "Speichere"; "du"
   lowercase) and Swiss spelling (never "ß": "Grösse", "schliessen"); Italian addresses the user with "tu" (imperatives
   such as "Seleziona", "puoi", "tuo"; labels and instructions on administration pages may use the impersonal infinitive);
   French, Spanish, Portuguese, Greek and Turkish use the formal register (vous, usted, the third person "Selecione"/"pode",
   εσείς, siz); Arabic is Modern Standard Arabic in the masculine singular second person (buttons as verbal nouns: حذف،
   حفظ); European Portuguese vocabulary for `pt`; Turkish: never attach case suffixes to a placeholder (rephrase instead).
   Texts the user sends to an AI assistant (suggested chat prompts, the generated pgvector prompt) may address the
   assistant informally. Punctuation of the language: Spanish `¿…?`, Greek `;` as question mark, Arabic `؟ ؛ ،`, French
   non-breaking space before `: ; ? !` in the UI texts, "…" where English has it. Keep the terminology
   of the existing translations (project, source folder, index run, entity, evidence, chunk, embedding …).
3. Run the resource checks:

   ```bash
   dotnet test --project tests/ContextIndex.Web.Tests -c Release -- --filter-class "ContextIndex.Web.Tests.LanguageTests"
   ```

   They verify for every language: the same key set as English, the same placeholders, no empty values, every format
   string renders with sample arguments (no `FormatException`; plural texts also with the counts 0, 1, 2, 3, 11, 100 and
   1234), every plural text gives exactly the categories of its language, every service message is translated, flags and fonts
   exist, the picker lists all languages, and German contains no "ß" and no formal address (capitalised Sie/Ihr/Ihnen —
   a sentence that starts with "Sie" meaning "they" names its subject instead, so it cannot read as formal). `PageAndResourceTests` checks that every key used in a component exists in
   every language, `LocalizationTests` that markup contains no hard-coded English, and `TranslationStyleTests` that no
   translation keeps English prose, each language uses one form of address, and Spanish, Greek and Arabic use their own
   question marks (and Arabic its comma and semicolon).

## Adding a language

1. Copy `SharedResource.resx` to `SharedResource.<code>.resx` (two-letter code) and translate every value.
2. Add the language to `UiLanguages.All` (native name, flag file, `RightToLeft`), and copy its flag SVG unmodified
   from flag-icons into `wwwroot/lib/flag-icons/flags/4x3/` (record the SHA-256 in THIRD-PARTY-NOTICES.md).
3. If the script is not covered by the self-hosted fonts (Latin, Greek, Arabic), add an OFL web-font subset to
   `wwwroot/fonts`, an `@font-face` with its `unicode-range` in `css/fonts.css` and the family to the font stacks in
   `css/tokens.css`; record the license.
4. For a right-to-left language check the RTL rules above and extend `css/rtl.css` if needed. Formatting exceptions
   (digits, calendar) go into `UiLanguages.FormattingCulture`.
5. Update the expectations in `LanguageTests` (language list) and run the Web and E2E tests.
