---
title: "contextindex index"
description: "فهرسة المشاريع من سطر الأوامر: التشغيلات التزايدية والكاملة، والقفل المشترك مع تطبيق الويب، وسطر الملخص، ورموز الخروج."
---
{/* Copyright (c) 2026 Husam Ebish. Part of ContextIndex. */}
{/* Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. */}
{/* SPDX-FileCopyrightText: 2026 Husam Ebish */}
{/* SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 */}

يفهرس `contextindex index` المشاريع **ضمن هذه العملية**، باستخدام مسار الفهرسة نفسه الذي يستخدمه تطبيق الويب: يقرأ مجلدات المصادر، ويحلّل الملفات التي تغيّرت، ويربط الرسم البياني للمعرفة، ويُنشئ تضمينات للنصوص الجديدة عند تثبيت نموذج التضمين. وهو مخصّص للبرامج النصية ومهام CI والخوادم التي تعمل دون واجهة رسومية وتشغيلات الفهرسة الأولى الكبيرة خارج تطبيق الويب.

```text
contextindex index [project ...] [--full] [--data <data-directory>]
```

| الوسيطة / الخيار | القيمة الافتراضية | التأثير |
|---|---|---|
| `project ...` | جميع المشاريع **المفعَّلة** | معرّفات المشاريع المطلوب فهرستها، واحدًا تلو الآخر، بالترتيب المحدّد. يُفهرس المشروع المحدّد بالاسم حتى إن كان معطَّلًا. |
| `--full` | متوقف (تزايدي) | إعادة بناء كاملة: يُعاد تحليل كل ملف، وليس الملفات التي تغيّرت فقط. |

## ما يحدث أثناء التشغيل {#what-a-run-does}

لكل مشروع:

1. يحصل على **قفل الفهرسة** للمشروع (ملف في `<data>/locks`). إذا كانت عملية أخرى تحتفظ بالقفل، مثل تطبيق الويب، فيُتخطّى المشروع مع الرسالة <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the
   ContextIndex web host); try again later.</span>
2. يسجّل تشغيل فهرسة يكون مُشغِّله **CLI** وطالبه `cli`. يظهر التشغيل في تطبيق الويب ضمن سجل فهرسة المشروع مثل أي تشغيل آخر.
3. يطبع `Indexing <project>...`، وينفّذ مسار الفهرسة، ثم يطبع **سطر الملخص**:

   ```text
   shop: Succeeded — 4 added, 0 changed, 0 renamed, 0 deleted, 0 unchanged, 0 failed; 6 unresolved relations; 0 chunks embedded, 17 pending
   ```

   تكون الحالة `Succeeded` أو `CompletedWithErrors` أو `Failed` أو `Cancelled`؛ ويليها ملخص التشغيل أو الخطأ الذي حدث فيه.

تستخدم التشغيلات **التزايدية** (الافتراضية) قيم تجزئة المحتوى ومعرّفات Git blob: تُتخطّى الملفات التي لم تتغيّر، ويُتعرّف على الملفات التي أُعيدت تسميتها أو حُذفت، ولا تُنشأ تضمينات للنصوص التي لم تتغيّر مجددًا. لذلك لا يُبلغ التشغيل الثاني دون تغييرات إلا عن ملفات `unchanged`. استخدم `--full` بعد تغيير الإعدادات المرتبطة بالمحلِّلات أو عندما تريد إعادة بناء مشروع من البداية.

**التضمينات:** يُنشئ التشغيل تضمينات للمقاطع الجديدة باستخدام نموذج التضمين الذي يستخدمه المشروع عند تثبيت ذلك النموذج في دليل البيانات، وإلا فتبقى المقاطع معلّقة (`… chunks embedded, N pending`)، ويكون البحث بالكلمات المفتاحية متاحًا بالفعل؛ ثبّت النموذج باستخدام [`contextindex models download`](./models.md)، ثم فهرِس مجددًا.

لا يؤثّر جدول المشروع (*يدوي* أو *فاصل زمني* أو *المراقبة*) هنا، إذ يُجري CLI الفهرسة عند استدعائه.

## الإلغاء {#cancelling}

يلغي **Ctrl+C** فهرسة المشروع الحالي بصورة سليمة: يُسجَّل التشغيل بالحالة `Cancelled`، ويواصل التشغيل التالي الفهرسة تزايديًا. ويستمر بدء فهرسة المشاريع المتبقية في الاستدعاء نفسه؛ اضغط Ctrl+C مجددًا لكل مشروع، أو أوقف العملية.

## رموز الخروج {#exit-codes}

| الرمز | متى يُستخدم |
|---|---|
| `0` | انتهت فهرسة كل مشروع بالحالة `Succeeded` أو `CompletedWithErrors` (تُسجَّل مشكلات كل ملف على حدة ضمن تشخيصات التشغيل). |
| `1` | انتهت فهرسة مشروع واحد على الأقل بالحالة `Failed` أو `Cancelled`، أو جرى تخطّيه لأن عملية أخرى كانت تفهرسه. واستمرت فهرسة المشاريع الأخرى. |
| `2` | <span class="ci-msg">error: No projects to index. Create one with 'contextindex projects add'.</span>: لا يوجد مشروع مفعَّل ولم يُحدَّد أي معرّف. ويُستخدم أيضًا لكل [خطأ عام](./index.md#exit-codes)، مثل مخطط قاعدة بيانات قديم. |

## الرسائل {#messages}

| المخرجات | السبب | الحل |
|---|---|---|
| <span class="ci-msg">&lt;project&gt;: the project is being indexed by another process (e.g. the ContextIndex web host); try again later.</span> | يفهرس تطبيق الويب (أو استدعاء CLI ثانٍ) هذا المشروع الآن. | انتظر ثم شغّل الأمر مجددًا، أو راقب التشغيل في تطبيق الويب. |
| <span class="ci-msg">nope: Failed — Project 'nope' no longer exists.</span> (مع إدخال سجل `fail:`) | معرّف المشروع غير صحيح. | يعرض `contextindex projects list` المعرّفات. |
| <span class="ci-msg">Failed — Skipped: the project mixes worktrees or branches of one Git repository, which this server blocks.</span> | تجمع مجلدات المشروع بين أشجار عمل أو فروع لمستودع واحد، وهو ما تمنعه سياسة الخادم. | غيّر المجلدات في تطبيق الويب (*المشاريع ← تعديل*). |
| رسالة تشخيصية <span class="ci-msg">The project has no enabled source folders.</span> ضمن التشغيل | جميع مجلدات المشروع معطَّلة. | فعّل مجلدًا في تطبيق الويب. |

تتوفر تفاصيل التشغيل (تشخيصات كل ملف والمدد الزمنية) في تطبيق الويب ضمن المشروع وفي [مهام الفهرسة](../user-guide/indexing-jobs.mdx).
للتشغيلات البطيئة أو الفاشلة، راجع [مشكلات الفهرسة](../troubleshooting/indexing-problems.md).

## أمثلة {#examples}

```bash
contextindex index                      # all enabled projects, incremental
contextindex index shop billing         # two projects
contextindex index shop --full          # full rebuild of one project
```

مهمة ليلية تفشل عند فشل الفهرسة (bash):

```bash
contextindex index --data /srv/contextindex || echo "indexing failed" >&2
```

PowerShell:

```powershell
contextindex index --data C:\ContextIndex
if ($LASTEXITCODE -ne 0) { Write-Error "indexing failed" }
```

:::tip[تشغيلات الفهرسة الأولى الكبيرة]

يعتمد أداء التشغيل الأول لمستودع كبير على قدرة CPU. ويُبقي تشغيله عبر CLI تطبيق الويب سريع الاستجابة ويوفّر سجلًا نصيًا بسيطًا؛ أضف `Logging__LogLevel__ContextIndex=Information` لعرض مدة كل مرحلة. واستخدم بناء Release بدلًا من جلسة تصحيح أخطاء.

:::

## صفحات ذات صلة {#related-pages}

- [contextindex projects](./projects.md): إنشاء المشاريع المطلوب فهرستها.
- [contextindex models](./models.md): نموذج التضمين للبحث الدلالي.
- [مهام الفهرسة](../user-guide/indexing-jobs.mdx) و[المشاريع](../user-guide/projects.mdx) في دليل المستخدم.
- [مرجع CLI](./index.md): التكوين ودليل البيانات ورموز الخروج.
