# نطاق الحالات الذهبية للمرحلتين 2 و3

`phase-2-3.json`: كل قاعدة BR داخل بوابة المرحلتين (55)، بمصدر دليلها: `recorded` (اختبار قديم يسمّيها)، `by-meaning` (السلوك مسجَّل ولا يسمّيها اختبار)، `to_record` (الاختبار القديم موجود ولم يُسجَّل بعد؛ مهمة P0-9). يُحدَّث بـ`node tools/golden-extractor/scope-sync.cjs` بعد أي تسجيل.

التوليد والفحص:

```
node tools/golden-extractor/scope-sync.cjs --check  # النطاق يطابق golden/_recorded/index.json
node tools/golden-extractor/emit-cases.cjs          # يكتب golden/<domain>/BR-*.case.yaml من golden/_recorded (--check لا يكتب، ويعمل بلا ../legacy من legacy-labels.json)
node tools/golden-extractor/emit-docs.cjs           # جداول docs/business-rules من النطاق وحالة كل ملف
node --test tools/golden-extractor/*.test.cjs
python tools/reference-calcs/verify_cases.py        # الطبقات الثلاث: الدليل من سطر التسجيل، فصل المهام (BR-WF03/WF04)، وإعادة التشغيل على estr_ref.py
dotnet test --project tests/Estr.GoldenTests        # سطر coverage: n/55 وسطر schema؛ ESTR_GOLDEN_COVERAGE_STRICT=1 يفشل إن بقي ناقص
```

لا قيمة متوقعة تُكتب باليد. `approved_by` يبقى `PENDING` حتى يوقّع المحاسب (ومدير المشروع لـBR-F*).

خطة المشروع (MASTER-PLAN-2026-11-25، P0-8) تسمّي ملف النطاق `docs/rebuild/phase23-scope.json`؛ مكانه الفعلي هذا المجلد (`golden/scope/phase-2-3.json`)، و`GoldenCoverageTests` يتحقق أن `source.plan` فيه ملف موجود.

المعرّف المكرر في `legacy/docs/business-rules.md` (BR-BK04 وBR-BK05 لقاعدتين لكل منهما) يبقى سطرين في `index.json` (`duplicateId`)، ويحمل سطر النطاق `duplicate_id` بالسؤال المفتوح للمحاسب.
