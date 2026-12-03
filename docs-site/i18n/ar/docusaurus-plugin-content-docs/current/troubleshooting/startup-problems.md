---
title: "ContextIndex لا يبدأ التشغيل"
description: "ينهي مضيف الويب عمله عند بدء التشغيل أو يتعذّر الوصول إلى الصفحة: المنافذ، وأسماء المضيفين، وترقيات قاعدة البيانات، وأخطاء التكوين، ودليل البيانات، ومكتبات النظام المفقودة."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

عندما لا يبدأ ContextIndex التشغيل، تجد السبب في **سجل** مضيف الويب: نافذة وحدة التحكم (شغّله من طرفية كي لا تُغلق النافذة)، أو سجل systemd (`journalctl -u contextindex`)، أو ملف سجل وكيل التشغيل، أو `docker compose logs contextindex`.
ويخزّن ContextIndex أثناء تشغيله سجله أيضًا في `<data>/logs` ([مخزن السجلات المحلي](../administration/observability#local-log-store))، لكن بدء التشغيل الذي يفشل
مبكرًا قد لا يترك فيه شيئًا، فاطّلع أولًا على المخرجات المذكورة أعلاه.

## السطور الأولى عند بدء التشغيل بنجاح {#the-first-lines-of-a-healthy-start}

```text
info: ContextIndex.Startup[0]
      ContextIndex data directory: <folder>; database: Sqlite (default); deployment mode: Local
info: Microsoft.Hosting.Lifetime[14]
      Now listening on: http://127.0.0.1:5184
info: Microsoft.Hosting.Lifetime[0]
      Application started. Press Ctrl+C to shut down.
```

تحقّق من دليل البيانات وقاعدة البيانات في السطر الأول: تنتج كثير من بلاغات «فقدان البيانات» عن تشغيل البرنامج بحساب آخر أو بقيمة مختلفة لـ `ContextIndex__DataDirectory`، مما يجعله يرى تثبيتًا آخر (فارغًا). يبيّن `database:` المزوّد ومصدر اختياره: `default`، أو `database.json` (اختير أثناء الإعداد)، أو `configuration`.

## الرسائل عند بدء التشغيل {#messages-at-start}

| الرسالة في السجل | السبب | الحل |
|---|---|---|
| *Failed to bind to address http://127.0.0.1:5184: address already in use.* | يستخدم المنفذ برنامج آخر أو نسخة ثانية من ContextIndex. | أوقفه، أو ابدأ التشغيل باستخدام `--urls http://127.0.0.1:<port>` (أو `ASPNETCORE_URLS`). |
| `The PostgreSQL management database needs an upgrade to this ContextIndex version (…)` | إصدار جديد يعمل على قاعدة بيانات PostgreSQL، ومضيف الويب لا يرقّي PostgreSQL دون نسخة احتياطية. | [أنشئ نسخة احتياطية ونفّذ الترحيل](../installation/upgrading#postgresql-direct-installation-or-server). |
| `The management database was upgraded by a newer ContextIndex version: …` | شُغّل إصدار أقدم على قاعدة بيانات أحدث. | شغّل الإصدار الأحدث، أو [ارجع إلى الإصدار السابق](../installation/upgrading#rollback). |
| `The database schema needs an upgrade (…), and automatic migrations are disabled (ContextIndex:Database:Migrations:AutomaticUpgrade=Never). Run 'contextindex migrate' first.` | `AutomaticUpgrade=Never`. | `contextindex migrate`. |
| `The configured database contains tables but no ContextIndex migration history. …` | تشير سلسلة الاتصال إلى قاعدة بيانات تطبيق آخر. | استخدم قاعدة بيانات فارغة. |
| خطأ ترقية يذكر المساحة الناقصة | تتطلّب ترقية SQLite نسخة احتياطية متحقَّقًا منها، ولا توجد مساحة كافية على القرص. | حرّر مساحة على محرك الأقراص الذي يحتوي على دليل البيانات (أو مجلد النسخ الاحتياطي)، ثم ابدأ التشغيل مجددًا. |
| `ContextIndex:Oidc requires Authority and ClientId when enabled.` | تسجيل الدخول الموحّد مفعَّل، لكن إعداده غير مكتمل. | أكمل إعداد `ContextIndex:Oidc` أو عطّله. |
| `ContextIndex:TrustedProxies: '…' is not an IP address.` / `ContextIndex:TrustedNetworks: '…' is not a CIDR network (e.g. 10.0.0.0/8).` | إدخال غير صالح للوكيل. | صحّحه. |
| `Couldn't find a valid ICU package installed on the system.` | Linux دون ICU. | ثبّت حزمة ICU في التوزيعة. |
| *Central mode is serving plain HTTP on a non-loopback address. Use HTTPS or a TLS-terminating reverse proxy (and set ContextIndex:AllowInsecureHttp=true only behind such a proxy).* (حرج، يستمر بدء التشغيل) | يستمع الوضع المركزي على عنوان شبكة عبر HTTP. | ضع أمامه وكيلًا عكسيًا ينهي اتصال TLS؛ لا يعمل تسجيل الدخول عبر HTTP غير المشفّر في الوضع المركزي. |
| تحذير بأن جهة إصدار OAuth ستُحدَّد من ترويسة المضيف في الطلب (الوضع المركزي) | لم يُضبط `PublicBaseUrl` ولا `AllowedHosts` صراحةً. عندئذٍ يعيد تسجيل الدخول عن بُعد إلى MCP (OAuth) الاستجابة *503*. | اضبط `ContextIndex:PublicBaseUrl` (أو `AllowedHosts`) وأعد التشغيل. |

تعني أخطاء الأذونات المتعلقة بدليل البيانات (*Access to the path … is denied*) أن الحساب الذي يشغّل ContextIndex لا يمكنه الكتابة في دليل بياناته: صحّح المالك والأذونات، أو اجعل `ContextIndex__DataDirectory` يشير إلى مجلد يملكه الحساب.

## يعمل، لكن الصفحة لا تفتح {#it-runs-but-the-page-does-not-open}

| العَرَض | السبب | الحل |
|---|---|---|
| *This site can't be reached* من حاسوب آخر | يستمع الوضع المحلي على `127.0.0.1` فقط. | استخدم الجهاز نفسه، أو نفق SSH (`ssh -L 5184:127.0.0.1:5184 server`)، أو أعدّ خادمًا ([أوضاع النشر](../administration/deployment-modes)). |
| *400 Bad Request* | لا يقبل الوضع المحلي سوى `localhost` و`127.0.0.1` و`[::1]` أسماءً للمضيف. | استخدم `http://127.0.0.1:5184` أو اضبط `AllowedHosts`. |
| Docker: يتعذّر الوصول إلى الصفحة | يُنشر المنفذ على `127.0.0.1` في **المضيف**؛ لذا يتعذّر الوصول إليه من حاسوب آخر بحكم التصميم. أو أن الحاوية لم تصبح سليمة بعد. | `docker compose ps` (الحالة الصحية)، `docker compose logs contextindex`. |
| تُحمَّل الصفحة، لكنها تظل غير تفاعلية خلف وكيل | لا يمرّر الوكيل اتصالات WebSocket. | اضبط ترقيات اتصال WebSocket (ترويستا `Upgrade` و`Connection`). راجع [Linux](../installation/linux#a-team-server-central-mode-behind-a-reverse-proxy). |
| تعرض كل صفحة شاشة الإعداد | لا يوجد مستخدم في دليل البيانات وقاعدة البيانات **هذين**. | تحقّق من السطر الأول في السجل؛ راجع [مشكلات تسجيل الدخول ← إعداد التشغيل الأول](./sign-in-problems#the-first-run-setup). |

يستجيب `/health` دون تسجيل الدخول، وهو العنوان المناسب للمراقبة وفحوصات الحالة الصحية للحاويات.

## صفحات ذات صلة {#related-pages}

- [الترقية](../installation/upgrading)
- [التثبيت على Windows](../installation/windows)، [Linux](../installation/linux)، [macOS](../installation/macos)، [Docker](../installation/docker)
- [دليل البيانات](../administration/data-directory)
