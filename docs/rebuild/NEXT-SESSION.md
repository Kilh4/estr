# الجلسة القادمة: Claude Code على جهاز المالك

> كُتب 2026-11-24 بعد دمج نسخة الجهاز مع GitHub. يُقرأ بعد `AGENTS.md` و`STATE.md`.

## 1. ربط مجلد الجهاز بـGitHub (مرة واحدة)

في PowerShell:

```powershell
cd C:\Users\bdalm\estr-workspace\estr
git remote add origin https://github.com/Kilh4/estr.git
git fetch origin
git checkout -B merge/local-into-github origin/merge/local-into-github
Remove-Item _estr.bundle
```

`main` المحلي جزء من تاريخ هذا الفرع، فلا يضيع شيء. بعد دمج الـPR في GitHub: `git checkout main; git pull`.

## 2. تشغيل Claude Code داخل المجلد

```powershell
cd C:\Users\bdalm\estr-workspace\estr
claude
```

إن لم يكن مثبتًا: من https://code.claude.com/docs/en/setup (يحتاج اشتراك Pro أو Max أو Team أو Enterprise).

## 3. Ruflo (إضافات Claude Code فقط)

داخل Claude Code:

```text
/plugin marketplace add ruvnet/ruflo
/plugin install ruflo-core@ruflo
/plugin install ruflo-swarm@ruflo
```

- **لا** يُشغَّل `npx ruflo init` في هذا المستودع: يكتب `CLAUDE.md` وhooks خاصة به فوق قواعد المشروع. إن احتيج لاحقًا، فعلى فرع منفصل، ثم يُعاد `CLAUDE.md` و`AGENTS.md` كما هما.
- Ruflo لا يضيف توكنات. يستعمل حدود اشتراك Claude نفسه، وتشغيل عدة وكلاء معًا يستهلك أكثر لا أقل.
- وكلاء Ruflo يخضعون لـ`AGENTS.md` مثل أي جلسة، ومنها: مراجعة كل شريحة بوكيل لم يكتب كودها، ولا «نجح» بلا أمر ونتيجته.

## 4. أول مهمة لـClaude Code (الصقها كما هي)

```text
اقرأ AGENTS.md ثم docs/rebuild/STATE.md ثم docs/rebuild/NEXT-SESSION.md.
أنت على الفرع merge/local-into-github. نفّذ بالترتيب، وسجّل كل أمر ونتيجته الفعلية في STATE.md:
1) dotnet build Estr.sln -warnaserror ثم كل الاختبارات. أصلح ما ينكسر من التزامات الدمج والهوية
   (App.xaml، Themes/Tokens.xaml، الخطوط المضمّنة، IdentityTokensTests) دون إضعاف أي اختبار.
2) شغّل البرنامج (Estr.Api ثم Estr.Desktop) وتأكد أن الخطوط والألوان ظهرت، والتقط صورة للنافذة.
3) حقق في "Audit integrity FAILED for tenant shabeel: 1 finding(s)" على estr_dev قبل أي عمل جديد.
4) Testcontainers لاختبارات التكامل (قاعدة المالك). Docker موجود على هذا الجهاز. أخبرني قبل إضافة الحزمة.
5) نواة المال من archive/github-phase0: حد 4 خانات في Money، ونوع Quantity، وحد سعر الوحدة 6 خانات،
   مع إبقاء Money صنفًا (class). ثم حوّل مبالغ وحدة الاعتمادات من decimal إلى Money، والتوقيت إلى DateTimeOffset.
6) مراجعة مستقلة لالتزام Codex dd3b128 بوكيل لم يكتبه.
7) افتح PR من merge/local-into-github إلى main ولا تدمجه بنفسك.
```

## ما لم يُشغَّل بعد الدمج

- بناء .NET والاختبارات: البيئة السحابية التي دمجت لا تصل إلى NuGet. أول نتيجة هي CI على GitHub لهذا الفرع، ثم الأمر رقم 1 أعلاه.
- برنامج ويندوز بعد تغيير الخطوط والألوان: لم يُشغَّل.
