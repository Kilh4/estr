# سجل الليل

- 2026-12-02 08:21:40 المشغّل الليلي بدأ (pid 30324)

## وردية Claude (Opus 5.5) — 2026-12-02 من 08:24

### CI-WIN1
- السبب الجذري من سجل CI `46814029464`: `Assert.Throws() Failure: Exception type was not an exact match · Expected: PostgresException · Actual: NpgsqlException : Exception while reading from stream ---- IOException: Unable to read data from the transport connection: An existing connection was forcibly closed by the remote host.` على خادم PostgreSQL ويندوز يُغلق المقبس عند رفض كلمة المرور فيصل العميلَ «إعادة تعيين» قبل أن يقرأ خطأ `28P01` الذي أرسله الخادم. سباق في النقل على ويندوز، لا في كودنا. الاختباران الوحيدان اللذان يعتمدان على نوع الخطأ عند كلمة مرور خاطئة: `DeploymentRolesTests.cs:59` و`:251` (`grep 28P01|wrong-password|PostgresException)` في `tests/`).
- الإصلاح في الاختبار فقط، دون إضعاف: كل محاولة يجب أن تفشل، ولا تنجح أي محاولة دخول، ويجب أن يُرى رفض الخادم (`28P01` / `PostgresException`) مرة واحدة على الأقل؛ المحاولة التي يقطعها النقل (IOException/SocketException) تُعاد حتى 5 مرات. وفي دورة الصادر: كل دورة تفشل لكل المشتركين، ويُرى رفض الخادم لـ«shabeel» في دورة واحدة على الأقل.
- `dotnet build Estr.sln -warnaserror --artifacts-path artifacts/night` ← `0 Warning(s) 0 Error(s)`
- عبر `heavy-lock.ps1`: `dotnet test --no-build --artifacts-path artifacts/night --project tests/Estr.IntegrationTests --filter-class '*DeploymentRolesTests*'` ← `total: 5 failed: 0 succeeded: 5` (وضع الحاوية)
- `dotnet test --no-build … --project tests/Estr.UnitTests` ← `total: 266 failed: 0` · `… tests/Estr.ArchitectureTests` ← `total: 489 failed: 0`
- لم يُشغَّل محليًا بوضع الخادم الخارجي (يحتاج كلمة مرور الخادم المحلي، والأسرار ممنوعة ليلًا)؛ التحقق على ويندوز من CI بعد الرفع.

### CAL-0 (مواصفات المعايرة)
- `.work/cal-1/SPEC.md` (نواة المال على `cal/base-1` = `aa8de8d^`)، `.work/cal-2/SPEC.md` (F6+F7 على `cal/base-2` = `b3f2bb6^`)، `.work/cal-3/cal-3.md` (أدلة 10 قواعد، قراءة فقط)، وطريقة الحكم المخفية `.work/cal-0/EVAL.md`.
- `git branch -f cal/base-1 aa8de8d^` ← `bfd53dc` · `git branch -f cal/base-2 b3f2bb6^` ← `1f14157`.
- المشغّل `.work/cal-0/run-all.sh` بدأ 08:32 (pid 12684)، أول سطر في سجله: `start cal-1 codex gpt-6.2-astra xhigh (base cal/base-1)`.

### FIX-SQL1 (مصنّف SQL في تجربة المزامنة)
- قبل الإصلاح، الاختبارات الجديدة (أمر ثانٍ بعد `;`، أو مخفي خلف تعليق، في `Classify` و`ReadAsync`): `dotnet test … --filter-class '*SyncSpikeRegistryTests*'` ← `total: 30 failed: 9 succeeded: 21`.
- الإصلاح: `EffectWriter.OneStatement` يقبل `;` واحدة في الآخر فقط، ويرفض أي `;` أخرى أو `--` أو `/*` قبل التصنيف وقبل القراءة.
- `dotnet build Estr.sln -warnaserror --artifacts-path artifacts/night` ← `0 Warning(s) 0 Error(s)`
- `… --filter-class '*SyncSpikeRegistryTests*'` ← `total: 30 failed: 0 succeeded: 30`
- عبر `heavy-lock.ps1`: `… --filter-class '*SyncSpike*'` ← `total: 58 failed: 0 succeeded: 58` (`free RAM 1.7 GB`)
- الوحدة `total: 266 failed: 0` · المعمارية `total: 489 failed: 0`
- 2026-12-02 08:43:01 وردية 1 · القائد claude (claude (session default, --continue)) · حد الاستخدام حتى 10:40 · السجل `C:\Users\bdalm\AppData\Local\Temp\claude\9051345d5a0e7ce1\26d902f5-8c79-4554-9234-48eb287caa0e\scratchpad\night\logs\20261202-082441-claude.jsonl`
- 2026-12-02 09:05:36 وردية 2 · القائد codex (gpt-6.2-astra xhigh) · حد الاستخدام حتى 12:45 · السجل `C:\Users\bdalm\estr-workspace\estr\.work\night\shifts\20261202-084302-codex-gpt-6.2-astra\log.txt`
- 2026-12-02 09:17:32 وردية 3 · القائد agy-carbon (gemini-4-carbon high) · حد الاستخدام حتى 09:47 · السجل `C:\Users\bdalm\estr-workspace\estr\.work\night\shifts\20261202-090537-agy-gemini-4-carbon\log.txt`
- 2026-12-02 09:17:44 وردية 4 · القائد agy-neon (gemini-4-neon high) · حد الاستخدام حتى 09:47 · السجل `C:\Users\bdalm\estr-workspace\estr\.work\night\shifts\20261202-091732-agy-gemini-4-neon\log.txt`
- 2026-12-02 09:48:14 وردية 5 · القائد claude (claude (session default, --continue)) · حد الاستخدام حتى 10:40 · السجل `C:\Users\bdalm\AppData\Local\Temp\claude\9051345d5a0e7ce1\26d902f5-8c79-4554-9234-48eb287caa0e\scratchpad\night\logs\20261202-094733-claude.jsonl`
- 2026-12-02 09:48:23 وردية 6 · القائد agy-carbon (gemini-4-carbon high) · حد الاستخدام حتى 10:18 · السجل `C:\Users\bdalm\estr-workspace\estr\.work\night\shifts\20261202-094814-agy-gemini-4-carbon\log.txt`
- 2026-12-02 09:48:37 وردية 7 · القائد agy-neon (gemini-4-neon high) · حد الاستخدام حتى 10:18 · السجل `C:\Users\bdalm\estr-workspace\estr\.work\night\shifts\20261202-094823-agy-gemini-4-neon\log.txt`
- 2026-12-02 10:18:56 وردية 8 · القائد claude (claude (session default, --continue)) · حد الاستخدام حتى 10:40 · السجل `C:\Users\bdalm\AppData\Local\Temp\claude\9051345d5a0e7ce1\26d902f5-8c79-4554-9234-48eb287caa0e\scratchpad\night\logs\20261202-101823-claude.jsonl`
- 2026-12-02 10:19:10 وردية 9 · القائد agy-carbon (gemini-4-carbon high) · حد الاستخدام حتى 10:49 · السجل `C:\Users\bdalm\estr-workspace\estr\.work\night\shifts\20261202-101856-agy-gemini-4-carbon\log.txt`
- 2026-12-02 10:19:19 وردية 10 · القائد agy-neon (gemini-4-neon high) · حد الاستخدام حتى 10:49 · السجل `C:\Users\bdalm\estr-workspace\estr\.work\night\shifts\20261202-101910-agy-gemini-4-neon\log.txt`

## وردية Claude — 2026-12-02 من 10:40 (بعد حد 5 ساعات من 08:43 إلى 10:40)

- حال البدلاء أثناء الحد: Codex قاد وردية 09:05 ثم بلغ حده حتى 12:45 (بلا commit على `night/2026-12-02`)؛ agy كل وردية تنتهي خلال ثوانٍ: `error: Your AI credits balance is too low to continue.` و`RESOURCE_EXHAUSTED (code 429)` — رصيد نافد لا حد مؤقت.

### P0-9 (التسجيل)
- `node tools/golden-extractor/extract.cjs --legacy ../legacy --out golden/_recorded --files ageing5,fi6,audit14,control5,control6,costs4` ← `ageing5 pass 1 fail 0 · audit14 pass 2 · control5 pass 5 · control6 pass 2 · costs4 pass 2 · fi6 pass 4` · `{"files":16,"ran":6,"pass":16,"fail":0,"rules":173,"rulesWithRecordedTests":75,"rulesNamedInATest":68}`
- `node tools/golden-extractor/scrub.cjs golden/_recorded --check` ← `{"files":33,"changed":0,"mode":"check"}`
- `python tools/secrets/scan_recorded.py golden/_recorded` ← `scanned 33 files, 60 findings` (المفاتيح `key` و`termsKey`: أسماء فحوص audit14، ورموز شروط الدفع N30/D210/INS3 في fi6، ورمز تكلفة في control6 — بيانات عمل لا أسرار). أُضيفت القيم بعينها إلى `ALLOWED_BUSINESS` (قرار أمن أ1 أخذه Opus) ← `scanned 33 files, 0 findings` · `python tools/secrets/test_scan_recorded.py` ← `Ran 5 tests … OK`
- `node tools/golden-extractor/scope-sync.cjs` ← `scope-sync: 21 rules updated` · `node tools/golden-extractor/emit-cases.cjs` ← `Error: BR-R02 is in scope with recorded evidence but has no entry in emit-specs.cjs` — يلزم 21 مدخلًا في `emit-specs.cjs` قبل أي commit (فحص CI `emit-cases --check` سيفشل بدونها). التسجيلات وتعديل الفاحص في الشجرة غير محفوظة عمدًا.

### CAL-4 (تقييم الجولة 1)
- CAL-1 Sol في نسخة تقييم بالاختبارات المخفية من `aa8de8d`: `dotnet build Estr.sln -warnaserror` ← `0 Warning(s) 0 Error(s)` · الوحدة `total: 147 failed: 3 succeeded: 144` (الثلاثة `Assert.Contains() Failure: … Not found: "قرّب"` — صياغة رسالة) · المعمارية `total: 38 failed: 0`.
- CAL-3: فاحص آلي لكل إسناد (`/tmp/cal3check.py`) ← الخمسة `stmt_ok 10, test_ok 10, code_exists 10, code_bad 0`؛ وفتح يدوي لإسنادات BR-P04 وBR-GL09 لكل نموذج: صحيحة المعنى.
- النتائج في `docs/engineering/model-routing.md` §1-ج.
