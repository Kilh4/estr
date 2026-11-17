---
name: estr-legacy-extraction
description: "Read the legacy ESTR 5.0 Node.js source, locate a business rule and its test, and turn it into a language-neutral golden case and a typed design. Use before porting any behaviour. استخراج القواعد من إستر القديم."
---

# استخراج القواعد من إستر 5.0

إستر القديم مرجع للسلوك، لا للبنية. تنقل منه: القاعدة، مثالها بالأرقام، وحالات الرفض. لا تنقل: المفاتيح الموضعية، التعرف على الأعمدة بالتسمية، ولا بنية `records`.

## خريطة القراءة

| تبحث عن | اقرأ |
| --- | --- |
| من أين يبدأ الطلب وبأي ترتيب تُفحص الأشياء | `server/app.cjs` — `createApp` ثم `handle` |
| الحفظ والإرسال والاعتماد والإلغاء | `server/store.cjs` — `write`، `action` |
| شكل شاشة وحقولها | `data.js` (الكتالوج) عبر `model.js` (`schema`)؛ المفتاح `t0s0-1` = تبويب 0، قسم 0، حقل 1 |
| من أين يأتي كل حقل مرجعي | `server/links.cjs` — `SYNONYMS` |
| الحساب | `calc.js` |
| الترحيل والمخزون | `server/ledger.cjs`، `server/vouchers.cjs`، `server/gl.cjs` |
| الدورات والمتبقي | `server/flow.cjs` (`doc_line_links`)، و`CHAINS` في `server/links.cjs` |
| قاعدة بمعرّفها | `docs/business-rules.md`: المعرّف ← المسار ← ملف الاختبار |
| سبب قرار | `docs/adr/ADR-0xx-*.md` |
| ما لم يُبنَ | `docs/remaining.md`، `docs/coverage-map.md` |

ابدأ من `docs/business-rules.md` لا من الكود: الجدول يعطيك القاعدة ومسارها واختبارها في سطر واحد.

## من الاختبار إلى حالة ذهبية

اختبارات `test/*.test.cjs` تقود النظام عبر HTTP بأسماء الحقول العربية (`test/helpers.cjs`: `F`، `line`، `boot`). الحالة الذهبية تحفظ المعنى وتتخلص من المفاتيح:

المثال التالي يبيّن الشكل فقط؛ أرقامه للتوضيح وليست مسجلة من النظام.

```yaml
id: BR-F06
title: أمر الشراء المعتمد يلتزم بموازنة البند، والاستلام يفك الالتزام
source: { rule: docs/business-rules.md#BR-F06, test: test/costs4.test.cjs, legacy_version: 5.0.0 }
actors:
  buyer:    { job: purchasing_officer, place: project:P-101 }
  approver: { job: project_manager,   place: project:P-101, approval_limit: "500000.00" }
given:
  - budget: { project: P-101, cost_code: "03-CONC", amount: "100000.00" }
when:
  - as: buyer
    do: procurement.purchase_order.create
    with: { supplier: SUP-1, project: P-101, lines: [ { item: CEM-42, qty: "200", unit_price: "150.00", cost_code: "03-CONC" } ] }
    save_as: po
  - as: approver
    do: workflow.approve
    with: { document: $po }
then:
  - query: project_control.forecast
    with: { project: P-101, cost_code: "03-CONC" }
    expect: { committed: "30000.00", actual: "0.00" }
refusals:
  - as: buyer
    do: workflow.approve
    with: { document: $po }
    expect_error: { status: 403 }
```

القواعد:

1. **الأرقام من التشغيل.** شغّل `tools/golden-extractor` على `legacy/` وسجّل ما أعاده النظام فعلًا. لا تكتب `expect` من فهمك للقاعدة. المبالغ نصوص بخانتين كما يعيدها النظام القديم.
2. **أسماء لا مفاتيح.** `supplier`، `qty`، `unit_price` من `docs/glossary.md`. إن غاب المصطلح فأضفه للمسرد أولًا.
3. **حالات الرفض جزء من الحالة.** كل `assert.rejects` أو رد 4xx في الاختبار القديم يصير بندًا في `refusals`.
4. **حالة لكل معرّف BR.** قاعدة بلا اختبار في القديم تُعلَّم `status: needs_example` وتُرفع للمرجع المحاسبي أو صاحب العملية.
5. **لا تنسخ عيبًا.** إن أظهرت الحالة أحد العيوب العشرة (حذف قيود عند الإلغاء، فرق تقريب من الأرقام العائمة)، سجّل النتيجتين: `legacy_actual` و`expected_new` مع سبب الفرق، وانتظر الموافقة.

## من الشاشة إلى كيان

1. شغّل `tools/catalog-converter` للحصول على حقول الشاشة بأسمائها.
2. صنّف كل حقل: يدخل في قاعدة (يصير خاصية typed)، مرجع (يصير مفتاحًا أجنبيًا)، وصفي بلا منطق (يبقى في تعريف الشاشة، ويُخزَّن في عمود `extra jsonb` إن لم يكن له عمود).
3. ابحث عن التسمية في `server/` لتعرف هل يستعملها منطق: `grep -rn "اسم الحقل" legacy/server legacy/calc.js`.
4. اكتب الكيان من القواعد لا من الشاشة. شاشة «أمر شراء» في الكتالوج فيها عشرات الحقول؛ الكيان يحمل ما تحتاجه القواعد، والباقي امتداد.

## ما تسلّمه

- `golden/<domain>/<BR-id>.case.yaml` لكل قاعدة في الشريحة.
- سطور في `docs/business-rules/<domain>.md` بالمعرّف نفسه.
- إضافات `docs/glossary.md`.
- قائمة: قواعد بلا مثال، ونتائج قديمة مشكوك فيها.
