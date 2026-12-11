---
title: ربط وكيل برمجة
description: صفحة عمليات التكامل وMCP وإعدادات MCP جاهزة للنسخ لـ Claude Code وClaude Desktop وCodex CLI وVS Code مع GitHub Copilot وCursor وعملاء آخرين، محليًا (stdio) وعن بُعد (HTTP)، وكيفية اختبار الاتصال.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

توضح هذه الصفحة كيفية ربط عميل MCP بـ ContextIndex. تُنشئ واجهة الويب الإعدادات لك في صفحة
**عمليات التكامل وMCP**، وتملؤها بعنوان تثبيتك ودليل بياناته؛ وتشرح هذه الصفحة تلك الصفحة
وتوفر المقاطع نفسها لكل عميل، بالإضافة إلى عملاء لا تدرجهم الصفحة.

قبل أن تبدأ، اختر بين الاتصال **المحلي (stdio)** والاتصال **عن بُعد (HTTP)**؛ تجد مقارنة بينهما في [MCP](./index.md#local-or-remote).

## صفحة عمليات التكامل وMCP {#the-integrations-mcp-page}

افتحها من قائمة التنقل الجانبية ضمن <span class="ci-ui" data-key="NavDevelopers">المطورون</span> ← <span class="ci-ui" data-key="NavIntegrations">عمليات التكامل وMCP</span>
(العنوان `/developers`). يمكن لكل مستخدم سجّل الدخول فتحها. عنوانها هو <span class="ci-ui" data-key="ConnectAgentsTitle">ربط وكلاء البرمجة</span>.

| الجزء | ما يعرضه |
|---|---|
| شارة <span class="ci-ui" data-key="AllToolsReadOnly">تقرأ جميع الأدوات المستودعات ولا تعدّلها</span> | تظهر عندما تحمل كل أداة مسرودة توصيف القراءة فقط: دائمًا بالنسبة إلى الأدوات المدمجة؛ وتختفي ما دام مكوّن إضافي مفعَّل يوفّر أداة تغيّر البيانات. |
| علامتا التبويب <span class="ci-ui" data-key="LocalStdioTab">محلي · stdio</span> و<span class="ci-ui" data-key="RemoteHttpTab">عن بُعد · HTTP</span> | طريقتا النقل، ولكل منهما ثلاث خطوات مرقّمة. |
| <span class="ci-ui" data-key="Client">العميل</span> | يحدد العميل الذي تعرض الخطوات إعداداته. محليًا: <span class="ci-ui">Claude Code</span>، <span class="ci-ui">Codex CLI</span>، <span class="ci-ui" data-key="AnyMcpClientJson">أي عميل MCP (JSON)</span>، <span class="ci-ui" data-key="FromSource">من المصدر (dotnet run)</span>. عن بُعد: <span class="ci-ui">Claude Code</span>، <span class="ci-ui">Codex CLI</span>، <span class="ci-ui">VS Code</span>، <span class="ci-ui">Cursor</span>. |
| <span class="ci-ui" data-key="YourCredentials">بيانات اعتمادك</span> | مفاتيح API النشطة التي تملكها (حتى خمسة، مرتبة بدءًا من الأحدث استخدامًا)، مع الاسم والبادئة العامة ونطاق المشاريع وآخر استخدام؛ وروابط إلى <span class="ci-ui" data-key="ManageApiKeys">إدارة مفاتيح API</span>، وللمسؤولين إلى <span class="ci-ui" data-key="OAuthClients">عملاء OAuth</span>. لا تظهر الأسرار هنا أبدًا. |
| <span class="ci-ui" data-key="AuditChannelApi">HTTP API</span> | <span class="ci-ui" data-key="DevApiBaseUrl">عنوان URL الأساسي</span> لواجهة REST API (`…/api/v1`)، و<span class="ci-ui" data-key="DevApiDocsUrl">التوثيق التفاعلي</span> (`…/api/docs`)، وزرّا <span class="ci-ui" data-key="NavApiDocs">توثيق API</span> و<span class="ci-ui">OpenAPI (JSON)</span>. |
| <span class="ci-ui" data-key="McpTools">أدوات MCP</span> | كل أداة يسجّلها الخادم، مع وصف موجز وشارة <span class="ci-ui" data-key="ReadOnly">للقراءة فقط</span>، تليها تعليمات الخادم. تُقرأ القائمة من الخادم نفسه، لذا تطابق دائمًا ما يراه الوكلاء. |
| <span class="ci-ui" data-key="HttpApiExamples">أمثلة HTTP API</span> | أمثلة باستخدام `curl` وC# للبحث وجلب مستند وتحليل الأثر. |

لكل مقطع زر نسخ. تستخدم العناوين `ContextIndex:PublicBaseUrl` عند تعيينه، وإلا فتستخدم العنوان الذي فتحت
الصفحة من خلاله: افتح الصفحة عبر عنوان URL الذي سيستخدمه الوكلاء (وليس `localhost` على خادم).

### محلي · stdio {#local-stdio-tab}

<span class="ci-ui" data-key="LocalMcpHint">يشغّل ContextIndex بوصفه خادم MCP عبر stdio على هذا الجهاز، دون حاجة إلى الشبكة أو مفتاح API.</span>

1. **<span class="ci-ui" data-key="StepUseCli">استخدام واجهة CLI لـ ContextIndex</span>**: <span class="ci-ui" data-key="StepUseCliHint">يعمل خادم MCP بوصفه الأمر "mcp" في واجهة CLI، على الجهاز الذي يعمل عليه وكيل البرمجة.</span> تعرض كتلة الكود البرمجي <span class="ci-ui" data-key="CliLocation">واجهة CLI لـ ContextIndex على هذا الخادم</span>
   المسار الكامل لـ `contextindex(.exe)` عندما تكون واجهة CLI مثبّتة مع مضيف الويب (بجواره، أو في مجلده الفرعي `cli/`، أو في مجلد `cli/`
   بجوار `web/` ضمن أرشيف الإصدار)، وإلا فتعرض `contextindex` فقط (الأمر المتاح عبر `PATH`، كما توفره أداة .NET وصورة
   الحاوية)، مع ملاحظة تشرح كيفية تثبيت واجهة CLI.
2. **<span class="ci-ui" data-key="StepRegisterServer">تسجيل الخادم لدى العميل</span>**: إعدادات العميل المحدد (أدناه).
3. **<span class="ci-ui" data-key="AiVerify">التحقق</span>**: <span class="ci-ui" data-key="StepVerifyHint">اطلب من وكيل البرمجة أن يسرد مشاريع ContextIndex (get_project_information)، وسيظهر الاستدعاء في إحصاءات طلبات MCP.</span>

أسفل الخطوات: <span class="ci-ui">يقرأ الخادم المحلي الفهرس في &lt;دليل البيانات&gt; (للقراءة فقط، جميع المشاريع).</span>
تمرّر المقاطع دليل البيانات هذا إلى الخادم عبر `ContextIndex__DataDirectory`، ليقرأ الوكيل الفهرس نفسه الذي تقرؤه واجهة
الويب.

### عن بُعد · HTTP {#remote-http-tab}

<span class="ci-ui" data-key="RemoteMcpHint">نقطة نهاية Streamable HTTP لمساعدي الذكاء الاصطناعي على أجهزة أخرى، وتجري المصادقة بمفتاح API شخصي.</span>

- <span class="ci-ui" data-key="Endpoint">نقطة النهاية</span>: عنوان MCP، وهو `<base URL>/mcp`، مع <span class="ci-ui" data-key="CopyUrl">نسخ URL</span>.
- عند تعطيل نقطة النهاية، يظهر تحذير يقول <span class="ci-msg" data-key="RemoteMcpDisabled">نقطة نهاية MCP عن بُعد معطَّلة
  (ContextIndex:RemoteMcp:Enabled = false).</span>

1. **<span class="ci-ui" data-key="GsActionCreateApiKey">إنشاء مفتاح API</span>**: <span class="ci-ui" data-key="RemoteMcpKeyHint">استبدل cix_YOUR_API_KEY بمفتاح من صفحة مفاتيح API، أو احتفظ به في متغير بيئة.</span> يفتح زر <span class="ci-ui" data-key="CreateApiKey">إنشاء مفتاح API</span>
   صفحة [الوصول عبر API](../user-guide/api-access.mdx). عندما يكون خادم OAuth مفعَّلًا (وهو الإعداد الافتراضي)، يتبع ذلك التلميح
   <span class="ci-ui" data-key="OAuthAlternative">يمكن للعملاء الذين يدعمون OAuth تسجيل الدخول بدلًا من استخدام مفتاح.</span> يكفي مفتاح بصلاحية <span class="ci-ui" data-key="ApiKeyAccessRead">قراءة فقط</span>: فصلاحيتا الكتابة والإدارة لا أثر لهما عبر MCP.
2. **<span class="ci-ui" data-key="StepRegisterServer">تسجيل الخادم لدى العميل</span>**: إعدادات العميل المحدد (أدناه).
3. **<span class="ci-ui" data-key="AiVerify">التحقق</span>**: كما سبق.

## Claude Code {#claude-code}

**محليًا.** تُنشئ الصفحة هذا الأمر (`<data directory>` هو دليل بياناتك؛ وتُوضَع المسارات التي تتضمن مسافات بين علامتي اقتباس):

```bash
claude mcp add --transport stdio contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

إذا لم يكن `contextindex` متاحًا عبر `PATH`، فاستخدم المسار الكامل لواجهة CLI بدلًا منه (في أرشيفات الإصدار:
`<install folder>/cli/contextindex`، وعلى Windows المسار `cli\contextindex.exe`).

**عن بُعد باستخدام مفتاح API.** تُنشئ الصفحة أمرًا وملف المشروع المكافئ له:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp --header "Authorization: Bearer cix_YOUR_API_KEY"
```

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${CONTEXTINDEX_API_KEY}"
      }
    }
  }
}
```

تقرأ صيغة `.mcp.json` المفتاح من متغير البيئة `CONTEXTINDEX_API_KEY`، لذا يمكنك تضمين الملف في
المستودع عبر Git دون تضمين السر.

**عن بُعد باستخدام OAuth.** احذف الترويسة:

```bash
claude mcp add --transport http contextindex https://contextindex.example.org/mcp
```

ثم شغّل `/mcp` في Claude Code واختر المصادقة: يفتح المتصفح صفحة تسجيل الدخول إلى ContextIndex
و[صفحة الموافقة](./remote-mcp.md#consent). يتطلب ذلك عميل OAuth مسجّلًا أو تسجيل العملاء الديناميكي؛ راجع
[MCP عن بُعد عبر HTTP](./remote-mcp.md#oauth).

## Claude Desktop وعملاء JSON الآخرون {#json-clients}

يُنشئ خيار العميل المحلي <span class="ci-ui" data-key="AnyMcpClientJson">أي عميل MCP (JSON)</span> تنسيق `mcpServers` الذي يقرؤه Claude Desktop
(`claude_desktop_config.json`) وClaude Code (`.mcp.json`) وCursor (`.cursor/mcp.json`) وWindsurf ومعظم العملاء الآخرين:

```json title=".mcp.json · claude_desktop_config.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "contextindex",
      "args": [
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

في JSON، تُضاعَف الشرطات المائلة العكسية في مسارات Windows: `"C:\\Users\\<you>\\AppData\\Local\\ContextIndex"`.

## Codex CLI {#codex-cli}

يحفظ Codex CLI خوادم MCP لديه في `~/.codex/config.toml` (وفي المشروع الموثوق أيضًا في `.codex/config.toml`؛
وتقرأ إضافة Codex لبيئات التطوير الملف نفسه). تتضمن صفحة عمليات التكامل وMCP إعدادًا مسبقًا لـ **Codex CLI** في علامتي التبويب:
كتلة <span class="ci-ui" data-key="CodexCommand">Codex CLI (سطر الأوامر)</span> تتضمن الأمر `codex mcp add` الذي يكتب الإدخال نيابةً عنك، والإدخال نفسه في صورة جدول
`~/.codex/config.toml` للصقه. <span class="ci-ui" data-key="CodexConfigHint">يقرأ Codex الملف ~/.codex/config.toml، وفي المشروع الموثوق أيضًا الملف .codex/config.toml؛ وتستخدم إضافة Codex لبيئات التطوير الملف نفسه. أضف الجدول هناك، أو شغّل الأمر أعلاه الذي يكتبه نيابةً عنك.</span>

**محلي (stdio).** يستخدم الأمر واجهة CLI المثبّتة مع مضيف الويب (والموجودة أيضًا في `cli/` بجوار `web/` ضمن أرشيف الإصدار)، أو `contextindex` المتاح عبر `PATH` (من مجلد `cli/` في الأرشيف أو من
[أداة .NET](../cli/index.md#net-tool))؛ ودليل البيانات هو دليل بيانات هذا التثبيت:

```bash
codex mcp add contextindex --env ContextIndex__DataDirectory=<data directory> -- contextindex mcp
```

```toml title="~/.codex/config.toml (local)"
[mcp_servers.contextindex]
command = "contextindex"
args = ["mcp"]

[mcp_servers.contextindex.env]
ContextIndex__DataDirectory = "<data directory>"
```

تُكتَب مسارات Windows في صورة سلاسل حرفية في TOML بين علامتي اقتباس مفردتين، كما يكتبها `codex mcp add`:
`command = 'C:\ContextIndex\cli\contextindex.exe'`. ينتظر Codex مدة 10 ثوانٍ لبدء خادم stdio؛ على جهاز بطيء، أضف
`startup_timeout_sec = 30` إلى الإدخال (راجع [مشكلات اتصال MCP](../troubleshooting/mcp-connection.md)).

**عن بُعد (Streamable HTTP).** يقرأ Codex مفتاح API من متغير بيئة ويرسله بوصفه رمز bearer:

```bash
codex mcp add contextindex --url https://contextindex.example.org/mcp --bearer-token-env-var CONTEXTINDEX_API_KEY
```

```toml title="~/.codex/config.toml (remote)"
[mcp_servers.contextindex]
url = "https://contextindex.example.org/mcp"
bearer_token_env_var = "CONTEXTINDEX_API_KEY"
```

<span class="ci-ui" data-key="CodexRemoteKeyHint">يقرأ Codex مفتاح API من متغير البيئة CONTEXTINDEX_API_KEY ويرسله بوصفه رمز bearer، فلا يُحفظ المفتاح أبدًا في config.toml. عيّن المتغير في البيئة التي تشغّل Codex.</span> يحتوي المتغير على مفتاح `cix_…` من
[الوصول عبر API](../user-guide/api-access.mdx).

قد تتغير أسماء الخيارات بين إصدارات Codex؛ ويسرد `codex mcp --help` الخيارات المتاحة في إصدارك.

## VS Code وGitHub Copilot {#vs-code}

يقرأ وضع الوكيل في GitHub Copilot داخل VS Code خوادم MCP من `.vscode/mcp.json` (بتنسيق `servers`، وليس `mcpServers`).

**عن بُعد.** تُنشئ الصفحة إعدادات تطلب المفتاح مرة واحدة وتحفظه في مخزن الأسرار في VS Code:

```json title=".vscode/mcp.json"
{
  "inputs": [
    {
      "type": "promptString",
      "id": "contextindex-api-key",
      "description": "ContextIndex API key (cix_...)",
      "password": true
    }
  ],
  "servers": {
    "contextindex": {
      "type": "http",
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer ${input:contextindex-api-key}"
      }
    }
  }
}
```

لاستخدام OAuth، احذف `inputs` و`headers`؛ وسيعرض VS Code عندئذٍ تسجيل الدخول.

**محليًا** (لا يوجد إعداد مسبق في الصفحة؛ الخادم نفسه بتنسيق VS Code):

```json title=".vscode/mcp.json"
{
  "servers": {
    "contextindex": {
      "type": "stdio",
      "command": "contextindex",
      "args": ["mcp"],
      "env": { "ContextIndex__DataDirectory": "<data directory>" }
    }
  }
}
```

بعد الحفظ، ابدأ تشغيل الخادم من الملف (يعرض VS Code خيار **بدء** أعلى الإدخال)، أو من قائمة الأدوات في محادثة Copilot.

## Cursor {#cursor}

**عن بُعد.** تُنشئه الصفحة:

```json title=".cursor/mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "url": "https://contextindex.example.org/mcp",
      "headers": {
        "Authorization": "Bearer cix_YOUR_API_KEY"
      }
    }
  }
}
```

استبدل `cix_YOUR_API_KEY` بمفتاحك. لا تُضمّن الملف في Git مع مفتاح فعلي؛ واستخدم الملف العام `~/.cursor/mcp.json` بدلًا من
ملف المشروع إذا كان آخرون يشاركونك المستودع.

**محليًا:** [تنسيق JSON](#json-clients) أعلاه، في `.cursor/mcp.json`.

## من نسخة الكود المصدري {#from-source}

يشغّل خيار العميل المحلي <span class="ci-ui" data-key="FromSource">من المصدر (dotnet run)</span> واجهة CLI من نسخة مستنسخة من المستودع؛ وتعرضه الصفحة
بالتسمية <span class="ci-ui" data-key="McpJsonFromSource">من نسخة الكود المصدري</span>. المسار `src/ContextIndex.Cli` نسبي: ابدأ تشغيل الوكيل في
جذر المستودع، أو استبدله بمسار مطلق.

```json title=".mcp.json"
{
  "mcpServers": {
    "contextindex": {
      "command": "dotnet",
      "args": [
        "run",
        "--project",
        "src/ContextIndex.Cli",
        "--",
        "mcp"
      ],
      "env": {
        "ContextIndex__DataDirectory": "<data directory>"
      }
    }
  }
}
```

يبني `dotnet run` واجهة CLI أولًا، مما يجعل بدء التشغيل الأول بطيئًا؛ وقد يتوقف الوكلاء الذين لديهم مهلة قصيرة لبدء التشغيل عن المحاولة. بدلًا من ذلك، انشرها مرة واحدة
(`dotnet publish src/ContextIndex.Cli -c Release -o <dir>`) واستخدم `<dir>/contextindex mcp`. راجع أيضًا
[تشغيل ContextIndex من Visual Studio](../developer-guide/visual-studio#contextindexcli-and-the-mcp-stdio-server).

## ContextIndex في Docker {#docker}

تحتوي صورة الحاوية على واجهة CLI (`contextindex` متاح عبر `PATH` داخل الحاوية). أمام الوكيل الذي يعمل على مضيف Docker
خياران:

- **عن بُعد (موصى به):** اتصل بـ `http://<host>:<port>/mcp` باستخدام مفتاح API، كما سبق.
- **محليًا عبر الحاوية:** دع الوكيل يبدأ تشغيل خادم stdio داخل الحاوية قيد التشغيل. يعطّل `-T` الطرفية
  التي كانت ستُفسد البروتوكول؛ شغّل الأمر في مجلد ملف Compose:

  ```json
  {
    "mcpServers": {
      "contextindex": {
        "command": "docker",
        "args": ["compose", "exec", "-T", "contextindex", "contextindex", "mcp"]
      }
    }
  }
  ```

## أي دليل بيانات؟ {#data-directory}

يقرأ الخادم المحلي الفهرس في دليل بياناته. في غياب `ContextIndex__DataDirectory`، يستخدم المتغير
`CONTEXTINDEX_DATA` أو المسار الافتراضي للمنصة:

| المنصة | دليل البيانات الافتراضي |
|---|---|
| Windows | `%LOCALAPPDATA%\ContextIndex` |
| macOS | `~/Library/Application Support/ContextIndex` |
| Linux | `$XDG_DATA_HOME/contextindex`، وإلا `~/.local/share/contextindex` |

إذا كان مضيف الويب يستخدم PostgreSQL، فسيحتاج الخادم المحلي إلى إعدادات قاعدة البيانات نفسها (`ContextIndex__Database__Provider`
و`ContextIndex__Database__ConnectionString`، أو ملف `database.json` في دليل البيانات). راجع
[دليل البيانات](../administration/data-directory.md).

## اختبار الاتصال {#test-the-connection}

1. **اطلب من الوكيل** سرد مشاريع ContextIndex. يستدعي `get_project_information` ويجيب بقائمة مشاريعك. في
   Claude Code، يعرض `/mcp` الخادم على أنه متصل مع أدواته (يسردها [مرجع الأدوات](./tools.md))؛ ويفحص `claude mcp list` كل خادم.
2. **راجع الإحصاءات.** يظهر الاستدعاء ضمن <span class="ci-ui" data-key="Monitoring">المراقبة</span> ← <span class="ci-ui" data-key="NavMcpAnalytics">تحليلات MCP</span>
   (للمسؤولين)، مع طريقة النقل `stdio` أو `http`؛ راجع [تحليلات MCP](../user-guide/mcp-analytics.mdx).
3. **اختبر الخادم المحلي يدويًا.** يجب أن يبدأ دون خطأ وينتظر الإدخال:

   ```bash
   contextindex mcp
   ```

   يُطبَع الخطأ في stderr وينتهي الأمر (راجع [المشكلات والحلول](#problems-and-solutions)). أوقفه باستخدام Ctrl+C.
4. **اختبر نقطة النهاية عن بُعد باستخدام curl.** يعمل الطلب المفرد الذي لا يحمل الترويسة `MCP-Protocol-Version` دون `initialize`. أما السكربت الذي يرسل هذه الترويسة فعليه أن يُهيّئ الجلسة أولاً ويحتفظ بقيمة `Mcp-Session-Id`؛ انظر [عملاء HTTP عبر السكربت](./remote-mcp.md#scripted-clients):

   ```bash
   curl -s https://contextindex.example.org/mcp \
     -H "Authorization: Bearer cix_YOUR_API_KEY" \
     -H "Content-Type: application/json" \
     -H "Accept: application/json, text/event-stream" \
     -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
   ```

   تكون الاستجابة تدفق أحداث: `event: message`، ثم `data: {"result":{"tools":[…]}, …}`.
5. تعمل **MCP Inspector**، أداة اختبار البروتوكول، مع طريقتي النقل أيضًا (`npx @modelcontextprotocol/inspector`): اختر
   *Streamable HTTP* مع عنوان URL وترويسة `Authorization`، أو *STDIO* مع الأمر `contextindex` والوسيطة `mcp`.

## المشكلات والحلول {#problems-and-solutions}

| المشكلة | السبب | الحل |
|---|---|---|
| ينتهي الخادم المحلي فورًا مع الرسالة <span class="ci-msg">ContextIndex is not initialized in this data directory/database. Start the web host once or run 'contextindex migrate'; the stdio MCP server never creates or changes a database.</span> | دليل البيانات أو قاعدة البيانات فارغ، أو يبحث الخادم في دليل بيانات آخر. | تحقّق من `ContextIndex__DataDirectory`. ابدأ تشغيل مضيف الويب مرة واحدة، أو شغّل `contextindex migrate`. |
| <span class="ci-msg">The database schema is older than this ContextIndex version (…; pending migrations: …). The stdio MCP server never upgrades databases: start the web host or run 'contextindex migrate'.</span> | واجهة CLI أحدث من قاعدة البيانات (مثلًا بعد تحديث واجهة CLI وحدها). | ابدأ تشغيل مضيف الويب الجديد مرة واحدة (لترقية قاعدة البيانات)، أو شغّل `contextindex migrate`؛ راجع [contextindex migrate](../cli/migrate.md). |
| لا يسرد الوكيل أي مشاريع | المشاريع معطَّلة، أو لم تُفهرس بعد، أو يقرأ الخادم دليل بيانات آخر (مثل `%LOCALAPPDATA%` لمستخدم آخر). | قارن المسار في <span class="ci-ui">يقرأ الخادم المحلي الفهرس في …</span> مع `env` في إعداداتك. |
| يُبلغ الوكيل عن انتهاء المهلة عند بدء التشغيل | يبني `dotnet run` المشروع أولًا. | استخدم نسخة منشورة من واجهة CLI (راجع [من نسخة الكود المصدري](#from-source)). |
| `command not found` / `'contextindex' is not recognized` | واجهة CLI غير متاحة عبر `PATH` لدى الوكيل. | استخدم المسار الكامل لـ `contextindex(.exe)`. |
| عن بُعد: `401 Unauthorized` | مفتاح API مفقود أو غير صحيح أو منتهي الصلاحية أو ملغى، أو رمز OAuth منتهي الصلاحية. | أنشئ مفتاحًا جديدًا؛ وتحقّق من أن الترويسة هي بالضبط `Authorization: Bearer cix_…` أو `X-Api-Key: cix_…`. راجع [MCP عن بُعد عبر HTTP](./remote-mcp.md#errors). |
| عن بُعد: `429 Too Many Requests` | بُلغ حد معدل الطلبات للمفتاح أو المستخدم. | انتظر عدد الثواني المحدد في `Retry-After`؛ راجع [حدود معدل الطلبات](./remote-mcp.md#rate-limits). |
| عن بُعد: `404` على `/mcp` | نقطة النهاية معطَّلة (`ContextIndex:RemoteMcp:Enabled=false`)، أو لا يمرّر الوكيل الوسيط المسار. | فعّلها، أو أصلح مسار التوجيه في الوكيل الوسيط. |
| عن بُعد: `406 Not Acceptable` | العميل (أو أداة اختبار) لا يقبل `text/event-stream`. | أرسل `Accept: application/json, text/event-stream`. |
| تحتوي المقاطع على `http://localhost:…` على خادم | فُتحت الصفحة عبر `localhost`. | عيّن `ContextIndex:PublicBaseUrl`، أو افتح الصفحة عبر العنوان العام. |

## صفحات ذات صلة {#related-pages}

- [MCP](./index.md): مقارنة بين الاتصال المحلي والاتصال عن بُعد، وما لا يفعله الخادم أبدًا.
- [MCP عن بُعد عبر HTTP](./remote-mcp.md): مفاتيح API وOAuth والحدود والأخطاء.
- [مرجع الأدوات](./tools.md).
- [الوصول عبر API](../user-guide/api-access.mdx): إنشاء مفاتيح API وإلغاؤها.
- [contextindex mcp](../cli/mcp.md).
