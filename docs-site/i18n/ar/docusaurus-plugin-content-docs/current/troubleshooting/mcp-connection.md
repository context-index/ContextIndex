---
title: "يتعذّر على وكيل البرمجة استخدام ContextIndex"
description: "خادم MCP لا يبدأ، أو لا يرى الوكيل أدوات أو مشاريع، أو يرى بيانات قديمة، أو يُرفض الاتصال بخادم MCP عن بُعد: الأسباب والحلول لاتصالات stdio وHTTP."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

يصل وكلاء البرمجة إلى ContextIndex بطريقتين: إما أن يبدؤوا **خادم MCP المحلي** (`contextindex mcp`، عبر stdio) بأنفسهم، أو أن
يتصلوا **بنقطة نهاية MCP عن بُعد** لمضيف ويب قيد التشغيل (`http(s)://<host>/mcp`). راجع [ربط عميل](../mcp/connect-a-client)
لإعداد الاتصال.

## محلي (stdio) {#local-stdio}

| العَرَض أو الرسالة | السبب | الحل |
|---|---|---|
| يبلّغ الوكيل عن فشل بدء الخادم، أو يعرض *command not found* أو *ENOENT* | الأمر غير موجود ضمن `PATH` لعملية الوكيل. تحتوي أرشيفات الإصدار على CLI في `cli/`، بجوار `web/`؛ وتعرض مقتطفات **عمليات التكامل وMCP** عندئذٍ `contextindex` وحده. | استخدم **المسار المطلق** لـ `cli/contextindex` (`cli\contextindex.exe` على Windows) في الإعدادات. |
| Codex CLI: لا يبدأ الخادم في الوقت المحدد (تظهر مهلة بدء في سجل Codex أو قائمة `/mcp`)، مع أن الأمر يعمل عند تشغيله يدويًا | ينتظر Codex مدة 10 ثوانٍ لبدء خادم stdio. قد يستغرق بدء CLI لأول مرة على جهاز بطيء، أو قرص لم تُخزَّن بياناته مؤقتًا، أو باستخدام `dotnet run` من نسخة محلية من الكود المصدري وقتًا أطول. | أضف `startup_timeout_sec = 30` إلى جدول `[mcp_servers.contextindex]` في `~/.codex/config.toml`؛ وإذا كنت تعمل من نسخة محلية من الكود المصدري، فنفّذ بناء CLI أو نشره مرة واحدة مسبقًا. |
| `contextindex` هو أداة .NET ويرفض قاعدة البيانات (مخططها أقدم أو أحدث) | حُدّثت الأداة أو ثُبّتت بإصدار مختلف عن إصدار مضيف الويب. | `dotnet tool update -g ContextIndex.Cli --version <web host version> --source <folder>` ([أداة .NET](../cli/index.md#net-tool)). |
| macOS: تُنهى عملية الخادم عند البدء | سمة الحجر المطبّقة على الملفات المنزّلة. | `xattr -dr com.apple.quarantine <folder>` ([macOS](../installation/macos#gatekeeper-and-quarantine)). |
| <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | يستخدم خادم MCP دليل بيانات لم يسبق تشغيل ContextIndex فيه، وعادةً ما يكون السبب أن مضيف الويب يستخدم مجلدًا آخر (حساب آخر، أو خدمة، أو `ContextIndex__DataDirectory`). | مرّر دليل بيانات مضيف الويب: `--env ContextIndex__DataDirectory=<folder>` (Claude Code) أو `"env": { "ContextIndex__DataDirectory": "<folder>" }`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | يبدأ الوكيل إصدارًا من CLI أحدث من إصدار مضيف الويب الذي شُغّل آخر مرة. | شغّل مضيف الويب الجديد مرة واحدة (ليُجري الترقية)، أو وجّه الوكيل إلى CLI من الإصدار نفسه. |
| <span class="ci-msg">The management database was upgraded by a newer ContextIndex version: …</span> | يبدأ الوكيل إصدارًا أقدم من CLI. | وجّهه إلى مجلد `cli` في الإصدار الجديد. |
| تعمل الأدوات، لكن لا تظهر أي مشاريع | يُستخدم دليل بيانات آخر (راجع أعلاه)، أو أن قاعدة البيانات محددة في إعدادات مضيف الويب وحده (`appsettings.json`)، التي لا يقرؤها CLI. | حدّد قاعدة البيانات باستخدام متغيرات البيئة (`ContextIndex__Database__Provider`، `ContextIndex__Database__ConnectionString`) في إعدادات MCP أيضًا. |
| النتائج قديمة | يقرأ خادم MCP البيانات فقط؛ ولا يُجري الفهرسة. | أبقِ مضيف الويب قيد التشغيل (فهو يُجري الفهرسة وفق جدوله الزمني)، أو نفّذ `contextindex index`. |
| لا يُرجع البحث الدلالي أي نتائج، بينما يعمل البحث بالكلمات المفتاحية | لا يوجد نموذج تضمين مثبّت، أو أن تضمينات المشروع معلّقة. | نزّل النموذج (الذكاء الاصطناعي ← النماذج والتضمينات) واترك فهرسة المشروع تكتمل. |

اختبر الأمر يدويًا في البيئة نفسها التي يعمل فيها الوكيل:

```bash
/path/to/cli/contextindex info          # shows the data directory, the database and the projects
```

## عن بُعد (HTTP) {#remote-http}

| الاستجابة | السبب | الحل |
|---|---|---|
| `401` مع `WWW-Authenticate: Bearer resource_metadata="…"` | لا توجد بيانات اعتماد. يبدأ العملاء الذين يدعمون OAuth تسجيل الدخول هنا. | أرسل مفتاح API (`Authorization: Bearer cix_…`)، أو دع العميل يسجّل الدخول عبر OAuth. |
| `401` *Authentication is required: …* | مفتاح API غير صحيح، أو منتهي الصلاحية، أو مُلغى، أو أن حساب مالكه معطَّل. | أنشئ مفتاحًا جديدًا ضمن **المطورون ← الوصول عبر API**. |
| `invalid_token`: *The access token is invalid, expired or revoked.* | انتهت صلاحية رمز OAuth أو أُلغي (بسبب تغيير كلمة المرور أو الدور أو الحساب). | سجّل الدخول مجددًا في العميل. |
| `400` *HTTPS is required.* | استخدام OAuth عبر HTTP غير المشفّر من جهاز آخر. | استخدم HTTPS. |
| `503` *The OAuth authorization server is unavailable: in central mode its issuer and resource must not be taken from the request's Host header. …* | الوضع المركزي دون `PublicBaseUrl` أو تحديد صريح لـ `AllowedHosts`. | اضبط `ContextIndex:PublicBaseUrl`. |
| لا يستجيب `/mcp` بوصفه نقطة نهاية MCP (بل يعرض صفحة أو رسالة *not found*) | MCP عن بُعد معطَّل (`ContextIndex:RemoteMcp:Enabled=false`). | فعّله، أو استخدم الخادم المحلي. |
| <span class="ci-msg">The tool '…' changes data: the API key or token needs the scope 'mcp:write'.</span> | استُدعيت أداة MCP لمكوّن إضافي تغيّر البيانات من دون هذا النطاق، ولا يُحتسب النطاقان `write` و`admin` على `/mcp`. | أنشئ مفتاح API مع تفعيل <span class="ci-ui" data-key="ApiKeyMcpWrite">السماح لأدوات MCP في المكوّنات الإضافية بتغيير البيانات (mcp:write)</span>، أو سجّل الدخول من جديد عبر OAuth ووافق. |
| `429` *Too many requests. Wait before retrying.* | الحد المسموح به لكل مفتاح (240 طلبًا في الدقيقة افتراضيًا). | خفّض معدل الطلبات، أو ارفع قيمة `ContextIndex:RateLimiting:ApiRequestsPerMinute`. |
| يفشل الاتصال قبل تلقي أي استجابة | العنوان غير صحيح، أو أن الخادم يعمل في الوضع المحلي على جهاز آخر، أو أن وكيلًا يحظر الاتصال. | تحقّق من URL في المتصفح: `https://<host>/health`. |

لمزيد من المعلومات عن المفاتيح والرموز وتسجيل الدخول: [مشكلات تسجيل الدخول](./sign-in-problems#api-keys-and-mcp-clients-are-refused).

## صفحات ذات صلة {#related-pages}

- [ربط عميل](../mcp/connect-a-client)، [MCP عن بُعد](../mcp/remote-mcp)
- [البدء السريع ← ربط وكيل البرمجة](../getting-started/quick-start#7-connect-your-coding-agent-mcp)
