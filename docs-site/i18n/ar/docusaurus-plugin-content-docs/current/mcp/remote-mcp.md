---
title: MCP عن بُعد عبر HTTP
description: نقطة النهاية /mcp لمضيف الويب – مفاتيح API، وخادم تفويض OAuth 2.1 المضمّن مع الاكتشاف وPKCE والموافقة والتسجيل الديناميكي للعملاء، وحدود المعدل، والتحليلات، والإعدادات، وجميع الأخطاء.
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

يوفّر مضيف ويب ContextIndex قيد التشغيل MCP عبر **Streamable HTTP** على `/mcp`، للوكلاء على أجهزة أخرى أو في حاويات أو لفريق بأكمله. يخضع كل طلب للمصادقة وحدود المعدل، ويقتصر على مشاريع المستخدم الذي يرسله. تتناول هذه الصفحة كيفية مصادقة الجهات المستدعية، والحدود المطبّقة، ومعنى كل خطأ.

## نقطة النهاية {#the-endpoint}

| | |
|---|---|
| العنوان | `<base URL>/mcp`، مثل `https://contextindex.example.org/mcp`. يعرض حقل <span class="ci-ui" data-key="Endpoint">نقطة النهاية</span> في صفحة [عمليات التكامل وMCP](./connect-a-client.md#remote-http-tab) عنوانك. |
| الطرق | `POST` · `GET` · `DELETE` |
| ترويسات الطلب | `Content-Type: application/json`، و`Accept: application/json, text/event-stream`، وبيانات الاعتماد |
| الاستجابة | `text/event-stream` مع حدث `message` واحد لكل طلب |
| مفتاح التفعيل | `ContextIndex:RemoteMcp:Enabled` (القيمة الافتراضية `true`). عند ضبطه على `false`، لا يكون `/mcp` موجودًا وتعرض صفحة «المطورون» تحذيرًا. |

يُستخدم `ContextIndex:PublicBaseUrl` بوصفه عنوان URL الأساسي عند تعيينه، وإلا فيُستخدم مخطط الطلب ومضيفه. عند التشغيل خلف وكيل عكسي، اضبط `PublicBaseUrl` (والوكلاء الموثوقين) بحيث تشير بيانات تعريف OAuth والمقتطفات المُنشأة إلى العنوان العام؛ راجع [أوضاع النشر](../administration/deployment-modes.mdx).

## من يمكنه استدعاؤها {#authentication}

| بيانات الاعتماد | كيفية إرسالها | النتيجة |
|---|---|---|
| **مفتاح API** | `Authorization: Bearer cix_…` أو `X-Api-Key: cix_…` | صلاحية القراءة لمالك المفتاح، مع إمكانية تقييدها بمشاريع المفتاح |
| **رمز وصول OAuth** | `Authorization: Bearer <token>` | صلاحية القراءة للمستخدم الذي سجّل الدخول، بعد الموافقة |
| جلسة المتصفح | ملف تعريف ارتباط الجلسة لواجهة الويب | صلاحية القراءة للمستخدم (مفيدة فقط للأدوات التي تعمل في المتصفح على الأصل نفسه) |

تمنح جميعها وصولًا **للقراءة فقط** على `/mcp`: فالأدوات المدمجة تقرأ فقط، ولا تحمل مفاتيح API ورموز OAuth أبدًا صلاحيات المسؤول ولا حق إدارة مشروع (منحة Manage)، حتى عندما تكون مملوكة لمسؤول. تسري تغييرات الأذونات (المنح والأدوار وتعطيل الحساب) خلال 20 ثانية.

الاستثناء الوحيد هو النطاق `mcp:write` (إعداد في مفتاح API أو نطاق OAuth يوافق عليه المستخدم): يتيح **لأدوات MCP في المكوّنات الإضافية** التي تغيّر البيانات أن تعمل ضمن المشاريع التي يحق للمستخدم إدارتها، بعد أن يفعّل مسؤول هذه الأدوات ضمن [نقاط التوسعة](../administration/plugins.mdx#extension-points). ويُسجَّل كل استدعاء من هذا النوع في سجل التدقيق.

### مفاتيح API {#api-keys}

مفاتيح API هي أبسط بيانات اعتماد للوكلاء. ينشئ كل مستخدم مفاتيحه الخاصة في صفحة [الوصول عبر API](../user-guide/api-access.mdx) (في التنقل الجانبي <span class="ci-ui" data-key="NavDevelopers">المطورون</span> ← <span class="ci-ui" data-key="NavApiAccess">الوصول عبر API</span>)، أو باستخدام `POST /api/v1/account/api-keys` من جلسة المتصفح.

| الخاصية | القاعدة |
|---|---|
| التنسيق | `cix_` متبوعة بـ43 محرفًا عشوائيًا (32 بايت عشوائيًا، بترميز Base64 URL). لا تُخزَّن سوى بصمة تجزئة SHA-256. |
| العرض | **مرة واحدة**، عند إنشاء المفتاح. بعد ذلك، لا تظهر سوى بادئته العامة (أول 12 محرفًا). |
| الاسم | من 1 إلى 100 محرف. |
| انتهاء الصلاحية | من 1 إلى 3650 يومًا، أو دون انتهاء صلاحية. تُرفض المفاتيح منتهية الصلاحية. |
| المشاريع | جميع المشاريع التي يستطيع المالك قراءتها، أو مجموعة مختارة منها. يجب أن يستطيع المالك قراءة كل مشروع مختار. |
| المالك | يؤدي تعطيل حساب المالك أو قفله أو حذفه إلى جعل المفتاح غير قابل للاستخدام. |
| الإبطال | فوري، من صفحة الوصول عبر API أو باستخدام `DELETE /api/v1/account/api-keys/{id}`؛ يمكن للمسؤولين إبطال مفتاح أي مستخدم. |
| آخر استخدام | يُسجَّل مرة واحدة كل 5 دقائق على الأكثر؛ ويظهر في صفحتي الوصول عبر API وعمليات التكامل وMCP. |

صيغتا الترويسة متكافئتان. يجب كتابة `Authorization: Bearer` بهذه الصيغة بالضبط، وأن يبدأ المفتاح بـ`cix_`؛ وتُعامَل أي قيمة أخرى في `Authorization: Bearer` بوصفها رمز OAuth.

:::warning[أبقِ المفاتيح خارج المستودعات]

غالبًا ما تُضمَّن ملفات الإعدادات مثل `.mcp.json` أو `.cursor/mcp.json` في إيداعات Git. أشِر إلى المفتاح عبر متغير بيئة (`${CONTEXTINDEX_API_KEY}` في Claude Code، و`${input:…}` في VS Code)، أو احتفظ بالملف خارج المستودع. يُبطَل المفتاح المسرَّب من صفحة الوصول عبر API؛ ولا يلزم تغيير أي شيء آخر.

:::

### OAuth {#oauth}

يتضمن ContextIndex **خادم تفويض OAuth 2.1** (OpenIddict) يتبع مواصفة تفويض MCP. لا يحتاج العملاء الذين يدعمون OAuth في MCP (Claude Code وVS Code وغيرهما) سوى إلى عنوان URL: يكتشفون الخادم، ويتيحون للمستخدم تسجيل الدخول عبر المتصفح، ويحدّثون رموزهم بأنفسهم. لا حاجة إلى نسخ أي مفتاح يدويًا. الخادم مفعَّل افتراضيًا (`ContextIndex:OAuth:Enabled`).

#### كيف يسجّل العميل الدخول {#oauth-flow}

1. يستدعي العميل `/mcp` دون رمز، ويتلقى `401` مع
   `WWW-Authenticate: Bearer resource_metadata="<base URL>/.well-known/oauth-protected-resource/mcp"`.
2. يقرأ **بيانات تعريف المورد المحمي** (RFC 9728) على ذلك العنوان (وتتوفر أيضًا على
   `/.well-known/oauth-protected-resource`):

   ```json
   {
     "resource": "https://contextindex.example.org/mcp",
     "authorization_servers": ["https://contextindex.example.org/"],
     "bearer_methods_supported": ["header"],
     "scopes_supported": ["contextindex.read", "mcp:write"],
     "resource_name": "ContextIndex",
     "resource_documentation": "https://contextindex.example.org/developers"
   }
   ```

3. يقرأ **بيانات تعريف خادم التفويض** على `/.well-known/oauth-authorization-server` (أو
   `/.well-known/openid-configuration`): جهة الإصدار، ونقاط النهاية، و`code_challenge_methods_supported: ["S256"]`، والنطاقات، و`registration_endpoint` عند تفعيل التسجيل الديناميكي. كل عميل عام (يستخدم PKCE دون سر)، لذا لا تتضمن قائمتا `token_endpoint_auth_methods_supported` و`revocation_endpoint_auth_methods_supported` سوى `none`.
4. يسجّل نفسه إذا لم يكن لديه معرّف عميل بعد وكان [التسجيل الديناميكي](#dynamic-client-registration) مفعَّلًا.
5. يفتح المتصفح على `/connect/authorize` باستخدام **تدفق رمز التفويض وPKCE** (`S256` فقط)، والنطاقات، و`resource=<base URL>/mcp` (RFC 8707).
6. يسجّل المستخدم الدخول إلى ContextIndex (بحساب محلي أو عبر تسجيل الدخول الموحّد للشركة)، ثم يستجيب إلى [صفحة الموافقة](#consent).
7. يستبدل العميل رمز التفويض على `/connect/token` ويتلقى رمز وصول، ورمز تحديث عند استخدام `offline_access`.
8. يستدعي `/mcp` مع `Authorization: Bearer <access token>`.

#### نقاط النهاية {#oauth-endpoints}

| نقطة النهاية | الغرض |
|---|---|
| `/.well-known/oauth-protected-resource/mcp`، `/.well-known/oauth-protected-resource` | بيانات تعريف المورد المحمي (RFC 9728) |
| `/.well-known/oauth-authorization-server`، `/.well-known/openid-configuration` | بيانات تعريف خادم التفويض |
| `/.well-known/jwks` | مفاتيح التوقيع العامة |
| `/connect/authorize` | التفويض (GET أو POST)؛ يتيح للمستخدم تسجيل الدخول ويعرض صفحة الموافقة |
| `/connect/token` | نقطة نهاية الرموز: تدعم منحتي `authorization_code` و`refresh_token` فقط |
| `/connect/revoke` | إبطال الرموز (RFC 7009) |
| `/connect/register` | التسجيل الديناميكي للعملاء (RFC 7591)؛ تُرجع `404` ما لم تكن مفعَّلة |

#### النطاقات {#scopes}

| النطاق | يظهر في صفحة الموافقة باسم | المعنى |
|---|---|---|
| `contextindex.read` | <span class="ci-ui" data-key="OAuthScopeRead">البحث في معرفة مشاريعك وقراءتها</span> | نطاق القراءة. يُمنح دائمًا، حتى عندما لا يطلبه العميل. مطلوب في كل رمز. |
| `mcp:write` | <span class="ci-ui" data-key="OAuthScopeMcpWrite">تغيير البيانات في المشاريع التي تديرها عبر أدوات MCP في المكوّنات الإضافية</span> | فقط عند طلبه والموافقة عليه. على `/mcp` فقط، لأدوات MCP الخاصة بالمكوّنات الإضافية التي تغيّر البيانات؛ ويبقى HTTP API للقراءة فقط. |
| `openid` | <span class="ci-ui" data-key="OAuthScopeOpenId">تأكيد هويتك</span> | تسجيل الدخول عبر OpenID Connect |
| `profile` | <span class="ci-ui" data-key="OAuthScopeProfile">اسم المستخدم</span> | اسم المستخدم في رمز الهوية |
| `offline_access` | <span class="ci-ui" data-key="OAuthScopeOffline">البقاء متصلًا حتى الإبطال (رموز التحديث)</span> | إصدار رمز تحديث |

تُتجاهَل النطاقات الأخرى المطلوبة. ويمكن للعملاء المسجَّلين قبل وجود `mcp:write` طلبه أيضًا: يضيف ContextIndex النطاق إلى كل عميل عند بدء التشغيل (ويُسجَّل باسم `oauth.client-updated`)، ويبقى القرار للمستخدم في صفحة الموافقة.

#### صفحة الموافقة {#consent}

بعد تسجيل الدخول، يرى المستخدم <span class="ci-ui" data-key="OAuthConsentTitle">تفويض التطبيق</span>:

- <span class="ci-ui">يطلب &lt;اسم العميل&gt; الوصول إلى ContextIndex بهوية &lt;المستخدم&gt;.</span>
- <span class="ci-ui">معرّف العميل &lt;المعرّف&gt;، وستعود بعدها إلى &lt;العنوان&gt;.</span>: تحقّق من أن العنوان يخص أداتك (للوكيل المحلي، `http://127.0.0.1:…` أو `http://localhost:…`).
- للعملاء الذين سجّلوا أنفسهم، يظهر تحذير: <span class="ci-ui" data-key="OAuthConsentDynamicWarning">سجّل هذا التطبيق نفسه بنفسه ولم يراجعه أي مسؤول. لا تتابع إلا إذا كنت أنت من بدأ عملية تسجيل الدخول هذه.</span>
- النطاقات المطلوبة ومعنى كل منها (الجدول أعلاه).
- <span class="ci-ui" data-key="OAuthConsentReadOnly">الوصول للقراءة فقط: يمكن للتطبيق البحث في المشاريع التي يمكنك الوصول إليها وقراءتها، لكنه لا يستطيع أبدًا تغيير البيانات أو إدارة ContextIndex. ينتهي الوصول عند تغيير كلمة المرور أو عندما يزيل أحد المسؤولين التطبيق.</span>
  وعندما يطلب العميل `mcp:write`، يحلّ محله تحذير: <span class="ci-ui" data-key="OAuthConsentMcpWrite">يطلب التطبيق أيضًا تغيير البيانات: يمكن لأدوات MCP في المكوّنات الإضافية أن تنشئ المحتوى أو تغيّره أو تحذفه نيابةً عنك في المشاريع التي يحق لك إدارتها. ويُسجَّل كل استدعاء في سجل التدقيق. لا توافق إلا على التطبيقات التي تثق بها.</span>
- الزران <span class="ci-ui" data-key="OAuthConsentDeny">رفض</span> و<span class="ci-ui" data-key="OAuthConsentApprove">السماح بالوصول للقراءة فقط</span> (مع `mcp:write`: <span class="ci-ui" data-key="OAuthConsentApproveWrite">السماح بالوصول</span>).

يُحفَظ القرار لكل مستخدم وعميل ومجموعة نطاقات: عند تسجيل الدخول التالي للعميل نفسه، تُتخطّى الصفحة، ما لم يطلب العميل نطاقًا لم تتم الموافقة عليه بعد (مثل `mcp:write`)، أو يطلب الصفحة مجددًا (`prompt=consent`) أو يكن قد سجّل نفسه (يطلب العملاء الذين سجّلوا أنفسهم الموافقة دائمًا). يُرجع <span class="ci-ui" data-key="OAuthConsentDeny">رفض</span> خطأ OAuth `access_denied` إلى العميل. عندما يكون الطلب غير صالح أو العميل غير معروف، تعرض الصفحة
<span class="ci-msg" data-key="OAuthConsentInvalid">طلب التفويض هذا غير صالح أو أن التطبيق غير مسجَّل.</span>

#### الرموز {#tokens}

| | مدة الصلاحية | الإعداد |
|---|---|---|
| رمز التفويض | دقيقتان | – |
| رمز الوصول | 60 دقيقة | `ContextIndex:OAuth:AccessTokenLifetimeMinutes` (5–1440) |
| رمز التحديث | 14 يومًا، تتجدد عند كل استخدام | `ContextIndex:OAuth:RefreshTokenLifetimeDays` (1–365) |

- رموز الوصول **مرتبطة بالمورد** `<base URL>/mcp` (الجهة المستهدفة بها)، وتتضمن `contextindex.read`. تعمل على `/mcp` وعلى نقاط نهاية القراءة في [HTTP API](../http-api/authentication.md)، ولا تعمل مطلقًا على نقاط نهاية التسيير أو الإدارة.
- يُعاد التحقق من المستخدم مع كل طلب. يؤدي **تعطيل الحساب أو قفله أو حذفه، أو تغيير كلمة المرور أو الدور** إلى إبطال جميع رموز المستخدم ورموز التحديث التابعة له دفعة واحدة (يحمل الرمز بصمة لختم أمان الحساب).
- يؤدي **حذف العميل** ضمن <span class="ci-ui" data-key="OAuthClients">عملاء OAuth</span> إلى إبطال الموافقات الممنوحة له وجميع رموزه.
- يمكن للعملاء إبطال رموزهم على `/connect/revoke`.
- تُوقَّع الرموز وتُشفَّر بمفاتيح RSA يُنشئها ContextIndex مرة واحدة ويخزّنها في `<data directory>/keys/oauth-*.key`، مشفَّرة باستخدام ASP.NET Core Data Protection. يمكن للمشغّلين توفير شهادات PKCS#12 بدلًا منها (`ContextIndex:OAuth:SigningCertificatePath` و`EncryptionCertificatePath` وكلمتي المرور لهما).

#### العملاء المسجَّلون {#registered-clients}

يسجّل المسؤول عملاء OAuth ضمن <span class="ci-ui" data-key="NavDevelopers">المطورون</span> ← <span class="ci-ui" data-key="OAuthClients">عملاء OAuth</span>
(`/admin/oauth-clients`، راجع [عملاء OAuth](../administration/oauth-clients.mdx))، أو باستخدام `POST /api/v1/admin/oauth-clients`. العملاء **عامّون** (دون سر)، ويجب أن يستخدموا PKCE، ولا يُسمح لهم إلا باستخدام منحتي رمز التفويض ورمز التحديث.

| الحقل | القاعدة والرسالة |
|---|---|
| معرّف العميل | اختياري؛ يُنشأ بصيغة `mcp-` متبوعة بـ20 محرفًا سداسيًا عشريًا عند تركه فارغًا. <span class="ci-msg">The client ID must be 3-100 characters (letters, digits, '.', '_', ':', '-').</span> مكرر: <span class="ci-msg">An OAuth client with ID '…' already exists.</span> |
| الاسم المعروض | <span class="ci-msg">A display name of 1-100 characters is required.</span> يظهر في صفحة الموافقة. |
| عناوين URI لإعادة التوجيه | من 1 إلى 10 (<span class="ci-msg">At least one redirect URI is required.</span>، <span class="ci-msg">At most 10 redirect URIs are allowed.</span>). يجب أن يكون كل عنوان مطلقًا (<span class="ci-msg">'…' is not an absolute URI.</span>)، وألا يتضمن جزءًا محددًا أو معلومات مستخدم (<span class="ci-msg">'…' must not contain a fragment or user info.</span>)، وأن يستخدم `https` أو `http://127.0.0.1` أو `http://[::1]` أو `http://localhost` أو مخططًا للاستخدام الخاص بصيغة اسم نطاق معكوس مثل `com.example.app:/oauth` (وإلا تظهر <span class="ci-msg">'…' is not allowed: use https, http://127.0.0.1, http://[::1] or http://localhost, or a reverse-domain private-use scheme.</span>). |

:::tip[عناوين URI لإعادة التوجيه إلى الاسترجاع المحلي دون منفذ]

يستمع وكلاء سطر الأوامر على منفذ محلي عشوائي لتلقي إعادة التوجيه. سجّل عنوان الاسترجاع المحلي **دون منفذ**، مثل
`http://127.0.0.1/callback` أو `http://localhost/callback`: يقبل عنوان URI بهذه الصيغة أي منفذ (RFC 8252). زوّد الوكيل بمعرّف العميل إذا لم يستطع تسجيل نفسه.

:::

#### التسجيل الديناميكي للعملاء {#dynamic-client-registration}

يسجّل كثير من عملاء MCP أنفسهم (RFC 7591) بدلًا من طلب معرّف عميل. هذه الميزة **معطَّلة افتراضيًا**: يسجّل المسؤولون العملاء صراحةً. فعّلها باستخدام `ContextIndex:RemoteMcp:AllowDynamicClientRegistration=true`. عندئذٍ:

- يقبل `POST /connect/register` مستند بيانات تعريف العميل بتنسيق JSON، ويُرجع `201` مع `client_id` و`client_id_issued_at` و`client_name` و`redirect_uris` و`grant_types` و`response_types` و`token_endpoint_auth_method: "none"` و`scope`؛
- لا يُقبل سوى العملاء العامّين (تكون قيمة `token_endpoint_auth_method` هي `none` أو يكون الحقل غائبًا)، ومنحتي `authorization_code` و`refresh_token`، ونوع الاستجابة `code`، وعناوين URI لإعادة التوجيه التي تستخدم الاسترجاع المحلي أو HTTPS (لا تُقبل مخططات الاستخدام الخاص)؛ الاسم الافتراضي هو `MCP client`، ويُقتطع إلى 100 محرف؛
- يخضع التسجيل لحدود حسب عنوان العميل كما في تسجيل الدخول (10 مرات كل 5 دقائق افتراضيًا)، ويُسجَّل في سجل التدقيق، ويُشار إلى هؤلاء العملاء في قائمة العملاء بأنهم سجّلوا أنفسهم، وتعرض صفحة الموافقة لهم التحذير دائمًا.

تأتي الأخطاء في مستندات أخطاء OAuth بالحالة `400`:

| `error` | `error_description` |
|---|---|
| `invalid_client_metadata` | <span class="ci-msg">The request body must be a JSON client metadata document.</span> · <span class="ci-msg">Client metadata is required.</span> · <span class="ci-msg">Only public clients (token_endpoint_auth_method=none) can be registered.</span> · <span class="ci-msg">Only the authorization_code and refresh_token grant types are supported.</span> · <span class="ci-msg">Only the code response type is supported.</span> |
| `invalid_redirect_uri` | رسائل عناوين URI لإعادة التوجيه الواردة في الجدول أعلاه |

#### متطلبات نقاط نهاية OAuth {#oauth-requirements}

- **HTTPS.** لا تستجيب `/connect/*` و`/.well-known/*` لطلبات HTTP غير المشفَّرة إلا من عملاء الاسترجاع المحلي (الوضع المحلي، وأجهزة المطورين)، أو عند ضبط `ContextIndex:AllowInsecureHttp=true` (عندما ينتهي اتصال TLS عند وكيل عكسي). وإلا فتُرجع `400` مع
  `{"error":"invalid_request","error_description":"HTTPS is required."}`.
- **عنوان عام ثابت في الوضع المركزي.** في الوضع المركزي، دون `ContextIndex:PublicBaseUrl` ودون تعيين `AllowedHosts` صراحةً، ستُستمد جهة الإصدار من ترويسة `Host` التي يختارها أي عميل. عندئذٍ تُرجع نقاط نهاية OAuth الرمز `503` مع `temporarily_unavailable` و<span class="ci-msg">The OAuth authorization server is unavailable: in central mode its issuer and
  resource must not be taken from the request's Host header. Configure ContextIndex:PublicBaseUrl (or explicit AllowedHosts) and
  restart the server.</span> يُسجَّل النص نفسه بوصفه تحذيرًا عند بدء التشغيل.

## حدود المعدل {#rate-limits}

| ما يخضع للحد | الحد | التقسيم | الإعدادات |
|---|---|---|---|
| `/mcp` وHTTP API | دلو الرموز (token bucket): يُعاد ملؤه بمعدل 240 طلبًا في الدقيقة، مع السماح بدفعات تصل إلى 240 طلبًا (دقيقة كاملة)، ويمكن أن ينتظر حتى 20 طلبًا في قائمة انتظار | مفتاح API، وإلا المستخدم، وإلا عنوان العميل | `ContextIndex:RemoteMcp:RequestsPerMinute`، أو `ContextIndex:RateLimiting:ApiRequestsPerMinute`، و`ApiBurst` (القيمة الافتراضية: عدد الطلبات في الدقيقة)، و`ApiQueueLimit` (20) |
| `/connect/authorize`، `/connect/token`، `/connect/revoke` | 60 في الدقيقة | عنوان العميل | – |
| `/connect/register` (وتسجيل الدخول) | 10 كل 5 دقائق | عنوان العميل | `ContextIndex:RateLimiting:AuthPermitLimit`، و`AuthWindow` |

يتلقى الطلب المرفوض `429 Too Many Requests` مع `Retry-After` (بالثواني) ومستند مشكلة: عنوانه
<span class="ci-msg">Too many requests</span>، وتفاصيله <span class="ci-msg">Too many requests. Wait before retrying.</span> لا يخضع خادم stdio المحلي لأي حد للمعدل. راجع [الإصدارات والحدود](../http-api/versioning.md) للاطلاع على ما يخص HTTP API.

## التحليلات {#analytics}

يُسجَّل كل استدعاء أداة، عبر وسيلتَي النقل، لأغراض [تحليلات MCP](../user-guide/mcp-analytics.mdx): اسم الأداة، ووسيلة النقل (`http` أو
`stdio`)، والنتيجة (نجاح أو خطأ أو إلغاء)، والمدة، وحجما الوسيطات والنتيجة، وعدد تقديري للوحدات النصية (tokens) في النتيجة
(عدد الأحرف ÷ 4)، والمشروع إذا حدّد الاستدعاء مشروعًا واحدًا بالضبط. وتُحدَّد هوية المستدعي اعتمادًا على بيانات الاعتماد المصادَق عليها فقط:
معرّف المستخدم، و**معرّف** مفتاح API، ومعرّف عميل OAuth، وطريقة المصادقة. **لا تُخزَّن الوسيطات والنتائج مطلقًا.**

يُحتفَظ باسم `clientInfo` الذي يبلّغ به العميل عن نفسه بوصفه تسمية غير موثوقة ما دام خيار <span class="ci-ui" data-key="StoreMcpClientLabels">تخزين تسميات عملاء MCP</span> مفعَّلًا
(إعدادات المراقبة؛ أحرف ASCII قابلة للطباعة، بحد أقصى 64 حرفًا). وتؤدي طلبات MCP المرفوضة (401/403) إلى إصدار إشعار تحذيري
عندما يبلغ عددها 20 على الأقل خلال 15 دقيقة (`mcpAuthFailureWarningCount`).

## عملاء HTTP عبر السكربت {#scripted-clients}

تُهيّئ عملاء MCP مثل Claude Code وVS Code جلساتها بنفسها. ويجب أن يفعل السكربت أو البرنامج الصغير الذي يستدعي `/mcp` مباشرةً الشيء نفسه.
يعمل `/mcp` بالجلسات مع العملاء الذين يُهيّئون أنفسهم: الطلب الذي يحمل الترويسة `MCP-Protocol-Version` دون ترويسة `Mcp-Session-Id`
صالحة يتلقى رمز الحالة `400`، لأن طلب `initialize` وحده يستطيع فتح جلسة.

1. **أرسل `initialize` أولاً.** لا ترسل `Mcp-Session-Id` معه. تحمل الاستجابة ترويسة `Mcp-Session-Id`، فاحتفظ بقيمتها.
2. **أرسل `notifications/initialized`** مع ترويسة الجلسة، ثم الطلبات.
3. **أرسل `Mcp-Session-Id` و`MCP-Protocol-Version` في كل طلب لاحق.** استخدم إصدار البروتوكول الذي أرسلته في `initialize`.
4. **عند `404` تكون الجلسة قد انتهت** (أو أُعيد تشغيل الخادم): نفّذ `initialize` من جديد واستخدم معرّف الجلسة الجديد.

يُقبل الطلب الذي لا يحمل `MCP-Protocol-Version` ولا جلسة لاستدعاءات `tools/list` و`tools/call` و`ping`، لذلك يظل أمر `curl` المكوّن من سطر
واحد في [ربط وكيل برمجة](./connect-a-client.md) يعمل. أما السكربتات التي ترسل الترويسة فعليها أن تُهيّئ الجلسة.

```bash
# 1. Initialize; the Mcp-Session-Id header of the response identifies the session
curl -s -D headers.txt https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"my-script","version":"1.0"}}}'
SESSION=$(grep -i '^mcp-session-id:' headers.txt | cut -d' ' -f2 | tr -d '\r')

# 2. Confirm the initialization, then call a tool with the session header
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","method":"notifications/initialized"}'
curl -s https://contextindex.example.org/mcp \
  -H "Authorization: Bearer cix_YOUR_API_KEY" \
  -H "Mcp-Session-Id: $SESSION" \
  -H "MCP-Protocol-Version: 2025-06-18" \
  -H "Content-Type: application/json" \
  -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":2,"method":"tools/list"}'
```

```python
import requests

URL = "https://contextindex.example.org/mcp"
PROTOCOL = "2025-06-18"
HEADERS = {
    "Authorization": "Bearer cix_YOUR_API_KEY",
    "Content-Type": "application/json",
    "Accept": "application/json, text/event-stream",
}

def post(payload, session=None):
    headers = dict(HEADERS)
    if session:
        headers["Mcp-Session-Id"] = session
        headers["MCP-Protocol-Version"] = PROTOCOL
    response = requests.post(URL, headers=headers, json=payload, timeout=30)
    response.raise_for_status()  # 400 and 404 raise here; see the table below
    return response

init = post({"jsonrpc": "2.0", "id": 1, "method": "initialize",
              "params": {"protocolVersion": PROTOCOL, "capabilities": {},
                         "clientInfo": {"name": "my-script", "version": "1.0"}}})
session = init.headers["Mcp-Session-Id"]
post({"jsonrpc": "2.0", "method": "notifications/initialized"}, session)
print(post({"jsonrpc": "2.0", "id": 2, "method": "tools/list"}, session).text)  # an event stream
```

الاستجابة تيار أحداث، كما هو موضّح في [ربط وكيل برمجة](./connect-a-client.md). أغلق الجلسة التي لم تعد تحتاجها بالطلب `DELETE /mcp`
مع ترويسة `Mcp-Session-Id`.

## الأخطاء {#errors}

يُعبَّر عن المشكلات في الطلب نفسه بحالات HTTP، أما المشكلات داخل استدعاء الأداة فيُعبَّر عنها **بنتائج الأداة** مع `isError: true` (راجع
[مرجع الأدوات](./tools.md#errors)).

| الحالة | متى تحدث | الإجراء المطلوب |
|---|---|---|
| `401` مع `WWW-Authenticate: Bearer resource_metadata="…"` | لا توجد بيانات اعتماد | أرسل مفتاح API، أو دع العميل ينفّذ تدفق OAuth. |
| `401` مع `error="invalid_token"`، `error_description="The access token is invalid, expired or revoked."` | رمز OAuth منتهي الصلاحية أو ملغى أو صادر لمورد آخر أو لا يتضمن `contextindex.read` أو طرأ تغيير على مستخدمه | يجدّد العميل الرمز أو يسجّل الدخول مجددًا. |
| `401` مع `WWW-Authenticate: Bearer realm="ContextIndex", error="invalid_token", error_description="The API key is invalid, expired or revoked."` | مفتاح API غير معروف أو منتهي الصلاحية أو ملغى، أو حساب مالك المفتاح معطَّل | أنشئ مفتاحًا جديدًا. |
| `404` | `RemoteMcp:Enabled=false`، أو أن الوكيل لا يمرّر `/mcp` | فعّل الخيار أو أصلح الوكيل. |
| `400` مع النص `Bad Request: A new session can only be created by an initialize request.` | طلب يحمل `MCP-Protocol-Version` دون `Mcp-Session-Id` صالح، وهو ما يرسله سكربت لم يُهيّئ الجلسة | أرسل `initialize` أولاً؛ انظر [عملاء HTTP عبر السكربت](#scripted-clients). |
| `404` بعد إصدار جلسة | انتهت الجلسة أو أُعيد تشغيل الخادم | أعد التهيئة؛ انظر [عملاء HTTP عبر السكربت](#scripted-clients). |
| `406` | ترويسة `Accept` لا تتضمن `application/json` أو `text/event-stream` | أرسل كليهما. |
| `429` | بلوغ حد معدل الطلبات | انتظر عدد الثواني المحدد في `Retry-After`. |
| `400` / `503` على `/connect/*` | متطلب HTTPS أو `PublicBaseUrl` | راجع [متطلبات نقاط نهاية OAuth](#oauth-requirements). |

## إعدادات التكوين {#configuration}

| المفتاح | القيمة الافتراضية | التأثير |
|---|---|---|
| `ContextIndex:RemoteMcp:Enabled` | `true` | إتاحة `/mcp`. |
| `ContextIndex:RemoteMcp:RequestsPerMinute` | `240` | معدل دلو الرموز في API وMCP. |
| `ContextIndex:RemoteMcp:AllowDynamicClientRegistration` | `false` | السماح بالتسجيل الذاتي وفق RFC 7591 على `/connect/register`. |
| `ContextIndex:OAuth:Enabled` | `true` | خادم التفويض المضمّن ورموز OAuth على `/mcp` وAPI القراءة. |
| `ContextIndex:OAuth:AccessTokenLifetimeMinutes` | `60` | 5–1440. |
| `ContextIndex:OAuth:RefreshTokenLifetimeDays` | `14` | 1–365. |
| `ContextIndex:OAuth:SigningCertificatePath` / `…Password`, `EncryptionCertificatePath` / `…Password` | – | شهادات PKCS#12 بدلًا من المفاتيح المُولَّدة. |
| `ContextIndex:PublicBaseUrl` | – | العنوان العام؛ يحدّد المُصدِر والمورد `<PublicBaseUrl>/mcp`. مطلوب لاستخدام OAuth في الوضع المركزي ما لم يُحدَّد `AllowedHosts` صراحةً. |
| `ContextIndex:AllowInsecureHttp` | `false` | قبول HTTP غير المشفّر على نقاط نهاية OAuth (مع إنهاء TLS لدى وكيل). |

عند استخدام المفاتيح في صورة متغيرات بيئة، تتحول `:` إلى `__` (مثلًا `ContextIndex__RemoteMcp__AllowDynamicClientRegistration=true`). للاطلاع على جميع المفاتيح:
[مرجع الإعدادات](../administration/configuration-reference.mdx).

## صفحات ذات صلة {#related-pages}

- [ربط وكيل برمجة](./connect-a-client.md).
- [مرجع الأدوات](./tools.md).
- [الوصول عبر API](../user-guide/api-access.mdx) و[عملاء OAuth](../administration/oauth-clients.mdx).
- [المصادقة في HTTP API](../http-api/authentication.md).
- [تعزيز الأمان](../administration/security-hardening.md).
