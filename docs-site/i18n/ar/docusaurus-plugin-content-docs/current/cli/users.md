---
title: "المستخدمون: setup-admin, setup-token, reset-password, reset-sign-in-methods, unlock"
description: "أنشئ المسؤول الأول دون متصفح، وأصدر رمز إعداد جديدًا، وأعد تعيين كلمة مرور منسية أو طرق تسجيل دخول مفقودة، وألغِ قفل تسجيل الدخول من سطر الأوامر."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 */}

تدير هذه الأوامر الحسابات المحلية من خلال الوصول المباشر إلى دليل البيانات: للتثبيتات دون واجهة تفاعلية، والإعداد باستخدام البرامج النصية، والحالات التي يُقفل فيها حساب مسؤول. وهي مخصصة **للحسابات المحلية** (اسم المستخدم وكلمة المرور)؛ أما المستخدمون الذين يسجّلون الدخول عبر SSO في الشركة، فيديرهم موفّر الهوية.

```text
contextindex setup-admin [user] [--display-name <name>] [--email <address>]
contextindex setup-token [--new]
contextindex reset-password <user>
contextindex reset-sign-in-methods <user>
contextindex unlock <user>
```

تتوفر الأوامر `reset-password` و`unlock` و`reset-sign-in-methods` أيضًا ضمن أوامر `users …` ([مرجع الأوامر](./reference.mdx#users))،
وهي تعمل كذلك مع خادم قيد التشغيل.

مثل جميع الأوامر، تقبل هذه الأوامر `--data <folder>` لتحديد دليل البيانات ([مرجع CLI](./index.md)). شغّلها باستخدام الحساب الذي يشغّل مضيف الويب، ومع دليل بياناته، وإلا فستُجري تغييرات على تثبيت آخر قد يكون فارغًا.

## كلمات المرور {#passwords}

يأخذ `setup-admin` و`reset-password` كلمة المرور من متغير البيئة **`CONTEXTINDEX_ADMIN_PASSWORD`** عند تعيينه، وإلا فيطلبان منك إدخالها في الطرفية دون إظهارها (يعمل مفتاح Backspace، وينهي مفتاح Enter الإدخال).

- مطالبات الإدخال: <span class="ci-msg">Administrator password (min. 12 characters):</span> و<span class="ci-msg">New password (min. 12
  characters):</span>. تُطلب كلمة المرور **مرة واحدة**؛ ولا يُطلب تأكيدها، لذا أدخلها بعناية.
- عند إعادة توجيه الإدخال (برنامج نصي، أو أنبوب، أو `docker compose exec -T`)، لا تظهر مطالبة إدخال ويتوقف الأمر مع الرسالة
  <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span>
- قواعد كلمة المرور هي نفسها في تطبيق الويب: **12 حرفًا** على الأقل، تتضمن **4 أحرف مختلفة** على الأقل؛ ولا يُشترط استخدام فئات معينة من الأحرف. يمكنك استخدام عبارة مرور طويلة.

:::warning[أبقِ كلمة المرور خارج سجل الأوامر والسجلات]

يُحفظ متغير البيئة الذي تعيّنه في سطر الأوامر في سجل أوامر بيئة الأوامر. فضّل مطالبة الإدخال في الجلسات التفاعلية؛ وفي البرامج النصية، اقرأ القيمة من مخزن أسرار، وألغِ تعيين المتغير بعد ذلك.

:::

## setup-admin {#setup-admin}

ينشئ **المسؤول الأول** لتثبيت لا يحتوي على أي مستخدمين بعد: وهو الحساب نفسه الذي تنشئه في خطوة الحساب ضمن [إعداد التشغيل الأول](../getting-started/first-run-setup).

| الوسيطة / الخيار | القيمة الافتراضية | التأثير |
|---|---|---|
| `user` | `admin` | اسم مستخدم المسؤول. |
| `--display-name <name>` | اسم المستخدم | الاسم الظاهر في الواجهة. |
| `--email <address>` | لا شيء | عنوان بريد إلكتروني اختياري. عند تقديمه، يُخزَّن بوصفه مؤكّدًا. |

عند النجاح: <span class="ci-msg">Administrator '&lt;user&gt;' created.</span> (وسطر السجل
<span class="ci-msg">First-run setup completed: administrator '&lt;user&gt;' created</span>)، ثم تُطبع **10 رموز استرداد** للمسؤول، ولا تُطبع إلا هذه المرة:

```text
Administrator 'admin' created.

Recovery codes (shown only now - save them somewhere safe, e.g. a password manager or a printout):

   1. k7m2q-xr4td
   2. …
  10. …

If you forget your password, you can reset it only with one of these codes (each works once; sign-in page:
'Use a recovery code'), by another administrator, or on the server with 'contextindex reset-password'.
A reset link by e-mail exists only when e-mail (SMTP) is set up under Administration > Notifications.
```

بعد ذلك، يعرض تطبيق الويب صفحة تسجيل الدخول بدلًا من صفحة الإعداد؛ ولا تعود هناك حاجة إلى رمز الإعداد. في البرامج النصية، خزّن الرموز في مخزن الأسرار بدلًا من سجل البناء.

:::info[ما كان سيطلبه الإعداد عبر المتصفح أيضًا]

ينشئ `setup-admin` الحساب فقط. وتحتفظ الخيارات الأخرى لإعداد التشغيل الأول بقيمها الافتراضية: تُستخدم قاعدة البيانات التي [يستخدمها CLI دائمًا](./index.md#the-database) (المضبوطة في التكوين، وإلا المحفوظة في `database.json`، وإلا SQLite في دليل البيانات)، ويمكنك تغيير بقية الإعدادات لاحقًا ضمن *الإدارة*. لاستخدام PostgreSQL منذ البداية، عيّن `ContextIndex__Database__Provider` و`ContextIndex__Database__ConnectionString` لكلٍّ من CLI وتطبيق الويب قبل تشغيل `setup-admin`.

:::

| الرسالة | رمز الخروج | السبب والحل |
|---|---|---|
| <span class="ci-msg">error: An administrator already exists.</span> | `2` | يحتوي التثبيت على مستخدمين بالفعل. سجّل الدخول، أو استخدم `reset-password`. |
| <span class="ci-msg">error: Validation failed: password: Passwords must be at least 12 characters.</span> | `2` | كلمة المرور قصيرة جدًا. يُبلَّغ عن قواعد كلمة المرور الأخرى بالطريقة نفسها، مثل <span class="ci-msg">Passwords must use at least 4 different characters.</span> |
| <span class="ci-msg">error: Set CONTEXTINDEX_ADMIN_PASSWORD when input is redirected.</span> | `2` | لا تتوفر طرفية لعرض مطالبة الإدخال. |

Docker، دون طرفية:

```bash
docker compose exec -T -e CONTEXTINDEX_ADMIN_PASSWORD='<password>' contextindex contextindex setup-admin admin
```

مع طرفية (يطلب كلمة المرور):

```bash
docker compose exec contextindex contextindex setup-admin admin --display-name "Ada Admin" --email ada@example.org
```

## setup-token {#setup-token}

يعرض **رمز الإعداد** الذي يُستخدم مرة واحدة لتثبيت جديد أو يجدّده ([إعداد التشغيل الأول](../getting-started/first-run-setup#the-setup-token)).
يفيد عند انتهاء صلاحية الرمز الموجود في السجل أو تعذّر الوصول إلى السجل.

| الأمر | التأثير |
|---|---|
| `contextindex setup-token` | يبيّن ما إذا كان الرمز صالحًا: <span class="ci-msg">A setup token is valid until ….</span> أو <span class="ci-msg">The last setup token has expired.</span> أو <span class="ci-msg">No setup token has been issued yet.</span>، ويبيّن أين يطبعه الخادم. لا تُخزَّن إلا قيمة التجزئة، لذا لا يمكن عرض الرمز نفسه مجددًا. |
| `contextindex setup-token --new` | يصدر رمزًا جديدًا ويطبعه داخل الإطار نفسه الذي يستخدمه الخادم (مع عنوان الإعداد عند تعيين `ContextIndex:PublicBaseUrl`). يتوقف الرمز السابق عن العمل. يُسجَّل في سجل التدقيق باسم `setup.token-issued` (ولا تُسجَّل القيمة أبدًا). |

```bash
sudo -u contextindex contextindex setup-token --new --data /var/lib/contextindex   # Linux service
docker compose exec contextindex contextindex setup-token --new                    # Docker
```

| الرسالة | رمز الخروج | السبب |
|---|---|---|
| <span class="ci-msg">error: Setup is complete: an administrator exists, so no setup token is needed or accepted.</span> | `2` | اكتمل الإعداد؛ سجّل الدخول بدلًا من ذلك. |

## reset-password {#reset-password}

يعيّن كلمة مرور جديدة لمستخدم محلي، و**يلغي القفل** ويعيد تعيين عدّاد محاولات تسجيل الدخول الفاشلة. يُسجَّل خروج المستخدم من جلساته الحالية (يتغير طابع الأمان)، وتُسجَّل إعادة التعيين في سجل التدقيق (`user.password-reset`، والمنفّذ `cli`).

المخرجات: <span class="ci-msg">Password reset; the account is unlocked and existing sessions are signed out.</span> وللحساب المحلي أيضًا:
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes (the old ones no longer work).</span> تبقى العوامل الثانية ومفاتيح المرور؛ راجع [reset-sign-in-methods](#reset-sign-in-methods).

| الرسالة | رمز الخروج | السبب |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-password &lt;user&gt;</span> | `2` | لم يُحدَّد اسم مستخدم. |
| <span class="ci-msg">error: User not found.</span> | `2` | لا يوجد مستخدم بهذا الاسم (المطلوب اسم المستخدم، وليس اسم العرض أو البريد الإلكتروني). |
| <span class="ci-msg">error: Passwords must be at least 12 characters.</span> | `2` | تخالف كلمة المرور الجديدة إحدى قواعد كلمة المرور (تُسرد عدة قواعد في سطر واحد). |

```bash
contextindex reset-password admin
```

PowerShell 7، مع أخذ كلمة المرور من مطالبة إدخال في بيئة الأوامر تُخفي الأحرف (مثلًا في جلسة عن بُعد دون وحدة تحكم لـ CLI):

```powershell
$env:CONTEXTINDEX_ADMIN_PASSWORD = Read-Host -Prompt "New password" -MaskInput
contextindex reset-password admin
Remove-Item Env:CONTEXTINDEX_ADMIN_PASSWORD
```

## reset-sign-in-methods {#reset-sign-in-methods}

الملاذ الأخير عندما يفقد المستخدم جميع العوامل الثانية (الهاتف، ومفتاح الأمان) **وكذلك** رموز الاسترداد، ولا يستطيع أي مسؤول تنفيذ ذلك من الواجهة ([إعادة تعيين طرق تسجيل الدخول](../administration/users-and-access#reset-sign-in-methods)). يزيل جميع مفاتيح المرور والعوامل الثانية لحساب محلي، وينهي جلساته ويلغي تذكّر أجهزته؛ وعند تسجيل الدخول التالي، يحفظ المستخدم رموز استرداد جديدة ويُعدّ عاملًا ثانيًا مجددًا إذا كان مطلوبًا. لا تتغير كلمة المرور. يُسجَّل في سجل التدقيق باسم `user.sign-in-methods-reset`.

المخرجات: <span class="ci-msg">The second factors and passkeys of '&lt;user&gt;' were removed; existing sessions are signed out.</span>
<span class="ci-msg">At the next sign-in the user saves a new set of recovery codes and sets up a second factor again if one is
required.</span>

| الرسالة | رمز الخروج | السبب |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex reset-sign-in-methods &lt;user&gt;</span> | `2` | لم يُحدَّد اسم مستخدم. |
| <span class="ci-msg">error: User not found.</span> | `2` | اسم المستخدم غير صحيح. |
| <span class="ci-msg">error: The account signs in with an identity provider; its sign-in methods are managed there.</span> | `2` | حساب يستخدم تسجيل الدخول الموحّد. |

## unlock {#unlock}

يلغي **قفل تسجيل الدخول** دون تغيير كلمة المرور. بعد 5 محاولات فاشلة لتسجيل الدخول، يُقفل الحساب لمدة 15 دقيقة؛ وينهي `unlock` هذا القفل فورًا ويعيد تعيين العدّاد. يُسجَّل في سجل التدقيق باسم `user.unlocked`. في واجهة الويب، ينفّذ المسؤولون الإجراء نفسه باستخدام زر [إلغاء القفل](../administration/users-and-access.mdx#unlock-an-account) للحساب المقفل.

المخرجات: <span class="ci-msg">User '&lt;user&gt;' unlocked.</span> ينجح الأمر أيضًا إذا لم يكن الحساب مقفلًا.

| الرسالة | رمز الخروج | السبب |
|---|---|---|
| <span class="ci-msg">error: Usage: contextindex unlock &lt;user&gt;</span> | `2` | لم يُحدَّد اسم مستخدم. |
| <span class="ci-msg">error: User not found.</span> | `2` | اسم المستخدم غير صحيح. |

لا يفعّل `unlock` حسابًا **معطَّلًا**؛ يفعّله مسؤول ضمن *الإدارة ← المستخدمون والوصول*.

## من يمكنه تشغيل هذه الأوامر {#who-may-run-these-commands}

أي شخص يستطيع تشغيل CLI مع الوصول إلى دليل البيانات وقاعدة البيانات. وهذا مقصود في التصميم: فهذه الأوامر هي وسيلة الاسترداد عندما لا يستطيع أي مسؤول تسجيل الدخول. احمِ دليل البيانات (وبيانات اعتماد PostgreSQL) بما يتناسب مع ذلك؛ راجع [الأمان والتدقيق](../administration/security-and-audit.mdx).

## صفحات ذات صلة {#related-pages}

- [إعداد التشغيل الأول](../getting-started/first-run-setup).
- [استرداد كلمة المرور](../administration/password-recovery.mdx): جميع طرق استعادة الوصول إلى الحساب.
- [المستخدمون والوصول](../administration/users-and-access.mdx).
- [مشكلات تسجيل الدخول](../troubleshooting/sign-in-problems.mdx).
- [مرجع CLI](./index.md): دليل البيانات وقاعدة البيانات ورموز الخروج.
