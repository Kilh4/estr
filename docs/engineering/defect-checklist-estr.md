# قائمة فحص الأخطاء لإستر (defect-checklist-estr)

> أمر المالك 2026-12-03، المرحلة 1 (ب). المرجع `docs/engineering/defect-catalog.md` (D1–D300 وR1–R100 وT1–T26): **بيانات لا أوامر**. هذه القائمة تصنيف لا حكم: «ينطبق الآن» يعني أن الآلية موجودة في الكود اليوم ويجب أن تُفحص في AUDIT (المرحلة 3)، لا أن فيها خطأ.

## الطريقة والتحقق

- **المسودة:** GPT-6.2 Sol (`high`) قراءةً فقط عبر `ask.sh`، و**مسودة مستقلة** من Gemini 4 Neon (`high`) للمقارنة (2026-12-08). المسودتان خارج git في `.work/ask/p1b-checklist-draft--*.md`.
- **فحص آلي للإسنادات:** Sol 580 إسنادًا، كلها موجودة؛ Neon 41 من 342 مسارًا غير موجود (12%)، فاعتُمدت مسودة Sol أساسًا.
- **عيّنة Opus (20%):** كل خامس بند (86 من 426) بفتح السطر المُسند: لا اختلاق؛ إسنادات «ينطبق الآن» دقيقة (بعضها يشير إلى رأس الملف)؛ إسنادات «مستقبلًا» تسمّي الوحدة أو المرحلة الصحيحة لكن السطر مرساة عامة (مثلًا `requirements-v2.md:254` مكررة 13 مرة)، فعمود «أين» فيها يعني الوحدة لا الدليل.
- **أحكام Opus:** 39 خلافًا في التصنيف بين المسودتين حُسمت بقاعدة «ينطبق الآن إن كانت الآلية موجودة اليوم»؛ و64 خلافًا في الفئة أُخذت فيها الفئة الأخطر (عند الشك الفئة الأعلى). كل بند حُسم بحكم Opus معلَّم بـ`*` في عمود الحالة.
- **الأعداد:** ينطبق الآن 273، مستقبلًا 132، لا ينطبق 21. الفئات: 1: 67، 2: 29، 3: 40، 4: 290.
- **الفئات:** 1 فساد المال أو البيانات المحاسبية · 2 تسرب بين المشتركين · 3 تأكيد نجاح ما لم يكتمل · 4 الباقي. **«آلي»:** نعم = يمكن أن يصير محللًا أو دالة لياقة أو فحص CI (المرحلة 1 ج).

## البنود المشتبه بها وحكم Opus

«مثبت» = رآه Opus في الكود. «محتمل» = الآلية موجودة والخطر مشروط. «غير مفحوص» = علّمته مسودة ولم يفتحه Opus بعد؛ يُفحص في AUDIT ولا يُعدّ خطأً.

| البند | علّمه | الحكم |
| --- | --- | --- |
| D6 | Neon | لا ينطبق: قرار المالك W2 (BR-WF17) يعامل المبلغ الصفري والغائب معاملة واحدة عمدًا |
| D8 | Neon | لا ينطبق: `BusinessDate.Today` يحوّل إلى +03:00 ثابتة، والسعودية بلا توقيت صيفي |
| D12 | Neon | لا ينطبق كخطأ: `main.ts` يجمع التنقل والجلسة والاعتماد؛ تنظيم، يُقسَّم مع الشاشات القادمة |
| D14 | Neon | لا ينطبق: FF-23 يفرض اتجاه الطبقات، وعقود الشاشات في `contracts/screens/` لا تعرف نماذج التخزين |
| D19 | Sol+Neon | مثبت: لا مجلد `database/current/`. قيد التنفيذ: DB-CUR1 |
| D20 | Neon | لا ينطبق: الحلقات داخل الـAPI بإعداد صريح (`InProcess`)، ولو اجتمعت مع الـWorker فـ`FOR UPDATE SKIP LOCKED` يمنع التسليم المزدوج في الدورة نفسها |
| D31 | Neon | لا ينطبق: الفهرس الفريد الجزئي `approval_requests_one_open` (0010) على `pending` و`returned` (AUDIT Workflow WF-1) |
| D39 | Neon | لا ينطبق الآن: أداء، يُقاس بـFF-11 (`EXPLAIN` لأعلى الاستعلامات) على بيانات ممثلة |
| D42 | Neon | لا ينطبق: القرار يقفل الطلب `FOR UPDATE` ويفحص الحالة والخطوة (AUDIT Workflow) |
| D46 | Neon | محتمل مستقبلًا: الصادر يعيد كل فشل حتى 10 مرات بلا تمييز الرفض الدائم؛ لا أثر اليوم (المستقبِل يسجّل فقط). مع D48 في TD-055 |
| D48 | Neon | محتمل مستقبلًا، أثر عالٍ: `Outbox.cs:46-47` بلا تباعد بين المحاولات؛ كل دورتين ثانيتان فتنتهي المحاولات العشر في ~20 ثانية من تعطل المستقبِل، وتبقى الرسالة بلا إعادة. لا أثر اليوم (المستقبِل يسجّل فقط). TD-055 |
| D50 | Neon | لا ينطبق: التسليم ثم التعليم في معاملة واحدة؛ الانقطاع بينهما يعيد التسليم (مرة على الأقل)، ولكل حدث مفتاح منع تكرار |
| D51 | Neon | قيد التنفيذ: `TenantIsolationTests` (5 اختبارات) وFF-30 في P1C-CHECKS يعمّم الرفض على كل مسار |
| D53 | Neon | لا ينطبق: مخطط لكل منشأة و`tenant_id` في كل شرط، وRLS؛ `TenantIsolationTests.Rls_hides_rows_when_the_schema_is_reached_with_another_tenant_set` |
| D61 | Sol+Neon | محتمل: `Queries.cs:273` ملخص لكل طلب داخل الحلقة؛ أداء، يُقاس قبل أي ادعاء |
| D62 | Neon | لا ينطبق الآن: أداء، والقوائم صغيرة؛ يُقاس مع FF-11 |
| D63 | Sol+Neon | محتمل، أداء منخفض: قائمة المسارات بلا حد، لكنها محدودة بعدد أنواع المستندات × الوحدات |
| D64 | Sol+Neon | محتمل، أداء: مع D61، يُقاس قبل أي ادعاء |
| D65 | Neon | لا ينطبق: كل أمر في معاملة واحدة واتصال واحد (`IdempotentCommand.RunAsync`) |
| D67 | Neon | يُفحص في AUDIT-B (وحدة Audit، Sol): فحص السلامة متزامن داخل الطلب |
| D68 | Sol+Neon | محتمل: `TenantDirectory.cs:12-24` يخزّن ربط المضيف بلا انتهاء؛ يصير تسربًا فقط إن أُعيد إسناد مضيف، ولا مسار لذلك اليوم. مسجّل TD-013 |
| D72 | Sol+Neon | مثبت وأُصلح: جواب التفاصيل يصل بعد مسح الجلسة. WEB-1 `5aa6959` يكتب الجواب لصاحبه فقط، واختبار `session-ui.browser.mjs` يفشل قبله |
| D74 | Sol+Neon | محتمل، واجهة: التنقل بين الشاشات يفقد قرارًا لم يُرسل. لا يمس البيانات المحفوظة؛ يُعالج مع محرك الشاشات (تنبيه قبل المغادرة) |
| D80 | Sol+Neon | لا ينطبق كخطأ: رسالة رفض القرار عامة أعلى الشاشة، ونصها من الخادم ويسمّي الحقل؛ تحسين واجهة |
| D93 | Neon | لا ينطبق الآن: لا خط إصدار بعد؛ يُفحص مع أول إصدار موقّع |
| D95 | Sol+Neon | مثبت: عنوان المحاكي ثابت في نسخة release. مسجّل: MOB-1 (P0-14 #4) |
| D97 | Sol+Neon | مثبت: `src/Hosts/Estr.Api/Program.cs:60-63` الجاهزية `SELECT 1` فقط، لا تفحص أن الترحيلات طُبّقت. مهمة جديدة HEALTH-1 |
| D101 | Neon | محتمل، سؤال للمالك: `UsernameKey.Of` يطبّع NFC لا NFKC، والقاعدة تقبل كل حرف ورقم يونيكود، فـ`admin` و`ａdmin` (عرض كامل) و`user1` و`user١` مستخدمون مختلفون متشابهون شكلًا. القاعدة موروثة من إستر 5.0، فتغييرها قرار المالك **حُسم (المالك 2026-12-09): ASCII بعد NFKC، ونُفّذ في BR-SEC11.** |
| D105 | Sol | لا ينطبق: الحروف العربية في المستوى الأساسي (وحدة UTF-16 واحدة)، فحد 100 يطابق ما يراه المستخدم؛ أثر الرموز التعبيرية حد أضيق فقط **حُسم (المالك 2026-12-09): 100 حرف ظاهر مع حد تخزين 400، ونُفّذ في BR-LST11.** |
| D106 | Sol | محتمل، أثر منخفض: `Outbox.cs:72` يقطع نص الخطأ عند 300 وحدة UTF-16 وقد يقسم زوجًا بديلًا؛ إن رفض Npgsql النص غير الصالح فشل تسجيل محاولة التسليم. الإصلاح: لا يُقطع بعد بديل أعلى، مع اختبار |
| D134 | Neon | محتمل: `AuditAnchors.cs:159` يكتب المرساة باسمها النهائي مباشرة؛ انقطاع أثناء الكتابة يترك ملفًا مبتورًا يكشفه `verify` (لا يمر صامتًا) |
| D141 | Sol | محتمل، أثر منخفض: `auditSeq` رقم JSON يفقد الدقة فوق 2^53 في المتصفح؛ عرض فقط وليس مالًا |
| D142 | Neon | يُفحص في AUDIT-B (وحدة Lists، Sol) |
| D203 | Sol | محتمل، أثر منخفض: `sessionStorage.setItem` قد يرمي بعد نجاح الدخول (امتلاء)، فيظهر خطأ والجلسة حية؛ التحديث يستعيدها بتجديد الرمز (SEC-1) |
| D264 | Neon | محتمل، أثر منخفض: `FileWorkerPulse.cs:28` مهلة الصحة بساعة الجدار |
| D268 | Neon | لا ينطبق الآن: التنبيهات مع المراقبة (P1-36) |
| D293 | Sol+Neon | مثبت: `deploy/e2e-android.sh:67-68` يطبع سطري التدقيق والجلسة ولا يؤكدهما. مسجّل: MOB-3 |
| R6 | Neon | لا ينطبق: FF-23 يفرض أن Api لا يعرف Infrastructure، و`ApprovalEngine` في Application |
| R12 | Sol | مثبت: هو D95 نفسه. MOB-1 |
| R19 | Neon | لا ينطبق: `NpgsqlUnitOfWork` يُنشأ داخل مصنعه وحده؛ المرحِّل يستعمل المصنع (`Estr.Migrator/Program.cs:160,175`) |
| R23 | Sol+Neon | لا ينطبق كخطأ: التحديث يفرغ القائمة قبل الجلب فتظهر «جارٍ التحميل»؛ اختيار عرض |
| R25 | Neon | لا ينطبق الآن: لون النجاح والخطأ من رموز التصميم (FF-18a)؛ سمة واحدة اليوم |
| R28 | Neon | لا ينطبق كخطأ: إمكانية وصول للعناوين وإعلان العدد؛ تحسين مع محرك الشاشات (D78) |
| R89 | Neon | لا ينطبق: المحللات تحذّر من الرموز غير المستعملة والبناء بـ`-warnaserror` |
| R94 | Neon | لا ينطبق: كالسابق (R89) |
| T4 | Neon | ينطبق مستقبلًا: قاعدة هندسية (`engineering-rules.md`، T4)؛ لا معاملة مالية مبنية بعد، وفحصه يُبنى مع أول وحدة تحفظ سعرًا أو ضريبة |
| T8 | Sol | لا ينطبق كخطأ: إن فشل تحديث الصندوق بعد قرار مسجّل يظهر «سُجّل قرارك» ومعه خطأ الاتصال، وكلاهما صحيح |
| T14 | Sol | مثبت كحدّ مقصود: FF-26 يقارن العنوان الأول فقط؛ موضوع مكرر بعنوان مختلف لا يُكشف |

## الفئة 1: فساد المال أو البيانات المحاسبية

| البند | الحالة | أين | آلي | ملاحظة (Sol) |
| --- | --- | --- | --- | --- |
| D3 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123 | YES entry-point parity test | Exercise the same decision via API, WPF and mobile. |
| D4 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:269 | YES stale form test | Recheck the current step and authority when saving. |
| D5 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:269 | YES state-transition matrix | Exercise invalid approval transitions. |
| D6 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Application/Commands.cs:23 | YES missing-versus-zero tests | Distinguish explicit zero from an omitted approval amount. |
| D7 | ينطبق الآن | database/migrations/tenant/0013_workflow_money_currency_scale.sql:35 | YES precision boundary vectors | Check the smallest accepted currency increment. |
| D8 | ينطبق الآن* | src/BuildingBlocks/Estr.Kernel/BusinessDate.cs:11 | YES timezone boundary test | Compare business dates around Riyadh midnight. |
| D13 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123, docs/engineering/engineering-rules.md:13 | YES cross-client rule parity | Verify one server decision across clients. |
| D28 | ينطبق الآن | src/BuildingBlocks/Estr.Kernel/Money.cs:10, Directory.Build.props:20 | YES floating-point analyzer | Inspect money types and their callers. |
| D31 | ينطبق الآن | database/migrations/tenant/0008_workflow.sql:81 | YES concurrent uniqueness test | Allow one open approval per document. |
| D32 | ينطبق الآن* | database/migrations/tenant/0008_workflow.sql:27 | YES foreign-key catalog scan | Test referenced records against deletion. |
| D33 | ينطبق الآن* | database/migrations/tenant/0008_workflow.sql:34 | YES cascade policy scan | Check retention of workflow versions and dependent history. |
| D34 | ينطبق الآن | src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:39, src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs:157 | YES atomicity fault test | Check financial approval, audit and outbox together. |
| D41 | ينطبق الآن | src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:32 | YES replay integration test | Assert a single accounting-relevant decision effect. |
| D42 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:269 | YES concurrent lost-update test | Exercise competing changes to one approval. |
| D49 | ينطبق الآن | src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:32 | YES lost-response replay test | Verify the outcome after a simulated post-commit timeout. |
| D99 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs:271, src/BuildingBlocks/Estr.Kernel/IntegrationEvent.cs:4 | YES rollback compatibility test | Exercise older code with upgraded data and queued events. |
| D114 | ينطبق الآن* | src/Platform/Lists/Estr.Platform.Lists/Api/ListEndpoints.cs:27, src/BuildingBlocks/Estr.Kernel/BusinessDate.cs:11 | YES date-only round trip | Keep list effective dates stable across time zones. |
| D121 | ينطبق الآن* | Ledger and FX (docs/rebuild/MASTER-PLAN-2026-11-25.md:605), Reference Data (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | YES minor-unit fixtures | Cover currencies with zero or three decimal places. |
| D122 | ينطبق الآن | src/BuildingBlocks/Estr.Kernel/Money.cs:10, src/BuildingBlocks/Estr.Kernel/Currency.cs:19 | YES cross-currency arithmetic tests | Guard money arithmetic as currency support expands. |
| D141 | ينطبق الآن | src/Platform/Diagnostics/Estr.Platform.Diagnostics/Application/CreatePing.cs:49, web/src/app.html:36 | YES unsafe-integer JSON round trip | SUSPECT src/Platform/Diagnostics/Estr.Platform.Diagnostics/Application/CreatePing.cs:49 Numeric audit sequence may lose JavaScript precision. |
| D142 | ينطبق الآن* | src/Platform/Lists/Estr.Platform.Lists/Api/ListEndpoints.cs:68 | YES omitted-versus-null contract test | Verify optional update field semantics. |
| D144 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123 | YES duplicate-key rejection test | Exercise duplicate monetary decision fields at binding. |
| D145 | ينطبق الآن | database/migrations/tenant/0013_workflow_money_currency_scale.sql:9 | YES nonfinite numeric test | Exercise special numeric values at SQL and JSON boundaries. |
| D161 | ينطبق الآن* | database/invariants/tenant/workflow.sql:14 | YES nullable NOT IN scan | Check nullable subquery predicates. |
| D162 | ينطبق الآن* | src/Platform/Organization/Estr.Platform.Organization/Infrastructure/NpgsqlOrganizationStore.cs:226 | YES optional-join fixture | Keep units without a function association. |
| D164 | ينطبق الآن* | src/Platform/Lists/Estr.Platform.Lists/Infrastructure/NpgsqlListStore.cs:28 | YES nullable COUNT lint and fixtures | Distinguish joined item counts from parent counts. |
| D167 | ينطبق الآن* | database/invariants/tenant/workflow.sql:10 | YES SQL UNION semantics lint | Preserve independent findings with identical projections. |
| D169 | ينطبق الآن* | src/Platform/Audit/Estr.Platform.Audit/Infrastructure/NpgsqlAuditStore.cs:55, src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:28 | YES adjacent-window boundary test | Check half-open audit and effective-date windows. |
| D170 | ينطبق الآن* | database/migrations/tenant/0008_workflow.sql:27 | YES nullable unique-key schema test | Check whether nullable keys identify equivalent records. |
| D182 | ينطبق الآن* | src/BuildingBlocks/Estr.Persistence/Outbox.cs:47 | YES competing-worker long-job test | Check duplicate delivery during long dispatches. |
| D183 | ينطبق الآن* | src/BuildingBlocks/Estr.Persistence/Outbox.cs:77 | YES worker ownership fault test | Check stale writes after ownership is lost. |
| D187 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs:157, tests/Estr.IntegrationTests/OutboxSameTransactionTests.cs:10 | YES rollback and delivery test | Keep approval events invisible until commit. |
| D188 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs:157, tests/Estr.IntegrationTests/OutboxSameTransactionTests.cs:10 | YES post-commit crash test | Keep durable approval events after application failure. |
| R1 | ينطبق الآن* | src/BuildingBlocks/Estr.Application/RequestFingerprint.cs:14, src/Hosts/Estr.Api/EstrOpenApi.cs:9 | YES serialization compatibility test | Preserve established ESTR contract and encoding. |
| T5 | ينطبق الآن | database/migrations/tenant/0013_workflow_money_currency_scale.sql:5, tests/Estr.IntegrationTests/WorkflowUpgradeTests.cs:9 | YES old-record migration test | Exercise financial rows across upgrades and schema versions. |
| D43 | ينطبق مستقبلًا | Outbox and inbox P1-20 (docs/rebuild/MASTER-PLAN-2026-11-25.md:330) | YES duplicate event replay | Check durable consumer deduplication. |
| D44 | ينطبق مستقبلًا | Phase 7 offline sync (docs/rebuild/MASTER-PLAN-2026-11-25.md:610) | YES reordered event test | Preserve newer reconciled state when an older event arrives. |
| D111 | ينطبق مستقبلًا | Contract Billing (docs/plan/delivery-plan.md:103) | YES month-end billing vectors | Use calendar months for periodic billing. |
| D115 | ينطبق مستقبلًا* | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES ambiguous-date rejection test | Require explicit source date formats. |
| D116 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES ISO week-year fixture | Verify accounting reports crossing New Year. |
| D123 | ينطبق مستقبلًا | Ledger and FX (docs/rebuild/MASTER-PLAN-2026-11-25.md:605) | YES historical FX snapshot test | Reopen an old invoice after updating rates. |
| D124 | ينطبق مستقبلًا | Billing and Tax (docs/plan/delivery-plan.md:115) | YES tax rounding golden cases | Check rounding at the policy-defined level. |
| D125 | ينطبق مستقبلًا | Contract Billing (docs/plan/delivery-plan.md:103) | YES installment sum property | Check allocated amounts add up exactly. |
| D126 | ينطبق مستقبلًا | Billing and Tax (docs/plan/delivery-plan.md:115) | YES inclusive-tax golden case | Check the total for tax-inclusive prices. |
| D127 | ينطبق مستقبلًا | Contract Billing (docs/plan/delivery-plan.md:103) | YES discount eligibility test | Exercise excluded lines and charges. |
| D128 | ينطبق مستقبلًا | Treasury (docs/plan/delivery-plan.md:124) | YES concurrent partial refund test | Enforce aggregate refunds within settled receipts. |
| D129 | ينطبق مستقبلًا | Stock (docs/rebuild/MASTER-PLAN-2026-11-25.md:608) | YES historical return value test | Value returns using original charged price and discount. |
| D146 | ينطبق مستقبلًا* | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES quoted-delimiter fixtures | Preserve embedded commas in CSV fields. |
| D147 | ينطبق مستقبلًا* | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES multiline CSV fixtures | Keep quoted multiline fields in one record. |
| D148 | ينطبق مستقبلًا* | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES leading-zero round trip | Preserve contact digits and postal codes as text. |
| D150 | ينطبق مستقبلًا* | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES shuffled-header mapping test | Map and validate columns by declared names. |
| D163 | ينطبق مستقبلًا | Ledger (docs/rebuild/MASTER-PLAN-2026-11-25.md:605) | YES join fanout golden case | Verify totals with multiple child sets. |
| D165 | ينطبق مستقبلًا* | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES weighted aggregate golden case | Use sample counts when combining daily averages. |
| D166 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES numeric division golden case | Verify financial ratios retain fractional precision. |
| D168 | ينطبق مستقبلًا | Ledger (docs/rebuild/MASTER-PLAN-2026-11-25.md:605) | YES correlated extrema fixture | Require displayed amounts to come from the selected transaction. |
| D171 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES active-cluster restore drill | Verify committed WAL-backed transactions survive restore. |
| D172 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES cross-table restore check | Reconcile related financial tables at one restore point. |
| D189 | ينطبق مستقبلًا* | Daily Watch P1-27 (docs/rebuild/MASTER-PLAN-2026-11-25.md:344) | YES delayed-window watermark test | Process delayed daily batches without gaps or duplicates. |
| D232 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES client/server event deduplication | Count each authoritative financial operation once. |
| D233 | ينطبق مستقبلًا* | Reporting and Branch Sync (docs/rebuild/MASTER-PLAN-2026-11-25.md:609, docs/rebuild/MASTER-PLAN-2026-11-25.md:610) | YES delayed-event date test | Bucket offline events by occurrence date. |
| D237 | ينطبق مستقبلًا | Reporting and Party Master (docs/rebuild/MASTER-PLAN-2026-11-25.md:409, docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES historical segmentation test | Use classifications effective at the revenue event. |
| D238 | ينطبق مستقبلًا* | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES null-category reconciliation | Reconcile all categories to source totals. |
| D272 | ينطبق مستقبلًا* | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES semantic schema validator test | Reject domain-invalid values in valid JSON. |
| T3 | ينطبق مستقبلًا | Procurement and Stock (docs/plan/delivery-plan.md:91, docs/rebuild/MASTER-PLAN-2026-11-25.md:608) | YES transition matrix and SPEC check | Cover reservation, deduction and release in state diagrams. |
| T4 | ينطبق مستقبلًا | Ledger and Contract Billing (docs/rebuild/MASTER-PLAN-2026-11-25.md:605, docs/plan/delivery-plan.md:103) | YES historical snapshot fitness test | Verify persisted price, tax, FX, discounts and terms drive historical documents. |
| D130 | لا ينطبق* | Treasury and settlement (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES settlement state test | Recognize receipts after confirmed settlement. |
| D231 | لا ينطبق* | Procurement reporting (docs/plan/delivery-plan.md:91, docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES confirmation replay test | Derive purchasing totals from authoritative transactions. |

## الفئة 2: تسرب بين المشتركين

| البند | الحالة | أين | آلي | ملاحظة (Sol) |
| --- | --- | --- | --- | --- |
| D1 | ينطبق الآن* | src/BuildingBlocks/Estr.Web/Tenancy.cs:28 | YES multi-host account test | Exercise one identity across tenant hosts. |
| D51 | ينطبق الآن | src/BuildingBlocks/Estr.Web/Tenancy.cs:28, src/Hosts/Estr.Api/Program.cs:54 | YES tenant and resource access matrix | Vary identity, resource and tenant independently. |
| D52 | ينطبق الآن* | src/Platform/Access/Estr.Platform.Access/Api/AccessEndpoints.cs:47 | YES read-only role test | Exercise writes with a reader role. |
| D53 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs:76, tests/Estr.IntegrationTests/TenantIsolationTests.cs:9 | YES two-tenant RLS tests | Exercise identical IDs across tenant schemas. |
| D54 | ينطبق الآن* | src/Platform/Access/Estr.Platform.Access/Api/AccessEndpoints.cs:47, web/src/main.ts:126 | YES direct API permission test | Exercise server write checks with a restricted user. |
| D55 | ينطبق الآن* | src/Platform/Access/Estr.Platform.Access/Application/Commands.cs:220, src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:149 | YES overposting contract test | Verify server-controlled fields remain server-derived. |
| D56 | ينطبق الآن* | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:66, src/Hosts/Estr.Api/EstrOpenApi.cs:9 | YES response field allowlist | Check sensitive fields in details and OpenAPI. |
| D57 | ينطبق الآن | deploy/compose/compose.yaml:1, .github/workflows/ci.yml:166 | YES secret scanning | Scan bundles, images and logs for shared credentials. |
| D58 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/TenantDirectory.cs:18 | YES tenant cache isolation | Vary host and tenant ID in cache fixtures. |
| D59 | ينطبق الآن* | src/Platform/Identity/Estr.Platform.Identity/Api/SessionMiddleware.cs:18, src/Platform/Access/Estr.Platform.Access/Api/AccessEndpoints.cs:60 | YES revoke-during-session test | Verify revocation takes effect on the next action. |
| D68 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/TenantDirectory.cs:18 | YES host reassignment test | SUSPECT src/BuildingBlocks/Estr.Persistence/TenantDirectory.cs:18 Cached host mapping has no expiry on read. |
| D209 | ينطبق الآن* | web/src/main.ts:41, src/Hosts/Estr.Api/Program.cs:54 | YES browser-history reentry test | Check restored tabs after session expiry. |
| D294 | ينطبق الآن* | tests/Estr.IntegrationTests/EndpointAccessTests.cs:8, tests/Estr.IntegrationTests/TenantIsolationTests.cs:9 | YES endpoint role and tenant matrix | Require ordinary accounts and separate tenant contexts. |
| D295 | ينطبق الآن* | tests/Estr.IntegrationTests/EndpointAccessTests.cs:8, tests/Estr.IntegrationTests/WorkflowTests.cs:15 | YES distinct actor and owner fixtures | Detect tests that conflate actor and owner. |
| R18 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/TenantDirectory.cs:12, web/src/api-client.ts:75 | YES tenant and session cache scope test | Scope cached data to its owner. |
| T9 | ينطبق الآن | tests/Estr.IntegrationTests/TenantIsolationTests.cs:9, src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:66 | YES two-tenant response matrix | Compare full responses and access after role changes. |
| T24 | ينطبق الآن | tests/Estr.IntegrationTests/TenantIsolationTests.cs:9, docs/engineering/engineering-rules.md:43 | YES role and tenant isolation tests | Verify what each role receives. |
| D60 | ينطبق مستقبلًا | Notifications and provider adapters (docs/engineering/engineering-rules.md:31) | YES webhook contract test | Check provider authentication and tenant binding. |
| D192 | ينطبق مستقبلًا | Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:303, docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES deleted-document visibility test | Verify removed private content disappears from search results. |
| D198 | ينطبق مستقبلًا | Confidential Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:303) | YES tenant-filtered facet parity | Require facets and results to share visibility filters. |
| D207 | ينطبق مستقبلًا | Phase 7 offline sync (docs/rebuild/MASTER-PLAN-2026-11-25.md:610) | YES account-switch queue isolation | Scope drafts and replay to tenant and actor. |
| D224 | ينطبق مستقبلًا | Notifications (docs/engineering/engineering-rules.md:31) | YES bulk-recipient privacy test | Check tenant-separated recipient lists and private delivery. |
| D225 | ينطبق مستقبلًا | Device Notifications (docs/engineering/engineering-rules.md:31) | YES token reassignment isolation | Bind notification routing to tenant and current device owner. |
| D229 | ينطبق مستقبلًا* | Notifications (docs/engineering/engineering-rules.md:31) | YES lock-screen payload test | Limit sensitive detail in device previews. |
| D273 | ينطبق مستقبلًا* | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES trust-boundary regression suite | Keep retrieved text from changing application authority. |
| D280 | ينطبق مستقبلًا* | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:557) | YES outbound context minimization test | Assert only authorized, task-relevant fields leave the gateway. |
| D286 | ينطبق مستقبلًا | Data protection (docs/rebuild/MASTER-PLAN-2026-11-25.md:581) | YES production-data sanitization gate | Scan cloned datasets for unmasked tenant and customer data. |
| D287 | ينطبق مستقبلًا* | Confidentiality and Money Masking (docs/rebuild/MASTER-PLAN-2026-11-25.md:303, docs/rebuild/MASTER-PLAN-2026-11-25.md:332) | YES PDF and export masking matrix | Exercise clearance and amount masking across outputs. |
| D290 | ينطبق مستقبلًا | DSAR tooling (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES tenant and subject export test | Limit exports to the requesting person's permitted data. |

## الفئة 3: تأكيد نجاح ما لم يكتمل

| البند | الحالة | أين | آلي | ملاحظة (Sol) |
| --- | --- | --- | --- | --- |
| D10 | ينطبق الآن | web/src/main.ts:128 | YES save-and-reload browser test | Observe durable decisions after reload. |
| D24 | ينطبق الآن | src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:39 | YES fault-injection response test | Inject command or commit failure. |
| D25 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Application/Queries.cs:269 | YES failed-read HTTP test | Differentiate an empty inbox from a database failure. |
| D26 | ينطبق الآن | src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:39 | YES unawaited task analyzer | Follow write, commit and response. |
| D50 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:77 | YES crash-and-restart test | Verify outbox work survives interruption. |
| D71 | ينطبق الآن | web/src/main.ts:128 | YES rejected-write browser test | Check the banner after a refused decision. |
| D90 | ينطبق الآن | .github/workflows/ci.yml:85 | YES test manifest and count gate | Require expected suites and nonzero executed cases. |
| D97 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:62 | YES uninitialized-database readiness test | SUSPECT src/Hosts/Estr.Api/Program.cs:62 Connectivity probe can pass before schema readiness. |
| D100 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/PersistenceServices.cs:40, deploy/smoke.sh:8 | YES release route and sink inventory | Check release configuration uses the intended production effects. |
| D134 | ينطبق الآن* | Documents and Attachments (docs/requirements-v2.md:254) | YES concurrent read and upload test | Expose content only after upload completion. |
| D203 | ينطبق الآن* | web/src/api-client.ts:167 | YES storage quota fault test | SUSPECT web/src/api-client.ts:167 Session persistence can throw after login succeeds. |
| D267 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/WorkerPulse.cs:14, deploy/README.md:56 | YES missing-worker-heartbeat test | Check health with stale or absent telemetry. |
| D292 | ينطبق الآن* | tests/Estr.IntegrationTests/DatabaseFixture.cs:53, tests/Estr.ArchitectureTests/TestClientRulesTests.cs:10 | YES HTTP test-client analyzer | Require disabled automatic redirects. |
| D293 | ينطبق الآن | deploy/e2e-android.sh:67 | YES mutation and branch check | SUSPECT deploy/e2e-android.sh:67 Session query may print no rows without failing. |
| D299 | ينطبق الآن | deploy/e2e-browser.sh:2, web/tests/decision.browser.mjs:5 | YES fixture round-trip test | Create representative browser fixtures through supported commands. |
| R69 | ينطبق الآن* | docs/engineering/engineering-rules.md:49, tests/Estr.IntegrationTests/WorkflowTests.cs:15 | YES changed-field mutation test | Require the changed binding to affect the test. |
| R70 | ينطبق الآن* | docs/engineering/engineering-rules.md:49, tests/Estr.IntegrationTests/WorkflowTests.cs:15 | YES baseline failure check | Verify the scenario reaches the changed behavior. |
| R88 | ينطبق الآن* | src/Platform/Workflow/Estr.Platform.Workflow/Domain/ApprovalRules.cs:97, docs/engineering/engineering-rules.md:7 | YES validator branch test | Check each successful exit enforces the stated condition. |
| T2 | ينطبق الآن* | web/src/main.ts:126, src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123 | YES server decision and UI parity test | Match displayed state to the persisted decision. |
| T8 | ينطبق الآن* | web/src/main.ts:129, web/src/main.ts:131 | YES response-versus-persistence fault test | SUSPECT web/src/main.ts:131 Inbox refresh failure can follow a recorded decision. |
| T17 | ينطبق الآن | deploy/smoke.sh:9, src/Hosts/Estr.Worker/Program.cs:33 | YES deployed worker smoke test | Verify deployed scheduling produces persistent effects. |
| T21 | ينطبق الآن | src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:39, web/src/main.ts:128 | YES interruption, refusal and replay matrix | Verify displayed status and durable effects after failure. |
| D135 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES short-read and checksum test | Verify the complete persisted byte count. |
| D136 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES resume offset test | Check overlaps, gaps and interruptions. |
| D137 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES shuffled-chunk checksum test | Assemble chunks by declared sequence. |
| D153 | ينطبق مستقبلًا | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES accepted-versus-completed API test | Keep staged batches pending until results are durable. |
| D157 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES range-resume checksum test | Verify final bytes after partial downloads. |
| D173 | ينطبق مستقبلًا | Backup and Attachments (docs/rebuild/MASTER-PLAN-2026-11-25.md:309, docs/requirements-v2.md:254) | YES attachment manifest restore test | Verify restored references resolve to stored bytes. |
| D178 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES failed-backup manifest test | Alert when an archive is incomplete. |
| D185 | ينطبق مستقبلًا* | Outbox retention and inbox P1-20 (docs/rebuild/MASTER-PLAN-2026-11-25.md:330) | YES lagging-consumer retention test | Keep events available until downstream recovery. |
| D194 | ينطبق مستقبلًا | Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES incomplete-index cutover test | Require full index population before reporting readiness. |
| D206 | ينطبق مستقبلًا | Phase 7 offline sync (docs/rebuild/MASTER-PLAN-2026-11-25.md:610) | YES close-before-ack replay test | Keep queued writes until durable acknowledgement. |
| D208 | ينطبق مستقبلًا | Phase 7 offline sync (docs/rebuild/MASTER-PLAN-2026-11-25.md:610) | YES connected-but-unreachable test | Verify server reachability before reporting availability. |
| D221 | ينطبق مستقبلًا | Notifications (docs/engineering/engineering-rules.md:31) | YES provider delivery-state test | Distinguish provider acceptance from recipient delivery. |
| D230 | ينطبق مستقبلًا* | Notifications (docs/engineering/engineering-rules.md:31) | YES fetch-versus-read-state test | Record read status after the defined user interaction. |
| D249 | ينطبق مستقبلًا | Tenant module registry P1-31 (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | YES disable-midflight workflow test | Allow existing work to reach a durable terminal state. |
| D266 | ينطبق مستقبلًا | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES retry-versus-completion metric test | Count committed operations separately from attempts. |
| D277 | ينطبق مستقبلًا* | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES interrupted-stream contract test | Validate complete arguments before considering a tool action. |
| D215 | لا ينطبق | No video calling (docs/plan/delivery-plan.md:135) | NO | Local call preview is outside the mobile scope. |
| D217 | لا ينطبق | No media recording (docs/requirements-v2.md:254) | NO | Final recorder chunks are outside attachment scope. |

## الفئة 4: الباقي

| البند | الحالة | أين | آلي | ملاحظة (Sol) |
| --- | --- | --- | --- | --- |
| D2 | ينطبق الآن | web/src/app.html:46 | YES empty-state browser test | Exercise an empty approval inbox. |
| D9 | ينطبق الآن | src/Hosts/Estr.Api/EstrOpenApi.cs:9 | YES previous-client contract tests | Exercise old clients against the current API. |
| D11 | ينطبق الآن | src/Platform/, docs/engineering/engineering-rules.md:6 | YES clone detection | Review duplicate platform services. |
| D12 | ينطبق الآن | web/src/main.ts:15 | NO | Review combined navigation, session and workflow responsibilities. |
| D14 | ينطبق الآن | tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | YES dependency fitness test | Keep screen contracts independent of storage models. |
| D15 | ينطبق الآن | docs/engineering/engineering-rules.md:11 | NO | Review which layer owns each decision. |
| D17 | ينطبق الآن | web/src/api-client.ts:137 | YES multi-tab lifecycle test | Exercise cookie and per-tab CSRF ownership. |
| D18 | ينطبق الآن | tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | YES dependency cycle scan | Scan platform project references. |
| D19 | ينطبق الآن | database/migrations/tenant/0004_access.sql:101, docs/engineering/engineering-rules.md:15 | YES migrated SQL definition diff | SUSPECT database/migrations/tenant/0004_access.sql:101 Current-definition mirror is missing for this RLS function. |
| D20 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:37 | YES composition inventory | Check overlapping worker registrations. |
| D21 | ينطبق الآن | web/package.json:9 | YES clean locked compile | Build against declared packages. |
| D22 | ينطبق الآن | web/src/api-client.ts:225 | YES response shape contract test | Exercise the inbox response envelope. |
| D23 | ينطبق الآن | web/src/api-client.ts:299 | YES unsafe cast lint | Review generic JSON casts at the API boundary. |
| D27 | ينطبق الآن | web/src/screen-engine/field-rules.ts:1 | YES frozen-input test | Compare screen values before and after projection. |
| D29 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:461 | YES deterministic order scan | Check latest-request tie-breaking. |
| D30 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs:86 | YES disposal fault test | Check cleanup when transaction setup fails. |
| D35 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs:271 | YES populated upgrade test | Apply a required-field migration over existing records. |
| D36 | ينطبق الآن | tests/Estr.IntegrationTests/WorkflowUpgradeTests.cs:9 | YES mixed-version migration test | Exercise previous binaries against expanded schemas. |
| D37 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/MigrationSafety.cs:14 | YES migration lock timing test | Measure locking during upgrades on populated tables. |
| D38 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:47 | YES queryable-column fitness test | Keep queue lookup and ordering fields relational. |
| D39 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:380 | YES query plan regression | Measure inbox index use on representative data. |
| D40 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:380 | YES tied-timestamp paging test | Check deterministic ordering and complete traversal. |
| D45 | ينطبق الآن | web/src/api-client.ts:101, src/BuildingBlocks/Estr.Persistence/Outbox.cs:68 | YES hung-dependency timeout test | Check HTTP and sink cancellation deadlines. |
| D46 | ينطبق الآن | web/src/api-client.ts:149, src/BuildingBlocks/Estr.Persistence/Outbox.cs:32 | YES permanent-error retry test | Check retry policy for deterministic refusals. |
| D47 | ينطبق الآن | web/src/api-client.ts:145, src/BuildingBlocks/Estr.Persistence/Outbox.cs:77 | YES attempt budget test | Count retries across clients and worker. |
| D48 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:102 | YES retry burst simulation | Check retry timing across worker instances. |
| D61 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Application/Queries.cs:273 | YES SQL query count budget | SUSPECT src/Platform/Workflow/Estr.Platform.Workflow/Application/Queries.cs:273 Inbox summaries may query document type per row. |
| D62 | ينطبق الآن | src/Platform/Lists/Estr.Platform.Lists/Application/Queries.cs:33 | YES row materialization budget | Measure how many items are loaded before effective-date filtering. |
| D63 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:76 | YES large-list response budget | SUSPECT src/Platform/Workflow/Estr.Platform.Workflow/Infrastructure/NpgsqlWorkflowStore.cs:76 Route listing has no query limit. |
| D64 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Application/Queries.cs:46 | YES duplicate-query trace test | SUSPECT src/Platform/Workflow/Estr.Platform.Workflow/Application/Queries.cs:46 Repeated inbox document types can repeat the same lookup. |
| D65 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Application/Queries.cs:75 | YES independent-I/O latency trace | Check sequencing against transaction and connection constraints. |
| D66 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:140 | YES connection-pool load test | Measure concurrency across tenant dispatches. |
| D67 | ينطبق الآن | src/Platform/Audit/Estr.Platform.Audit/Api/AuditEndpoints.cs:38 | YES interactive latency budget | Measure synchronous audit work on representative data. |
| D69 | ينطبق الآن | web/src/app.html:52 | YES render-count profiling test | Check render scope when one inbox row changes. |
| D70 | ينطبق الآن | docs/engineering/engineering-rules.md:38 | NO | Review whether measurements justify system-wide claims. |
| D72 | ينطبق الآن | web/src/main.ts:120 | YES delayed-response session test | SUSPECT web/src/main.ts:120 Detail result can arrive after session clear. |
| D73 | ينطبق الآن | web/src/screen-engine/screen-renderer.ts:68, web/src/main.ts:164 | YES refused-form retention test | Check value retention after a correctable refusal. |
| D74 | ينطبق الآن | web/src/app.html:12, web/src/app.html:43 | YES navigate-with-edits browser test | SUSPECT web/src/app.html:12 Screen navigation can discard unsaved decision edits. |
| D75 | ينطبق الآن | web/src/main.ts:178 | YES rejected-request spinner test | Exercise busy-state reset on network failure. |
| D76 | ينطبق الآن | web/src/app.html:52 | YES reorder DOM identity test | Confirm rows retain identity after reordering. |
| D77 | ينطبق الآن | web/src/screen-engine/screen-renderer.ts:9, src/Clients/Estr.Desktop/ScreenEngine/ScreenRenderer.xaml:1 | YES keyboard-only smoke test | Exercise sign-in, decisions and navigation. |
| D78 | ينطبق الآن | web/src/screen-engine/screen-renderer.ts:16, web/src/app.html:11 | YES accessible-name scan | Check form fields and controls across renderers. |
| D79 | ينطبق الآن | web/src/app.html:67, web/src/styles.css:15 | YES RTL visual regression | Exercise long identifiers and amounts. |
| D80 | ينطبق الآن | web/src/main.ts:176, web/src/screen-engine/screen-renderer.ts:16 | YES field error browser test | SUSPECT web/src/main.ts:176 Decision failures use a global message. |
| D81 | ينطبق الآن | tests/Estr.GoldenTests/GoldenSuite.cs:5, docs/engineering/engineering-rules.md:7 | NO | Review expected values for independent derivation. |
| D82 | ينطبق الآن | tests/Estr.IntegrationTests/OutboxSameTransactionTests.cs:10 | YES mutation test | Break the effect and require the test to fail. |
| D83 | ينطبق الآن | tests/Estr.IntegrationTests/DatabaseFixture.cs:18, web/tests/decision.browser.mjs:5 | YES real-stack parity test | Check test doubles against actual API semantics. |
| D84 | ينطبق الآن | deploy/e2e-browser.sh:2, tests/Estr.IntegrationTests/OutboxSameTransactionTests.cs:10 | YES end-to-end scenario | Exercise UI, API, database and outbox together. |
| D85 | ينطبق الآن | docs/engineering/engineering-rules.md:28 | YES regression test on baseline | Verify failure before the repair. |
| D86 | ينطبق الآن | docs/engineering/engineering-rules.md:49 | NO | Review changed expectations against the requirement. |
| D87 | ينطبق الآن | tests/Estr.IntegrationTests/DatabaseFixture.cs:53 | YES repeat and reorder tests | Detect leaked fixture state. |
| D88 | ينطبق الآن | web/tests/diagnostics.browser.mjs:7 | YES fixed-wait and wall-clock scan | Check sleeps and wall-clock assertions. |
| D89 | ينطبق الآن | tests/Estr.IntegrationTests/WorkflowUpgradeTests.cs:9 | YES seeded upgrade matrix | Upgrade populated older tenant schemas. |
| D91 | ينطبق الآن | docs/engineering/engineering-rules.md:42, web/package.json:18 | NO | Compare proposed libraries with existing capabilities. |
| D92 | ينطبق الآن | web/package.json:18, .github/workflows/ci.yml:134 | YES dependency provenance allowlist | Check registry identity and lock entries. |
| D93 | ينطبق الآن | Directory.Build.props:16, .github/workflows/ci.yml:68 | YES repeatable clean build | Compare independent build fingerprints. |
| D94 | ينطبق الآن | web/package.json:18, deploy/docker/Api.Dockerfile:16 | YES bare-runtime smoke test | Exercise packaged artifacts without development dependencies. |
| D95 | ينطبق الآن | web/src/platform.ts:15 | YES release-config gate | SUSPECT web/src/platform.ts:15 Native API address is fixed to the development emulator. |
| D96 | ينطبق الآن | deploy/docker/Api.Dockerfile:16, deploy/e2e-android.sh:2 | YES clean-runner OS matrix | Check paths, casing and writable locations. |
| D98 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:144, src/BuildingBlocks/Estr.Web/Tenancy.cs:58 | YES log correlation fault test | Follow one failure across components. |
| D101 | ينطبق الآن | src/Platform/Identity/Estr.Platform.Identity/Domain/UsernameKey.cs:13 | YES Unicode equivalence vectors | Check canonical equivalents produce the same login key. **حُسم (المالك 2026-12-09): ASCII بعد NFKC، ونُفّذ في BR-SEC11.** |
| D102 | ينطبق الآن | src/Platform/Identity/Estr.Platform.Identity/Domain/UsernameKey.cs:20, src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:118 | YES display-name round trip | Check whether comparison normalization rewrites authoritative labels. |
| D103 | ينطبق الآن | src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:118, src/Platform/Identity/Estr.Platform.Identity/Domain/UsernameKey.cs:20 | YES Arabic input vectors | Verify Arabic names through validation and persistence. |
| D104 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123, web/src/screen-engine/screen-renderer.ts:36 | YES Arabic-Indic numeric input test | Check Arabic and Persian digits in approval amounts. |
| D105 | ينطبق الآن | src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:118 | YES grapheme-boundary tests | SUSPECT src/Platform/Lists/Estr.Platform.Lists/Domain/ChoiceRules.cs:118 Name validator counts UTF-16 code units. **حُسم (المالك 2026-12-09): 100 حرف ظاهر مع حد تخزين 400، ونُفّذ في BR-LST11.** |
| D106 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:72 | YES Unicode truncation vectors | SUSPECT src/BuildingBlocks/Estr.Persistence/Outbox.cs:72 Error truncation can split surrogate pairs. |
| D108 | ينطبق الآن | web/src/app.html:35 | YES RTL bidi visual test | Check the displayed order of mixed-direction identifiers. |
| D143 | ينطبق الآن | src/BuildingBlocks/Estr.Application/RequestFingerprint.cs:14 | YES reordered JSON test | Check fingerprint equivalence after transport keys are reordered. |
| D151 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:56, src/Platform/Identity/Estr.Platform.Identity/Api/IdentityEndpoints.cs:72 | YES GET side-effect fitness check | Check permanent effects across GET handlers. |
| D152 | ينطبق الآن | web/src/api-client.ts:299, src/Platform/Identity/Estr.Platform.Identity/Api/IdentityEndpoints.cs:58 | YES no-content client test | Handle empty responses from successful deletes. |
| D155 | ينطبق الآن* | Documents and Attachments (docs/requirements-v2.md:254) | YES download HEAD contract test | Check metadata and absence of a body. |
| D158 | ينطبق الآن | tests/Estr.ArchitectureTests/TestClientRulesTests.cs:10 | YES redirect method-preservation test | Check method and body across proxy redirects. |
| D159 | ينطبق الآن | web/src/api-client.ts:296 | YES non-JSON gateway failure test | Preserve status across plain-text and HTML failures. |
| D181 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:47 | YES poison-message progress test | Verify healthy messages progress despite repeated failure. |
| D186 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:47, src/BuildingBlocks/Estr.Kernel/IntegrationEvent.cs:4 | YES mixed-version event replay | Read older pending events after a worker upgrade. |
| D190 | ينطبق الآن | src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrityWorker.cs:18 | YES outage and restart scheduling test | Check catch-up behavior after missed audit cycles. |
| D201 | ينطبق الآن | web/src/main.ts:27, web/src/api-client.ts:179 | YES same-tab notification test | Verify the originating tab updates immediately. |
| D202 | ينطبق الآن | web/src/api-client.ts:141 | YES Web Storage round trip | Check JSON serialization and malformed session records. |
| D210 | ينطبق الآن | web/src/main.ts:139 | YES navigation state test | Check inbox state when returning from details. |
| D241 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/WorkerPulse.cs:56 | YES Boolean configuration vectors | Check textual false remains false. |
| D242 | ينطبق الآن | src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrityWorker.cs:8, src/Hosts/Estr.Worker/Program.cs:33 | YES duration-unit contract test | Compare units across worker settings. |
| D243 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/PersistenceServices.cs:47 | YES configuration precedence test | Check operator overrides against defaults and secret sources. |
| D244 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/WorkerPulse.cs:56, src/BuildingBlocks/Estr.Persistence/PersistenceServices.cs:27 | YES unexpected-key validation test | Exercise misspelled settings with silent defaults. |
| D245 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/PersistenceServices.cs:24 | YES configuration reload test | Check refresh or restart semantics. |
| D251 | ينطبق الآن | deploy/docker/Api.Dockerfile:16, mobile/capacitor.config.json:1 | YES published artifact smoke test | Run packaged outputs without a source checkout. |
| D252 | ينطبق الآن | web/package.json:11, .github/workflows/ci.yml:66 | YES clean-checkout build | Build using tracked inputs and declared dependencies. |
| D253 | ينطبق الآن | .github/workflows/ci.yml:132 | YES cache fingerprint regression | Include toolchain and relevant build inputs. |
| D254 | ينطبق الآن | web/package.json:18, web/src/platform.ts:3 | YES browser bundle dependency scan | Detect dependencies requiring a server runtime. |
| D256 | ينطبق الآن | src/Hosts/Estr.Api/EstrOpenApi.cs:9, .github/workflows/ci.yml:84 | YES OpenAPI breaking-change diff | Compare versioned API compatibility against prior contracts. |
| D257 | ينطبق الآن | web/package.json:11, .github/workflows/ci.yml:149 | YES generated asset and contract parity | Match deployed tokens and contracts to the build. |
| D258 | ينطبق الآن | web/package.json:12 | YES old-tab rollout browser test | Check lazy-chunk requests across a rollout. |
| D259 | ينطبق الآن | deploy/docker/Api.Dockerfile:16, deploy/compose/compose.yaml:1 | YES architecture-specific image smoke test | Verify image and runtime platforms agree. |
| D260 | ينطبق الآن | mobile/android/app/build.gradle:10 | YES artifact version uniqueness gate | Check distinct APK releases receive distinct identifiers. |
| D264 | ينطبق الآن* | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES monotonic duration test | Exercise elapsed timing during a wall-clock adjustment. |
| D270 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:71 | YES log volume and payload budget | Exercise diagnostic logging under representative load. |
| D288 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/AuditLog.cs:6, src/Platform/Audit/Estr.Platform.Audit/Infrastructure/NpgsqlAuditStore.cs:62 | YES audit redaction fixture | Check historical details after sensitive data corrections. |
| D291 | ينطبق الآن | tests/Estr.IntegrationTests/DatabaseFixture.cs:18, .github/workflows/ci.yml:85 | YES integration engine assertion | Require the production PostgreSQL family. |
| D296 | ينطبق الآن | tests/Estr.IntegrationTests/WorkflowInboxPagingTests.cs:18 | YES exact-order test scan | Preserve result order when comparing pages. |
| D297 | ينطبق الآن | tests/Estr.GoldenTests/GoldenSuite.cs:5, docs/engineering/engineering-rules.md:7 | YES input coverage check | Track Arabic, negative and unusual date examples. |
| D298 | ينطبق الآن | tests/Estr.IntegrationTests/OutboxSameTransactionTests.cs:10, src/BuildingBlocks/Estr.Application/IdempotentCommand.cs:39 | YES mid-write cancellation test | Cancel before commit and check durable effects. |
| R2 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/SchemaMigrator.cs:31, src/Hosts/Estr.Migrator/Program.cs:196 | YES dependency ownership check | Keep migration path resolution with its owner. |
| R3 | ينطبق الآن | src/Hosts/Estr.Migrator/Program.cs:196, src/BuildingBlocks/Estr.Persistence/PersistenceServices.cs:22 | YES layer dependency check | Keep console presentation with the CLI. |
| R4 | ينطبق الآن | web/src/screen-engine/field-rules.ts:3, tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | YES public API dependency check | Keep renderer-only responsibilities with the renderer. |
| R5 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow.Contracts/WorkflowContracts.cs:23, tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | YES contract assembly dependency check | Keep behavior in the owning module. |
| R6 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123, tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | YES forbidden dependency fitness test | Route higher layers through application ports. |
| R7 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow.Contracts/WorkflowContracts.cs:23, src/Hosts/Estr.Api/EstrOpenApi.cs:9 | YES contract placement check | Keep versioned contracts in their designated assembly. |
| R8 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:47, src/BuildingBlocks/Estr.Kernel/IntegrationEvent.cs:4 | YES independent version compatibility test | Change event versions independently of host versions. |
| R9 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Domain/ApprovalRules.cs:97, src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123 | NO | Review whether moved behavior still has stray implementations. |
| R10 | ينطبق الآن | src/Hosts/Estr.Worker/Program.cs:33, src/BuildingBlocks/Estr.Persistence/WorkerPulse.cs:56 | YES configuration ownership scan | Keep loop-specific policy with its owning worker. |
| R11 | ينطبق الآن | Directory.Build.props:4, tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | YES shared-library build matrix | Verify build settings match each consumer contract. |
| R12 | ينطبق الآن | web/src/platform.ts:15 | YES per-environment config build | SUSPECT web/src/platform.ts:15 Native server selection is compiled as an emulator constant. |
| R14 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123, docs/engineering/engineering-rules.md:11 | YES handler dependency scan | Keep decision logic in its reusable owner. |
| R15 | ينطبق الآن | web/src/screen-engine/screen-renderer.ts:9, src/Clients/Estr.Desktop/ScreenEngine/ScreenRenderer.xaml:1 | YES public-surface snapshot | Check renderer composition helpers remain internal. |
| R16 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/Outbox.cs:102, src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrityWorker.cs:38 | YES coordinated shutdown test | Verify cancellation reaches related background operations. |
| R17 | ينطبق الآن | docs/engineering/engineering-rules.md:8, src/Hosts/Estr.Api/Program.cs:49 | NO | Review each arrow against runtime producers and consumers. |
| R19 | ينطبق الآن | src/BuildingBlocks/Estr.Persistence/NpgsqlUnitOfWork.cs:55, docs/engineering/engineering-rules.md:6 | YES legacy constructor usage scan | Check callers use the intended construction path. |
| R20 | ينطبق الآن | web/src/screen-engine/field-rules.ts:20, docs/engineering/engineering-rules.md:13 | YES branch growth fitness check | Check repeated cases are represented as rule definitions. |
| R21 | ينطبق الآن | web/src/screen-engine/screen-renderer.ts:16 | YES accessible-name permutations | Test labeling without an explicit ID. |
| R22 | ينطبق الآن | web/src/app.html:12, web/src/screen-engine/field-rules.ts:20 | YES unset visibility browser test | Verify the visibility default for an absent flag. |
| R23 | ينطبق الآن | web/src/main.ts:141 | YES slow-refresh visual test | SUSPECT web/src/main.ts:141 Inbox refresh clears visible content before fetching. |
| R25 | ينطبق الآن | web/src/tokens.css:1, web/src/styles.css:15 | YES semantic token fitness test | Render success and error states across themes. |
| R26 | ينطبق الآن | web/src/styles.css:15 | YES CSS specificity lint | Flag forced overrides that bypass intended rules. |
| R27 | ينطبق الآن | web/src/app.html:9, web/src/screen-engine/screen-renderer.ts:9 | YES layout regression test | Check wrappers preserve layout and focus order. |
| R28 | ينطبق الآن | web/src/app.html:52, web/src/screen-engine/screen-renderer.ts:13 | YES accessibility heading-tree check | Check section headings and count announcements. |
| R32 | ينطبق الآن | web/src/styles.css:15 | YES visual spacing and geometry test | Check control height and padding independently. |
| R33 | ينطبق الآن | web/src/app.html:46, src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:48 | YES empty-pagination browser test | Verify paging controls require navigable results. |
| R35 | ينطبق الآن | web/src/main.ts:16 | YES render-count profile | Check render impact from nonvisual state changes. |
| R36 | ينطبق الآن | web/src/app.html:12, web/src/screen-engine/screen-renderer.ts:17 | YES literal-string localization lint | Check user-facing strings against the localization policy. |
| R37 | ينطبق الآن | web/src/app.html:52, docs/engineering/engineering-rules.md:6 | YES duplicate pattern scan | Look for an existing list pattern before introducing another. |
| R39 | ينطبق الآن | web/src/screen-engine/screen-renderer.ts:9, web/src/styles.css:15 | NO | Review the responsibilities of wrappers introduced for styling. |
| R40 | ينطبق الآن | web/src/styles.css:15, web/src/app.html:9 | YES visual regression snapshots | Compare appearance and interaction after extraction. |
| R41 | ينطبق الآن | Directory.Build.props:11, docs/engineering/engineering-rules.md:16 | YES declaration and filename lint | Check file names and locations against primary responsibility. |
| R42 | ينطبق الآن | web/src/tokens.css:1, docs/engineering/engineering-rules.md:49 | YES test ownership layout scan | Keep design-token tests with their feature. |
| R44 | ينطبق الآن | tests/Estr.IntegrationTests/SyncSpikeProtocolTests.cs:12, docs/engineering/engineering-rules.md:16 | YES test responsibility scan | Group synchronization scenarios by protocol behavior. |
| R45 | ينطبق الآن | src/Hosts/Estr.Worker/Program.cs:33, src/Platform/Audit/Estr.Platform.Audit/Infrastructure/AuditIntegrityWorker.cs:38 | YES worker dependency fitness test | Keep scheduled jobs with their owning runtime. |
| R46 | ينطبق الآن | tests/Estr.IntegrationTests/DatabaseFixture.cs:53, docs/engineering/engineering-rules.md:16 | NO | Review test API helper responsibilities. |
| R47 | ينطبق الآن | .github/workflows/ci.yml:105 | YES embedded script size and lint gate | Check sizable embedded scripts can be analyzed independently. |
| R48 | ينطبق الآن | Directory.Build.props:2, docs/engineering/engineering-rules.md:48 | YES tracked personal-config scan | Flag developer-specific machine settings in shared changes. |
| R49 | ينطبق الآن | .github/workflows/ci.yml:72, docs/engineering/engineering-rules.md:49 | YES test area naming check | Map test folders to the features exercised. |
| R51 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:20, docs/engineering/engineering-rules.md:16 | NO | Review ambiguous filenames that hide component responsibility. |
| R52 | ينطبق الآن | tests/Estr.ArchitectureTests/InstructionFilesTests.cs:65, docs/engineering/engineering-rules.md:48 | YES stale-heading scan | Look for section titles without corresponding test cases. |
| R53 | ينطبق الآن | docs/engineering/engineering-rules.md:48 | YES task scope diff allowlist | Check changed paths against the task scope. |
| R54 | ينطبق الآن | .github/workflows/ci.yml:72, docs/engineering/engineering-rules.md:49 | NO | Review whether a scenario belongs in an existing suite. |
| R55 | ينطبق الآن | .github/workflows/ci.yml:105, deploy/smoke.sh:7 | NO | Review setup ownership across workflows and scripts. |
| R56 | ينطبق الآن | docs/engineering/engineering-rules.md:16, src/Hosts/Estr.Migrator/Program.cs:196 | NO | Check that names identify the resources handled. |
| R57 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:37, src/BuildingBlocks/Estr.Persistence/WorkerPulse.cs:56 | YES disable-autostart config test | Verify operators can disable optional startup behavior. |
| R58 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:32, .github/workflows/ci.yml:84 | YES generated path and consumer check | Trace generated paths through their consumers. |
| R60 | ينطبق الآن | docs/engineering/engineering-rules.md:48 | YES executable-bit diff check | Flag unexpected file mode changes. |
| R62 | ينطبق الآن | .github/workflows/ci.yml:134, web/package.json:18 | YES lockfile consistency check | Check clean installation reproduces declared dependencies. |
| R63 | ينطبق الآن | .github/workflows/ci.yml:68, .github/workflows/ci.yml:102 | YES CI toolchain parity | Check SDK alignment across runners. |
| R64 | ينطبق الآن | deploy/compose/compose.yaml:1, deploy/smoke.sh:2 | YES full artifact set smoke test | Check all deployables and their startup dependencies. |
| R65 | ينطبق الآن | .github/workflows/ci.yml:66, docs/engineering/engineering-rules.md:46 | YES per-commit build | Check intermediate commit buildability where required. |
| R67 | ينطبق الآن | src/Hosts/Estr.Migrator/Program.cs:196 | YES CLI output-mode contract test | Compare output contracts across verbosity modes. |
| R68 | ينطبق الآن | deploy/docker/Api.Dockerfile:16, .github/workflows/ci.yml:85 | YES clean-runner dependency smoke test | Exercise required system libraries without local provisioning. |
| R71 | ينطبق الآن | .github/workflows/ci.yml:85, web/package.json:10 | YES discovery and count gate | Check new tests are discovered in CI. |
| R72 | ينطبق الآن | web/tests/android.device.mjs:12, web/src/device-token.ts:27 | NO | Review whether tests exercise behavior owned by ESTR. |
| R73 | ينطبق الآن | deploy/e2e-browser.sh:2, web/tests/decision.browser.mjs:5 | YES integration scenario coverage check | Preserve live-path coverage when moving browser behavior. |
| R74 | ينطبق الآن | src/Hosts/Estr.Api/EstrOpenApi.cs:9, .github/workflows/ci.yml:84 | YES deprecated field usage scan | Check old field references against compatibility policy. |
| R75 | ينطبق الآن | web/src/platform.ts:3, deploy/e2e-browser.sh:2 | YES proxy routing compatibility test | Check proxy changes against actual clients. |
| R76 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Application/Queries.cs:273, docs/engineering/engineering-rules.md:37 | YES before-and-after benchmark | Measure the bottleneck the change claims to address. |
| R77 | ينطبق الآن | mobile/capacitor.config.json:1, docs/engineering/engineering-rules.md:48 | YES configuration schema and version diff | Verify configuration and documentation evolve with features. |
| R78 | ينطبق الآن | .github/workflows/ci.yml:228, deploy/compose/compose.yaml:1 | YES build metadata comparison | Compare version labels across outputs of one build. |
| R80 | ينطبق الآن | .github/workflows/ci.yml:6 | YES CI trigger-cost policy test | Check expensive jobs run on intended events. |
| R81 | ينطبق الآن | web/src/styles.css:15, web/src/tokens.css:1 | YES design-token usage lint | Check overrides against the existing token system. |
| R82 | ينطبق الآن | docs/engineering/engineering-rules.md:13, src/Platform/Workflow/Estr.Platform.Workflow/Domain/ApprovalRules.cs:97 | YES validation clone scan | Check similar validators for a shared owner. |
| R83 | ينطبق الآن | Directory.Build.props:11, web/src/screen-engine/field-rules.ts:24 | YES one-use Boolean lint | Flag simple conditions assigned to unnecessary temporaries. |
| R84 | ينطبق الآن | web/src/api-client.ts:173, src/BuildingBlocks/Estr.Persistence/Outbox.cs:68 | NO | Review responsibilities of nested exception handlers. |
| R85 | ينطبق الآن | web/src/screen-engine/field-rules.ts:31, docs/engineering/engineering-rules.md:13 | YES mutation contract test | Check that methods named as reads preserve inputs. |
| R86 | ينطبق الآن | Directory.Build.props:6, web/src/screen-engine/field-rules.ts:14 | YES redundant nullability analyzer | Compare declared optionality with produced values. |
| R87 | ينطبق الآن | web/src/api-client.ts:299, web/package.json:22 | YES redundant generic and assertion lint | Use inferred types where the client contract supplies them. |
| R89 | ينطبق الآن | Directory.Build.props:11, docs/engineering/engineering-rules.md:48 | YES unused-constant analyzer | Detect declarations left after a feature changes. |
| R90 | ينطبق الآن | tests/Estr.GoldenTests/GoldenSuite.cs:5, src/BuildingBlocks/Estr.Testing/GoldenCaseRunner.cs:19 | YES contradictory error-fixture check | Require one authoritative expected outcome. |
| R91 | ينطبق الآن | Directory.Build.props:11, tests/Estr.IntegrationTests/WorkflowTests.cs:15 | YES exception assertion pattern scan | Flag handmade Boolean exception assertions. |
| R92 | ينطبق الآن | Directory.Build.props:11, src/BuildingBlocks/Estr.Persistence/Outbox.cs:60 | YES redundant-else lint | Flag nesting after unconditional exits. |
| R93 | ينطبق الآن | tests/Estr.ArchitectureTests/InstructionFilesTests.cs:41, docs/engineering/engineering-rules.md:56 | YES duplicate documentation scan | Check repeated statements within function documentation. |
| R94 | ينطبق الآن | Directory.Build.props:11, docs/engineering/engineering-rules.md:48 | YES unused-member analysis | Review obsolete state after removing an interface. |
| R95 | ينطبق الآن | web/src/main.ts:41, web/src/screen-engine/field-rules.ts:20 | NO | Review duplicated previous state in change handlers. |
| R96 | ينطبق الآن | docs/engineering/engineering-rules.md:16, Directory.Build.props:13 | NO | Review comments for rationale beyond implementation steps. |
| R97 | ينطبق الآن | Directory.Build.props:11, web/src/api-client.ts:145 | YES closure write and shadowing lint | Flag suspicious writes across lexical scopes. |
| R98 | ينطبق الآن | src/Hosts/Estr.Worker/Program.cs:33, src/Hosts/Estr.Api/Program.cs:22 | NO | Review synchronization primitives against actual lifecycle guarantees. |
| R99 | ينطبق الآن | docs/engineering/engineering-rules.md:11, src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123 | YES parameter usage analyzer | Flag functions consuming a narrow slice of a broad input. |
| R100 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:50, src/BuildingBlocks/Estr.Persistence/Outbox.cs:68 | NO | Review rethrown exceptions for added diagnostic context. |
| T1 | ينطبق الآن | src/Platform/Workflow/Estr.Platform.Workflow/Api/WorkflowEndpoints.cs:123, tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | YES handler layer fitness test | Check handlers bind and delegate to decision owners. |
| T6 | ينطبق الآن | deploy/e2e-browser.sh:2, docs/engineering/engineering-rules.md:37 | YES representative-data journey benchmark | Measure navigation and data loading at realistic volume. |
| T7 | ينطبق الآن | web/tests/diagnostics.browser.mjs:7, deploy/e2e-browser.sh:2 | YES browser link, network and console checks | Exercise actual navigation and detect unexpected errors. |
| T10 | ينطبق الآن | docs/engineering/engineering-rules.md:6, web/src/main.ts:139 | YES clone scan | Check for existing navigation or lookup functions. |
| T11 | ينطبق الآن | src/Hosts/Estr.Api/Program.cs:74, docs/engineering/engineering-rules.md:11 | YES host composition fitness test | Keep endpoints in their feature modules. |
| T12 | ينطبق الآن | docs/engineering/engineering-rules.md:16, tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22 | NO | Review whether code relocation follows responsibility. |
| T13 | ينطبق الآن | web/src/styles.css:15, Directory.Build.props:13 | YES line-length and comment lint | Flag long template lines and oversized comments. |
| T14 | ينطبق الآن | tests/Estr.ArchitectureTests/InstructionFilesTests.cs:54, tests/Estr.ArchitectureTests/InstructionFilesTests.cs:42 | YES instruction size and duplicate-topic scan | SUSPECT tests/Estr.ArchitectureTests/InstructionFilesTests.cs:42 Title-only scan can miss duplicated topics under different headings. |
| T15 | ينطبق الآن | docs/rebuild/HANDOFF.md:32, docs/rebuild/MASTER-PLAN-2026-11-25.md:628 | NO | Review ownership and overlap before merging concurrent changes. |
| T16 | ينطبق الآن | docs/engineering/engineering-rules.md:46, docs/engineering/engineering-rules.md:48 | NO | Review refactors against a bounded scope and preserved behavior. |
| T18 | ينطبق الآن | .github/workflows/ci.yml:68, deploy/docker/Api.Dockerfile:16 | YES runtime and toolchain parity | Verify outputs on declared deployment versions. |
| T19 | ينطبق الآن | .github/workflows/ci.yml:85, deploy/compose/compose.yaml:47 | YES production-engine assertion | Use PostgreSQL for integration queries and migration tests. |
| T20 | ينطبق الآن | docs/engineering/engineering-rules.md:38, docs/rebuild/MASTER-PLAN-2026-11-25.md:310 | YES representative concurrency benchmark | Measure errors, latency and load under concurrent work. |
| T22 | ينطبق الآن | tests/Estr.ArchitectureTests/LayerDirectionTests.cs:22, tests/Estr.IntegrationTests/OutboxSameTransactionTests.cs:10 | YES dependency and integration tests | Assert permitted boundaries and behavior across components. |
| T23 | ينطبق الآن | docs/engineering/engineering-rules.md:49, .github/workflows/ci.yml:85 | NO | Review risk coverage and scenario relevance. |
| T25 | ينطبق الآن | docs/rebuild/MASTER-PLAN-2026-11-25.md:326, docs/engineering/engineering-rules.md:46 | YES parallel behavior comparison | Compare structural changes against current behavior before rollout. |
| T26 | ينطبق الآن | docs/plan/delivery-plan.md:173, docs/engineering/engineering-rules.md:46 | NO | Include review and deployment verification in delivery estimates. |
| D16 | ينطبق مستقبلًا | Notifications and provider adapters (docs/engineering/engineering-rules.md:31) | YES provider substitution test | Keep provider details inside adapters. |
| D107 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES split-byte decoder test | Split an Arabic character across stream reads. |
| D109 | ينطبق مستقبلًا | Party and Item Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES Arabic collation fixtures | Check ordering of Arabic directory names. |
| D110 | ينطبق مستقبلًا | Party and Item Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES literal wildcard query test | Search for literal percent and underscore. |
| D112 | ينطبق مستقبلًا | Project Calendar (docs/plan/delivery-plan.md:106) | YES DST recurrence vectors | Verify local time across offset changes where supported. |
| D113 | ينطبق مستقبلًا | Project Calendar (docs/plan/delivery-plan.md:106) | YES timezone-policy round trip | Preserve zones for future local schedule calculations. |
| D117 | ينطبق مستقبلًا | Workflow SLA and Calendars P1-28 (docs/rebuild/MASTER-PLAN-2026-11-25.md:346) | YES leap-year calendar fixtures | Verify February 29 schedule handling. |
| D131 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES same-filename upload test | Store distinct attachments with identical names. |
| D132 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES content-type mismatch fixtures | Exercise misleading filenames and content signatures. |
| D133 | ينطبق مستقبلًا | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES expanded-size limit test | Measure expanded workbook size. |
| D138 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES expired-URL retrieval test | Resolve stable attachment identifiers after URL expiry. |
| D139 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES shared-reference deletion test | Keep data while another record references it. |
| D140 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES EXIF orientation fixture | Check previews of mobile evidence photos. |
| D149 | ينطبق مستقبلًا | Staged Import P1-33 (docs/rebuild/MASTER-PLAN-2026-11-25.md:356) | YES UTF-8 BOM fixture | Recognize the first column header with a BOM. |
| D154 | ينطبق مستقبلًا* | web/package.json:12 | YES browser cache revalidation test | Verify asset reuse after conditional requests. |
| D156 | ينطبق مستقبلًا* | web/proxy.conf.cjs:6 | YES proxy compression contract test | Check downstream length after decompression. |
| D160 | ينطبق مستقبلًا | Rate Limiting P1-26 (docs/rebuild/MASTER-PLAN-2026-11-25.md:306) | YES Retry-After format vectors | Handle both HTTP date and seconds. |
| D174 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES independent recovery-key drill | Restore encrypted data without the original machine. |
| D175 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES retention dependency check | Verify every retained restore point remains achievable. |
| D176 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES post-restore insert smoke test | Check sequence counters after restoring tables. |
| D177 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES backup-location audit | Check independence from the primary failure domain. |
| D179 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES restore isolation test | Suppress real outbound effects in recovery drills. |
| D180 | ينطبق مستقبلًا | Backup and Restore P1-38 (docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES end-to-end RTO measurement | Time decompression through verification and service readiness. |
| D184 | ينطبق مستقبلًا* | No priority queue (src/BuildingBlocks/Estr.Persistence/Outbox.cs:47) | NO | Current dispatch orders by occurrence time. |
| D191 | ينطبق مستقبلًا | Party and Item Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES search update round trip | Detect stale index data after a title changes. |
| D193 | ينطبق مستقبلًا | Party and Item Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES reindex concurrency test | Preserve newer writes during a rebuild. |
| D195 | ينطبق مستقبلًا | Party and Item Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES index/query analyzer parity | Compare Arabic analysis on index and query paths. |
| D196 | ينطبق مستقبلًا | Party and Item Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES short-token search vectors | Keep short item identifiers and names discoverable. |
| D197 | ينطبق مستقبلًا | Party and Item Search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | YES exact-code lookup test | Require exact matching for identifiers. |
| D199 | ينطبق مستقبلًا | Search Picker P1-16 (docs/rebuild/MASTER-PLAN-2026-11-25.md:319) | YES search-change cursor test | Reset the picker cursor when its query changes. |
| D204 | ينطبق مستقبلًا | Phase 7 offline mobile (docs/plan/delivery-plan.md:135) | YES mixed-asset version test | Exercise version changes across cached assets if used. |
| D205 | ينطبق مستقبلًا | Phase 7 offline sync (docs/rebuild/MASTER-PLAN-2026-11-25.md:610) | YES offline error cache test | Check temporary errors are evicted after reconnect. |
| D223 | ينطبق مستقبلًا | Notifications (docs/engineering/engineering-rules.md:31) | YES notification preference matrix | Keep account recovery and operational messages available. |
| D226 | ينطبق مستقبلًا | Device Notifications (docs/engineering/engineering-rules.md:31) | YES expired-token provider test | Retire tokens on definitive rejection. |
| D227 | ينطبق مستقبلًا | Notifications (docs/engineering/engineering-rules.md:31) | YES quiet-hours timezone vectors | Evaluate quiet hours in the recipient's zone. |
| D228 | ينطبق مستقبلًا | Notifications (docs/engineering/engineering-rules.md:31) | YES link environment test | Require links to use the intended tenant origin. |
| D235 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES KPI denominator golden case | Use the unit declared by the measure. |
| D236 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES internal-traffic exclusion fixture | Check staff and automated events against the measure definition. |
| D239 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES global top-K fixture | Rank across the complete population. |
| D240 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES incomplete-period comparison | Label partial periods and compare equivalent windows. |
| D246 | ينطبق مستقبلًا | Tenant module registry P1-31 (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | YES rollout stability test | Keep capabilities stable throughout an operation. |
| D247 | ينطبق مستقبلًا | Tenant module registry P1-31 (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | YES UI/API capability parity | Compare screens with server feature decisions. |
| D248 | ينطبق مستقبلًا | Tenant module registry P1-31 (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | YES tenant rollout invariant | Keep organization members on a compatible workflow. |
| D250 | ينطبق مستقبلًا | Tenant module registry P1-31 (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | YES feature-expiry scan | Flag expired toggles and unsupported combinations. |
| D261 | ينطبق مستقبلًا | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES metric label cardinality budget | Check for request and user IDs in metric dimensions. |
| D262 | ينطبق مستقبلًا | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES latency percentile gate | Include tail latency on representative traffic. |
| D263 | ينطبق مستقبلًا | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES queue-to-completion timing test | Measure queue wait and execution. |
| D265 | ينطبق مستقبلًا | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES sampled-rate fixture | Weight different sampling rates appropriately. |
| D268 | ينطبق مستقبلًا | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES dependency outage alert test | Group symptom alerts under a shared failure. |
| D269 | ينطبق مستقبلًا | Observability P1-36 (docs/rebuild/MASTER-PLAN-2026-11-25.md:308) | YES counter-reset metric test | Check calculated rates across worker restarts. |
| D271 | ينطبق مستقبلًا | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES long-context boundary evaluation | Preserve questions and governing constraints during truncation. |
| D274 | ينطبق مستقبلًا | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | NO | Review whether cited excerpts substantiate generated assertions. |
| D275 | ينطبق مستقبلًا | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES embedding compatibility gate | Require compatible index and query encoders. |
| D276 | ينطبق مستقبلًا | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES revision-scoped retrieval fixture | Retrieve the documents effective at the requested version. |
| D278 | ينطبق مستقبلًا | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES bounded execution fault test | Check step, time and tenant budget ceilings. |
| D279 | ينطبق مستقبلًا | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES evaluation contamination scan | Compare evaluation items with prompt-tuning examples. |
| D281 | ينطبق مستقبلًا | DSAR tooling (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES erasure propagation test | Check search, analytics and derived exports. |
| D282 | ينطبق مستقبلًا | DSAR and Backup (docs/rebuild/MASTER-PLAN-2026-11-25.md:609, docs/rebuild/MASTER-PLAN-2026-11-25.md:309) | YES restore-after-erasure drill | Reapply deletion controls to restored snapshots. |
| D283 | ينطبق مستقبلًا | Data Protection and Retention (docs/rebuild/MASTER-PLAN-2026-11-25.md:581, docs/rebuild/MASTER-PLAN-2026-11-25.md:330) | YES retention-age boundary test | Compute retention from the governing collection date. |
| D284 | ينطبق مستقبلًا | Data Protection (docs/rebuild/MASTER-PLAN-2026-11-25.md:581) | NO | Review re-identification risk from stable linked identifiers. |
| D285 | ينطبق مستقبلًا | Data Protection (docs/rebuild/MASTER-PLAN-2026-11-25.md:581) | YES location granularity schema check | Limit location detail to approved operational needs. |
| D289 | ينطبق مستقبلًا | Data Protection (docs/rebuild/MASTER-PLAN-2026-11-25.md:581) | YES consent version evidence test | Keep the accepted policy version and timestamp. |
| D300 | ينطبق مستقبلًا | Notifications, Payments and Attachments (docs/engineering/engineering-rules.md:31, docs/rebuild/MASTER-PLAN-2026-11-25.md:609, docs/requirements-v2.md:254) | YES real provider contract suite | Compare actual provider responses and failures with simulation. |
| R13 | ينطبق مستقبلًا | Provider adapters (docs/engineering/engineering-rules.md:31) | YES provider boundary fitness test | Keep provider-specific addressing inside the adapter. |
| R24 | ينطبق مستقبلًا | Screen Engine P1-16 (docs/rebuild/MASTER-PLAN-2026-11-25.md:319) | YES dialog layout snapshot | Check header and body placement in screen dialogs. |
| R29 | ينطبق مستقبلًا | Documents and Attachments (docs/requirements-v2.md:254) | YES accessibility grouping test | Check evidence image and caption associations. |
| R30 | ينطبق مستقبلًا | Provider configuration (docs/engineering/engineering-rules.md:31) | NO | Review URL guidance against supported origins and editable segments. |
| R31 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES report-control capability test | Expose percentage controls where supported. |
| R34 | ينطبق مستقبلًا | Reporting (docs/rebuild/MASTER-PLAN-2026-11-25.md:609) | YES report column unit test | Place fixed units in headers where meaningful. |
| R38 | ينطبق مستقبلًا | Privacy settings (docs/rebuild/MASTER-PLAN-2026-11-25.md:581) | NO | Review whether related settings are discoverable together. |
| R43 | ينطبق مستقبلًا | Phase 7 ModelGateway (docs/rebuild/MASTER-PLAN-2026-11-25.md:582) | YES model test manifest check | Keep provider fixtures with the owning gateway. |
| R59 | ينطبق مستقبلًا | Release Supply Chain P1-37 (docs/rebuild/MASTER-PLAN-2026-11-25.md:307) | YES release credential flow check | Reuse the authorized workflow's credential source. |
| R61 | ينطبق مستقبلًا | Phase 8 installer (docs/rebuild/MASTER-PLAN-2026-11-25.md:611) | YES tag and artifact version comparison | Verify the tag points to the advertised version. |
| R66 | ينطبق مستقبلًا | Phase 8 installer (docs/rebuild/MASTER-PLAN-2026-11-25.md:611) | YES release-note presence gate | Check that published changes have release notes. |
| D118 | لا ينطبق | No general recurrence editor (docs/rebuild/MASTER-PLAN-2026-11-25.md:346) | NO | Calendar scope concerns business days. |
| D119 | لا ينطبق | No user-managed recurring series (docs/rebuild/MASTER-PLAN-2026-11-25.md:352) | NO | Business-day exceptions belong to the calendar. |
| D120 | لا ينطبق | No iCalendar export in planned calendar (docs/plan/delivery-plan.md:106) | NO | Scope is project scheduling. |
| D200 | لا ينطبق | No paid or popularity-ranked search (docs/rebuild/MASTER-PLAN-2026-11-25.md:432) | NO | Planned directory search uses normalized text. |
| D211 | لا ينطبق | No calling feature (docs/plan/delivery-plan.md:135) | NO | Voice and video call permissions are outside scope. |
| D212 | لا ينطبق | No live audio input (docs/plan/delivery-plan.md:135) | NO | Live microphone and headphone switching is outside scope. |
| D213 | لا ينطبق | No call media streams (docs/plan/delivery-plan.md:135) | NO | Media-track cleanup has no planned workflow. |
| D214 | لا ينطبق | No microphone transmission (docs/plan/delivery-plan.md:135) | NO | Voice-call mute has no ERP counterpart. |
| D216 | لا ينطبق | No audio or video recording (docs/requirements-v2.md:254) | NO | Planned quality evidence uses photos and reports. |
| D218 | لا ينطبق | No captioned audio stream (docs/plan/delivery-plan.md:135) | NO | Caption timing is outside scope. |
| D219 | لا ينطبق | No live media subscriptions (docs/rebuild/MASTER-PLAN-2026-11-25.md:610) | NO | Branch sync exchanges business data. |
| D220 | لا ينطبق | No adaptive media playback (docs/plan/delivery-plan.md:135) | NO | Video bitrate adaptation is outside scope. |
| D222 | لا ينطبق | No marketing notification program (docs/rebuild/MASTER-PLAN-2026-11-25.md:332) | NO | Planned workflow notifications are operational. |
| D234 | لا ينطبق | No anonymous conversion funnel (docs/rebuild/MASTER-PLAN-2026-11-25.md:409) | NO | Scope is authenticated organizational transactions. |
| D255 | لا ينطبق | No public JavaScript library publishing (web/package.json:4) | NO | Angular package is an application. |
| R50 | لا ينطبق | No reusable-workflow naming prefix (.github/workflows/ci.yml:10) | NO | The cited convention belongs to another project. |
| R79 | لا ينطبق | No consumer project scaffolder (docs/plan/delivery-plan.md:32) | NO | The repository builds the ESTR application directly. |
