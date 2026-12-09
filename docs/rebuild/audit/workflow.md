# AUDIT — Workflow (Opus 5.5، أ1، 2026-12-08)

النطاق: `src/Platform/Workflow/**` (2366 سطرًا)، وترحيلات `0008`–`0013`، مقارنةً بـ`docs/business-rules/workflow.md` (BR-WF01..17) وقرار المالك 2026-11-26 (BR-WF04 على كل اعتماد) وقرار W2 (BR-WF17). الطريقة: كل مسار يغيّر حالة طلب أو خطوة، وهل يصل إلى النتيجة مسار آخر لا يمر بالفحص.

## كل مسار يغيّر الحالة (الطريق الثاني)

| المسار | الدالة | ما يحرسه |
| --- | --- | --- |
| اعتماد/اعتماد جزئي/رفض/إرجاع | `ApprovalEngine.DecideAsync` | قفل الصف (`RequestForUpdateAsync` = `FOR UPDATE`)، والحالة `pending` فقط، والخطوة المنتظرة نفسها (`workflow.step_moved`)، و`EnsureSeparateDuties` (BR-WF04/05)، و`tasks.decide` على وحدة الطلب، وحمل دور الخطوة على الوحدة أو فوقها (BR-WF06) |
| رد صاحب الطلب على الإرجاع | `ApprovalEngine.RespondAsync` (عبر `GeneralRequestCommands.RespondAsync` المحاط بمنع التكرار) | الحالة `returned`، وصاحب الطلب وحده، ثم يعود إلى الخطوة نفسها (BR-WF15) |
| سحب صاحب الطلب | `GeneralRequestCommands.WithdrawAsync` | صاحبه وحده، والطلب مفتوح (`pending` أو `returned`) |
| سحب عبر بند استثناء | `ExceptionCommands.ResolveAsync` (`withdraw_request`) | `workflow.routes.manage` على المنشأة كلها (BR-WF12/14)، والقفل على الطلب قبل البند |
| إنهاء الطلب | `ApprovalEngine.EndAsync` | يُستدعى من المسارات الثلاثة أعلاه فقط (البحث عن `EndAsync(` و`CloseRequestAsync`) |

لا مسار آخر يكتب `approval_requests.status` أو `approval_request_steps.status` (البحث عن `UpdateStepAsync(` و`SetOpenStatusAsync`: المحرك وحده).

## النتائج

| # | البند | الملف والدالة | السيناريو | التصنيف |
| --- | --- | --- | --- | --- |
| WF-1 | تكرار الإرسال (BR-WF03) | `SubmitAsync`: `HasOpenRequestAsync` ثم الإدراج | إرسالان متوازيان للمستند نفسه يمرّان بالفحص معًا | **لا ينطبق**: الفهرس الفريد الجزئي `approval_requests_one_open` (`0010`) على `pending` و`returned` يرفض الثاني في قاعدة البيانات |
| WF-2 | BR-WF04/05 بطريق ثانٍ (إرجاع ثم رد) | `DecideAsync` بعد `RespondAsync` | من اعتمد الخطوة 1 يحاول قرار الخطوة 2 بعد إرجاعها والرد عليها | **لا ينطبق**: `EnsureSeparateDuties` يقرأ الخطط المعتمدة في كل قرار، والإرجاع لا يمسح `acted_by` لما اعتُمد قبله |
| WF-3 | BR-WF16 (لا يرفع اعتماد لاحق المبلغ) | `ApprovedSoFar`، `PartialAmount` | «اعتماد» كامل بعد اعتماد جزئي | **لا ينطبق**: الاعتماد الكامل يثبّت `soFar` لا المبلغ المطلوب، والجزئي يُرفض إن ساوى ما ثبت أو زاد |
| WF-4 | BR-WF06 (خارج النطاق = غير موجود) | `DecideAsync` يفحص الحالة قبل الصلاحية | مستخدم يرى الطلب ولا يملك القرار يعرف أنه «مقرَّر من قبل» (422) بدل 403 | **لا ينطبق**: سياسة `unit_scope` على `approval_requests` تخفي الطلب عمّن لا يرى وحدته فيصله 404؛ ومن يراه يعرف حالته أصلًا |
| WF-5 | BR-WF17 (بلا مبلغ) | `PartialAmount` | اعتماد جزئي لطلب بلا مبلغ | **لا ينطبق كخطأ**: يُرفض برسالة «أكبر من صفر وأقل من 0.00»، وهي صحيحة لكنها غير مفيدة. ملاحظة واجهة فقط |

## الخلاصة

لا خطأ مثبتًا ولا محتملًا في Workflow. قواعد التزامن مضمونة في قاعدة البيانات (الفهرس الفريد الجزئي، وفهرس البند المفتوح الواحد، و`FOR UPDATE`)، ومسارات إنهاء الطلب ثلاثة كلها محروسة. اختبارات `WorkflowTests` و`WorkflowExceptionsTests` والحالات الذهبية BR-WF/BR-P تغطي القواعد؛ وأسطر `rule-paths.md` لمسارات Workflow تُراجع بعد دمج P1C-CHECKS.
