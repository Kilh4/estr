---
name: estr-data-postgres
description: "PostgreSQL schema, migrations, tenancy, constraints, indexes, concurrency and outbox conventions for ESTR. Use when writing a migration, a table, an EF Core mapping or a query. قاعدة بيانات إستر."
---

# قاعدة البيانات

## المشتركون والمخططات

- قاعدة واحدة، مخطط لكل مشترك (`t_<slug>`)، ومخطط `hub` للمورد. هذا قرار إستر القديم (ADR-001) ويبقى.
- `TenantSchemaInterceptor` يضبط `search_path` لكل اتصال من سياق الطلب. اتصال بلا سياق مشترك يفشل، لا يذهب إلى مخطط افتراضي.
- داخل مخطط المشترك، كل وحدة تملك جداولها ببادئة: `gl_`، `proc_`، `inv_`، `ctr_`، `pc_`، `site_`، `trs_`، `idn_`، `acc_`، `wf_`.
- الشركات داخل المشترك بعمود `company_id` على كل جدول مستندات وأثر، وفهرس يبدأ به.

## الأعمدة

| المعنى | النوع |
| --- | --- |
| معرّف | `bigint generated always as identity`؛ معرّف عام للروابط الخارجية `uuid` |
| مبلغ | النطاق `money_amount` (لا `numeric(p,s)`: ذاك يقرّب الخانة الزائدة قبل أي قيد) مع عمود `currency char(3)` وقيد `CHECK (amount_at_currency_scale(العمود, currency))`؛ الصف التابع بعملة أصله بمفتاح أجنبي `(tenant_id, parent_id, currency)` (ADR-039، دالة اللياقة FF-21) |
| كمية، سعر وحدة | `numeric(19,6)` |
| نسبة | `numeric(9,4)` |
| سعر صرف | `numeric(19,8)` |
| تاريخ عمل | `date` |
| وقت تسجيل | `timestamptz` |
| حالة | `text` مع `CHECK` على القيم، أو جدول مرجعي |
| حقول إضافية بلا منطق | `extra jsonb not null default '{}'` |
| إصدار للقفل التفاؤلي | `version integer not null` يزيد مع كل تعديل |

الكمية وسعر الوحدة `numeric(19,6)` والنسبة `numeric(9,4)` وسعر الصرف `numeric(19,8)` تبقى كما هي حتى تُقرَّر نطاقاتها (متابعات ADR-039). ترحيل يمس مبالغ قائمة يرافقه فحص قراءة في `database/preflights/` يسمّي السجلات التي لا يقبلها.

ممنوع: `real`، `double precision`، `money`، `float`، نص يحمل مبلغًا، JSON يحمل حقلًا تقرؤه قاعدة عمل.

## القيود في القاعدة

القاعدة خط الدفاع الأخير؛ ما يمكن فرضه فيها يُفرض فيها أيضًا:

- `NOT NULL` و`FOREIGN KEY` على كل مرجع. المرجع معرّف سجل، لا نص.
- `CHECK (debit >= 0 AND credit >= 0 AND (debit = 0) <> (credit = 0))` على سطر القيد.
- توازن القيد بقيد مؤجل (constraint trigger, `DEFERRABLE INITIALLY DEFERRED`).
- فريد على `(source_type, source_id, posting_kind)` لمنع الترحيل مرتين.
- فريد على `(book_id, number)` للترقيم.
- `append_only_guard` على `gl_journal_line`، `inv_stock_move`، `pc_cost_line`، `acc_audit_entry`.
- `EXCLUDE` لمنع تداخل الفترات المالية وتداخل التفويضات.

## الترحيلات

- ترحيلات EF Core لكل وحدة في `Infrastructure/Migrations/`، مرقمة ومراجَعة يدويًا. القيود والدوال التي لا يعبّر عنها EF تُكتب SQL خامًا داخل الترحيل.
- الترحيل المطبق لا يُعدَّل. الخطأ يُصلَح بترحيل لاحق.
- تغيير يمس بيانات موجودة: نسخة احتياطية ← تجربة على نسخة ← `database/checks/verify_totals.sql` قبل وبعد ← تطبيق. الأعداد والمجاميع يجب ألا تتغير (سلوك `legacy/server/migrations.cjs`).
- `Estr.Migrator` يطبق على كل المخططات واحدًا واحدًا، ويسجل ما نجح. الخادم لا يقبل طلبات مشترك مخططه متأخر.
- تغيير متوافق أولًا: أضف العمود، انشر الكود الذي يكتب فيه، انقل البيانات، ثم احذف القديم في إصدار لاحق.

## التزامن

- قفل تفاؤلي بعمود `version` على كل كيان يعدّله مستخدم. التعارض 409.
- قفل صف صريح (`FOR UPDATE`) حيث يُحسب من رصيد: عدّاد الترقيم، رصيد صنف في مخزن، المتبقي في سطر مصدر، المتاح في عهدة، الموازنة عند الالتزام.
- ترتيب ثابت لأخذ الأقفال (حسب المعرّف تصاعديًا) لتجنب الانسداد.
- المعاملة قصيرة: لا استدعاء خارجي ولا استدعاء نموذج داخلها.

## صندوق الصادر

`outbox_message(id, occurred_at, type, payload jsonb, tenant, correlation_id, dispatched_at, attempts, last_error)` في مخطط المشترك. يُكتب في معاملة العملية نفسها. العامل يقرأ بـ`FOR UPDATE SKIP LOCKED`، يرسل، يعلّم. المستقبِل يسجل `message_id` في `inbox` قبل أن ينفذ الأثر، فالرسالة المكررة لا تكرر الأثر.

## الفهارس والاستعلامات

- فهرس لكل مفتاح أجنبي ولكل مسار ترشيح في قائمة: `(company_id, place_id, state, document_date)`.
- البحث العربي: عمود `search_text` موحَّد (بلا تشكيل، ألف وياء وتاء مربوطة موحدة، أرقام لاتينية) مع فهرس `pg_trgm`. التوحيد دالة واحدة مشتركة مع `ArabicText` في C# (سلوك `fold` في `legacy/server/links.cjs`).
- لا `SELECT *` ولا `OFFSET` كبير في القوائم الطويلة؛ ترقيم بالمفتاح.
- كل استعلام تقرير له خطة تنفيذ مراجَعة على بيانات بحجم واقعي قبل قبوله.
- التقارير الثقيلة تقرأ من نسخة قراءة أو جداول ملخصة تُحدَّث من صندوق الصادر، وتعرض وقت آخر تحديث.

## التدقيق والاحتفاظ

- `acc_audit_entry` لكل تغيير: من، متى، الكيان، قبل وبعد، معرّف الطلب. append-only.
- جداول الأثر الكبيرة (`gl_journal_line`، `inv_stock_move`، `acc_audit_entry`) تُقسَّم بالسنة المالية حين يبرر الحجم ذلك؛ تُصمَّم مفاتيحها من البداية لتقبل التقسيم.

## أدوار القاعدة

`estr_app` (قراءة وكتابة بلا DDL وبلا حذف من جداول الأثر) · `estr_migrator` (DDL) · `estr_readonly` (تقارير) · لا اتصال من عميل أو من عامل الذكاء الاصطناعي بدور يكتب.

## ما أضافته مراجعة المراجع (التفصيل في `estr-sync-integrity`)

- **جداول ينشئ سجلاتها موقع بلا شبكة** (حركات المخزون، الحضور، الكميات اليومية، سندات العهدة، طلبات الموقع): المفتاح الأساسي `uuid` من النوع v7 يولده التطبيق (لا `identity`، فالتسلسل المحلي يتصادم بين المواقع). الرقم البشري (رقم السند) من نطاق مخصص للموقع `site_number_range(site_id, from, to)` ويُعرض بجانب المعرّف. تحقق من توفر `uuidv7()` في إصدار PostgreSQL المثبّت قبل الاعتماد على دالة قاعدة البيانات.
- **بيانات مؤرخة:** عمود `valid_during daterange` و`recorded_at timestamptz` و`EXCLUDE USING gist` على (المفتاح الطبيعي، الفترة) لمنع التداخل. ممنوع `UPDATE` على أعمدة السعر والأجر والحد؛ أضف صفًا.
- **RLS:** كل جدول فيه `project_id` أو `org_unit_id` أو `confidentiality` له `ENABLE ROW LEVEL SECURITY` و`FORCE` وسياسة تقرأ `current_setting('app.user_id')` و`app.org_scope`. المتغيرات تُضبط في بداية كل معاملة (`SET LOCAL`) لا في الجلسة، حتى لا تتسرب عبر مجمع الاتصالات. اختبار معماري يعدّ الجداول بلا سياسة.
- **العزل:** كل معالج أمر يعلن مستواه. التقارير والإقفال `BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY`. صف `commitment` مقفل بـ`FOR UPDATE` لحماية الحدود من write skew.
- **سلسلة التجزئة:** `prev_hash bytea`, `row_hash bytea` على `audit_entry` و`journal_entry`، تُحسب في معاملة الإدراج نفسها بقفل استشاري على السلسلة (advisory lock) لتسلسل الكتابة.
- **الصادر والوارد:** جدول `outbox` بأعمدة `idempotency_key`, `schema_version`, `seq`, `depends_on`, `status` (`pending/sent/parked/dead`)، ومؤشر جزئي على `status = 'pending'`.
