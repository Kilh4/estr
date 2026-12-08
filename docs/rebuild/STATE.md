# حالة إعادة البناء

> يحدّثه الوكيل في نهاية كل شريحة. لا تُكتب «نجح» إلا مع الأمر ونتيجته الفعلية.

**المرحلة:** 1 — نواة المنصة، بدأت بأمر المالك (2026-11-17) قبل اكتمال بوابة المرحلة 0؛ ما بقي من المرحلة 0 يُكمل بالتوازي (انظر أدناه).
**آخر شريحة منجزة:** 15 — الإرجاع للاستيضاح والرد والاعتماد الجزئي؛ بها يكتمل محرك الاعتماد بدفعاته الثلاث (عدا قرارات المالك المفتوحة). **التالية:** 16 — محرك الشاشات وقواعد الحقول (fieldRules).
**آخر خط أساس (2026-11-17، جهاز التطوير ويندوز 11، .NET SDK 10.0.404، PostgreSQL 18.7):**
البناء نظيف (27 مشروعًا) · الوحدة 103/103 (منها 7 لتجربة ZATCA) · دوال اللياقة 32/32 · التكامل 99/99 · الحالات الذهبية 0/5 تنجح (4 «لم يُبنَ»، 1 «بحاجة لمثال») · `verify` على `estr_dev` نظيف بعد `0010` · الدخان من برنامج ويندوز ناجح حتى الشريحة 10، **ولم يُشغَّل للشرائح 11 إلى 15** (خادم المالك يعمل على المنفذ 5080) — 2026-11-18.

## دمج GitHub (2026-11-24)

- المستودع البعيد صار `https://github.com/Kilh4/estr`. قبل اليوم كانت هذه النسخة بلا remote (TD-007).
- كان على GitHub بداية ثانية مستقلة للمرحلة 0 (جلسة سحابية على لينكس بلا NuGet، ثم جلسة على ويندوز فيها Docker 29.9.3 بمحرك لينكس). المالك اختار الدمج. **هذه النسخة هي الأصل**، وتاريخ GitHub مدموج بـ`-s ours`، ونسخته كما كانت محفوظة في الفرع `archive/github-phase0`.
- أُخذ منها: `tools/legacy-inventory/` و`docs/rebuild/legacy-inventory.*` و`docs/rebuild/catalog-tiers.*` و`docs/rebuild/catalog-unnamed-fields.csv` و`tools/spikes/isolation/`، وفكرة CI على لينكس مع PostgreSQL.
- لم يُؤخذ منها (مكرر أو أضعف هنا): وحدة Ping، والـharness اليدوي بدل xUnit، وملفات اختبارات المعمارية.
- مؤجَّل لالتزام منفصل: نواة المال من نسخة GitHub (حد 4 خانات، `Quantity`، حد سعر الوحدة 6 خانات) — انظر TD في سجل الدين.
- تعديلات Codex غير المحفوظة حُفظت في الالتزام `dd3b128` كما هي، ولم تُراجَع بعد مراجعةً مستقلة.
- البيئة السحابية التي دمجت لا تصل إلى NuGet، فلم يُبنَ .NET فيها. أول نتيجة بعد الدمج من CI على GitHub، التشغيل #8 للالتزام `6eda18d` على الفرع `merge/local-into-github` (https://github.com/Kilh4/estr/actions/runs/45448520217):

| المهمة | الأمر | النتيجة الفعلية |
| --- | --- | --- |
| linux (ubuntu-24.04، postgres:18) | `dotnet build Estr.sln -warnaserror -p:EnableWindowsTargeting=true` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| linux | `dotnet test --no-build --project tests/Estr.UnitTests` | `total: 103 failed: 0 succeeded: 103` |
| linux | `dotnet test --no-build --project tests/Estr.ArchitectureTests` | `total: 34 failed: 0 succeeded: 34` (32 سابقة + FF-18 الجديدة) |
| linux | `dotnet test --no-build --project tests/Estr.IntegrationTests` | `total: 105 failed: 0 succeeded: 105` |
| linux | `dotnet test --no-build --project tests/Estr.GoldenTests` | `total: 6 failed: 5 succeeded: 1` (متوقع: الشرائح لم تُبنَ) |
| windows (windows-latest، PostgreSQL 18 عبر choco) | `dotnet build Estr.sln -warnaserror` (يشمل WPF والخطوط المضمّنة وTokens.xaml) | `0 Warning(s) 0 Error(s)` |
| windows | الوحدة / اللياقة / التكامل | `103/103` · `34/34` · `105/105` |
| web | `npm ci` ثم `npm run lint` ثم `npm test` ثم `npm run build` | الفحص نظيف · `pass 3 fail 0` · `main 131.93 kB, styles 11.56 kB` |
| contracts | `node tools/design-tokens/build.mjs --check` · `python tools/screens/verify.py` · `python tools/reference-calcs/verify_cases.py` | `generated files are current` · `OK workflow.decision` · `match 4, mismatch 0, needs_example 1` |

  **لم يُختبر:** تشغيل برنامج ويندوز بعد تغيير الخطوط والألوان (البناء نجح، والنافذة لم تُفتح)، والدخان من برنامج ويندوز للشرائح 11 إلى 15.
- ملاحظة مفتوحة: عند تشغيل الخادم على جهاز المالك صباح 2026-11-24 كتب `AuditIntegrityWorker`: `Audit integrity FAILED for tenant shabeel: 1 finding(s)`. لم يُحقَّق فيها بعد.

### الخطوة 1 على جهاز المالك (2026-11-24، ويندوز 11، .NET SDK 10.0.404، PostgreSQL 18)

| الأمر | النتيجة الفعلية |
| --- | --- |
| `dotnet build Estr.sln -warnaserror` | `Build succeeded. 0 Warning(s) 0 Error(s)` |
| `dotnet test --no-build --project tests/Estr.UnitTests` | `total: 103 failed: 0 succeeded: 103` |
| `dotnet test --no-build --project tests/Estr.ArchitectureTests` | `total: 34 failed: 0 succeeded: 34` |
| `dotnet test --no-build --project tests/Estr.IntegrationTests` (قبل الإصلاح) | `total: 105 failed: 1 succeeded: 104`: `AuditTests.A_check_on_request_verifies_the_chain_and_is_itself_recorded` عند `ok` |
| `dotnet test --no-build --project tests/Estr.GoldenTests` | `total: 6 failed: 5 succeeded: 1` (لم يُبنَ) |

- السبب: متغيرا المستخدم `Estr__Audit__AnchorDirectory` و`Estr__Audit__AnchorKeyFile` على الجهاز تسربا إلى خادم الاختبار، فاشتغل التثبيت. ملاحظة الفحص: `anchor/key: the anchor key file cannot be read: DirectoryNotFoundException`. وبحذف المتغيرين للعملية وحدها: `total: 1 failed: 0 succeeded: 1`.
- الإصلاح في الاختبارات فقط: `DatabaseFixture.ConfigureHermetic` تستعمله المصانع الخمسة، ويضبط إعدادات التثبيت فارغة ما لم يطلبها الاختبار. لم يُغيَّر كود الإنتاج، ولم يُضعَف أي تأكيد.
- بعد الإصلاح، والمتغيران ما زالا مضبوطين، أعاد المراجع المستقل التشغيل: البناء `0 Warning(s) 0 Error(s)` · التكامل `total: 105 failed: 0 succeeded: 105` · الوحدة `103/103` · اللياقة `34/34` · الذهبية `total: 6 failed: 5 succeeded: 1` (لم يُبنَ). الحكم: موافقة.
- الخطوة 2 (وكيل Ruflo، وتحقق القائد من الصورة): `dotnet run --project src/Hosts/Estr.Api` ← `Now listening on: http://localhost:5080`، ثم `dotnet run --project src/Clients/Estr.Desktop` ← نافذة «فحص الاتصال بالخادم»، والدخول بـ`admin` يعرض «مرحبًا مدير النظام» وشجرة HQ. الخطوط من خطوط إستر المضمّنة لا Segoe UI، والأزرار بلون الكوبالت، والخلفية فاتحة، والاتجاه من اليمين لليسار. الخطوط الـ11 موجودة في `Estr.Desktop.g.resources`. **لم تطابق الهوية بعد:** رؤوس التبويب بنمط WPF الافتراضي، ولا شعار، ولا الهيكل المصمم (موثق في `identity.md` تحت «ما بقي»).
- الخطوة 3 (قيد التحقيق عند إعادة تشغيل الجهاز): `GET /v1/audit/integrity/checks` ← آخر فحصين (17:53Z و05:52Z) `ok:false`، `anchoring:true`، `anchorsChecked:0`، وملاحظة واحدة `anchor/key: the anchor key file cannot be read: DirectoryNotFoundException`. السلسلة بلا ملاحظات (29 سطرًا، الرأس 29). المجلد `%LOCALAPPDATA%\Estr` غير موجود. لم يُعرف بعد: هل كُتبت أختام سابقًا ثم حُذفت؟ لا يُنشأ مفتاح جديد قبل قرار المالك.
- الخطوة 3، النتيجة (وكيل Ruflo باحث، وتحقق القائد بنفسه): المفتاح والأختام **لم تُحذف**. أنشأها `db-setup` في 2026-11-17 من داخل تطبيق Claude Desktop (حزمة MSIX)، فحوّل ويندوز الكتابة إلى `%LOCALAPPDATA%\Packages\AnthropicPBC.Claude_fnn82j28hfe8t\LocalCache\Local\Estr`. فيه `audit-anchor-key.pem` و`.pub.pem` وختما shabeel عند السطرين 21 و26. أي عملية عادية (الخادم) تبحث في `%LOCALAPPDATA%\Estr` فلا تجده، ومن هنا `DirectoryNotFoundException`. `artifacts/logs/db-setup.log` في 2026-11-18: `verify: ok (migrations, RLS, audit chains, invariants, anchors)`. السلسلة بلا ملاحظات حتى الرأس 35. لم يُشغَّل `verify` مع الأختام اليوم (لا كلمة مرور postgres لدى الوكيل). قرار المالك: نسخ المجلد إلى المسار الحقيقي.
- الخطوة 3، المعالجة (وكيل Ruflo `step3-remediator`): `Copy-Item -Recurse` من مجلد الحزمة إلى `C:\Users\bdalm\AppData\Local\Estr`، وبصمات SHA-256 للملفات الأربعة متطابقة، والأصل لم يُمس. بعد إعادة تشغيل الخادم، `POST v1/audit/integrity/checks` ← `ok:true, anchoring:true, anchorsChecked:3, findings:[]`. فحص العامل عند الإقلاع راجع الختمين 21 و26، ثم كتب ختمًا جديدًا عند السطر 35. `Estr.Migrator verify --anchors … --anchor-key …pub.pem` ← `exit 1`: `FAIL migration t_shabeel:0011_workflow_zero_amount.sql: not applied`، ولا ملاحظة على الأختام أو السلسلة. الترحيل 0011 من التزام Codex `dd3b128` الذي لم يُراجع بعد (الخطوة 6)، فلا يُطبَّق على `estr_dev` قبل مراجعته.
- الخطوة 3، المراجعة المستقلة (`step3-reviewer`، لم يحقق ولم يعالج): **موافقة**. أعاد التحقق بنفسه:
  - البصمات متطابقة، والمصدر 4 ملفات والمجلد الحقيقي 5.
  - الأختام 21 و26 و35 كلها بالمفتاح `cfaec1df6692ded0`.
  - `POST v1/audit/integrity/checks` ← `ok:true, linesChecked:40, anchorsChecked:3, findings:[]`.
  - تحذيران:
    1. السطور 27 إلى 35 لم يكن لها ختم خارجي قبل الختم 35. لو أُعيدت كتابتها باتساق بصلاحية مدير القاعدة لما كُشفت، والختم 35 يثبّت حالتها الحالية. لا دليل على تلاعب.
    2. سبب تحويل MSIX مدعوم بقوة لكنه غير مثبت مباشرة. القاعدة: لا يُشغَّل `db-setup` من داخل تطبيق Claude Desktop.
  - ملاحظات: نسخة ثانية من المفتاح الخاص في مجلد الحزمة (يقرر المالك حذفها)؛ الأختام على الجهاز نفسه مقبولة للتطوير فقط (ADR-020)؛ في `dd3b128` ملف `.pyc` محفوظ بالخطأ.
- الخطوة 4، Testcontainers (بموافقة المالك 2026-11-24؛ الكاتب `step4-testcontainers`، والمراجع `step4-reviewer` لم يكتب الكود):
  - الحزمة: `Testcontainers.PostgreSql 4.17.0` للاختبار فقط، في `Estr.Testing`، ولا يشير إليها أي مشروع إنتاجي. **سبب الإضافة:** كل تشغيل لاختبارات التكامل يرفع حاوية `postgres:18` جديدة (منفذ وكلمة مرور عشوائيان، وتُحذف في النهاية، وRyuk احتياطًا)، فتعمل الاختبارات على PostgreSQL حقيقي دون الاعتماد على خادم المطوّر المحلي (قاعدة المالك).
  - الوضع الخارجي فقط بـ`ESTR_TEST_PG_EXTERNAL=1`، وهو لمهمة ويندوز في CI التي لا تشغّل حاويات لينكس.
  - `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)`.
  - `dotnet test --project tests/Estr.IntegrationTests --output Detailed` ← `[estr-tests] PostgreSQL mode: container; server_version 18.7 (Debian 18.7-1.pgdg13+5)` · `total: 106 failed: 0 succeeded: 106` (105 سابقة + `DatabaseModeTests`). بعده `docker ps -a` فارغ.
  - الوضع الخارجي على الخادم المحلي ← `mode: external` · `106/106`.
  - الوحدة `103/103` · اللياقة `34/34` · الذهبية `total: 6 failed: 5 succeeded: 1` (لم يُبنَ).
  - Docker مطفأ فعلًا (`DockerCli.exe -Shutdown`) ← `total: 106 failed: 106`، و`grep -c "Start Docker Desktop"` = 106، فلا رجوع صامت. أُعيد تشغيل Docker ← `Hello from Docker!`.
  - المراجعة الأولى طلبت تعديلين: الرسالة لم تظهر لأن `Build()` كان خارج `try`، وسطر الوضع لم يظهر في CI. أُصلحا وأُعيد فحصهما، والحكم: موافقة.
  - **لم يُختبر:** CI على GitHub بهذا التغيير.
- الخطوة 5، قرارات المالك (2026-11-24): محلل حقيقي لـ`default(Money)` بحزمة البناء؛ `ToAmountText` صارمة؛ ترحيل جديد الآن لأعمدة الاعتمادات إلى `numeric(19,4)` مع عمود للعملة؛ الحالات الذهبية BR-MNY01..04 يوقّعها المحاسب. الخطة: `step5-architect`.
- الخطوة 5a+5b (الكاتب `step5ab-kernel`، والمراجع `step5ab-reviewer`):
  - **الحزمة:** `Microsoft.CodeAnalysis.CSharp 4.14.0` وقت البناء والاختبار فقط، ولا تُشحن مع البرنامج. **سبب الإضافة:** محلل `eng/Estr.Analyzers` (ESTR0001: لا `default(Money)`). النسخة 4.14.0 ليست أحدث من مترجم SDK 10.0.404 (Roslyn 5.9.0-1.26529)، وهذا شرط للمحلل. جاءت معها تلقائيًا `Microsoft.CodeAnalysis.Analyzers 3.11.0` من العائلة نفسها.
  - **إثبات أن المحلل يعمل:** سطر مخالف ← `error ESTR0001: default of type Money produces null…` و`Build FAILED`؛ حُذف السطر فعاد البناء ← `0 Warning(s) 0 Error(s)`. أعاد المراجع الإثبات بنفسه.
  - **المراجعة:** طلب المراجع تعديلات، أهمها F1: الاعتمادات كانت تقبل 16 خانة صحيحة و`Money` يقبل 15، فتتعطل قائمة المسارات. صار الحد 15 مع اختبارات للحدين. وF3: `Money.Parse` يرفض النص ذا الخانات الزائدة قبل التحويل. بعد الإصلاح أعاد المراجع الفحص، والحكم: **موافقة**.
  - **النتائج بعد الإصلاح:** `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)` · الوحدة `total: 147 failed: 0` · اللياقة `total: 60 failed: 0` · التكامل `total: 106 failed: 0` (حاوية) · الذهبية `total: 10 failed: 9 succeeded: 1` · `verify_cases.py` ← `match: 8, mismatch: 0, needs_example: 1, no_reference: 1`.
  - **الحالات الذهبية BR-MNY01..04:** قيمها من `estr_ref.py`، و`approved_by` بانتظار توقيع المحاسب. تفشل في `GoldenTests` بـ«لم يُبنَ بعد» لأنه لا مشغّل للنواة، فلا يفحصها الآن إلا `verify_cases.py`.
- الخطوة 5c+5d (الكاتب `step5cd-workflow`، والمراجع `step5cd-reviewer` لم يكتب الكود؛ الحكم **موافقة**):
  - **ما أعاد المراجع تشغيله:** `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)` · الوحدة `total: 152 failed: 0` · اللياقة `total: 60 failed: 0` · التكامل `total: 118 failed: 0` · الذهبية `total: 10 failed: 9 succeeded: 1` · `tools/screens/verify.py` ← `OK workflow.decision` · الويب `pass 3 fail 0` والبناء اكتمل.
  - **دوال الحراسة في 0012:** قارنها المراجع سطرًا بسطر مع 0008 و0010، فلم يُفقد شرط، والفرق الوحيد إضافة `currency`. الـtrigger مطابق لـ0011.
  - **مواضع تغيّرت من كود Codex:** 3 أسطر حذفها التغيير ترجع إلى `dd3b128`، وكلها تغيير نوع فقط.
  - **تحذيرات للمتابعة:**
    1. عملة الخطوة تُؤخذ من الحد الأدنى وحده.
    2. صف بأكثر من خانتين كُتب خارج الـAPI يُسقط القوائم؛ يُقترح invariant.
    3. رسالة `currency_mismatch` تظهر أيضًا حين لا يوجد الصف أصلًا.
    4. ESTR0001 يخطئ في الوسيط المحذوف لـ`Money? x = null`؛ يُصلح المحلل وتُزال الدوال البديلة لاحقًا.
  - **تنبيه:** `ALTER TYPE` يعيد كتابة الجدول بقفل حصري، وهذا مقبول لأن الجداول صغيرة اليوم.
  - الترحيل `0012_workflow_money_scale4.sql`: أعمدة المبالغ `numeric(19,4)`، وعمود `currency char(3)` لكل صف، والصفوف الموجودة تأخذ «SAR».
  - مبالغ الاعتمادات `Money`، والتوقيت `DateTimeOffset`، والأوقات على السلك `+00:00` بدل `Z`.
  - حسب الكاتب: البناء `0 Warning(s) 0 Error(s)` · الوحدة 152 · اللياقة 60 · التكامل 118 · الذهبية 1/10 · الويب سليم.
- الخطوة 6، مراجعة مستقلة لالتزام Codex `dd3b128` (الوكيل `step6-codex-reviewer`). الحكم العام: **موافقة بشروط**.
  - **الحكم لكل محور:** الترحيلات ✓ · الأمان ✓ · محرك الشاشات ✓ بملاحظات · قواعد العمل: تعديل توثيقي · النظافة: تعديل صغير.
  - **الأوامر:** `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)` · التكامل ← `total: 118 failed: 0`.
  - **تجربة على نسخة:** حاوية مؤقتة بحالة `estr_dev` (0001–0010 الأصلي، وصفوف مقررة وجزئية ومرجعة وصفرية) طُبّق عليها 0011 ثم 0012، وخرج كلاهما بـ`exit 0`. القيم حُفظت (100.10 ← 100.1000)، والعملة SAR، والـtriggers كلها مفعّلة.
  - **ملف `.pyc`:** حُذف سابقًا في `f8f3efd`، فلا إجراء.
  - **الإصلاحات المطلوبة:**
    - F1: توثيق مجلد `migration-repairs/` في ADR.
    - F2: قاعدة BR-WF17 للاعتماد الكامل بمبلغ صفري، مع حالة ذهبية.
    - F3: نقل فحص `revision_reason_required` إلى مكانه الصحيح، مع اختبار له.
    - F4: سطر سبب وترخيص لحزم Angular وPlaywright.
    - F5: إزالة `InternalsVisibleTo Estr.Desktop.UiTests` الذي يشير إلى مشروع غير موجود.
    - F6: عرض العملة من الصف بدل «ر.س.» الثابتة.
    - F7: نقل فلترة صندوق الوارد إلى SQL.
    - F8: تحديث مهارة محرك الشاشات، وإضافة الويب إلى CI.
  - **قرار المالك (2026-11-25):** تُصلح F1–F8 كلها قبل طلب الدمج. وفي W2: الطلب بلا مبلغ يمر بكل خطوات المسار (BR-WF17).
  - **الإصلاحات:** نفّذها وكيلا Ruflo بالتوازي، `step6-fix-workflow` (F2 F3 F6 F7) و`step6-fix-governance` (F1 F4 F5 F8). وراجعها `step6-fix-reviewer` الذي لم يكتب أيًّا منها، والحكم **موافقة**.
    - تأكيدات اختبارات تغيّرت (2، كلاهما بقرار المالك): المبلغ «0» و«0.00» من `pending|skipped` إلى `pending|waiting` (W2)؛ واختبار `no_change` صار يرسل سببًا (F3).
    - مهمة الويب في CI كانت موجودة أصلًا (`ci.yml:58-74`).
    - أُصلح ما نبّه إليه المراجع في ADR-021 من أرقام أسطر خاطئة.
  - **ما أعاد المراجع تشغيله:** `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)` · الوحدة `total: 155 failed: 0` · اللياقة `total: 60 failed: 0` · التكامل `total: 123 failed: 0` (حاوية) · الذهبية `total: 11 failed: 10 succeeded: 1` (لم يُبنَ) · `verify_cases.py` ← `match: 9, mismatch: 0` · `screens/verify.py` ← `OK` · الويب ← `pass 3 fail 0`، والبناء اكتمل.
  - **متابعة:**
    - حذف المُنشئ الداخلي غير المستعمل `MainViewModel.cs:214`.
    - إضافة حزم NuGet إلى `dependencies.md`.
    - BR-WF17 يسري على كل أنواع المستندات؛ تُضاف قاعدة تمنع إرسال صفر لمستند مسعّر.
    - حالة رفض في الحالة الذهبية لـBR-WF17.
    - Playwright لم يُشغَّل.
  - **تطبيق 0011 و0012 على `estr_dev`:** موصى به بعد إيقاف الخادم وأخذ نسخة احتياطية بـ`pg_dump`، ثم `.\eng\dev.ps1 db-setup` من PowerShell عادي.
- الخطوة 7: `git push origin merge/local-into-github` ← `13ba235..b3f2bb6`. فُتح طلب الدمج https://github.com/Kilh4/estr/pull/2 ولم يُدمج. ثُبّت `gh` 2.105.0 بموافقة المالك (`winget install GitHub.cli` ← `Successfully installed`).
  - CI على GitHub، التشغيل `45504733660` للالتزام `b3f2bb6`: الوظائف الأربع `success`.
    - **linux:** البناء `0 Warning(s) 0 Error(s)` · الوحدة `total: 155 failed: 0` · اللياقة `total: 60 failed: 0` · `PostgreSQL mode: container; server_version 18.7` · التكامل `total: 123 failed: 0` · الذهبية `total: 11 failed: 10` (لم يُبنَ).
    - **windows:** البناء `0 Warning(s) 0 Error(s)` · الوحدة 155 · اللياقة 60 · `PostgreSQL mode: external; server_version 18.7` · التكامل `total: 123 failed: 0`.
    - **web:** `Application bundle generation complete`.
    - **contracts:** `generated files are current` · `match: 9, mismatch: 0`.
### بعد فتح PR #2 (2026-11-25) — اكتمل وحُفظ
- **ff-hardening بعد استئنافه** (`review-ff-contracts`: ثلاث جولات، والحكم الأخير **موافقة**):
  - **ESTR0002:** لا عشري ثنائي، ولا `dynamic`، ولا `System.Numerics` العشرية، ويُحلَّل الكود المولَّد أيضًا.
  - **منع الإسكات:** ممنوع كليًا ومفحوص (pragma، وNoWarn عبر خاصية، وRunAnalyzers، وAnalyzer Remove، ووسم «مولَّد»، وCI).
  - **`Estr.Contracts.Abstractions`:** مشروع جديد فيه `IUnitOfWork`. العقود تعتمد على Kernel وAbstractions فقط.
  - **طبقة النطاق:** قائمة مسموح (BCL وKernel ونطاق الوحدة نفسها)، وقائمة منع تشمل `System.IO` كاملًا والشبكة والبيانات والعمليات والإعدادات. ولا P/Invoke في النطاق والعقود والنواة (فحص Cecil).
  - **`PasswordRules`:** صارت تستلم `CommonPasswords` كبيانات، والقراءة في البنية التحتية. السلوك مطابق.
  - **`IntegrityInterval`:** من دقيقة إلى 168 ساعة، ويرفض ما سواه عند التشغيل برسالة عربية.
  - **سجل تصنيف المشاريع:** في جدول واحد، مع اختبارات ذاتية لكل قاعدة، و`Mono.Cecil 0.11.3` مثبَّت.
- **الأسرار** (`review-tests-secrets`، **موافقة نهائية**): 17 اختبار `node --test`، و5 اختبارات للفاحص المستقل، والقائمة المسموحة 24 قيمة مأخوذة من التسجيلات.
- **أدوات ثُبّتت بموافقة المالك:**
  - `winget install EclipseAdoptium.Temurin.21.JDK` ← `openjdk version "21.0.13.1"`.
  - `EclipseAdoptium.Temurin.11.JDK` ← `"11.0.33"`.
  - `JAVA_HOME` للمستخدم ← JDK 21.
  - Playwright `chromium-1255`.
  - أدوات أندرويد لم تُثبَّت بعد، لأنها تنتظر نسخة Capacitor وتفعيل Windows Hypervisor Platform.
- **تشغيل القائد على الشجرة النهائية** (`--artifacts-path artifacts/build-final`):
  - `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)`.
  - الوحدة `total: 209 failed: 0` · المعمارية `total: 319 failed: 0`.
  - التكامل `PostgreSQL mode: container; server_version 18.7` · `total: 131 failed: 0`.
  - الذهبية `total: 11 failed: 10` (لم يُبنَ).
  - `verify.py` ← `OK` · `verify_legacy.py` ← `978 files, 0 failures` · `verify_cases.py` ← `match: 9, mismatch: 0`.
  - tokens ← `current`.
  - `redact.test.cjs` ← `pass 17 fail 0` · `scrub --check` ← `changed 0` · `test_scan_recorded.py` ← `Ran 5 tests OK` · `scan_recorded.py` ← `0 findings`.
  - web ← `pass 3 fail 0`.

- **CI لـ`530fc5e`**، التشغيل `45585145992`: contracts وwindows وweb وlinux كلها `success`.

### إكمال بوابة المرحلة 0 (أمر المالك 2026-11-25)
- **قرارات المالك:**
  - حزم الويب والجوال: مولّد OpenAPI لـTS وC#، وCapacitor مع التخزين الآمن، و`@axe-core/playwright`.
  - `applicationId` = `com.estr.erp`.
  - خادم الفرع: «الأقوى والأذكى والأكثر ميزات». فُسِّر بـ**Linux Ubuntu LTS + Docker Engine** لأنه الأقوى للخوادم، ويُكتب في ADR-branch-server-os.
  - المحاكي الآن.
- **Windows Hypervisor Platform:** `Enable-WindowsOptionalFeature -FeatureName HypervisorPlatform` بصلاحية المسؤول ← `RestartNeeded: True`. ينتظر إعادة تشغيل الجهاز.
- **الموجة 1 تعمل:**
  - P0-2: Worker وCompose.
  - P0-7: تجربة المزامنة وADR.
  - P0-8: حالات ذهبية لـ33 قاعدة.
  - P0-1: Android SDK.
- **P0-1، أدوات أندرويد** (`p0-1-android-sdk`، على Sonnet؛ والنموذج صار Opus بعد سؤال المالك):
  - **Capacitor:** النسخة المستقرة 8.6.2، تتطلب minSdk 24 وcompileSdk 36 وtargetSdk 36، وAGP 8.13.0 وGradle 8.14.3، وJDK 21.
  - **Command-line tools:** `commandlinetools-win-15859902_latest.zip`. بصمة SHA-256 المنشورة تطابق المحسوبة: `90ae805d…fb04a`.
  - **`sdkmanager --list_installed`:** `build-tools;36.1.0` · `emulator 37.3.10` · `platform-tools 37.0.3` · `platforms;android-36` · `system-images;android-36;google_apis;x86_64`.
  - **التحقق:** `adb version` ← `1.0.41 (37.0.3)` · `emulator -list-avds` ← `estr_api36` · `emulator -accel-check` ← `WHPX(10.0.26300) is installed and usable`. لم يُشغَّل المحاكي بعد.
  - **متغيرات المستخدم:** `ANDROID_HOME` و`ANDROID_SDK_ROOT` = `%LOCALAPPDATA%\Android\Sdk`، وأضيفت ثلاثة مسارات إلى PATH.
  - **تنبيه:** الوكيل قبِل تراخيص SDK الثمانية كلها، لا الترخيص القياسي وحده. وحزم TV وXR وGDK وMIPS والمعاينة غير مثبتة.
- **المالك (2026-11-25):** «سوِّ كل شيء أنت»: دمج PR #2 بعد CI أخضر، ثم تطبيق 0011/0012 على estr_dev.
  - **حماية `main`:** `gh api …/branches/main/protection` ← `403 Upgrade to GitHub Pro or make this repository public`. لم يُغيَّر شيء. القائد لا يدمج إلا بـCI أخضر.
- **مراجعة Opus لعمل 2026-11-24** (aa8de8d و1f14157 وb3f2bb6) ← **آمن للدمج وتطبيق 0012**، بشرط فحص مسبق.
  - **التجربة على نسخة:** postgres:18.7، Migrator من `71db5e3` ثم HEAD. كل القيم محفوظة بالضبط (`EXCEPT ALL` = 0 في 9 جداول)، والعملة SAR، والسياسات وRLS والصلاحيات لم تتغير، و`verify: ok`.
  - **W1:** 0012 يفشل بـ`22003` على مبلغ ≥ 10^15، ويتراجع كاملًا.
    - **الفحص المسبق على estr_dev** (قراءة فقط، بـ`psql` مع `default_transaction_read_only=on`) ← الصفر في الجداول الأربعة: `route_steps 0 · requests 0 · request_steps 0 · general 0`.
  - **W2:** `verify` بالبناء الجديد يتعطل على قاعدة لم تطبّق 0012.
  - **W3:** التطبيق يحتاج إيقاف الخادم.
  - **I1–I11** ملاحظات، كلها عند `money-workflow-hardening` (Opus)، ومعها ترحيل 0013 لقيود القاعدة.
- **مراجعات Opus للموجة 1:** P0-2 «طلب تعديل» (C1: الأسرار في متغيرات البيئة؛ C2: كلمة المرور نصًا عند إنشاء الدور، TD-010؛ W1–W7). P0-7 «طلب تعديل» (W1 خطر deadlock؛ W2 وW3 سباقات في إعادة الحكم والإيقاظ؛ W5 رفض لا يصل للموقع؛ W6 حماية المال بالسجل فقط؛ W7–W9 أمانة الـADR). P0-8 «طلب تعديل» (C1 حالات new_behaviour تؤكد السلوك القديم؛ C2: 24 حالة يعتمد فيها المدير ما أنشأه؛ C3 BR-BK05؛ W1 نسخ سطري من legacy في estr_ref). الإصلاحات عند وكلاء Opus: `p0-2-fix-opus` و`p0-7-fix-opus` و`p0-8-fix-opus` و`money-workflow-hardening`.
- **قرار المالك (2026-11-26):** BR-WF04 (لا أحد يقرر في طلبه، ولا حتى مدير النظام) يسري على **كل** الاعتمادات، ومنها المحاسبة والمشتريات.
- **حد الاستخدام** أوقف الوكلاء ليلة 2026-11-25 واستؤنفوا بعده.
- **money-workflow-hardening انتهى (2026-11-27):** ترحيل 0013 يحوّل أعمدة المبالغ الثمانية إلى نطاق `money_amount` (يرفض الخانة الخامسة وما فوق 15 خانة صحيحة وNaN وInfinity)، مع قيد على مقياس العملة وFK لتطابق عملة الخطوة مع طلبها.
  - **أداة الترحيل:** فحوص مسبقة `database/preflights/tenant/*.sql` وأمر `preflight`، ومهلة أقفال `--lock-timeout`. سطر «applied» لا يُطبع إلا بعد الحفظ، و`verify` يقول «invariants not run: migrations pending» بدل التعطل.
  - **`Money.Parse`:** صارمة ولا ترمي استثناءات .NET الخام.
  - **صندوق الوارد:** صفحات بمؤشر (cursor).
  - **الأرقام:** الوحدة 266 · المعمارية 322 · التكامل 187/188 في الشجرة (الفاشل اختبار لـp0-2-fix قيد التعديل) و150/150 في نسخة معزولة · 19 اختبارًا جديدًا ناجحة.
  - **Migrator حقيقي على حاوية:** `preflight: ok` · `verify: ok` · `max(version)=13`.
  - **قرار المالك (2026-11-27):** `money_amount` معيار لكل أعمدة المبالغ، يُكتب في ADR-039 ويُحدَّث المرجع، مع فحص لياقة.
- **مراجعة Opus لـ0013 وADR-039 (2026-12-01): موافقة.** التجربة جرت على حاوية واحدة عبر القفل: Migrator من `dd3b128^` (حتى 0010)، ثم بذر بيانات بكل الحالات، ثم Migrator الحالي.
  - **الفحص المسبق والتطبيق:** `preflight: ok` · `apply: done` (0011–0013).
  - **القيم:** فروق رقمية 0، وفروق الصفوف 0/74.
  - **الأعمدة:** الثمانية كلها `money_amount`.
  - **الرفض بالاسم:** `money_amount_scale` و`money_amount_range` و`*_amount_scale`، وFK للعملة.
  - **النسخ والاستعادة:** `pg_dump`/`pg_restore` ← `restore-exit 0`، والقيود الأحد عشر `convalidated = t`، والرفض قائم بعد الاستعادة.
  - **لم يكتمل (الذاكرة):** إعادة التجربة مع مستخدم مدير ومقارنة md5، والاختبارات.
  - **ملاحظات:** FF-21 فيه ثغرات W1–W6، وADR-039 W7 (منع خفض مقياس العملة). كلها عند `money-workflow-hardening` (Opus).
- **مراجعة Opus لـP0-2 (2026-12-01):** لم تكتمل، فالذاكرة الفارغة نزلت تحت 2 جيجا أثناء بناء الصور.
  - **ما ثبت مباشرة:** الخدمات الثلاث `healthy`، والـMigrator `Exited (0)`، والـWorker أرسل الـoutbox (`t_smoke: 2/2`) والـAPI `InProcess=false`.
  - **باقٍ:** SMOKE OK، وفحوص رفع الصلاحيات وRLS (السكربت جاهز `scratchpad\p02-probes.sh`)، وإعادة 8 اختبارات. يحتاج ≥ 3.5 جيجا فارغة.
- **مراجعة Opus لـP0-2، مكتملة (2026-12-01): موافقة.**
  - **التشغيل الكامل:** `bash deploy/smoke.sh` عبر القفل ← `SMOKE OK` · `outbox dispatched by worker: 1` · `outbox lines in the API log: 0` · `outbox: alive` و`audit-integrity: alive` · `verify: ok`.
  - **محاولات رفع الصلاحيات:** 28 كلها رُفضت (18 كـ`estr_app` و10 كـ`estr_migrator`).
  - **RLS:** صفر صفوف بلا شركة أو بشركة أخرى، وإدراج لشركة أخرى مرفوض.
  - **التنظيف:** 0 حاويات و0 أحجام.
  - **ملاحظة معلوماتية:** `platform.tenants` بلا RLS عمدًا (سجل المضيفين).
  - **إعادة تشغيل القائد للاختبارات الثمانية عبر القفل (بعد `wsl --shutdown` وإيقاف خادم التطوير القديم PID 15524/19084):** `DeploymentRolesTests` ← `total: 5 failed: 0` · SyncSpike L2 وL5c وO1 ← `total: 3 failed: 0`.
- **تنتظر:** P0-3 وP0-4 (بعد P0-2)، وP0-5 (بعد P0-1 وP0-4 وإعادة التشغيل)، وP0-6، وP0-9 (بعد P0-8)، وP0-10.
- **تنتظر المالك:**
  - P0-11: SDK زاتكا 3.4.8.
  - P0-12: ملفات أونكس.
  - P0-13: محاسب ومدير مشروع لمراجعة المسرد.

### 2026-12-02: توزيع النماذج، والرفع، والمشغّل الليلي
- **قاعدة المالك لتوزيع العمل** على Claude وCodex وagy محفوظة في `docs/engineering/model-routing.md`، والمهارة في `.claude/skills/estr-multi-model/`، والذاكرة المشتركة `BOARD.md` و`HANDOFF.md`. الأدلة كاملة (الأدوات، الدخان، الصلاحيات وأقفالها) في تلك الوثيقة.
- **الالتزامات:** `cba727a` (موجة المرحلة 0) و`8dce453` (القاعدة والمهارة). `git push origin merge/local-into-github` ← `530fc5e..8dce453`. لم يُدمج شيء في main.
- **CI لـ`8dce453`:**
  - التشغيل `46814019279` (pull_request): linux ✓ · web ✓ · compose ✓ · contracts ✓ · **windows ✗**: التكامل `total: 202 failed: 1`. الفاشل `DeploymentRolesTests.An_outbox_cycle_where_every_tenant_failed_or_the_list_failed_is_not_alive` (`DeploymentRolesTests.cs:251`): `Assert.Contains() Failure: Filter not matched`؛ أول الإخفاقات `Tenant = dispbe58f41f, Reason = NpgsqlException` ثم `PostgresException`. في وضع الخادم المشترك (`PostgreSQL mode: external`) يمر الاختبار على مشتركي الاختبارات الأخرى أيضًا، وسبب «shabeel» لم يكن `PostgresException`. على لينكس (حاوية) نجح. → المهمة CI-WIN1 في BOARD.md.
  - التشغيل `46814029464` (push): linux ✓ · web ✓ · compose ✓ · contracts ✓ · **windows ✗**: التكامل `total: 202 failed: 1`، والفاشل هنا اختبار **آخر** من الصنف نفسه: `DeploymentRolesTests.The_application_role_is_stored_as_a_scram_verifier_and_signs_in_with_the_password_only`. اختباران مختلفان من `DeploymentRolesTests` في تشغيلين للالتزام نفسه ← تداخل بين اختبارات متوازية على خادم مشترك (حالة مشتركة لدور التطبيق)، لا عطل ثابت. CI-WIN1 يعالجه.
- **CI-WIN1 (وردية Claude الليلية، `f64915b`):** السبب الجذري: على خادم PostgreSQL ويندوز يصل رفض كلمة المرور أحيانًا كـ«إعادة تعيين» للمقبس (`NpgsqlException → IOException: An existing connection was forcibly closed`) قبل أن يُقرأ `28P01`. أُصلح الاختباران دون إضعاف (كل محاولة تفشل، ولا دخول، ورفض الخادم يُرى مرة على الأقل؛ إعادة حتى 5). CI: التشغيلان `46817483035` و`46817474596` ← linux ✓ · windows ✓ · web ✓ · compose ✓ · contracts ✓.
- **P0-9 (`e079abf`، Claude ليلًا):** الحالات الذهبية 54/55؛ BR-AU02 بانتظار سيناريو يُرى عبر HTTP. الأوامر ونتائجها في `NIGHT-LOG.md`. يوقّع المحاسب الحالات الجديدة (حزمة المراجعة `docs/rebuild/owner-review/golden-accounting-pack.md`، مسودة كتبها البديل وتحقق Opus من عينة أرقامها مقابل التسجيل).
- **P0-10 (حزمة BR-REQ) اكتملت ليلًا:** 24/24 فصلًا (`a4b911c` نوع حالة القرار، `b34d5f3` و`f22d8bd` و`8569ec7` و`ec29037` الفصول، `4cefe99` إصلاح أربع ثغرات فحص وجدها البديل). `verify_cases.py` ← `match 83, mismatch 0, needs_example 3, decision 3, schema_invalid 0`. بوابة بشرية: قرار المالك لكل فصل في `docs/rebuild/owner-review/br-req-pack-1..4.md`. CI (push) لـ`f22d8bd` و`8569ec7` و`ec29037` و`4cefe99` و`532adae`: `completed success`؛ ولـ`b34d5f3` push وpull_request: `success`.
- **مراجعة Opus لفرع البديل `night/2026-12-02`:** `f0ebd4a` (جذر المستودع من `Estr.sln` بدل `AGENTS.md`) **مرفوض**: التفاف على نقص `AGENTS.md` في نسخته الذي سبّبه حادث النقل، لا حاجة حقيقية. `2b996bb` (وصف استجابات الفحص لـAPI Explorer، خطوة نحو P0-3 بلا حزم) **طلب تعديل**: يعلن 403 و404 و422 لإنشاء الإشارة ولا مسار في `CreatePingHandler` يعيدها، واختباره يفحص الإعلان مقابل نفسه؛ يُعاد مع P0-3 مقيّدًا بما يعيده الكود فعلًا. حزمة مراجعة المحاسب **مقبولة كمسودة**.
- **ليلة 2026-12-02 (المشغّل الليلي):** التفاصيل والأوامر في `NIGHT-LOG.md`؛ FIX-SQL1 (`9121725`)؛ نتائج المعايرة الجولة 1 في `model-routing.md`.
- **agy، إعادة اختبار التكامل بعد بناء كامل** (`perm-probe-2`): `dotnet build Estr.sln -warnaserror --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false` في عزله ← `0 Warning(s) 0 Error(s)` · عبر الوسيط والقفل: `DatabaseModeTests` ← `total: 1 failed: 0` · التكامل كاملًا ← `total: 202 failed: 0 succeeded: 202` · `[estr-tests] PostgreSQL mode: container; server_version 18.7 (Debian 18.7-1.pgdg13+5)`.
- **المشغّل الليلي** (`scratchpad\night\estr-night.ps1`، بأمر المالك): يبقي الجهاز صاحيًا بـ`SetThreadExecutionState`، ويقود Claude أولًا (`claude -p --continue --permission-mode auto`)، ثم Codex (Astra للصعب وSol للعادي)، ثم agy (Carbon ثم Neon)، بقفل `lead.lock`، ويكتب كل تبديل في `HANDOFF.md` و`NIGHT-LOG.md` وملف القائد الذي تعرضه `estr_control.py` (تبويبات «القائد الليلي» و«سجل الليل» و«تقرير الليل»).
  - **اختبار المحاكاة** (`-Simulate "claude=limit,ok;codex=limit;agy-carbon=ok" -MaxShifts 4`):
    ```text
    08:12:00 shift 1: claude        → حد الاستخدام حتى 08:12
    08:12:10 shift 2: codex         → حد الاستخدام حتى 08:13
    08:12:20 shift 3: agy-carbon    → انتهت الوردية
    08:12:31 shift 4: claude        → انتهت الوردية
    ```
  - **الحصص كلها نافدة** (`-Simulate "claude=limit90,limit90,ok;codex=limit;agy-carbon=limit;agy-neon=limit"`): بعد agy-neon ← `all exhausted; waiting 30 s` ← `shift 5: claude` أولًا ← حدّ ← `shift 6: codex` ← `انتهت الوردية`.
  - **Claude بلا واجهة بوضع auto:** `claude -p --permission-mode auto` ← `NIGHT-OK False success`.

### 2026-12-03: P0-3 (العقد والعملاء المولَّدون) وجزء الجلسات من P0-4
- **موافقات المالك (2026-12-03):** Kiota 1.39.0، وopenapi-typescript 7.13.0، وopenapi-fetch 0.17.0، وMicrosoft.Extensions.ApiDescription.Server 10.0.15؛ ثم Microsoft.AspNetCore.OpenApi 10.0.15 وMicrosoft.Kiota.Bundle 2.2.0 (تبيّن أنهما لازمتان)؛ ثم TypeScript 5.9.3 في `tools/openapi-codegen` وحده (نظيرة openapi-typescript 7، والويب على TypeScript 6). السبب والرخصة لكل منها في `docs/engineering/dependencies.md`.
- **P0-3 الجزء 1 (`0865ef3`، Opus):** الوثيقة `contracts/openapi/estr-v1.json` (OpenAPI 3.1.1) تُكتب وقت البناء حين يطلبها `node tools/openapi-codegen/build.mjs`، ومنها `web/src/api/schema.d.ts` وعميل C# في `src/Clients/Estr.ApiClient/Generated`. فحص `--check` في مهمة linux في CI.
  - **الأحمر ثم الأخضر:** `--check` ← `generated API files are current (45 paths, 84 C# files)`؛ بعد تغيير مسار نقطة نهاية مؤقتًا ← `generated API files are stale (8)` و`rc=1`؛ بعد الإرجاع ← `current` و`rc=0`.
  - مخرجات Kiota فُقدت علامات «مولَّد» (`<auto-generated/>` و`[GeneratedCode]`) لأن FF02 يمنع إخفاء الكود عن محللات إستر، فصار يُحلَّل كالمكتوب يدويًا؛ وأُطفئت قاعدتا أسلوب فقط (IDE0005 وIDE0161) لذلك المجلد وحده.
- **تعديل `FloatingPointPolicyTests` (FF02): استثناء `.work/`.** كان FF02 يفحص كل ملفات القرص، فيمر على `.work/night-lead/` (نسخة كاملة للمستودع يعمل فيها قائد الليل البديل) ويعدّ ما فيها من `analyzers.props` و`#pragma` الموجودَين في المستودع نفسه «تجاوزًا»: `.work/night-lead/eng/analyzers.props: an ESTR rule appears in a build file` و`.work/night-lead/tests/Estr.ArchitectureTests/MoneyTypeTests.cs: #pragma warning disable of an ESTR rule`. `.work/` مجلد مهام مُهمَل في git (مواصفات وتقارير ونسخ التفويض)، وكوده لا يدخل المستودع إلا بالدمج، وعندها يفحصه FF02 في مكانه الحقيقي. فأضيف `.work` إلى `ExcludedDirectories` مع تعليق بالسبب، ولم يُضعَف أي فحص على ملفات المستودع. بعده: المعمارية `total: 489 failed: 0`.
- **P0-3 الجزء 2 (`fb02d63`):** المنفّذ Codex GPT-6.2 Sol (`high`) بمواصفة Opus `.work/p0-3b/SPEC.md`، والمراجعة Opus وحده (لا مراجعة من جهة ثانية: agy خارج التناوب بقرار المالك). 52 عملية بـ`operationId` ونوع النجاح وحالات الخطأ؛ أسماء بدل الكائنات المجهولة بالـJSON نفسه؛ إعلانات الصلاحية متطابقة قبل وبعد في الملفات الثمانية (مقارنة سطرية). FF-22 جديد (أحمر بحذف إعلان، أخضر بإرجاعه). **إصلاح Opus عند الدمج:** Sol جعل `Application/Commands.cs` في Access يعتمد على طبقة `Api`؛ نُقل السجلّان إلى `Application/CommandAnswers.cs`.
  - **تحقق Opus على الشجرة المدموجة:** البناء `0 Warning(s) 0 Error(s)` · الوحدة `total: 266 failed: 0` · المعمارية `total: 490 failed: 0` · التكامل (القفل الثقيل) `total: 214 failed: 0 succeeded: 214` · `--check` ← `current (45 paths, 143 C# files)` · الويب lint نظيف و`pass 3 fail 0`.
- **P0-4، جزء الجلسات (أ2، Opus):**
  - `73975d8`: رمز CSRF في `sessionStorage` (`estr.web.csrf`) للتبويب وحده، لا `localStorage`. الجلسة نفسها كوكي HttpOnly.
  - `8e09b09`، **ما يحفظه المتصفح لا يفتح الجلسة:** `sessionId` معرّف GUID للجلسة، والكوكي يحمل رمزًا عشوائيًا آخر يُطابَق بتجزئته فقط (`SessionMiddleware` ← `authenticator.AuthenticateAsync(token)`). اختبار جديد `What_the_browser_keeps_in_session_storage_cannot_open_the_session_without_the_httponly_cookie`: القيم الثلاث مختلفة، و`sessionId` أو رمز CSRF ككوكي أو Bearer أو معًا ← 401، وكتابة بهما معًا ← 401، ورمز الكوكي نفسه ← 200. `IdentityTests` ← `total: 15 failed: 0`.
  - `8e09b09`، **الخروج بين التبويبات:** حلّ محل مستمع `storage`: قناة `BroadcastChannel` تحمل اسم الحدث فقط (`signed-in`/`signed-out`)، وكل تبويب يعيد فحص `/v1/identity/me` حين يعود للواجهة؛ الجلسة الميتة أو المستبدَلة تمسح التبويب برسالة عربية. اختباره في المتصفح ضمن Playwright في P0-4.

### 2026-12-03 (وضع مستقل): FF-23، وإصلاح CI لينكس، وP0-4، وP0-5
- **FF-23 (`a1707ef`):** اتجاه الطبقات من الـIL (Cecil) ومنه أنواع المترجم المولّدة؛ سدّ ثغرة FF-03 التي لم ترَ مرجع Application→Api داخل lambda غير متزامنة. وجد خرقًا قديمًا (الشريحة 11): `AuditEndpoints` يستعمل `Infrastructure.AuditIntegrity`؛ صار منفذ Application `IAuditIntegrityChecks`. المعمارية `total: 508 failed: 0` · التكامل `total: 214 failed: 0` · FF-23 أحمر بإرجاع المرجع القديم ثم أخضر.
- **CI لـ`67b6ada`:** windows وweb وcompose وcontracts ✓، **linux ✗**: `generated API files are stale (3)`: `contracts/openapi/estr-v1.json` و`Generated/.kiota.log` و`kiota-lock.json`. السبب بتوليد الوثيقة في `mcr.microsoft.com/dotnet/sdk:10.0`: أوصاف من تعليقات XML تحمل CRLF من نسخة ويندوز. الإصلاح `6c83264`: تطبيع كل نصوص الوثيقة إلى LF وحذف سجل Kiota؛ وثيقة لينكس بعد التطبيع = المحفوظة بايتًا ببايت.
- **CI لـ`6c83264`:** التشغيلان (push وpull_request): linux ✓ windows ✓ web ✓ compose ✓ contracts ✓.
- **P0-4 (`d3e52fb`):** الجزء أ لـSol (شاشة Ping ومحرك الشاشات وopenapi-fetch وستة اختبارات Playwright)، والجزء ب ومراجعة الدمج لـOpus. توقف Sol أولًا عند قيد الأسرار (صحيح)، ورفض فاحص الصلاحيات تخفيف القيد له، فقُسمت المهمة: لا أسرار عند Sol، وOpus يشغّل المكدّس.
  - `bash deploy/e2e-browser.sh` (عبر القفل) ← `Running 7 tests using 2 workers` ← `7 passed (14.7s)`؛ Playwright 1.65.1، Chrome 158.0.8127.107؛ الصورة `artifacts/web-browser/diagnostics-ping.png`؛ كلمة مرور المسؤول لا تظهر في السجل (العدد 0).
  - **اكتُشف بالتشغيل الحقيقي:** صور Docker تنسخ `workflow.decision.screen.json` وحده؛ صارت كل `contracts/screens/*.screen.json`.
  - تحقق Opus على الشجرة المدموجة: البناء 0/0 · الوحدة 266/266 · المعمارية 508/508 · التكامل 214/214 · العقد current (46 مسارًا) · الشاشات OK (2) · الويب `main 145.05 kB`.
- **P0-5:**
  - (أ، ج، د) `e0cb9cf` و`749f768`: Capacitor 8.6.2 و`com.estr.erp`؛ `gradlew --version` ← `Gradle 8.14.3`، `Launcher JVM: 21.0.13.1`؛ `assembleDebug` ← `BUILD SUCCESSFUL in 1m 59s`؛ badging: `package: name='com.estr.erp' versionCode='1' versionName='1.0'`، `minSdkVersion:'24'`، `targetSdkVersion:'36'`. التحصين من الـAPK المبني (`mobile/check-apk.sh`): release ← `ok: … cleartext none, only MainActivity exported, not debuggable`؛ debug ← `cleartext only 10.0.2.2`؛ فحص debug كأنه release ← `release is debuggable` (rc=1). مهمة android في CI.
  - (ب، كود فقط) `535218f`: الدخول كجهاز داخل أندرويد عبر CapacitorHttp، والرمز في الذاكرة فقط. **لم يُشغَّل حتى النهاية:** أوقف حارس الذاكرة التشغيل الأول أثناء إقلاع المحاكي (الذاكرة الفارغة 0.5 جيجا)، وهُدم المكدّس يدويًا. **Android: لم يُختبر على المحاكي بعد؛ iOS: لم يُختبر (لا macOS).**
  - **ينتظر المالك:** إضافة `@aparajita/capacitor-secure-storage` 8.0.1 (MIT) لحفظ رمز الجهاز في Keystore؛ رفض فاحص الصلاحيات تثبيتها لأن المالك لم يسمّها.

### 2026-12-08: خفض دقائق GitHub Actions (CI-MIN1) بلا إضعاف فحص
- **ما تغيّر وأين:** `.github/workflows/ci.yml` فقط: (1) `push` على `main` وحده، و`pull_request` و`workflow_dispatch`، فلا يعمل التشغيلان معًا لكل commit؛ (2) `concurrency` يلغي تشغيل طلب الدمج الأقدم عند commit أحدث (لا إلغاء على main)؛ (3) مهمة `scope` جديدة: إن كان كل ما تغيّر منذ الرأس السابق `docs/**` أو `*.md` في الجذر **وكان تشغيل الرأس السابق ناجحًا** تُتخطى windows وe2e وandroid وcompose؛ وlinux (كل اختبارات .NET واللياقة ومنها T14) وweb وcontracts تعمل دائمًا. لم يُغيَّر أي أمر فحص. `paths-ignore` لا يصلح هنا: GitHub يقارن طلب الدمج كله بـmain فلا يتخطى شيئًا.
- **القياس قبل:** آخر 5 تشغيلات (`47186408272` و`47186395603` و`47182219690` و`47182205448` و`47178975132`، 2026-12-03، كلها ناجحة): كل commit تشغيلان؛ windows 15–18 دقيقة (منها **8.3 دقيقة تثبيت PostgreSQL 18 عبر choco**) وتُحسب ×2 في المستودع الخاص؛ linux 3.5–5، وe2e 3.5–10، وcompose وandroid ≈ 4، وweb وcontracts < 1. التقدير ≈ 54 دقيقة محسوبة للتشغيل الواحد ≈ **108 لكل commit**. **بعد (تقدير، لم يُقس):** ≈ 54 لكل commit فيه كود، و≈ 8 لـcommit توثيق على أساس أخضر. القياس الفعلي من أول تشغيلات بعد الرفع.
- **ما اختُبر بالأمر والنتيجة:** `py -I -c "yaml.safe_load(...)"` ← 8 مهام، وwindows/e2e/android/compose بـ`needs: scope` والشرط. سكربت `scope` مستخرجًا من الملف ومشغّلًا محليًا بـ`gh` على المستودع: كود حقيقي (5baa9b3←072f6c1) ← `full=true`؛ توثيق فوق أساس لم يُشغَّل (072f6c1←130b99a) ← `full=true ... 'none'`؛ commit مصطنع فيه `docs/rebuild/HANDOFF.md` أو `AGENTS.md` فوق 5baa9b3 الناجح ← `full=false`؛ `web/README.md` أو `src/probe.cs` أو `.github/workflows/ci.yml` ← `full=true`؛ توثيق فوق 67b6ada الفاشل ← `full=true ... 'failure'`؛ رأس سابق غير موجود (force push) و`opened` و`push` ← `full=true`.
- **ما بقي غير متحقق منه:** سلوك الملف على GitHub نفسه (التخطي والإلغاء الفعليان، وأن مهمة متخطاة لا تُظهر طلب الدمج فاشلًا) حتى أول رفع؛ وتسريع تثبيت PostgreSQL على ويندوز (أكبر بند) لم يُجرَّب. ممارسة مقترحة من التسليم: الرفع كل 3 مهام تقريبًا بدل كل commit.

### 2026-12-08: المرحلة 1 (ب) قائمة فحص الأخطاء (P1-B)
- **ما تغيّر وأين:** `docs/engineering/defect-checklist-estr.md` جديد: البنود الـ426 (D1–D300 وR1–R100 وT1–T26) مصنفة ومرتبة بفئات المالك (1 مال، 2 تسرب، 3 نجاح غير مكتمل، 4 الباقي). المنفّذ: مسودة GPT-6.2 Sol `high` (ج، قراءة فقط) ومسودة مستقلة Gemini 4 Neon `high`؛ الحكم والدمج Opus 5.5.
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا قاعدة جديدة مفروضة آليًا (هذا تصنيف). FF-26 (T14) يمر على الملف الجديد: `dotnet test --no-build --project tests/Estr.ArchitectureTests` ← `failed: 0 succeeded: 60`.
- **ما اختُبر بالأمر والنتيجة:** فحص آلي للإسنادات (سكربت Python على المسودتين): Sol 426 بندًا و580 إسنادًا كلها موجودة؛ Neon 426 بندًا و41 مسارًا غير موجود من 342. عيّنة Opus كل خامس بند (86) بفتح السطر: لا اختلاق؛ «مستقبلًا» إسناد مرساة لا دليل. خلافات المسودتين: 39 في التصنيف (حسمها Opus)، و64 في الفئة (أُخذت الأخطر). النتيجة: ينطبق الآن 273، مستقبلًا 132، لا ينطبق 21؛ الفئة 1: 67، 2: 29، 3: 40، 4: 290. فتح Opus الملفات لـ11 من 48 بندًا مشتبهًا: **مثبت** D97 (الجاهزية `SELECT 1` فقط، `Program.cs:60-63`، مهمة HEALTH-1)، وD293 (MOB-3)، وD19 (DB-CUR1)، وD95/R12 (MOB-1)، وT14 (حدّ مقصود في FF-26)؛ **محتمل** D68 (TD-013) وD141 وD134 وD264 وD61.
- **ما بقي غير متحقق منه:** 37 بندًا مشتبهًا «غير مفحوص» تُفحص في AUDIT (المرحلة 3)؛ إسنادات «مستقبلًا» تحتاج إسنادًا حقيقيًا حين تُبنى الوحدة؛ تصنيف كل بند لم يُراجعه Opus واحدًا واحدًا (العيّنة 20%).

### 2026-12-08: DB-CUR1 `database/current/` (المرحلة 1 ج)
- **ما تغيّر وأين:** `database/current/tenant/functions/` (10 دوال) و`database/current/tenant/policies/` (33 سياسة RLS) مولّدة من قاعدة فارغة بعد الترحيلات، و`database/current/README.md`، و`tests/Estr.IntegrationTests/DatabaseCurrentTests.cs`. لا دوال ولا سياسات في مخطط `platform` اليوم. المنفّذ GPT-6.2 Sol `high` (ب)؛ المراجعة Opus 5.5؛ دُمج `f3f897c`.
- **أي قاعدة صارت مضمونة وبأي اختبار:** قاعدة `engineering-rules.md` §٢ «التعريف الحالي لكل دالة وسياسة RLS في `database/current/` مع فحص يطابقه بما تنتجه الترحيلات على قاعدة فارغة»: `Database_current_matches_what_the_migrations_produce` (ملف ناقص أو زائد أو مختلف بايتًا = فشل يسمّي كل مسار)، و`Two_tenants_produce_the_same_definitions`، و`Comparer_reports_changed_missing_and_extra_files`. يعمل في CI ضمن التكامل على لينكس وويندوز بلا تعديل على `ci.yml`.
- **ما اختُبر بالأمر والنتيجة (Opus على الـworktree):** `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)`؛ المعمارية ← `total: 536 failed: 0` (FF-24 يقبل الملفات المولّدة)؛ `dotnet test --no-build --project tests/Estr.IntegrationTests --filter-class *DatabaseCurrentTests` (عبر القفل) ← `total: 3 failed: 0`؛ وبعد زرع مسافة في `tenant/functions/unit_visible.sql` ← `failed: 1` و`Different: tenant/functions/unit_visible.sql`، ثم أُعيد الملف. Sol سجّل التكامل كاملًا ← 218/218 (لم يُعِده Opus).
- **ما بقي غير متحقق منه:** مسار التسمية للدوال المحمّلة بأكثر من توقيع ولمخطط `platform` لم يُنتج ملفًا (لا أجسام من هذا النوع اليوم)؛ «رأس كل دالة يذكر سبب وجودها ومن يستدعيها» لم يُفرض (يحتاج `COMMENT ON FUNCTION` في ترحيل جديد).

### 2026-12-08: SEC-2 ربط الجلسة بنوع نقلها وعلم Secure (P0-14 #8 #9)
- **ما تغيّر وأين:** `Sessions.cs` (فحص النوع داخل `SessionAuthenticator.AuthenticateAsync` قبل أي أثر جانبي: لمس أو انتهاء أو سحب أو تدقيق)، و`SessionMiddleware.cs` (الكوكي = متصفح، `Bearer` = جهاز؛ `Bearer` الفارغ يسقط إلى الكوكي)، و`IdentityEndpoints.cs` (خيارات كوكي واحدة للتعيين والحذف، `Secure` إلا في Development عبر http)، و`Login.cs` (ثوابت `SessionKinds`)، و`SessionTransportTests.cs` جديد، و`IdentityTests.cs` (العميل عبر https). المنفّذ GPT-6.2 Astra (`ad69df0`)، والإصلاحات Opus 5.5 (`4da8bbf`، `e2b85db`)، ومراجعتان من Gemini-4 Carbon (الثانية: جاهز للدمج، 0 مانع)؛ دُمج `9229fb1`.
- **أي قاعدة صارت مضمونة وبأي اختبار:** جلسة المتصفح لا تُقبل إلا بكوكيها وجلسة الجهاز لا تُقبل إلا بـ`Bearer`، والرفض لا يُنهي الجلسة (`Browser_session_requires_its_cookie_and_survives_refusal`، `Device_session_in_a_cookie_receives_the_unknown_session_problem`)؛ النقل الخطأ لا يمدّ نافذة الخمول ولا يعرف الانتهاء ولا يُنهيه (`The_wrong_transport_neither_keeps_a_session_alive_nor_learns_or_ends_its_expiry`)؛ الكوكي `Secure` في كل بيئة غير Development (`Sign_in_sets_the_browser_cookie_for_the_host_environment`).
- **ما اختُبر بالأمر والنتيجة (Opus على شجرة الدمج):** `dotnet build Estr.sln -warnaserror` ← `0 Error(s)`؛ الوحدة ← 266/266؛ المعمارية ← 536/536؛ التكامل عبر القفل (`SessionTransportTests` و`IdentityTests` و`EndpointAccessTests` و`WalkingSkeletonTests`) ← `total: 47 failed: 0`. GoldenSuite ← 86 فشلًا «لم يُبنَ بعد» كما هو متوقع ولا تمنع في CI.
- **تحقق لاحق على HEAD قبل الرفع:** التكامل كاملًا عبر القفل ← `total: 229 failed: 0` (4م59ث)؛ الويب lint وtest وbuild ← ناجحة؛ فحوص العقود الثلاثة عشر و`openapi-codegen --check` ← ناجحة؛ `bash deploy/e2e-browser.sh` ← فشل `decision.browser.mjs` لأن الـAPI المزيّف يجيب `/me` قبل الدخول فيطلب SEC-1 رمز CSRF من مسار لا يعرفه؛ صُحّح المزيّف ليرد 401 كالخادم الحقيقي بلا تغيير تأكيد ← `8 passed`، ومنها التبويب المستقل، فكوكي `Secure` على `http://127.0.0.1` يعمل في Chromium.
- **ما بقي غير متحقق منه:** ملاحظتا Carbon N-1 (حذف الكوكي يُرسل أيضًا عند خروج جهاز، آمن لأن عملاء الجهاز لا يرسلون اعتمادات) وN-2 (رمز CSRF يُصدر لجلسة الجهاز بلا استعمال)، سابقتان على SEC-2 ومؤجلتان إلى AUDIT Identity.

### 2026-12-08: AUDIT Access (المرحلة 3، أ1)
- **ما تغيّر وأين:** `docs/rebuild/audit/access.md` (النتائج والطريق الثاني لكل قاعدة BR-ACC01..12)، وسطر TD-054 في `tech-debt-register.md`. لا تغيير في الكود.
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا جديد؛ تأكد أن BR-ACC01..12 مغطاة باختبارات `AccessTests` الخمسة عشر، وأن لا مسار كتابة على `role_assignments` غير المخزن.
- **ما اختُبر بالأمر والنتيجة:** قراءة الكود والترحيل والثوابت، والبحث (`INSERT INTO role_assignments`، `UPDATE users SET status`) ← المخزن وحده يكتب الإسنادات، ولا مسار يعطّل مستخدمًا. التكامل كاملًا على HEAD (ومنه `AccessTests`) ← 229/229.
- **ما بقي غير متحقق منه:** AC-1 محتمل مستقبلًا (العدّ يشمل مسؤولًا معطّلًا) ولم يُكتب اختباره لأن التعطيل غير مبني؛ AC-2 سؤال للمالك (مدة الدور الممنوح مقابل مدة صلاحية المانح)؛ أسطر `rule-paths.md` لـAccess بعد دمج P1C-CHECKS.

### 2026-12-08: AUDIT Workflow (المرحلة 3، أ1)
- **ما تغيّر وأين:** `docs/rebuild/audit/workflow.md`: كل مسار يغيّر حالة طلب أو خطوة وما يحرسه، وخمس نتائج. لا تغيير في الكود.
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا جديد؛ تأكد أن مسارات إنهاء الطلب ثلاثة (القرار، وسحب صاحبه، وسحب البند بصلاحية المسارات) وكلها تمر بالقفل والفحوص، وأن تكرار الإرسال يمنعه الفهرس `approval_requests_one_open`.
- **ما اختُبر بالأمر والنتيجة:** البحث عن كل كاتب لـ`status` (`UpdateStepAsync(`، `SetOpenStatusAsync`، `EndAsync(`، `CloseRequestAsync`) ← المحرك وحده؛ قراءة الفهارس الفريدة في `0008`–`0010`؛ التكامل كاملًا على HEAD ← 229/229.
- **ما بقي غير متحقق منه:** لا اختبار تزامن صريح لإرسالين متوازيين (الحماية في قاعدة البيانات)؛ رسالة الاعتماد الجزئي لطلب بلا مبلغ (WF-5) ملاحظة واجهة.

### 2026-12-08: AUDIT Identity (المرحلة 3، أ1)
- **ما تغيّر وأين:** `docs/rebuild/audit/identity.md`: كل طريق إلى جلسة صالحة أو تغيير حالتها وما يحرسه، وست نتائج، وإغلاق ملاحظتَي Carbon N-1 وN-2. لا تغيير في الكود.
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا جديد؛ تأكد أن فحص النوع قبل أي أثر جانبي (SEC-2)، والمقارنة ثابتة الزمن، وكل `UPDATE` على الجلسات مقيّد بـ`user_id`، والاسم فريد في قاعدة البيانات.
- **ما اختُبر بالأمر والنتيجة:** قراءة الكود والترحيلات؛ التكامل كاملًا على HEAD ← 229/229؛ `deploy/e2e-browser.sh` ← 8/8.
- **ما بقي غير متحقق منه:** تجاوز CSRF لطرق GET سليم بشرط أن لا يغيّر GET حالة، وفحصه FF-29 عند Sol (P1C-CHECKS) لم يُدمج بعد.

### 2026-12-08: WEB-1، وحكم Opus على كل بند مشتبه في قائمة الفحص
- **ما تغيّر وأين:** `web/src/main.ts` (WEB-1، `5aa6959`): الخروج يمسح الشاشة ولو لم يصل الخادم ويقول ذلك (P0-14 #6)؛ وإذا انتهت الجلسة في التبويب وطلب معلّق، يُترك التشغيل فلا تبقى الشاشة مشغولة، ولا يُكتب جواب متأخر إلا لمن طلبه (#7). `web/tests/session-ui.browser.mjs` جديد. و`defect-checklist-estr.md`: لا بند «غير مفحوص» (37 حكمًا)، وTD-055 للصادر بلا تباعد.
- **أي قاعدة صارت مضمونة وبأي اختبار:** شاشة الحساب تُمسح عند كل خروج، والجواب المتأخر لا يدخل دخولًا أحدث: اختبارا `session-ui.browser.mjs` (مُحاكيان).
- **ما اختُبر بالأمر والنتيجة:** `npx playwright test -c tests/playwright.config.mjs session-ui` ← 2 passed؛ وعلى `main.ts` السابق ← 2 failed (`element(s) not found`)؛ الويب lint وtest (15/15) وbuild ← ناجحة.
- **ما بقي غير متحقق منه:** مراجعة Carbon لـWEB-1 (أ2) جارية؛ الاختباران الجديدان لم يُشغَّلا ضمن `e2e-browser.sh` الكامل بعد (يشغّلهما CI). من الأحكام: D48/D46 محتملان مستقبلًا (TD-055)، وD101 سؤال للمالك (تطبيع أسماء المستخدمين NFC لا NFKC)، وD67 وD142 إلى AUDIT-B.

### 2026-12-08: قياس CI-MIN1 بعد الرفع
- **ما تغيّر وأين:** لا شيء؛ قياس فقط للتشغيل `48123057514` على `3ee9e57`.
- **أي قاعدة صارت مضمونة وبأي اختبار:** تشغيل واحد لكل commit على PR #2 (حدث `pull_request` وحده؛ لا تشغيل `push` موازٍ كما كان لـ`5baa9b3`).
- **ما اختُبر بالأمر والنتيجة:** `gh run view 48123057514 --json jobs` ← المهام الثماني ناجحة؛ الدقائق المحتسبة (تقريب كل مهمة لأعلى، وويندوز ×2): 51 دقيقة (ويندوز 30)، مقابل ≈108 قبل التعديل. واجهة `timing` أعادت 0 فلم يُعتمد عليها. الرصيد المتبقي التقريبي حتى 1 يناير ≈ 137 دقيقة.
- **ما بقي غير متحقق منه:** مسار تخطي المهام الثقيلة لـcommit توثيق فوق أساس أخضر لم يُجرَّب على GitHub بعد (كل commit رُفع فيه كود).

### 2026-12-08: P1C-CHECKS، آخر فحوص المرحلة 1 (ج) (FF-28..FF-31)
- **ما تغيّر وأين:** `tests/Estr.ArchitectureTests/ClockRules.cs` و`ClockRulesTests.cs` (FF-28)، و`tests/Estr.IntegrationTests/GetIsReadOnlyTests.cs` (FF-29) و`PermissionRefusalTests.cs` (FF-30) و`RulePathsTests.cs` (FF-31)، و`docs/engineering/rule-paths.md` (26 مسار كتابة)، وأربعة صفوف في `fitness-functions.md`. المنفّذ GPT-6.2 Sol (ب)؛ مراجعة Opus؛ دُمج `05cb772`.
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا قراءة مباشرة للساعة في `src/` (FF-28، وقبله المحلل RS0030 عند البناء)؛ كل GET يترك جداول المنصة والمشترك كما هي عدا أعمدة لمس الجلسة (FF-29)، وهو شرط سلامة تجاوز CSRF لـGET؛ كل مسار بصلاحية يرد 403 `access.denied` لمستخدم بلا دور قبل أي بحث أو تحقق (FF-30، 24 حالة)؛ لكل مسار كتابة صف في `rule-paths.md` وبالعكس (FF-31).
- **ما اختُبر بالأمر والنتيجة:** البناء ← 0/0؛ الوحدة ← 266/266؛ المعمارية ← 549/550 (الفاشل FF-26 بسبب مهارات خارجية غير متتبعة أُضيفت إلى `.claude/skills/` على هذا الجهاز)؛ التكامل للفئات الأربع عبر القفل ← 28/28؛ روابط المعالجات الستة والعشرون في `rule-paths.md` ← 0 خطأ؛ زرع `DateTime.UtcNow` في `src/` ← رفضه البناء بـRS0030، ثم أُزيل. Sol أثبت حساسية C2–C4 بزرع مؤقت (التقرير `.work/p1c-checks/REPORT.md`).
- **ما بقي غير متحقق منه:** التكامل كاملًا بعد الدمج (ذاكرة)؛ FF-26 محليًا حتى يقرر المالك شأن المهارات الخارجية؛ T4 مستقبلي بلا فحص (لا معاملة مالية مبنية).

### 2026-12-08: المهارات الخارجية الثلاثون في المستودع (قرار المالك)
- **ما تغيّر وأين:** `.claude/skills/` (30 مهارة من مستودعات عامة، مصدرها والتزامها ورخصتها في `THIRD-PARTY-SKILLS.md`)، و`tests/Estr.ArchitectureTests/InstructionFilesTests.cs`: FF-26 يستثني من حد 20 KB المجلدات المدرجة في القائمة فقط (`38f42e2`).
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا تُستثنى مهارة للمشروع (`estr-*`، `systems-builder`) ولو أُدرجت، وكل مدرجة موجودة فعلًا (`FF26_no_project_skill_is_listed_as_third_party_and_every_listed_one_exists`)، وغير المدرجة تبقى تحت الحد (`FF26_skips_only_listed_third_party_skills`).
- **ما اختُبر بالأمر والنتيجة:** `dotnet test --project tests/Estr.ArchitectureTests` ← 552/552؛ بحث عن أنماط أسرار في المجلدات الثلاثين ← لا شيء.
- **ما بقي غير متحقق منه:** السكربتات داخل المهارات (23 بايثون، 2 shell، 4 JS) لم أقرأها سطرًا سطرًا (القائمة تقول إنها رُوجعت قبل التثبيت)؛ و`.agents/skills/` نسخة قديمة غير متتبعة (2026-11-25) من مهارات المشروع تختلف عن `.claude/skills/`، تُركت بانتظار المالك.

### 2026-12-08: WEB-1 بعد مراجعة Carbon (عائقان وخمسة للإصلاح)
- **ما تغيّر وأين:** `web/src/api-client.ts` و`web/src/main.ts` و`web/tests/session-ui.browser.mjs` (`872d91f`). F-2 (عائق، من SEC-1): كان تجديد رمز CSRF يأخذ أي جلسة في الكوكي المشترك فيُعاد إرسال كتابة المستخدم باسم من دخل من تبويب آخر؛ الآن يُجدَّد للجلسة نفسها فقط وإلا فشل الطلب بـ`session.replaced` ولا يُعاد شيء. F-1 (عائق): بعد خروج لم يسمعه الخادم كان الدخول التالي يُرفض بـ403؛ الآن يُنهي الدخول الجلسة السابقة على الخادم ثم يدخل. F-3..F-9: التشغيل المتروك لا يكتب شيئًا، و`recheck` لا يمس دخولًا أحدث، والخروج بـ401 يُعلَن للتبويبات.
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا تُعاد كتابة مستخدم باسم جلسة أخرى (اختبار F-2)، والدخول بعد خروج غير مؤكد ينهي الجلسة السابقة وينجح (اختبار F-1)، في `session-ui.browser.mjs` بمحاكاة تمثل الكوكي المشترك ورمز CSRF لكل جلسة.
- **ما اختُبر بالأمر والنتيجة:** `npx playwright test -c tests/playwright.config.mjs session-ui decision` ← 5/5؛ الاختباران الجديدان على الكود السابق ← 2 failed؛ الويب: ngc، و`node --test` ← 15/15، والبناء ← ناجحة.
- **ما بقي غير متحقق منه:** F-3..F-5 بلا اختبار مستقل لكل حارس (يغطيها اختبار #7 جزئيًا)؛ `e2e-browser.sh` الكامل لم يُشغَّل بعد التعديل (ذاكرة؛ يشغله CI)؛ مراجعة Carbon الثانية جارية.

### 2026-12-08: AUDIT-B، تدقيق Audit وOrganization وLists (المرحلة 3، فئة ب)
- **ما تغيّر وأين:** `docs/rebuild/audit/audit.md` و`organization.md` و`lists.md` (المنفّذ GPT-6.2 Sol، مراجعة Opus في ذيل كل ملف)، و`tests/Estr.UnitTests/AuditListsFindings.cs`، وإصلاح سطر في `ChoiceItem.Overlaps` (`src/Platform/Lists/.../Domain/ChoiceRules.cs`)، وTD-056 (`108dba0`).
- **أي قاعدة صارت مضمونة وبأي اختبار:** BR-LST07 (لا اسم مكرر في فترة متداخلة) حتى عند آخر تاريخ يدعمه `DateOnly`: `AuditListsFindings.An_open_ended_item_reserves_its_name_on_the_last_supported_date`.
- **ما اختُبر بالأمر والنتيجة:** الاختبار على الأساس قبل الإصلاح ← 1 failed؛ بعده: البناء 0/0، والوحدة 267/267، والمعمارية 552/552، و`ListsTests` عبر القفل 6/6. فتحتُ مواضع AUD-2 (الكتابة المباشرة لملف الختم) وLST-1 بنفسي.
- **ما بقي غير متحقق منه:** بقية «المحتمل» (AUD-1/3/4/5، ORG-1..3، LST-2..5) حالات صيانة أو أسئلة تصميم لم تُختبر بتزامن أو بانقطاع؛ AUD-2 ← TD-056 مع مراجعة ADR-020؛ D105 (وحدة حد 100 محرف) سؤال صغير للمالك. بهذا تمت المرحلة 3 (التدقيق) كلها.

### 2026-12-08: WEB-1 بعد مراجعة Carbon الثانية (N-1..N-4)
- **ما تغيّر وأين:** `web/src/api-client.ts` و`main.ts` و`web/tests/session-ui.browser.mjs` (`fd929e3`). الدخول بعد رفض 403 يدخل برمز الجلسة القديمة فتُفحص كلمة المرور أولًا، ثم تُنهى الجلسة القديمة بعد نجاح الدخول فقط (N-1، N-2)؛ ولا يكتب تجديد متأخر فوق جلسة أحدث (N-3)؛ ورسالة «دخل مستخدم آخر» تظهر (N-4).
- **أي قاعدة صارت مضمونة وبأي اختبار:** كلمة مرور خاطئة لا تُنهي أي جلسة، والدخول الناجح يُنهي الجلسة المنسية: اختبار F-1/N-1 في `session-ui.browser.mjs`.
- **ما اختُبر بالأمر والنتيجة:** `npx playwright test -c tests/playwright.config.mjs session-ui decision` ← 5/5؛ اختبار N-1 على كود `872d91f` ← 1 failed؛ الويب `node --test` ← 15/15، وngc والبناء ← ناجحة. مراجعة Carbon الثانية: لا عائق، وF-1..F-9 مغلقة.
- **ما بقي غير متحقق منه:** N-3 سباق بلا اختبار مخصص؛ `e2e-browser.sh` الكامل على الخادم الحقيقي لم يُشغَّل (ذاكرة)؛ نظرة Carbon الثالثة جارية.

### 2026-12-08: WEB-1 بعد نظرة Carbon الثالثة، وما أوقفه نقص الذاكرة
- **ما تغيّر وأين:** `web/src/api-client.ts`: إنهاء الجلسة القديمة بعد الدخول لا يؤخر ظهور الدخول (N-5)؛ `session-ui.browser.mjs`: الإنهاء بالمعرّف في المحاكاة يفحص الجلسة والرمز (N-6)؛ TD-057 (N-7). أغلق Carbon N-1..N-4، وصار WEB-1 جاهزًا بلا ملاحظة مفتوحة إلا TD-057.
- **أي قاعدة صارت مضمونة وبأي اختبار:** كما في القسمين السابقين؛ اختبارات `session-ui.browser.mjs` الأربعة.
- **ما اختُبر بالأمر والنتيجة:** `npx playwright test -c tests/playwright.config.mjs session-ui decision` ← 5/5؛ `node --test` ← 15/15؛ ngc والبناء ← ناجحة.
- **ما بقي غير متحقق منه:** أوقف Claude Code لنقص الذاكرة الحرج مهمتين في الخلفية: نظرة Carbon الثالثة (بعد أن كتبت جوابها كاملًا، فقُرئ) وMOB-1 عند Sol، الذي ترك تعديلات غير ملتزمة في `../wt/mob-1--codex-gpt-6.2-sol` (`build.gradle`، `check-apk.sh`، `platform.ts`، `main.ts`، واختبار جديد). لم يُعَد تشغيل MOB-1 بحسب القاعدة، ولم يُدمج منه شيء. `e2e-browser.sh` الكامل لم يُشغَّل (ذاكرة).

### 2026-12-08: WEB-2، اختبارات المتصفح تثبت ما تقوله أسماؤها، ولون الشريط من الرموز (P0-14 #13 #14 #16)
- **ما تغيّر وأين:** `web/tests/decision.browser.mjs` (اسمه يبدأ بـ«(mocked API)»، ومفتاح جديد لجسم متغير، والخروج DELETE)، و`web/tests/diagnostics.browser.mjs` (الاسم ظاهر للمستخدم؛ التبويب الثاني بلا رمز ويرفضه الخادم بـ401)، و`tools/design-tokens/build.mjs` يكتب `theme-color` في `web/src/index.html` من `color.light.accent` (`7b80d04`). نفّذه Opus بدل Sol لأن تشغيلين مفوَّضين أوقفهما نقص الذاكرة للتو.
- **أي قاعدة صارت مضمونة وبأي اختبار:** جسم قرار متغير بعد محاولة فاشلة أمر جديد بمفتاح جديد، والجسم نفسه يبقى بمفتاحه (`decision.browser.mjs`)؛ لا لون خارج الرموز في شريط المتصفح (`build.mjs --check`، FF-18a).
- **ما اختُبر بالأمر والنتيجة:** `npx playwright test -c tests/playwright.config.mjs decision` ← 1 passed، ومع زرع إبقاء المفتاح ← 1 failed؛ `node tools/design-tokens/build.mjs --check` ← ناجح، ومع زرع `#0033CD` ← exit 1، ثم ناجح؛ ngc والوحدة 15/15 والبناء ← ناجحة.
- **ما بقي غير متحقق منه:** W2 وW3 على الخادم الحقيقي (`deploy/e2e-browser.sh`) لم يُشغَّلا هنا (3 GB متاحة بعد إيقاف مهمتين لنقص الذاكرة)، ويشغلهما CI؛ وإثبات W3 بعطل مزروع لم يُنفَّذ بعد.

### 2026-12-09: قرارات المالك (الرفع، ‎.wslconfig، AC-2، D101، D105) وتنفيذها
**القرارات كما جاءت من المالك (2026-12-09):**
1. الرفع إلى `merge/local-into-github` مسموح مرة واحدة. إن فشل CI يُصلح السبب، ولا رفع ثانٍ إلا بإصلاح، ولا يُضعف أي اختبار.
2. `.wslconfig` بحد 3 GB، مع نسخة احتياطية من الموجود. بعده يُعاد MOB-1 ثم MOB-3 إن كانت الذاكرة الفاضية 4 GB أو أكثر، وإلا يُؤجَّلان.
3. AC-2: لا. من صلاحيته في المنح مؤقتة يمنح أدوارًا مؤقتة فقط، تنتهي مع صلاحيته أو قبلها.
4. D101: اسم المستخدم حروف إنجليزية وأرقام و`.` و`_` و`-` فقط، يُطبَّع NFKC ويُقارن بلا حالة الأحرف، ويُرفض إن طابق اسمًا موجودًا. الاسم الظاهر حر.
5. D105: الحد 100 حرف ظاهر (grapheme)، مع حد تقني منفصل للتخزين.
6. لا يبدأ شيء من حزم BR-REQ ولا من P0-6 وP0-11 وP0-12 وP0-13.

- **ما تغيّر وأين:**
  - AC-2: `AccessCommands.GrantAsync` يستدعي `EndsWithTheGrantor`، ومعه `IAccessStore.HoldEndsAsync`، وهو آخر انتهاء بين إسنادات المانح الحية التي تعطيه «منح الأدوار» على الوحدة، أو null إن كان أحدها دائمًا. القاعدة BR-ACC13.
  - D101: `UsernameKey` يطبّع NFKC ثم يقص المسافات، ويقبل `[A-Za-z0-9._-]{2,64}` فقط، فلم يعد `@` ولا الحروف غير الإنجليزية مقبولة. النص غير الصالح (نصف زوج بديل) يُعامل كاسم فارغ. القاعدة BR-SEC11.
  - D105: `ChoiceRules.Name` يعدّ المحارف الظاهرة بـ`StringInfo` (100)، وحد التخزين `MaxStoredNameUnits` = 400 وحدة UTF-16 (`lists.name_too_long_to_store`). الترحيل `0014_lists_name_graphemes.sql` يجعل فحص الجدولين 400. القاعدة BR-LST11.
  - صار `WorkflowMoneyHardeningTests` يقارن بآخر ترحيل بدل الرقم 13 الثابت. وأُضيف إلى الاختبار فحص أن 0013 موجود وأن الترحيلات متصلة بلا فجوة، فصار أشد لا أضعف.
  - `.wslconfig`: كُتب `[wsl2] memory=3GB`. لم يكن هناك ملف سابق، فلا نسخة احتياطية.
- **أي قاعدة صارت مضمونة وبأي اختبار:**
  - BR-ACC13: `AccessTests.A_temporary_grantor_grants_only_roles_that_end_with_their_right_or_before`. يرفض الدائم وما بعد الموعد، ويقبل الموعد نفسه، ويرفع القيد إسنادٌ دائم.
  - BR-SEC11: `IdentityRulesTests.A_user_name_is_ascii_after_nfkc` و`A_user_name_outside_the_allowed_letters_is_refused` (العربية، والرقم الهندي، و`@`، والسيريلية) و`Look_alike_user_names_share_one_key`.
  - BR-LST11: `ChoiceRulesTests.The_name_limit_counts_visible_characters_and_storage_has_its_own_limit` و`ListsTests.A_voweled_name_of_one_hundred_letters_is_stored`.
- **ما اختُبر بالأمر والنتيجة:**
  - قبل الإصلاح: الوحدة على الاختبارات الجديدة فشلت 7، وفي التكامل فشل AC-2 (`Actual: null`) وفشل D105 بلا الترحيل 0014 (خطأ القاعدة).
  - بعده: `dotnet build Estr.sln -warnaserror` بلا تحذير ولا خطأ.
  - الوحدة 278/278، والمعمارية 552/552.
  - التكامل الكامل 254/257 في أول تشغيل، والفاشلة الثلاثة كانت أرقام إصدار 13 الثابتة. بعد التصحيح `WorkflowMoneyHardeningTests` 16/16.
- **ما بقي غير متحقق منه:**
  - الذاكرة الفاضية بين 0.7 و1.6 GB، أقل من 4، فأُجِّل MOB-1 وMOB-3 بأمر المالك. `.wslconfig` يسري عند تشغيل WSL التالي.
  - أسماء المستخدمين الموجودة قبل D101 وفيها `@` أو حروف غير إنجليزية لم تُرحَّل. تبقى قابلة للدخول إن تطابق مفتاحها، ولا يمكن إنشاء مثلها بعد الآن. لا مستخدم كذلك في البذور ولا في الاختبارات.
  - في AC-2 تقييد المدة يخص صلاحية «منح الأدوار» وحدها، كما نص القرار، لا مدة صلاحيات الدور الممنوح نفسها.
  - بعد الرفع (`3ee9e57..0cf2b57`) نجح CI على `0cf2b57` بمهامه الثماني، ومنها e2e على الخادم الحقيقي. بذلك شُغّل W2 وW3 وتعديلات WEB-1 على الخادم الحقيقي. أما إثبات W3 بعطل مزروع فما زال غير منفّذ.

### 2026-12-09: TD-057، الدخول فوق جلسة متصفح حية يُنهيها على الخادم
- **ما تغيّر وأين:**
  - `IdentityEndpoints` (الدخول) يمرّر إلى `LoginHandler.HandleAsync` الجلسة التي حملها الكوكي، إن كانت جلسة متصفح حية، باسم `ReplacedSession`. الوسيط تحقق من رمز CSRF لهذه الجلسة قبل ذلك.
  - عند نجاح دخول المتصفح تُنهى تلك الجلسة في المعاملة نفسها. سبب الإنهاء `logout`، وهو من القيم التي يقبلها الجدول، فلا ترحيل. ويُكتب في التدقيق سطر `identity.session.replaced`.
  - الدخول الفاشل لا يُنهي شيئًا، ودخول الجهاز لا يمس جلسة المتصفح.
  - TD-057 مغلق في السجل.
- **أي قاعدة صارت مضمونة وبأي اختبار:** لا تبقى جلسة يتيمة حية بعد أن يستبدل الدخول الكوكي. الاختبار `IdentityTests.Signing_in_over_a_live_browser_session_ends_that_session_on_the_server`: كلمة مرور خاطئة لا تُنهي الجلسة الأولى، والدخول الصحيح باسم آخر يُنهيها (401 بكوكيها القديم).
- **ما اختُبر بالأمر والنتيجة:**
  - قبل الإصلاح فشل الاختبار عند السطر الأخير: `Expected: Unauthorized, Actual: OK`.
  - أول محاولة إصلاح سقطت على قيد `sessions_revoked_reason_check`، فاستُعمل `logout`.
  - بعدها: التكامل الكامل 258/258، والوحدة 278/278، والمعمارية 552/552، والبناء `-warnaserror` بلا تحذير.
- **ما بقي غير متحقق منه:**
  - العميل في `api-client.ts` ما زال يرسل DELETE للجلسة القديمة بعد الدخول، وصار زائدًا. يرد الخادم برفض، ويتجاهله العميل كما كان. لم أحذفه حتى لا أغيّر الويب بلا حاجة.
  - TD-056 لم يُمس لأنه مربوط بـADR-020، وهو «مقترح» ينتظر قائد التقنية.
  - لم يُرفع شيء. الرفعة الواحدة استُعملت، وهذا ليس إصلاحًا لـCI.

### سجل الجلسة نفسها قبل الحفظ
- **طلبات المالك:** لا نسخة أضعف ولا ميزة أقل (محفوظ في الذاكرة). يُستعاد كتالوج الشاشات القديمة كاملًا. تُكمل بوابة المرحلة 0 وتقوَّى نواة المنصة، ويُبنى نظام بيانات ERP عالمي.
- **الكتالوج** (`catalog-restorer`، وراجعه `catalog-reviewer` ووافق):
  - 978 شاشة و`tools/catalog-converter` استُعيدت من `origin/archive/github-phase0`، وأُعيد توليدها بالمسرد الحالي.
  - صيغة صارمة `contracts/screens/legacy-screen.schema.json`، وفاحص `tools/screens/verify_legacy.py` في CI ← `978 files, 0 failures`.
  - 27 رمزًا في `docs/glossary.md` صارت PascalCase، والمحوّل يرفض أي رمز غير صالح.
  - طلب الدمج بعدها ← `434 files changed, 39734 insertions(+), 2864 deletions(-)` بدل 251 ألف سطر محذوف.
- **تدقيق بقايا الأرشيف** (`archive-auditor`): لا يُستعاد Ping القديم ولا TestHarness ولا Kernel.Tests، فهي أضعف. ونُقل منها كل ما ينقص بنسخة أقوى:
  - `tests-adr-port`، **موافقة**: ADR-016 مع M4 مقاس على PG 18.7 (`committed total 120.0000 against budget 100.00`)، واختبارات حدود مفتاح التكرار، وصفوف التقريب، و`verify_cases.py` يفشل إن لم تطابق أي حالة.
  - `secrets-redaction`: الجولة الأولى «طلب تعديل» (B1–B5) وأُصلحت. 12 اختبار `node --test` ← `pass 12`. الفاحص صار مستقلًا: 25 مخالفة على النسخة المدسوسة ← 0 بعد التنظيف. `scrub --check` ← `changed 0`. **تنتظر إعادة المراجعة.** قرار المالك: لا إعادة كتابة لتاريخ git.
  - `ff-hardening`: المحلل ESTR0002 (لا عشري ثنائي)، وفحوص معمارية تختبر نفسها، ونقل اعتماد العقود إلى Kernel. المراجعة طلبت تعديلات F1–F9:
    - ثغرات إسكات المحلل.
    - نقل `IUnitOfWork` إلى `Estr.Contracts.Abstractions` جديد.
    - ثغرات صغيرة في المحلل.
    - التحقق من ساعات فحص التدقيق.
    - قاعدة: الوحدات لا تعتمد على الخادم أو العميل.
    - سجل تصنيف المشاريع.

    **توقف الوكيل في منتصفها عند حد الاستخدام**، وشجرة العمل فيها تغييراته الجزئية. **التالي:** يُستأنف الوكيل نفسه، ثم يُبنى ويُراجع، ولا يُحفظ قبل ذلك.
- **الخطة الكاملة:** `docs/rebuild/MASTER-PLAN-2026-11-25.md` (`master-architect`): بوابة المرحلة 0 في 15 شريحة، والمرحلة 1 في 26 شريحة، ونظام البيانات C0–C10 مع ADR-022..037.
- **قرارات المالك على الخطة (2026-11-25):**
  - اعتماد الخطة وADR-022 (أساسات بيانات المنصة في المرحلة 1 فقط)، وقبول ADR-017 وADR-020 وADR-021 وADR-033.
  - تثبيت Temurin JDK 21 مع تصحيح JAVA_HOME، وAndroid command-line tools مع SDK بلا Android Studio، وPlaywright Chromium، وTemurin JDK 11 لزاتكا.
  - لا جوال حقيقي: يُستعمل المحاكي، ويلزمه Windows Hypervisor Platform وإعادة تشغيل.
  - ADR-approval-auto-and-postpone: اعتماد تلقائي تحت حد، وتأجيل بحد مرتين، وتفويض عند الإجازة.
- **أسئلة الخطة 4–10 لم تُسأل بعد:** نظام خادم الفرع، وحزم OpenAPI وCapacitor وOpenTelemetry وغيرها، وتخزين WORM والنسخ الاحتياطي، و`applicationId` للجوال، وتسمية المحاسب ومدير المشروع والمستشار القانوني، وملفات أونكس وSDK زاتكا 3.4.8، ومسار تقرير صحة البيانات.
- Docker: `winget install Docker.DockerDesktop` (4.100.1) ← `Successfully installed`؛ `wsl --install --no-distribution` بصلاحية المسؤول ← `exit 0`. بعده `wsl --status` قال إن المحاكاة الافتراضية غير مفعّلة؛ المالك يعيد تشغيل الجهاز. لم يُجرَّب Docker بعد.
- دليل للخطوة 3: ملف المفتاح الذي يشير إليه المتغير ومجلده ومجلد التثبيت كلها غير موجودة (`Test-Path` = False)، والملاحظة الواحدة في التنبيه غالبًا هي نفسها. لم يُثبت بعد.

## مكان العمل

| المجلد | ما فيه |
| --- | --- |
| `C:\Users\bdalm\estr-workspace\estr` | المستودع الجديد |
| `C:\Users\bdalm\estr-workspace\legacy` | إستر 5.0، كل ملفاته للقراءة فقط (تحقق: `legacy files read-only: True`) |
| `C:\Users\bdalm\estr-workspace\estr-rebuild-kit` | الحزمة كما وصلت |

الأسرار في متغيرات بيئة المستخدم فقط: `ESTR_DEV_PG_SUPERPASSWORD` (مستخدم postgres المحلي، وُلِّد عشوائيًا عند التثبيت) و`ESTR_APP_DB_PASSWORD` (دور التطبيق، ولّده `db-setup`). لا كلمة مرور في أي ملف.

## الشرائح

| التاريخ | المرحلة | الشريحة | BR | الأمر المشغَّل | النتيجة الفعلية | دوال اللياقة | المراجِع |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 2026-11-17 | 0 | 1 المستودع والمحللات | — | `dotnet build Estr.sln -warnaserror` (`eng/dev.ps1 build`) | `Build succeeded.` 15 مشروعًا، 0 تحذير | — | وكيل مراجعة مستقل |
| 2026-11-17 | 0 | 1 المحللات تمنع المحظور | — | البناء نفسه | المحلل أوقف البناء فعلًا على `TaskAwaiter.GetResult` في ملف مولَّد (`RS0030`) قبل ضبط قائمة الاختبارات — دليل أنه يعمل | — | — |
| 2026-11-17 | 0 | 2 الهيكل الماشي: خادم + قاعدة + صادر + تدقيق | — | `dotnet test --project tests/Estr.IntegrationTests` | قبل المراجعة `total: 24 failed: 0`؛ بعد إصلاحاتها `total: 29 failed: 0 succeeded: 29` | — | وكيل مراجعة مستقل |
| 2026-11-17 | 0 | 2 الهيكل الماشي: برنامج ويندوز WPF | — | `_transfer\smoke.ps1`: تشغيل الخادم، ثم فتح البرنامج والضغط على الزر بـWindows UI Automation | `desktop window: إستر — فحص الاتصال \| framework=WPF` ثم `desktop status: وصلت الإشارة. المعرّف 01a1e830-9e6e-…، سطر التدقيق رقم 2.` و`db: 2 audit lines, 2 outbox dispatched` | — | — |
| 2026-11-17 | 0 | 2 الهيكل الماشي: Angular والجوال | — | — | **لم يُبنَ** | — | — |
| 2026-11-17 | 0 | 3 FF-01..04 وFF-17 وقواعد async | — | `dotnet test --project tests/Estr.ArchitectureTests` | `total: 12 failed: 0 succeeded: 12`؛ FF-04: `Estr.Platform.Diagnostics: Ce=5 Ca=1 I=0.83 A=0.10 D=0.07` | FF-01 ✓ FF-02 ✓ FF-03 ✓ FF-04 ✓ FF-17 ✓ | — |
| 2026-11-17 | 0 | 3 حساسية دوال اللياقة | — | إدخال `double Amount` في `Estr.Kernel` وملف `WebView2` في مشروع ويندوز مؤقتًا ثم إزالتهما | فشل FF-02 (`Estr.Kernel.ZzMutant.Amount (property)`) وFF-17؛ بعد الإزالة `total: 12 failed: 0` | — | — |
| 2026-11-17 | 0 | 4 محوّل الكتالوج | — | `node tools/catalog-converter/convert.ts --legacy ../legacy` | 978 شاشة. بعد قرار المالك (ADR-018): أ 392، ب 383، ج 203. التقرير `docs/rebuild/catalog/summary.md` | — | — |
| 2026-11-17 | 0 | 4 مستخرج الحالات الذهبية (التسجيل) | — | `node tools/golden-extractor/extract.cjs --files flow3,matching5,gl9,accounts5,books,approvals5,costs4,close5` | اختبارات إستر 5.0: 8 ملفات، `pass 40 fail 0`؛ 33 قاعدة BR لها تسجيل، 30 منها باسم الاختبار. الأدلة في `golden/_recorded/` | — | — |
| 2026-11-17 | 0 | 5 الحاسبة المرجعية وحالاتها | BR-SCH01، BR-EVM01، BR-CRT01، BR-EQR01، BR-ZTC01 | `python tools/reference-calcs/verify_cases.py` | `MATCH` للأربع، `NEEDS-EXAMPLE` لـBR-ZTC01؛ `schema_invalid: 0` | — | — |
| 2026-11-17 | 0 | 4 `GoldenCaseRunner` يفشل بوضوح | الخمس أعلاه | `dotnet test --project tests/Estr.GoldenTests` | `total: 6 failed: 5 succeeded: 1` — كل حالة تفشل بـ«لم يُبنَ بعد» وتسمّي الأوامر الناقصة، وBR-ZTC01 بـ«بحاجة إلى مثال» | FF-08 أحمر (متوقع) | — |
| 2026-11-17 | 0 | قاعدة التقريب مقابل إستر 5.0 | — | تشغيل `legacy/calc.js` (`times`، `cents`) على قيم منتصفية موجبة وسالبة، ثم `dotnet test --project tests/Estr.UnitTests` | القديم يقرّب السالب بعيدًا عن الصفر (−2.345 ← −2.35) مثل الحاسبة المرجعية و`RoundingPolicy`؛ القيم المسجلة صارت اختبارًا | — | — |
| 2026-11-17 | 0 | مراجعة مستقلة مقابل الدستور | — | وكيل لم يكتب الكود راجع C# وSQL والاختبارات | لا مانع حاسم؛ 19 ملاحظة. أُصلح: إنشاء المشترك في معاملة واحدة وقفل للمرحِّل، رسائل الصادر المسمومة وعزل المشتركين في العامل، تحقق التدقيق من رأس السلسلة ومن المشترك وفي لقطة واحدة، منع مفتاح التكرار خارج READ COMMITTED، ترميز null في التجزئة بلا لبس، التخلص الآمن، حظر التقريب البنكي، رفض تعديل دور ممتاز، إعادة مفتاح الطلب في برنامج ويندوز، صلاحية أعمدة على الصادر، وخمسة اختبارات تثبت أن المدقق يكشف ما يدّعي. الباقي في `tech-debt-register.md` (TD-008…TD-018) | — | — |
| 2026-11-17 | 0 | إعادة الفحص الشامل بعد الإصلاحات | — | `eng/dev.ps1 test` ثم `_transfer\smoke.ps1` ثم `Estr.Migrator verify` على `estr_dev` | الوحدة 11/11، اللياقة 12/12، التكامل 29/29، الذهبية 1/6 (المتوقع). الدخان: `http ping: 201`، `desktop status: وصلت الإشارة… سطر التدقيق رقم 2`، `db: 2 audit lines, 2 outbox dispatched`، `verify: ok`. أُعيد إنشاء `estr_dev` لأن صيغة التجزئة تغيرت (كان فيها سطرا دخان من هذه الجلسة فقط) | — | — |
| 2026-11-17 | 1 | 8 الهوية والجلسات | BR-SEC02، 03، 05، 06، 10 (جزء) | `eng/dev.ps1 test` | الوحدة `total: 25 failed: 0`، اللياقة `total: 15 failed: 0` (`Estr.Platform.Identity: Ce=4 Ca=1 I=0.80 A=0.08 D=0.12`)، التكامل `total: 47 failed: 0`. القيم المسجلة من إستر 5.0 (`security10`) تطابق: 401×5 ثم 423 بـ15 دقيقة، الاسم المجهول يُقفل، رموز كلمات المرور، 401 للجلسة المُنهاة | FF-01..04 ✓ FF-17 ✓ | لم يُراجَع بعد |
| 2026-11-17 | 1 | 8 الدخان من برنامج ويندوز | — | `_transfer\smoke.ps1` | `http ping without session: 401`، `http sign-in: 200`، `desktop after sign-in: مرحبًا مدير النظام`، `desktop status: وصلت الإشارة… سطر التدقيق رقم 9`، `db: 3 pings by 1 actor(s), all user:? true`، `verify: ok` | — | — |
| 2026-11-17 | 1 | 8 اكتشاف أثناء البناء | — | — | جلسة متصفح حية ترسل طلب دخول بلا رمز CSRF تُرفض 403 (حماية من CSRF الدخول). مقصود، وله اختبار | — | — |
| 2026-11-17 | 1 | 9 شجرة الشركة والكيانات | BR-ORG01…07، BR-KSA-40، BR-KSA-09/64 | `eng/dev.ps1 test` | الوحدة `total: 67 failed: 0`، اللياقة `total: 18 failed: 0` (`Estr.Platform.Organization: Ce=5 Ca=1 I=0.83 A=0.03 D=0.14`)، التكامل `total: 58 failed: 0` (11 جديدة للهيكل، كل منها في مشترك جديد)، الذهبية 1/6 كالمتوقع | FF-01..04 ✓ FF-17 ✓ | لم يُراجَع مستقلًا |
| 2026-11-17 | 1 | 9 الدخان من برنامج ويندوز | — | `_transfer\smoke.ps1` على `estr_dev` | `db-setup: t_shabeel: applied 0003_organization.sql`، `http me: 200 isSystemAdmin=True`، `http tree: 200 root=HQ units=1 warnings=1`، `desktop tree items: HQ — المركز الرئيسي`، تنبيه «المركز الرئيسي بلا كيان قانوني…» ظاهر، `verify: ok (migrations, RLS, audit chains, invariants)`. (صياغة التنبيه عُدّلت بعد هذا التشغيل، والاختبارات أُعيدت بعدها) | — | — |
| 2026-11-17 | 1 | 9 اكتشاف أثناء البناء | — | — | نقل مشروع تحت إدارته يُرفض «دورة» قبل «نوع غير مسموح»، وهو الأوضح؛ صُحح توقع الاختبار لا الكود. `verify` صار يشغّل ثوابت كل وحدة من `database/invariants/tenant/*.sql` بلا أن تعرف اللبنة المشتركة جداول الوحدة | — | — |
| 2026-11-17 | 1 | 10 الصلاحية بالوظيفة والمكان + RLS | BR-ACC01…10 | `eng/dev.ps1 test` | الوحدة `total: 77 failed: 0`، اللياقة `total: 21 failed: 0` (`Estr.Platform.Access: Ce=6 Ca=1 I=0.86 A=0.05 D=0.10`)، التكامل `total: 69 failed: 0` (11 جديدة للصلاحيات، منها اختبار RLS يرى فيه مدير المشروع صف مشروعه فقط، و`Every_write_on_company_data_names_its_permission`)، الذهبية 1/6 كالمتوقع | FF-01..04 ✓ FF-17 ✓ | لم يُراجَع مستقلًا |
| 2026-11-17 | 1 | 10 الدخان | — | `_transfer\smoke.ps1` على `estr_dev` | `t_shabeel: applied 0004_access.sql`، `grant-role: admin system_administrator at head office: already held` (العلم القديم تحوّل إسنادًا في الترحيل)، `http access me: 200 roles=system_administrator@HQ permissions=5`، `http org write without session: 401`، `desktop my access: أدوارك: مسؤول النظام في HQ`، `verify: ok (migrations, RLS, audit chains, invariants)` | — | — |
| 2026-11-17 | 1 | 10 اكتشاف أثناء البناء | — | — | أول تشغيل: 8 من 69 فشلت لأن ثابت الطبقة الثانية عدّ `org_unit_moves` (فيه `unit_id`) جدولًا بلا سياسة؛ استُثني صراحة مع سببه (تاريخ الهيكل مقروء للجميع). وسياسة الاختبار احتاجت اسم المخطط للدالة. ملف الحل `Estr.sln` صار يُدار على الجهاز وحده (كان النسخ يمحو إضافاته) | — | — |
| 2026-11-17 | 1 | 11 سجل التدقيق ونقاط التثبيت | BR-AUD01…09 | `dotnet build Estr.sln -warnaserror --artifacts-path artifacts\build` ثم `dotnet test --project … --artifacts-path …` (مجلد بناء منفصل لأن خادم المالك كان يعمل ويقفل ملفات `bin`) | البناء `0 Error(s)`، الوحدة `total: 82 failed: 0`، اللياقة `total: 24 failed: 0` (`Estr.Platform.Audit: Ce=5 Ca=1 I=0.83 A=0.05 D=0.11`)، التكامل `total: 74 failed: 0`، الذهبية 1/6 كالمتوقع | FF-01..04 ✓ FF-17 ✓ | المراجعة المستقلة تمت وأُصلحت ملاحظاتها (الصف أدناه) |
| 2026-11-17 | 1 | 11 على `estr_dev` | — | `eng\dev.ps1 db-setup` | `t_shabeel: applied 0005_audit.sql`، `audit-key-new: key cfaec1df6692ded0`، `t_shabeel: anchored line 21`، `verify: ok (migrations, RLS, audit chains, invariants, anchors)` | — | الدخان من برنامج ويندوز لم يُشغَّل: خادم المالك على المنفذ 5080 |
| 2026-11-17 | 1 | 11 اكتشاف أثناء البناء | — | — | اختبار «الكتابة المتسقة» يثبت أن السلسلة وحدها لا تكشف مالك القاعدة إن أعاد حساب التجزئات؛ النقاط الموقّعة تكشفه (ADR-020). وتوقّع ترتيب الأسطر في اختبار «ما فُعل باسمك» كان خطأً في الاختبار لا في الكود | — | — |
| 2026-11-17 | 1 | مراجعة مستقلة للشرائح 9–11 | BR-ORG07، BR-ACC07/11/12، BR-AUD10…12 | وكيل لم يكتب الكود راجع الكود والـSQL والاختبارات | 17 ملاحظة. أُصلح: النقل يحتاج الصلاحية على المكان القديم أيضًا؛ ربط الكيان يحتاج صلاحية المنشأة؛ الوحدة والإسناد خارج النطاق 404؛ المنح يُفحص قبل البحث عن الاسم؛ «آخر مسؤول» يعدّ الدائم وحده (والثابت في `access.sql` كذلك)؛ مفتاح منع التكرار مربوط بمرسله (`RequestFingerprint.ForActor`)؛ مفاتيح الأقفال بمسبقات منفصلة؛ المرحّل يعمل باسم المشترك (`ActAsTenantAsync`)؛ رفض تخفيض إصدار التجزئة؛ تقوية قراءة نقاط التثبيت؛ كشف حذف ملف نقطة؛ المفتاح العام لا يثبّت؛ «ما فُعل باسمك» يعدّ في القاعدة؛ إزالة ربط جدول المستخدمين من الصلاحيات؛ `ValidTo` بالمنطقة الزمنية؛ ثابت سياسة `unit_scope` يفحص الأمر والشرط؛ الترحيل `0006` (الإصدار 2 افتراضي، ومسار `unit_visible` بـ`pg_temp` أخيرًا). الباقي في الدَّين TD-035…040 | `dotnet build … --artifacts-path artifacts\build`: `0 Error(s)`؛ الوحدة `total: 84 failed: 0`؛ اللياقة `total: 24 failed: 0`؛ التكامل `total: 81 failed: 0` | — | السؤال TD-038 للمالك |
| 2026-11-17 | 1 | مراجعة: اكتشاف أثناء الإصلاح | — | — | أول تشغيل بعد ربط المفتاح بالمرسل: 4 اختبارات فشلت لأن عمود البصمة `char(64)` ولا يتسع لاسم الفاعل مضافًا. الحل: تجزئة الفاعل مع البصمة في 64 حرفًا، لا توسيع العمود | — | — |
| 2026-11-17 | 1 | مراجعة على `estr_dev` | — | `eng\dev.ps1 db-setup` ثم `psql` | `0006_review_hardening.sql` مسجل؛ `hash_version` افتراضيه `2`؛ `unit_visible` بـ`search_path=t_shabeel, pg_temp`؛ `verify: ok (migrations, RLS, audit chains, invariants, anchors)` | — | — |
| 2026-11-17 | 1 | 12 القوائم بمستوياتها | BR-LST01…10 | `dotnet build Estr.sln -warnaserror --artifacts-path artifacts\build` ثم `dotnet test --project … --artifacts-path …` | البناء `0 Error(s)`؛ الوحدة `total: 94 failed: 0`؛ اللياقة `total: 27 failed: 0`؛ التكامل `total: 87 failed: 0` (منها 6 للقوائم، وأولها بوابة الشريحة `What_a_user_adds_never_breaks_the_system`) | FF-01..04 ✓ FF-17 ✓ | مراجعة ذاتية (لا وكيل مستقل في هذه الجلسة): وُجد أن إعادة فتح عنصر انتهى قبل اليوم تجعله صالحًا بأثر رجعي، فمُنع (`NewEnd`) باختبار |
| 2026-11-17 | 1 | 12 على `estr_dev` | — | `eng\dev.ps1 db-setup` ثم `psql` | `t_shabeel: applied 0007_lists.sql`؛ العناصر `contracts.cancellation_reason 5`، `fleet.fuel_policy 3`، `site.constraint_type 7`؛ `verify: ok (migrations, RLS, audit chains, invariants, anchors)` | — | الدخان (`_transfer\smoke.ps1`، أضيف له فحص القوائم وتبويبها في برنامج ويندوز) لم يُشغَّل: خادم المالك يعمل |
| 2026-11-17 | 1 | 12 اكتشاف أثناء البناء | — | — | (1) التطبيق كان يستطيع إدراج عنصر «للبرنامج»، فيفشل لاحقًا ترحيل منتج يضيف الرمز نفسه؛ أُغلق بمحفّز `choice_product_guard` على الإدراج والتعديل. (2) اختبار الهيكل الماشي كان يعدّ كل الصادر المعلّق للمشترك، فيفشل إن كتب اختبار آخر بالتوازي؛ صار يعدّ حدثه وحده. (3) قاعدة اختبار من تشغيل سابق لم تُحذف (`estr_t_c36b3f8eba`)؛ حُذفت يدويًا | — | — |
| 2026-11-18 | 1 | 13 محرك الاعتماد (الدفعة 1) | BR-WF01…10 | `dotnet build Estr.sln -warnaserror --artifacts-path artifacts\build` ثم `dotnet test --project …` | البناء `0 Error(s)`؛ الوحدة `total: 102 failed: 0`؛ اللياقة `total: 32 failed: 0`؛ التكامل `total: 92 failed: 0` (منها 5 للاعتماد، وأولها بوابة الشريحة `A_two_step_route_takes_a_request_from_sending_to_approved_with_separate_people`) | FF-01..04 ✓ FF-07 ✓ (جديدة) FF-17 ✓ | قرارات المالك الثلاثة (الآلي، التأجيل، التفويض) لم يُبنَ منها شيء؛ «لا مسار» و«لا خطوة للمبلغ» ترفض الإرسال بدل الاعتماد الصامت |
| 2026-11-18 | 1 | 13 على `estr_dev` | — | `eng\dev.ps1 db-setup` | `t_shabeel: applied 0008_workflow.sql`؛ `verify: ok (migrations, RLS, audit chains, invariants, anchors)` | — | تبويب «الاعتمادات» في برنامج ويندوز (صندوق القرار، طلب جديد، طلباتي) بُني ولم يُجرَّب بالدخان |
| 2026-11-18 | 1 | 13 اكتشاف أثناء البناء | — | — | (1) `\d` في .NET يقبل الأرقام العربية الهندية فكان «١٥٠٠» يمر مبلغًا؛ صار `[0-9]`. (2) من لا يرى الطلب صار يُجاب «غير موجود» (404) لا «ليس طلبك»، وهو الأصح؛ عُدّل الاختبار ليغطي الحالتين | — | — |
| 2026-11-18 | 1 | 14 المدقق وقائمة الاستثناءات | BR-WF11…14 | `dotnet build … --artifacts-path …` ثم `dotnet test --project …` | البناء `0 Error(s)`؛ الوحدة `total: 102 failed: 0`؛ اللياقة `total: 32 failed: 0`؛ التكامل `total: 96 failed: 0` (منها 4 جديدة، وأولها بوابة الشريحة `A_step_nobody_else_holds_becomes_an_item_for_the_route_owner_not_a_silent_wait`) | FF-07 ✓ | المهلة يومان تقويميان لا أيام عمل (TD-047) |
| 2026-11-18 | 1 | 14 على `estr_dev` | — | `eng\dev.ps1 db-setup` | `t_shabeel: applied 0009_workflow_exceptions.sql`؛ `verify: ok (…)` | — | — |
| 2026-11-18 | 1 | 14 اكتشاف أثناء البناء | — | — | (1) دور «مسؤول مسارات الاعتماد» لا يرى الطلبات فلا يستطيع إغلاق بنودها؛ أضيف له الاطلاع في `0009`. (2) فاصلة منقوطة قبل `UNION` في الثابت أوقفت `verify` كله في الاختبارات؛ أُصلحت قبل الحفظ | — | — |
| 2026-11-18 | 1 | 15 الإرجاع والرد والجزئي | BR-WF15، BR-WF16 | `dotnet build … --artifacts-path …` ثم `dotnet test --project …` ثم `eng\dev.ps1 db-setup` | البناء `0 Error(s)`؛ الوحدة `total: 103 failed: 0`؛ اللياقة `total: 32 failed: 0`؛ التكامل `total: 99 failed: 0` (منها 3 جديدة، وأولها بوابة الشريحة `A_returned_request_comes_back_to_the_same_step_after_its_requesters_answer`)؛ `t_shabeel: applied 0010_workflow_return_partial.sql`؛ `verify: ok (…)` | FF-07 ✓ | الحدث `workflow.request.decided` صار بالنسخة 2 (المبلغ المعتمد)؛ TD-052 |
| 2026-11-17 | 0 | تجربة العزل (write skew) | — | ضمن `Estr.IntegrationTests` | بلا قفل: 120.00 على موازنة 100.00. بقفل الصف: الثاني انتظر ورأى 40.00 ورُفض. SERIALIZABLE: `40001`. القرار في `docs/adr/ADR-016-isolation-spike.md` | — | — |
| 2026-11-17 | 0 | تجربة ZATCA SDK: التوقيع والتحقق بالـSDK | BR-ZTC01 | SDK الهيئة 3.0.8 (المرفق من المالك): `-sign` ثم `-validate` لفاتورة مبسطة مكتوبة لهذه التجربة؛ التحقق بـJava 11 على الجهاز (`_transfer\zatca-validate.ps1`) | `[XSD] PASSED`، `[EN] PASSED`، `[KSA] PASSED`، `[QR] PASSED`، `[SIGNATURE] PASSED`، `[PIH] PASSED`، `GLOBAL VALIDATION RESULT = PASSED`. على Java 21 في السحابة فشل التوقيع وحده: `Curve not supported: secp256k1` | — | — |
| 2026-11-17 | 0 | تجربة ZATCA SDK: إعادة الإنتاج في .NET على ويندوز | BR-ZTC01 | `dotnet test --project tests/Estr.UnitTests` (`Spikes/ZatcaSdkSpikeTests`) | `total: 32 failed: 0 succeeded: 32`، منها 7 للتجربة: مفاتيح secp256k1 تعمل في .NET 10 على ويندوز؛ تجزئة الفاتورة `jmFWKdK9…/M=` مطابقة قبل التوقيع وبعده؛ توقيع الـSDK يتحقق في .NET؛ تجزئة الشهادة و«الخصائص الموقّعة» مطابقتان؛ PIH الأول مطابق | — | — |

## البوابات
| المرحلة | الحالة | الدليل (أمر + نتيجة) | توقيع |
| --- | --- | --- | --- |
| 0 | **لم تكتمل** | انظر «ما بقي من بوابة المرحلة 0» | — |

### ما تحقق من بوابة المرحلة 0
- البناء يفشل على التحذير، والمحللات تعمل (الشريحة 1).
- الهيكل الماشي في الخادم وقاعدة PostgreSQL والصادر والتدقيق وبرنامج WPF.
- FF-01 إلى FF-04 وFF-17 خضراء ومجرَّبة الحساسية.
- اختبارا العزل وwrite skew على PostgreSQL فعلي، والنتيجة في ADR-016.
- الحالات الذهبية الخمس مطابقة للحاسبة المرجعية، والمشغّل يفشل بوضوح.

### ما بقي من بوابة المرحلة 0
1. الهيكل الماشي في **Angular** و**الجوال (Capacitor)** وخادم الموقع، والنشر بـCompose.
2. **حالة ذهبية لكل قاعدة BR في نطاق المرحلتين 2 و3**: سُجّلت أدلة 33 قاعدة (الاعتماد، الحسابات، المطابقة، الإقفال، الأستاذ)، ولم تُكتب منها ملفات `*.case.yaml` بعد. قواعد المشتريات (BR-F06، BR-F07) لم يذكرها اختبار باسمها؛ تُستخرج من `flow3` و`costs4` بالمعنى.
3. **حالة لكل فصل من `requirements-v2.md`** (بادئة `BR-REQ-`) بأرقام محسوبة، وتُعرض على المالك قبل البناء. لم يبدأ.
4. تجربة **المزامنة** (موقعان، `dependency_check`، `merge_policy`) وADRها. لم تبدأ.
5. ~~تجربة **ZATCA SDK**~~ — **تمّت** بحزمة 3.0.8: المنحنى secp256k1، وصيغة PIH، والتجزئة والتوقيع، كلها في ADR-zatca-egs-units. بقي سؤال واحد للحزمة الحالية (ترتيب وسوم QR 7–9)، ولا يوقف البناء.
6. تجربة **قراءة أونكس**: لا وصول مباشر. تصير من ملفات يرفقها المالك (ADR-019): أول ملف ← جرد الجداول والأعداد.
7. مراجعة المسرد من المحاسب ومدير مشروع.
8. Angular والجوال ليس لهما مراجعة بعد لأنهما لم يُبنيا.

## قرارات المالك المسجلة
| التاريخ | القرار | ADR |
| --- | --- | --- |
| 2026-11-17 | إستر منتج مستقل يُباع، وشبيل أول مشترك؛ نقاط البيع وخدمة العملاء ومركز الخدمة داخل النطاق | ADR-018 |
| 2026-11-17 | لا وصول مباشر لأونكس؛ الاستيراد من ملفات يرفقها المالك | ADR-019 (مقترح حتى أول ملف) |
| 2026-11-17 | المستودع تحت git محليًا على جهاز المالك (`main`) | — |
| 2026-11-17 | ابدأ المرحلة التالية؛ والمنتج ينافس SAP وأوراكل ويتكيف بنوع المنشأة وحجمها | ADR-018 (قسم الطموح) |
| 2026-11-17 | تجزئة كلمات المرور PBKDF2-SHA256 بـ600,000 (البند البديل) | ADR-password-hashing |

## ينتظر قرارًا بشريًا
| الموضوع | أين | ما المطلوب |
| --- | --- | --- |
| الترحيلات SQL مرقمة بدل ترحيلات EF Core | `docs/adr/ADR-017-numbered-sql-migrations.md` | قائد التقنية يقبل أو يرفض |
| ADR مفتوحة من الحزمة | `docs/adr/` | `ADR-branch-server-os` و`ADR-approval-auto-and-postpone` مفتوحان (يوقفان المرحلتين 1 و7 فيما يمسانه)؛ `ADR-password-hashing` و`ADR-zatca-egs-units` و`ADR-parallel-run-bounds` مقترحة |
| حزمة ZATCA SDK الحالية | `docs/adr/ADR-zatca-egs-units.md` «نتائج التجربة» | الحزمة المرفقة 3.0.8 أقدم من الحالية (3.4.8، و4.0.0 تجريبية). تُنزَّل الحالية من بوابة مطوري الهيئة لحسم ترتيب وسوم QR 7–9 قبل شريحة الفوترة |
| وصول خارجي | — | ملف تصدير من أونكس (`.dmp` أو CSV/Excel) حين يتوفر، وصيغته تحسم ADR-019 |

## فروق مسجلة بين Angular وWPF
- Angular غير موجود بعد؛ شاشة فحص الاتصال في WPF وحدها.

## ما لم يُختبر ولماذا
- **Angular والجوال وخادم الموقع:** لم تُبنَ.
- **CI:** `.github/workflows/ci.yml` مكتوب ولم يُشغَّل (لا مستودع بعيد).
- **`REPEATABLE READ READ ONLY` للتقارير:** لا تقارير بعد (المرحلة 2).
- **حدود الوحدات على مستوى الجداول** (وحدة لا تقرأ جداول أخرى): FF-03 يفحص المراجع بين التجميعات وطبقات الوحدة، ولا يفحص نصوص SQL بعد.
- **الجوال وiOS والحمل المتزامن:** لم تُشغَّل على أي منها.
- **توقيع ZATCA من إستر نفسه:** التجربة أثبتت أن .NET يعيد إنتاج ما صنعه الـSDK. لم نوقّع بعد فاتورة بمفتاحنا ونمررها على الـSDK، ولم نتصل ببيئة محاكاة الهيئة (تحتاج تسجيل وحدة EGS وشهادة امتثال).

## السرعة المقيسة (نقاط مقبولة لكل دورة)
| الدورة | المخطط | المقبول | ملاحظة |
| --- | --- | --- | --- |
| 1 | — | — | لم تُقدَّر الشرائح بالنقاط بعد؛ لا موعد قبل ثلاث دورات مقيسة (خطة التسليم §5) |
