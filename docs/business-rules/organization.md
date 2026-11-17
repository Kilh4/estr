# قواعد هيكل الشركة

المصدر: `docs/target-architecture.md` §17.2.1 (ثلاثة محاور لا شجرة واحدة)، و`docs/requirements-v2.md` (الهيكل اليوم مركز رئيسي ومشاريع فقط، ويقبل مستوى إقليميًا لاحقًا دون إعادة بناء)، وقواعد الهيئة BR-KSA-40 وBR-KSA-09/64 كما ظهرت في تجربة SDK. إستر 5.0 كان يعرف شجرة واحدة (الشركة ← الفرع ← المشروع) في `legacy/server/access.cjs`، والإدارات قائمة مرجعية لا وحدات؛ فهذه القواعد **سلوك جديد** في معظمها.

| المعرّف | القاعدة | التنفيذ | الاختبار | الحالة |
| --- | --- | --- | --- | --- |
| BR-ORG01 | ثلاثة محاور مستقلة: **قانوني** (الكيان الذي يصدر الفاتورة ويملك الدفاتر)، و**إداري** (المركز ← مديرية ← مشروع ← إدارة)، و**وظيفي** (وظيفة الإدارة: مشتريات، معدات...) | `database/migrations/tenant/0003_organization.sql`، `Domain/` | كل `OrganizationTests` | منفّذ |
| BR-ORG02 | المديرية تحت المركز فقط؛ المشروع تحت المركز أو مديرية؛ الإدارة تحت المركز أو مديرية أو مشروع؛ مركز رئيسي واحد هو الجذر | `OrgRules.EnsureCanSitUnder`، وقيود الجدول، و`database/invariants/tenant/organization.sql` | `OrganizationRulesTests.Refused_placements`، `OrganizationTests.Placement_rules…` | منفّذ |
| BR-ORG03 | الوحدة تعمل لكيانها القانوني إن كان لها، وإلا لكيان أقرب وحدة فوقها. المركز الرئيسي لا يُترك بلا كيان بعد تحديده، والشجرة تنبّه ما دام بلا كيان | `OrganizationCommands.SetLegalEntityAsync`، `NpgsqlOrganizationStore.TreeAsync` | `OrganizationTests.Units_act_for_the_nearest_legal_entity_up_the_tree` | منفّذ |
| BR-ORG04 | الوحدة تُنقل بكل ما تحتها، ويُسجَّل النقل في سجل لا يُحذف. هكذا تُضاف المديرية لاحقًا: تُنشأ ثم تُنقل المشاريع تحتها | `MoveUnitAsync`، جدول `org_unit_moves` | `A_directorate_added_later…` | منفّذ |
| BR-ORG05 | لا تُنقل الوحدة تحت نفسها ولا تحت فرعها. كل تغيير في الشجرة يأخذ قفل شجرة المنشأة، وجدول المسارات (closure) يطابق `parent_id` دائمًا ويتحقق منه `verify` | `LockTreeAsync`، `org_unit_paths`، `VerifyInvariantsAsync` | `Placement_rules…` (`move_cycle`)، `Concurrent_creates…`، `Verify_finds_a_closure_table…` | منفّذ |
| BR-ORG06 | تُغلق الوحدة فقط إذا لم يبق تحتها وحدة نشطة، ولا تُفتح تحت المغلقة وحدة، والمركز لا يُغلق | `CloseUnitAsync` | `A_unit_closes_only_when_empty…` | منفّذ |
| BR-ORG07 | للإدارة وظيفة واحدة من قائمة الوظائف، ولا وظيفة لغير الإدارة. الوظائف السبع مزروعة، وتوسيعها مع القوائم (الشريحة 12) | `OrgRules.Function`، جدول `org_functions` | `Only_departments_carry_a_function…` | منفّذ |
| BR-KSA-40 | الرقم الضريبي 15 رقمًا يبدأ بـ3 وينتهي بـ3 (أرقام لاتينية) | `LegalEntityRules.Create`، قيد الجدول | `Vat_number_follows_br_ksa_40` | منفّذ |
| BR-KSA-09/64 | الكيان المسجل في الضريبة يحتاج العنوان الوطني كاملًا: الشارع، رقم المبنى (4)، الرقم الإضافي (4)، الحي، المدينة، الرمز البريدي (5) | `LegalEntityRules.Create`، قيد الجدول | `A_vat_registered_entity_needs…` | منفّذ |

## من يغيّر الهيكل
القراءة لأي مستخدم مسجَّل. التغيير بصلاحية `organization.structure.manage` على الوحدة المعنية (الوحدة الأم عند الإنشاء، وطرفا النقل كلاهما)، وتسجيل الكيانات بصلاحية `organization.legal_entity.manage` على المنشأة كلها. انظر `access.md`.

## ما لم يُبنَ بعد
- تعديل اسم الوحدة أو رمزها، وتعطيل الكيان القانوني، وإعادة فتح وحدة مغلقة.
- السريان المؤرخ للانتماء (من أي تاريخ صار المشروع تحت المديرية): سجل النقل يحفظ الوقت، ولا تقرير «كما كان يوم كذا» بعد.
- المفاتيح الثلاثة على أمر الشراء (جهة الشراء والاستلام والدفع) تأتي مع المشتريات في المرحلة 3.
