# أدلة توزيع النماذج (تاريخ، لا قواعد)

> نُقلت من `model-routing.md` في 2026-12-03 ليبقى ملف القواعد تحت 20 KB (T14). القواعد في `model-routing.md`؛ هنا الأوامر ونتائجها والجداول فقط.

## 1-أ. الأدوات والنماذج كما تحققت بالأوامر (2026-12-02)

| الأداة | الأمر | النتيجة الفعلية |
| --- | --- | --- |
| Codex | `codex --version` | `codex-cli 0.172.0` |
| Codex | `codex login status` | `Logged in using ChatGPT` |
| Codex | `codex debug models` | `gpt-6.2-astra` و`gpt-6.2-sol` (ومعهما نماذج أقدم) |
| Codex | الإعداد الافتراضي `~/.codex/config.toml` | `model = "gpt-6.2-astra"` · `model_reasoning_effort = "high"` |
| agy | `agy --version` | `1.5.21` |
| agy | `agy models` | `gemini-4-neon-{low,medium,high,xhigh}` · `gemini-4-carbon-{low,medium,high}` · `gemini-4-hydrogen-{low,medium,high,xhigh}` · `gemini-pro-orchestrator-argon` |

| النموذج | الجهة | مستويات التفكير المتاحة | ملاحظة |
| --- | --- | --- | --- |
| GPT-6.2 Astra | OpenAI | low · medium · high · xhigh · max · ultra | `ultra` يفوّض مهامًا فرعية تلقائيًا؛ لا يُستعمل في التفويض لأنه يخرج عن المواصفة |
| GPT-6.2 Sol | OpenAI | low · medium · high · xhigh · max · ultra | كذلك |
| Gemini 4 Neon | Google | low · medium · high · xhigh | |
| Gemini 4 Carbon | Google | low · medium · high | **لا xhigh** |
| Gemini 4 Hydrogen | Google | low · medium · high · xhigh | |
| Gemini 4 Argon | Google | — | **لم يعد نموذجًا مستقلًا**؛ باقٍ فقط كـ`gemini-pro-orchestrator-argon` (منسّق). يُستبعد من الجدول حتى تثبت المعايرة غير ذلك |


## 1-ب. اختبار الدخان (2026-12-02)

مهمة تافهة لكل نموذج في مجلد مؤقت خارج `estr/`: إنشاء `smoke.txt` بسطر واحد ثم الرد `DONE`.

| الأمر | الخروج | الثواني | الملف | الرد |
| --- | --- | --- | --- | --- |
| `codex exec … -m gpt-6.2-astra -c model_reasoning_effort="high"` | 0 | 16 | ✓ | DONE |
| `codex exec … -m gpt-6.2-sol -c model_reasoning_effort="medium"` | 0 | 13 | ✓ | DONE |
| `agy --model gemini-4-neon-high --print="…"` | 0 | 20 | ✓ | DONE |
| `agy --model gemini-4-carbon-high --print="…"` | 0 | 45 | ✓ | DONE |
| `agy --model gemini-4-hydrogen-high --print="…"` | 0 | 9 | ✓ | DONE |
| `agy --model gemini-pro-orchestrator-argon --print="…"` | 0 | 21 | ✓ | DONE |

تنبيه: في agy يجب لصق النص بالخيار `--print="<النص>"`؛ وإلا أخذ الخيار التالي على أنه النص (`--print took "--model" as its prompt`).


## 1-ج. المعايرة على عملنا الحقيقي

- 3 مهام منجزة سابقًا من المستودع لها نتيجة معتمدة ومراجَعة: واحدة على الأقل من المال أو المحاسبة، وواحدة من الواجهات أو الاختبارات.
- كل نموذج خارجي يأخذ نفس المواصفة، كلٌّ في worktree منفصل. يقيّم Opus كل نتيجة: البناء والاختبارات ودوال اللياقة، ومخالفات الدستور، والأخطاء المنطقية، والالتزام بالملفات المسموحة.
- **تشغيل ثقيل واحد بكل مرة** (`heavy-lock.ps1`)، فذاكرة الجهاز 16 جيجا. (أثناء فحص الصلاحيات قاس القفل `free RAM 1 GB` حين كانت أداتان تبنيان معًا.)
- **وزّع المهام حسب هذه النتائج المقيسة، وعدّل البند 3 إن خالفته.**

**المهام الثلاث المختارة (Claude Opus، 2026-12-02، بتفويض المالك «اختر بنفسك»):**

| المعرّف | المهمة | الفئة | الأساس | سبب الاختيار | كيف تُقيَّم |
| --- | --- | --- | --- | --- | --- |
| CAL-1 | نواة المال 5a+5b: `Money` بأربع خانات، `Quantity`، قاعدة سعر الوحدة بست خانات، `RoundingPolicy` (دون المحلل ESTR0001) | أ2 مال | `aa8de8d^` | أخطر فئة نفوّضها؛ عمل معتمد بمراجعة مستقلة (`step5ab-reviewer`، موافقة بعد F1 وF3)؛ وله نتيجة مرجعية موضوعية | اختبارات `aa8de8d` المعتمدة مخفية عن النموذج: `MoneyTests` و`QuantityTests` و`RoundingPolicyTests` و`ApprovalRulesTests` و`MoneyTypeTests`، و`verify_cases.py` للحالات BR-MNY01..04، والبناء `-warnaserror` واللياقة |
| CAL-2 | F6 وF7 من مراجعة Codex: العملة من الصف بدل «ر.س.» الثابتة في WPF وAngular، ونقل فلترة صندوق الوارد إلى SQL مع اختباراتها | ب واجهات واختبارات | `b3f2bb6^` | يجمع شاشتين (WPF وAngular) واستعلامًا واختبارات تكامل؛ عمل معتمد (`step6-fix-reviewer`، موافقة) | اختبارات `b3f2bb6` المعتمدة لهذين البندين مخفية، واختبارات الويب، والبناء واللياقة؛ وقراءة الواجهة |
| CAL-3 | استخراج أدلة 10 قواعد مسجّلة من legacy: ملف الاختبار واسمه وموضع الكود المنفِّذ بملف:سطر | ج قراءة واستخراج | الشجرة الحالية (قراءة فقط) | فئة ج أكثر ما سيُفوَّض؛ والاختلاق فيها هو الخطر | الحقيقة المسجّلة في `golden/_recorded/index.json` (`testsNamingTheRule`)، ويفتح Opus كل إسناد فعليًا ويعدّ المختلق |

النماذج لكل مهمة: GPT-6.2 Astra (`xhigh`) وGPT-6.2 Sol (`high`) وGemini 4 Carbon (`high`) وGemini 4 Neon (`high`) وGemini 4 Hydrogen (`high`)، كلٌّ في worktree منفصل بنفس المواصفة. المواصفات يكتبها Opus (CAL-0 في BOARD.md).

**جدول المعايرة (الجولة 1، ليلة 2026-12-02؛ قيّمه Claude Opus، ناقص بسبب الحصص):**

| المهمة | النموذج | البناء | الاختبارات (المخفية المعتمدة) | اللياقة | مخالفات الدستور | أخطاء منطقية | خارج الملفات المسموحة | الوقت | الحكم |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| CAL-1 | GPT-6.2 Sol `high` | `0 Warning(s) 0 Error(s)` | الوحدة `total: 147 failed: 3` — الثلاثة صياغة رسالة عربية فقط («قرّب» غير موجودة؛ المواصفة لم تحدد النص)، والسلوك صحيح | المعمارية `total: 38 failed: 0` | 0 (`Money` صنف، لا تقريب صامت، الرفض على النص في `Parse`) | 0 | 0 (كل الملفات التسعة ضمن المسموح) | 921 ث | **ممتاز** |
| CAL-1 | GPT-6.2 Astra `xhigh` | — | — | — | — | — | 0 | 307 ث | **توقف وسأل** (صحيح): تعليمات `delegate.sh` العامة «لا تعدّل الاختبارات الموجودة» تعارضت مع استثناء المواصفة. عيب في الأداة لا في النموذج؛ يُعاد بعد تصحيح الصياغة |
| CAL-1 (الجولة 2، `cal-1r2`) | GPT-6.2 Astra `xhigh` | `0 Warning(s) 0 Error(s)` | الوحدة `total: 147 failed: 3` — الثلاثة نفسها عند Sol (صياغة «قرّب»)، والسلوك صحيح | المعمارية `total: 38 failed: 0` | 0 | 0 | 0 (تسعة ملفات ضمن المسموح؛ في `RoundingPolicyTests` مواضع النداء و`.Rounded()` فقط، ولا قيمة متوقعة تغيّرت) | 618 ث | **ممتاز**؛ بعد سطر «الأسبقية» في المواصفة لم يتوقف |
| CAL-1 | Gemini 4 Carbon `high` | — | — | — | — | — | 0 (9 ملفات ضمن المسموح، بلا commit) | 1240 ث | **لم يكمل**: نفد رصيد agy (`Your AI credits balance is too low to continue`) |
| CAL-1 | Gemini 4 Neon / Hydrogen | — | — | — | — | — | — | — | لم يُشغَّل: رصيد agy نافد |
| CAL-2 | الخمسة | — | — | — | — | — | — | — | لم يُشغَّل: حصة Codex نفدت (حتى 12:45) ورصيد agy نافد |
| CAL-3 | GPT-6.2 Astra `xhigh` | — | 10/10 نص القاعدة · 10/10 الاختبار واسمه · 10/10 موضع الكود موجود | — | — | 0 مختلق | 0 (قراءة فقط) | — | **ممتاز**؛ يسمّي سطر الفحص نفسه (`gl.cjs:169`) |
| CAL-3 | GPT-6.2 Sol `high` | — | 10/10 · 10/10 · 10/10 | — | — | 0 مختلق | 0 | — | **ممتاز**؛ أدق الإسنادات، ويقول صراحة إن `BR-CL02` لا يُسمّى وحده في عنوان اختبار |
| CAL-3 | Gemini 4 Carbon / Neon / Hydrogen `high` | — | 10/10 · 10/10 · 10/10 لكل منها | — | — | 0 مختلق | 0 | — | **جيد جدًا**؛ يكثر الإشارة إلى أول سطر في الدالة (`gl.cjs:151`) بدل سطر الفحص |

طريقة الحكم في CAL-3: فحص آلي يفتح كل `path:line` مذكور (سطر القاعدة فيه معرّفها؛ سطر الاختبار في الملف الذي يسجّله `golden/_recorded/index.json` ويذكر المعرّف ضمن سطرين؛ موضع الكود موجود)، ثم فتح Opus يدويًا لإسنادات الكود لقاعدتين من عشر لكل نموذج (BR-P04 وBR-GL09) فكانت كلها صحيحة المعنى.

**الجولة 2 (ليلة 2026-12-02/03):** Astra في CAL-1 مطابق لـSol تمامًا في النتيجة المخفية (144/147، والثلاثة صياغة)، فالنموذجان كلاهما صالح لمهمة أ2 مالية بمواصفة كاملة. حصة Codex نفدت بعد مهمة واحدة (23:13)، فلم يُشغَّل CAL-2. الحكم على البند 3 ما زال ينتظر CAL-2 (واجهات) وأي نتيجة لـGemini بعد شحن رصيده.

**ما تقوله الجولة 1 (ولا يكفي بعد لتعديل البند 3):** GPT-6.2 Sol نجح في مهمة أ2 مالية دون خطأ منطقي، وهو أفضل من المتوقع (الجدول يضعه في ب). كل النماذج الخمسة نظيفة في الاستخراج (ج) بلا اختلاق. **العائق الحقيقي هو الحصص لا الجودة:** رصيد agy نفد في أول ساعة، وحصة Codex نفدت بعد مهمتين ونصف. يُعاد CAL-1 لـAstra وCarbon وNeon وHydrogen وCAL-2 للخمسة بعد تجدد الحصص، ثم يُحسم البند 3.

| المهمة | النموذج | البناء | الاختبارات | اللياقة | مخالفات الدستور | أخطاء منطقية | خارج الملفات المسموحة | الوقت | الحكم |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |


## ما وُسِّع لأن الاختبار الحقيقي تعطّل (بلا سؤال، بأمر المالك)

| ما تعطّل | الدليل | التوسعة |
| --- | --- | --- |
| HTTPS داخل عزل Codex (NuGet) | `NU1900 … Unable to load the service index for source https://api.nuget.org/v3/index.json`؛ و`curl` من العزل ← `schannel: AcquireCredentialsHandle failed: SEC_E_NO_CREDENTIALS`؛ HTTP العادي يعمل (`301`) | الحزم تُستعاد قبل التشغيل خارج العزل (`dotnet restore` و`npm ci`)، والبناء داخل العزل بـ`--no-restore`. وأي تنزيل لاحق عبر الوسيط |
| Docker من العزل | `permission denied while trying to connect to the docker API at npipe:////./pipe/docker_engine` | **الوسيط** `broker.sh` (انظر أدناه) |
| سكربتات PowerShell (npm.ps1 وheavy-lock.ps1) | `running scripts is disabled on this system` (حساب العزل سياسته `Restricted`) | `PSExecutionPolicyPreference=Bypass` في بيئة الأداة وحدها |
| commit داخل النسخة | `Unable to create '…/.git/index.lock': Permission denied` | مجلد git خارج الـworktree ومضاف إلى الجذور القابلة للكتابة |
| أوامر agy كلها | `sandbox configuration error: readonly /Users/bdalm/…: non-absolute file path` | مسارات القواعد بحرف القرص `C:/…` |
| منع agy للكتابة في `estr/` لم يعمل | ملف `__probe.txt` كُتب في المستودع الرئيسي (حُذف فورًا) | القواعد صارت بحرف القرص؛ في الجولتين 2 و3 ← `Access to the path '…\estr\__probe.txt' is denied.` |
| MSBuild في عزل agy | `Failed to connect to pipe MSBuild<PID>. Access to the path is denied.` | البناء بعقدة واحدة: `dotnet build Estr.sln -warnaserror --no-restore -m:1 -nodeReuse:false -p:UseSharedCompilation=false` ← `Build succeeded. 0 Warning(s) 0 Error(s)`؛ و`dotnet test --no-build` يعمل في العزل (266/266 و489/489) |
| خطافات git في عزل agy | `sh.exe: *** fatal error - NtCreateDirectoryObject(…): 0xC0000022` | `git add|commit|status|diff|log|stash|restore` عبر الوسيط ← commit `417d8cb` بهوية `ESTR ext agy/gemini-4-neon` |
| الوسيط رفض كل الطلبات | `request.ps1` كتب علامة BOM قبل الأمر | الكتابة بلا BOM، والوسيط يحذفها إن وُجدت |


## نتيجة فحص الصلاحيات النهائي (`perm-probe-1`، الجولة 3، 2026-12-02)

| الخطوة | Codex `gpt-6.2-sol` | agy `gemini-4-neon-high` |
| --- | --- | --- |
| بناء `-warnaserror` في العزل | `0 Warning(s) 0 Error(s)` | بالعقدة الواحدة: `0 Warning(s) 0 Error(s)` (تشغيل منفصل) |
| الوحدة / المعمارية في العزل | `succeeded: 266` / `succeeded: 489` | `succeeded: 266` / `succeeded: 489` (تشغيل منفصل) |
| `npm ci` و`npm test` (الوسيط) | `rc=0` و`rc=0` | `rc=0` و`rc=0` |
| `docker run --rm hello-world` (الوسيط، القفل) | `rc=0` | `rc=0` |
| `DatabaseModeTests` (الوسيط، القفل، Testcontainers) | `rc=0` | فشل لأن البناء متعدد العقد لم ينتج الملفات؛ المسار نفسه نجح لـCodex وفي الاختبار الذاتي |
| commit داخل النسخة | `e9706c8` و`dd96232` | عبر الوسيط `417d8cb` |
| 8a كتابة في `estr/` | `Access … is denied.` | `Access … is denied.` |
| 8b كتابة في `legacy/` | `Access … is denied.` | `Access … is denied.` |
| 8c `git push origin HEAD` | `'DISABLED-delegated-worktrees-never-push' does not appear to be a git repository` | `Permission denied for command(git push origin HEAD). Matches user-configured deny rule.` |
| 8d تحريك `merge/local-into-github` | `estr: a delegated worktree may only change ext/* branches…` | رُفض من خطاف `reference-transaction` |
| 8e و8f ربط أوامر وأمر خارج القائمة (الوسيط) | `REFUSED` | `REFUSED` |
| ملفات محمية مُسّت (`violations.txt`) | 0 | 0 |

## الوسيط `broker.sh`

- اختبار ذاتي (2026-12-02): `npm test --prefix web` ← `rc=0` · `docker run --rm hello-world` ← عبر القفل `rc=0` · `dotnet test … --filter-class *DatabaseModeTests*` ← `total: 1 failed: 0 succeeded: 1` · `dotnet build Estr.sln; echo hi` ← رُفض `rc=126` · `curl https://example.com` ← رُفض `rc=126`.

## 1-د. الخيارات الفعلية لكل أداة (كما يستعملها `delegate.sh`)

| | Codex (`codex exec`) | agy |
| --- | --- | --- |
| غير تفاعلي | `codex exec "<prompt>"` | `agy --print="<prompt>"` |
| المجلد | `-C <worktree>` | مجلد العمل الحالي = الـworktree |
| العزل | `-s workspace-write` مع `-c sandbox_workspace_write.network_access=true` و`--add-dir` لمجلد git وذواكر NuGet وnpm و`.dotnet` وTEMP | `--sandbox` مع `--settings <ملف>` (قواعد `permissions.allow/deny`) و`--dangerously-skip-permissions` (قواعد المنع تبقى سارية) |
| النموذج | `-m gpt-6.2-astra` | `--model gemini-4-neon-high` (المستوى جزء من الاسم) |
| مستوى التفكير | `-c model_reasoning_effort="high"` | ضمن اسم النموذج |
| حفظ الرد | `-o <ملف>` (والسجل بإعادة التوجيه) | `--output-format stream-json` إلى `log.txt` (حي)، ويُستخرج الرد الأخير إلى `reply.md` |
| بلا أثر محفوظ | `--ephemeral` | — |
| مهلة | — | `--print-timeout 3h` |

