# لوحة المهام

> يكتبها Claude وحده (والمشغّل الليلي يكتب بالنيابة عن القائد الحالي). القاعدة: `docs/engineering/model-routing.md`. الحالات: `todo` ← `spec-ready` ← `in-progress:<agent>/<model>` ← `done-awaiting-review` ← `cross-reviewed` ← `approved` ← `merged`، ومعها `blocked:<سبب>` و`awaiting-opus-review` و`عالقة` (فشلت 3 مرات).
> الترتيب هو ترتيب التنفيذ. الصعوبة: `hard` يأخذه Astra، و`normal` يأخذه Sol، إن قاد بديل.

## المهام

| المعرّف | المهمة | الفئة | الصعوبة | المنفّذ | النموذج | التفكير | الفرع | الحالة | آخر تحديث | الخطوة التالية |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| CI-WIN1 | اختبار `DeploymentRolesTests.An_outbox_cycle_where_every_tenant_failed_or_the_list_failed_is_not_alive` يفشل على ويندوز بوضع الخادم المشترك (CI `46814019279`): سبب إخفاق «shabeel» ليس `PostgresException`؛ وفي التشغيل `46814029464` فشل بدلًا منه `The_application_role_is_stored_as_a_scram_verifier_and_signs_in_with_the_password_only`. على الأرجح تداخل اختبارات متوازية على حالة دور التطبيق في الخادم المشترك. جد السبب الجذري؛ لا تُضعف التأكيد | أ2 | hard | Claude | Opus 5.5 | high | — | done-awaiting-review | 2026-12-02 | السبب: إعادة تعيين المقبس على ويندوز قبل قراءة `28P01`؛ أُصلح الاختباران دون إضعاف؛ ينتظر CI ويندوز بعد الرفع |
| CAL-0 | مواصفات المعايرة الثلاث (`.work/cal-1..3/SPEC.md`) والاختبارات المخفية لكل منها | أ1 | hard | Claude | Opus 5.5 | high | — | done | 2026-12-02 | المواصفات في `.work/cal-1..3/SPEC.md`، وطريقة الحكم في `.work/cal-0/EVAL.md`؛ الأساسان `cal/base-1` (`aa8de8d^`) و`cal/base-2` (`b3f2bb6^`) |
| CAL-1 | معايرة المال: نواة المال 5a+5b على `aa8de8d^` | أ2 | hard | Codex/agy | Astra xhigh، Sol high، Carbon high، Neon high، Hydrogen high | — | `ext/<agent>-<model>/cal-1` | in-progress:driver | 2026-12-02 | `.work/cal-0/run-all.sh` (نموذج واحد يكتب بكل مرة)؛ السجل `.work/cal-0/run-all.log` |
| CAL-2 | معايرة الواجهات والاختبارات: F6+F7 على `b3f2bb6^` | ب | normal | Codex/agy | كما سبق | — | `ext/<agent>-<model>/cal-2` | in-progress:driver | 2026-12-02 | بعد CAL-1 في نفس المشغّل |
| CAL-3 | معايرة الاستخراج: أدلة 10 قواعد من legacy بملف:سطر | ج | normal | Codex/agy | كما سبق | — | `ext/<agent>-<model>/cal-3` | in-progress:driver | 2026-12-02 | `ask.sh` بجانب CAL-1، قراءة فقط |
| CAL-4 | تقييم Opus لنتائج المعايرة وجدولها في `model-routing.md`، وتعديل البند 3 إن خالفته | أ1 | hard | Claude | Opus 5.5 | xhigh | — | todo | 2026-12-02 | بعد CAL-1..3 |
| FIX-SQL1 | مصنّف SQL في أداة تجربة المزامنة يقبل أمرًا ثانيًا بعد `;` | ب | normal | أول متاح | — | — | — | done-awaiting-review | 2026-12-02 | أُصلح (Claude ليلًا): `OneStatement`؛ 9 اختبارات جديدة كانت تفشل ثم نجحت، وSyncSpike كاملًا 58/58 |
| P0-3 | OpenAPI والعملاء المولَّدون (TD-002) | ب | normal | أول متاح | — | — | — | todo | 2026-12-02 | انظر MASTER-PLAN §P0-3 |
| P0-4 | هيكل Angular الماشي + Playwright | ب | normal | أول متاح | — | — | — | todo | 2026-12-02 | بعد P0-3 |
| P0-5 | Capacitor Android (8.6.2، com.estr.erp، المحاكي estr_api36) | ب | hard | أول متاح | — | — | — | todo | 2026-12-02 | بعد P0-4 |
| P0-9 | تسجيل وكتابة الحالات الـ22 الناقصة | أ1 (القيم المتوقعة) | hard | Claude | Opus 5.5 | xhigh | — | todo | 2026-12-02 | بعد P0-8 (تمّت) |
| P0-10 | حزمة BR-REQ (24 فصلًا، 4 شرائح) | أ1 (القيم المتوقعة) | hard | Claude | Opus 5.5 | xhigh | — | todo | 2026-12-02 | تُعرض على المالك قبل البناء |
| P0-14 | مراجعة مستقلة لـAngular والجوال | أ1 | hard | Claude | Opus 5.5 | high | — | todo | 2026-12-02 | بعد P0-3..P0-5 |
| P0-6 | خادم الفرع (Compose الموقع) | ب | normal | — | — | — | — | blocked:ADR-branch-server-os مفتوح | 2026-12-02 | ينتظر المالك |
| P0-11 | وسوم QR 7–9 لزاتكا | — | — | — | — | — | — | blocked:SDK 3.4.8 من المالك | 2026-12-02 | ينتظر المالك |
| P0-12 | قراءة أونكس | — | — | — | — | — | — | blocked:ملفات من المالك | 2026-12-02 | ينتظر المالك |
| P0-13 | مراجعة المسرد | — | — | — | — | — | — | blocked:محاسب ومدير مشروع | 2026-12-02 | ينتظر المالك |

## حالة الحصص

| الجهة | الحالة | آخر تحقق |
| --- | --- | --- |
| Claude | available | 2026-12-02 |
| OpenAI (Codex) | available | 2026-12-02 |
| Google (agy) | available | 2026-12-02 |
