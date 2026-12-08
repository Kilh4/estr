# AUDIT — Access (Opus 5.5، أ1، 2026-12-08)

النطاق: `src/Platform/Access/**` (1096 سطرًا)، و`database/migrations/tenant/0004_access.sql`، و`database/invariants/tenant/access.sql`، ومقارنتها بـ`docs/business-rules/access.md` (BR-ACC01..12) وبنود قائمة الفحص المنطبقة (D51، D52، D54، D55، D59، D294، D295). الطريقة: الطريق الثاني لكل قاعدة (هل يصل إلى النتيجة نفسها مسار آخر لا يمر بالفحص؟).

## النتائج

| # | البند | الملف والدالة | السيناريو | الأثر | التصنيف | الإصلاح والاختبار |
| --- | --- | --- | --- | --- | --- | --- |
| AC-1 | BR-ACC07 (آخر مسؤول دائم) | `NpgsqlAccessStore.LiveAdministratorsAsync` (السطر 207)، وثابت `database/invariants/tenant/access.sql` (BR-ACC07) | يُعدّ الإسناد لا المستخدم النشط: إن عُطِّل حساب مسؤول دائم (`users.status = 'disabled'`) بقي إسناده يُعدّ، فيُسمح بسحب آخر مسؤول **نشط**، ولا ينبّه `verify` | منشأة بلا من يدير صلاحياتها | **محتمل (مستقبلًا)**: لا مسار اليوم يعطّل مستخدمًا (لا `UPDATE users SET status` في `src/`)؛ يصير مثبتًا يوم يُبنى التعطيل | ضمّ `users` بشرط `status = 'active'` في العدّ وفي الثابت، مع اختبار: مسؤولان دائمان، يُعطَّل أحدهما، فسحب الآخر يُرفض بـ`access.last_administrator` (يفشل قبل الإصلاح). يُنفَّذ مع ميزة تعطيل المستخدم، وسُجّل في سجل الدَّين |
| AC-2 | BR-ACC02 (لا تصعيد) زمنيًا | `AccessCommands.GrantAsync` | من يملك «منح الأدوار» بإسناد **مؤقت** يمنح غيره دورًا **دائمًا** يبقى بعد انتهاء صلاحيته هو | امتداد صلاحية لما بعد مدة المانح | **لا ينطبق كخطأ؛ سؤال للمالك**: القاعدة المكتوبة لا تربط مدة الممنوح بمدة المانح. قرار بشري، لا يُبنى قبله |
| AC-3 | BR-ACC11 (لا يعرف شيئًا) | `AccessGuard.DemandAsync` | رسالة الرفض تسمّي رمز الوحدة واسمها | — | **لا ينطبق**: الشجرة والأدوار مرئية لكل مستخدم مسجّل عمدًا (تعليق `GrantAsync`)، والإسناد خارج النطاق يُجاب 404 (`Out_of_place_and_foreign_assignments_answer_404…`) |

## الطريق الثاني، قاعدةً قاعدة (لا خطأ)

- **BR-ACC01/02/06:** المنح والسحب يمرّان بـ`WithinWhatTheyHoldAsync` نفسها، والإنشاء بـ`NotHeld` على المركز الرئيسي؛ لا مسار كتابة آخر على `role_assignments` (البحث عن `INSERT INTO role_assignments` و`UPDATE role_assignments`: المخزن وحده)، و`BootstrapAsync` للفاعل النظامي وحده.
- **BR-ACC03:** المنح لنفسه مرفوض؛ إعادة مفتاح غيره مرفوضة (BR-ACC12، `RequestFingerprint.ForActor` داخل `IdempotentCommand.RunAsync`)؛ الإعادة الناجحة تعيد الجواب المخزّن ولا تكتب شيئًا.
- **BR-ACC05/D59:** الصلاحية تُقرأ حيّة في كل طلب (`HoldsOverUnitAsync` بشرط `Live` والوقت)، فالسحب والانتهاء يسريان فورًا (`Revoking_takes_effect_at_once…`، `A_temporary_role_ends_by_itself`).
- **BR-ACC07:** التزامن: السحب تحت قفل المنشأة الاستشاري (`LockAsync`)، فسحبان متوازيان لمسؤولَين لا يتركان صفرًا. المؤقت لا يُعدّ (`A_temporary_administrator_does_not_keep…`). الثغرة الوحيدة AC-1.
- **BR-ACC09 (الطبقة الثانية):** الثابت يفحص أن كل جدول فيه `unit_id` عليه سياسة `unit_scope` مقيِّدة تستدعي `unit_visible`، والاستثناءان مسمّيان بسببهما.
- **D55 (الحقول التي يحددها الخادم):** `GrantRole` لا يحمل `valid_from` ولا `granted_by` ولا المعرّف؛ يحددها الخادم.
- **D52/D54/D294 (اختبار بمستخدم غير مدير):** `An_auditor_reads_and_checks_but_cannot_grant…` و`A_user_without_any_role_is_stopped_at_the_door`؛ وFF-30 (P1C-CHECKS، Sol) يعمّمه على كل مسار.

## الخلاصة

لا خطأ مثبتًا في Access. نتيجة محتملة واحدة مستقبلية (AC-1)، وسؤال للمالك (AC-2). أسطر `rule-paths.md` لمسارات Access تُراجع بعد دمج P1C-CHECKS.
