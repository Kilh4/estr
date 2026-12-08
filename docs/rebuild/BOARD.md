# لوحة المهام

> يكتبها Claude وحده (والمشغّل الليلي يكتب بالنيابة عن القائد الحالي). القاعدة: `docs/engineering/model-routing.md`. الحالات: `todo` ← `spec-ready` ← `in-progress:<agent>/<model>` ← `done-awaiting-review` ← `cross-reviewed` ← `approved` ← `merged`، ومعها `blocked:<سبب>` و`awaiting-opus-review` و`عالقة` (فشلت 3 مرات).
> الترتيب هو ترتيب التنفيذ. الصعوبة: `hard` يأخذه Astra، و`normal` يأخذه Sol، إن قاد بديل.

## المهام

| المعرّف | المهمة | الفئة | الصعوبة | المنفّذ | النموذج | التفكير | الفرع | الحالة | آخر تحديث | الخطوة التالية |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| CI-WIN1 | اختبار `DeploymentRolesTests.An_outbox_cycle_where_every_tenant_failed_or_the_list_failed_is_not_alive` يفشل على ويندوز بوضع الخادم المشترك (CI `46814019279`): سبب إخفاق «shabeel» ليس `PostgresException`؛ وفي التشغيل `46814029464` فشل بدلًا منه `The_application_role_is_stored_as_a_scram_verifier_and_signs_in_with_the_password_only`. على الأرجح تداخل اختبارات متوازية على حالة دور التطبيق في الخادم المشترك. جد السبب الجذري؛ لا تُضعف التأكيد | أ2 | hard | Claude | Opus 5.5 | high | — | done | 2026-12-02 | CI أخضر على `f64915b` (التشغيلان `46817483035` و`46817474596`، ويندوز ✓) |
| NIGHT-REVIEW | مراجعة Opus لفرع `night/2026-12-02` في `.work/night-lead` (التزاما البديل `f0ebd4a` و`2b996bb` و`docs/rebuild/owner-review/`) ثم دمج السليم | أ1 | hard | Claude | Opus 5.5 | high | night/2026-12-02 | done | 2026-12-02 | f0ebd4a مرفوض، 2b996bb طلب تعديل (حالات غير مسندة)، الحزمة مقبولة مسودة؛ التفاصيل في STATE.md |
| DELEGATE-WORDING | `delegate.sh`: السطر 47 «Do not edit existing tests…» يجب أن يضيف «إلا ما تسمح به المواصفة صراحةً» (أوقف Astra في CAL-1) | ب | normal | Claude نهارًا | — | — | — | blocked:ملف محمي (.claude/) ليلًا | 2026-12-02 | تعديل سطر واحد بعد عودة المالك |
| CAL-0 | مواصفات المعايرة الثلاث (`.work/cal-1..3/SPEC.md`) والاختبارات المخفية لكل منها | أ1 | hard | Claude | Opus 5.5 | high | — | done | 2026-12-02 | المواصفات في `.work/cal-1..3/SPEC.md`، وطريقة الحكم في `.work/cal-0/EVAL.md`؛ الأساسان `cal/base-1` (`aa8de8d^`) و`cal/base-2` (`b3f2bb6^`) |
| CAL-1 | معايرة المال: نواة المال 5a+5b على `aa8de8d^` | أ2 | hard | Codex/agy | Astra xhigh، Sol high، Carbon high، Neon high، Hydrogen high | — | `ext/<agent>-<model>/cal-1` | blocked:حصص | 2026-12-03 | Sol وAstra ممتازان (144/147، صياغة فقط)؛ Gemini ينتظر شحن رصيد agy |
| CAL-2 | معايرة الواجهات والاختبارات: F6+F7 على `b3f2bb6^` | ب | normal | Codex/agy | كما سبق | — | `ext/<agent>-<model>/cal-2` | blocked:حصص | 2026-12-03 | لم يُشغَّل: حصة Codex نفدت 23:13؛ الاختبارات المخفية جاهزة (`.work/cal-0/CalibrationHiddenWorkflowTests.cs`) |
| CAL-3 | معايرة الاستخراج: أدلة 10 قواعد من legacy بملف:سطر | ج | normal | Codex/agy | كما سبق | — | `ext/<agent>-<model>/cal-3` | done | 2026-12-02 | الخمسة 10/10 بلا اختلاق؛ النتيجة في model-routing.md |
| CAL-4 | تقييم Opus لنتائج المعايرة وجدولها في `model-routing.md`، وتعديل البند 3 إن خالفته | أ1 | hard | Claude | Opus 5.5 | xhigh | — | in-progress:claude | 2026-12-02 | الجولة 1 مسجّلة في model-routing.md؛ يكتمل بعد إعادة CAL-1/CAL-2 |
| FIX-SQL1 | مصنّف SQL في أداة تجربة المزامنة يقبل أمرًا ثانيًا بعد `;` | ب | normal | أول متاح | — | — | — | merged | 2026-12-03 | موافقة Opus النهائية (وردية 02:03): كل مسارات الكتابة (`WriteAsync` و`WriteScalarAsync`) تمر بـ`Admit` ← `Classify` ← `OneStatement`، و`ReadAsync` يفحص قبل التشغيل؛ وCI أخضر حتى `909b12b`. في فرع الجلسة منذ `9121725` |
| P0-3 | OpenAPI والعملاء المولَّدون (TD-002) | ب | normal | Claude + Codex | Opus 5.5 / GPT-6.2 Sol | high | `ext/codex-gpt-6.2-sol/p0-3b` | merged | 2026-12-03 | الجزء 1 `0865ef3` (Opus)، الجزء 2 `fb02d63` (Sol، مراجعة Opus وإصلاح طبقة عند الدمج). FF-22 جديد |
| P0-4 | هيكل Angular الماشي + Playwright | ب | normal | Claude + Codex | Opus 5.5 / GPT-6.2 Sol | high | `ext/codex-gpt-6.2-sol/p0-4` | merged | 2026-12-03 | `d3e52fb`: Sol (أ) + Opus (ب والمراجعة). 7 passed على المكدّس الحقيقي |
| P0-5 | Capacitor Android (8.6.2، com.estr.erp، المحاكي estr_api36) | ب | hard | Claude | Opus 5.5 | — | — | blocked:ذاكرة الجهاز (تشغيل المحاكي) ورزمة التخزين الآمن | 2026-12-02 | أ وج ود منجزة؛ ب كود فقط `535218f` |
| P0-9 | تسجيل وكتابة الحالات الـ22 الناقصة | أ1 (القيم المتوقعة) | hard | Claude | Opus 5.5 | xhigh | — | done-awaiting-review | 2026-12-02 | `e079abf`: 54/55 (BR-AU02 بانتظار سيناريو HTTP)؛ يوقّع المحاسب الحالات الـ21 الجديدة |
| P0-10 | حزمة BR-REQ (24 فصلًا، 4 شرائح) | أ1 (القيم المتوقعة) | hard | Claude | Opus 5.5 | xhigh | — | done-awaiting-review | 2026-12-02 | 24/24 فصلًا؛ حزم المالك 1–4 في owner-review/ — بوابة بشرية: قرار المالك لكل فصل قبل البناء |
| P0-14 | مراجعة مستقلة لـAngular والجوال | أ1 | hard | Claude | Opus 5.5 | high | — | blocked:SEC-1 وMOB-1 (P0-14 لم يجتز) | 2026-12-03 | المراجعة وأحكامها في `docs/rebuild/review-P0-14.md` |
| SEC-1 | تبويب جديد بكوكي حي لا يدخل (403 identity.csrf): نقطة إصدار رمز CSRF للجلسة الحالية، واستعادة التبويب، واختبار تبويب مستقل (P0-14 #3) | أ1 | hard | Claude | Opus 5.5 | high | — | done | 2026-12-08 | رُفع مع `3ee9e57`: التكامل كاملًا 229/229 وPlaywright 8/8 (منها التبويب المستقل) بعد تصحيح API مزيّف في `decision.browser.mjs` |
| SEC-2 | ربط نوع الجلسة بنوع النقل، وعلم Secure إلزامي خارج التطوير (P0-14 #8 #9) | أ2 | hard | Codex + Claude | GPT-6.2 Astra high، Opus 5.5 | high | `ext/codex-gpt-6.2-astra/sec-2` | merged | 2026-12-08 | دُمج `9229fb1` بعد جولة Carbon الثانية (جاهز، 0 مانع)؛ N-1 وN-2 إلى AUDIT Identity |
| P1-B | `docs/engineering/defect-checklist-estr.md`: تصنيف D1–D300 وR1–R100 وT1–T26 (أمر المالك، المرحلة 1 ب) | ج (المسودة) + أ1 (الحكم) | hard | Codex + agy + Claude | Sol high، Neon high، Opus 5.5 | high | — | done | 2026-12-08 | 426 بندًا؛ 48 مشتبهًا: 6 مثبتة، 5 محتملة، 37 تُفحص في AUDIT |
| HEALTH-1 | `/health/ready` يفحص أن ترحيلات المنصة وكل مشترك مطبّقة لا `SELECT 1` فقط (D97 مثبت) | أ2 | normal | Codex | GPT-6.2 Astra | high | `ext/codex-gpt-6.2-astra/health-1` | blocked:ذاكرة الجهاز | 2026-12-08 | أوقف Claude Code تشغيل Astra (ذاكرة حرجة) وأوقف Opus العملية اليتيمة؛ الـworktree `wt/health-1--codex-gpt-6.2-astra` جزئي ولا يُعتمد. يُعاد التشغيل بطلب المالك وبذاكرة كافية |
| CI-MIN1 | خفض دقائق GitHub Actions بلا إضعاف فحص | أ1 | normal | Claude | Opus 5.5 | high | — | done | 2026-12-08 | رُفع مع `3ee9e57`؛ القياس من أول تشغيلات CI بعده (STATE.md) |
| DB-CUR1 | `database/current/`: التعريف الحالي لكل دالة وسياسة RLS، واختبار تكامل يفشل إن خالف ما تنتجه الترحيلات على قاعدة فارغة (المرحلة 1 ج) | ب | normal | Codex | GPT-6.2 Sol | high | `ext/codex-gpt-6.2-sol/db-cur1` | merged | 2026-12-08 | `f3f897c`؛ تحقق Opus وزرع فرق |
| P1C-CHECKS | فحوص المرحلة 1 (ج) الباقية: الساعة (FF-28)، وGET لا يغيّر الحالة (FF-29)، ورفض الصلاحية لغير المدير (FF-30)، و`rule-paths.md` وفحصه (FF-31) | ب | normal | Codex | GPT-6.2 Sol | high | `ext/codex-gpt-6.2-sol/p1c-checks` | in-progress:codex/gpt-6.2-sol | 2026-12-08 | المواصفة `.work/p1c-checks/SPEC.md`؛ يتحقق Opus من كل نتيجة وكل سطر في rule-paths |
| AUDIT-A1 | المرحلة 3: تدقيق Access ثم Workflow ثم Identity (الطريق الثاني وبنود الكتالوج) | أ1 | hard | Claude | Opus 5.5 | high | — | done | 2026-12-08 | `docs/rebuild/audit/{access,workflow,identity}.md`: لا خطأ مثبت؛ AC-1 محتمل مستقبلًا (TD-054)، وAC-2 سؤال للمالك |
| AUDIT-B | المرحلة 3: تدقيق Audit وOrganization وLists | ب | normal | Codex | GPT-6.2 Sol | high | `ext/codex-gpt-6.2-sol/audit-b` | spec-ready | 2026-12-08 | `.work/audit-b/SPEC.md`؛ بعد P1C-CHECKS (ذاكرة)، ثم تحقق Opus من كل سطر |
| MOB-1 | عنوان HTTPS لنسخة release من إعداد البناء، وفشل البناء بلا عنوان أو بعنوان HTTP (P0-14 #4) | ب | normal | Sol | GPT-6.2 Sol | high | — | spec-ready | 2026-12-08 | `.work/mob-1/SPEC.md`؛ يحتاج JDK 21 وذاكرة لـGradle |
| MOB-2 | WebViewClient يفرض الأصل الكامل ويرفض data:/blob: للمستندات (P0-14 #5) | أ2 | hard | Claude | Opus 5.5 | high | — | todo | 2026-12-03 | يُجرَّب على المحاكي |
| MOB-3 | فحص الجوال يؤكد سطر التدقيق وجلسة الجهاز؛ check-apk يتحقق من المورد المشار إليه وكامل سياسة debug (P0-14 #11 #12) | ب | normal | Sol | GPT-6.2 Sol | high | — | spec-ready | 2026-12-08 | `.work/mob-3/SPEC.md`؛ بعد دمج MOB-1 (الملف نفسه) |
| WEB-1 | الخروج الفاشل، وأجيال الجلسة للطلبات الجارية، وسجل التبويب التالف (P0-14 #6 #7 #10) | أ2 | hard | Claude | Opus 5.5 | high | — | done-awaiting-review | 2026-12-08 | `5aa6959` (Opus): #6 و#7 مع اختبارين مُحاكيين يفشلان قبل وينجحان بعد؛ #10 كان مصلحًا؛ ينتظر مراجعة Carbon (`.work/ask/web-1-review--agy-gemini-4-carbon.md`) |
| WEB-2 | تقوية اختبارات Playwright (تغيّر الجسم، DELETE، الظهور، التبويب المستقل، التركيز وحده) ولون theme-color من الرموز (P0-14 #13 #14 #16) | ب | normal | Sol | GPT-6.2 Sol | high | — | spec-ready | 2026-12-08 | `.work/web-2/SPEC.md`؛ بعد P1C-CHECKS (ذاكرة) |
| P0-6 | خادم الفرع (Compose الموقع) | ب | normal | — | — | — | — | blocked:ADR-branch-server-os مفتوح | 2026-12-02 | ينتظر المالك |
| P0-11 | وسوم QR 7–9 لزاتكا | — | — | — | — | — | — | blocked:SDK 3.4.8 من المالك | 2026-12-02 | ينتظر المالك |
| P0-12 | قراءة أونكس | — | — | — | — | — | — | blocked:ملفات من المالك | 2026-12-02 | ينتظر المالك |
| P0-13 | مراجعة المسرد | — | — | — | — | — | — | blocked:محاسب ومدير مشروع | 2026-12-02 | ينتظر المالك |

## حالة الحصص

| الجهة | الحالة | آخر تحقق |
| --- | --- | --- |
| Claude | available | 2026-12-08 |
| OpenAI (Codex) | available | 2026-12-08 |
| Google (agy) | available (عاد للتناوب بطلب المالك 2026-12-08؛ `ask.sh agy gemini-4-neon low` ← `pong`) | 2026-12-08 |
