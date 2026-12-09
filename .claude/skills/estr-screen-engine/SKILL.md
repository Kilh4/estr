---
name: estr-screen-engine
description: "Define ESTR screens once as JSON and render them in both Angular and WPF; convert the legacy catalog; decide when a screen needs a hand-built centre; apply the ESTR design language. Use when adding or changing any screen. محرك الشاشات."
---

# محرك الشاشات

إستر القديم فيه 978 شاشة يرسمها كود واحد من الكتالوج (`data.js` + `model.js`). هذه الفكرة صحيحة وتبقى. الذي يتغير: التعريف يصير عقدًا له مخطط، مفاتيحه أسماء لا مواضع، والبيانات خلفه جداول typed.

## القرار: تعريف أم مركز؟

| الشاشة | تُبنى |
| --- | --- |
| ملف رئيسي أو مستند بحقول وجدول سطور وإجراءات قياسية | تعريف `*.screen.json` فقط |
| إعدادات وحدة | تعريف |
| قائمة مع تصفية وتصدير | تعريف (جزء `list`) |
| صفحة تجمع بيانات من عدة وحدات، أو لها تفاعل خاص (مطابقة بنكية، توقيع على الشاشة، شجرة الأدوار، مركز المشاريع، نقاط البيع) | مركز يدوي في Angular وفي WPF |

مراكز إستر القديم في `admin4-ui.js`، `site-ui.js`، `control-ui.js`، `contracting-ui.js`، `finance7-ui.js`، `security-ui.js`، `platform-ui.js`، `docs-ui.js`. هذه قائمة ما يُبنى يدويًا.

## شكل التعريف

```json
{
  "id": "procurement.purchase-order",
  "module": "procurement",
  "kind": "document",
  "title": { "ar": "أمر شراء", "en": "Purchase Order" },
  "entity": "PurchaseOrder",
  "permissions": { "screen": "procurement.purchase-order" },
  "header": [
    { "section": "basic", "title": { "ar": "المعلومات الأساسية" }, "fields": [
      { "name": "book", "type": "ref", "source": "numbering.document-book", "label": { "ar": "الدفتر" } },
      { "name": "number", "type": "code", "state": "display", "label": { "ar": "الكود" } },
      { "name": "documentDate", "type": "date", "state": "required", "label": { "ar": "تاريخ التحرير" } },
      { "name": "supplier", "type": "ref", "source": "party.supplier", "state": "required", "label": { "ar": "المورد" } },
      { "name": "net", "type": "money", "state": "display", "moneyClass": "prices", "label": { "ar": "الصافي" } }
    ] }
  ],
  "grids": [
    { "name": "lines", "title": { "ar": "الأصناف" }, "columns": [
      { "name": "item", "type": "ref", "source": "masterdata.item", "state": "required" },
      { "name": "quantity", "type": "quantity", "state": "required" },
      { "name": "unitPrice", "type": "money", "moneyClass": "prices" },
      { "name": "discountPercent", "type": "percent" },
      { "name": "taxCode", "type": "ref", "source": "gl.tax-code" },
      { "name": "lineNet", "type": "money", "state": "display", "moneyClass": "prices" },
      { "name": "costCode", "type": "ref", "source": "projectcontrol.cost-code" }
    ] }
  ],
  "actions": ["save", "submit", "approve", "reject", "cancel", "print", "createFrom:procurement.goods-receipt", "createFrom:procurement.supplier-invoice"],
  "panels": ["fulfilment", "basedOn", "nextStep", "posting", "attachments", "notes", "audit"],
  "list": { "columns": ["number", "documentDate", "supplier", "net", "state"], "filters": ["state", "supplier", "project", "documentDate"] },
  "extraFields": true
}
```

القواعد:

- `name` اسم الخاصية في عقد الخدمة (camelCase)، ثابت لا يتغير بتغير التسمية أو الترتيب.
- `type`: `text`، `code`، `textarea`، `number`، `quantity`، `money`، `percent`، `date`، `time`، `check`، `select`، `ref`. هي أنواع إستر القديم مع فصل `num` إلى أربعة.
- `ref` له `source` صريح دائمًا. لا مرجع بلا مصدر (في القديم 2,400 حقل مرجعي بلا مصدر محدد حسب `coverage-map.md`؛ هذه تُراجع ولا تُنقل عمياء).
- `moneyClass` على كل حقل مالي: `prices`، `billing`، `costs`، `wages`، `cash`، `ledger`. الخادم يحذف القيمة لمن لا يملك الفئة؛ المحرك يعرض مكانها نقاطًا مع سبب الحجب.
- حالة الحقل `state` إلزامية على كل حقل (`contracts/screens/screen.schema.json`): `input` أو `required` أو `display` أو `hidden` أو `highlight`. لا يوجد `required: true` ولا `readOnly` ولا `computed` في المخطط؛ الحقل المحسوب بالخادم يكون `display`، وقواعد `fieldRules` تغيّر الحالة حسب قيمة حقل آخر. المخطط الحالي يغطي مجموعة جزئية: الأنواع `select` و`textarea` و`money` و`text` فقط، وبلا `grids` ولا `ref` بعد. باقي هذا القسم تصميم مستهدف يُضاف إلى المخطط قبل استعماله. الحقل المحسوب يحسبه الخادم. المحرك يعاين فقط ويستبدل معاينته برد الخادم بعد الحفظ.
- `extraFields: true` يسمح بحقول يضيفها العميل، تُحفظ في `extra jsonb`.
- التعريف يُتحقق منه مقابل `contracts/screens/screen.schema.json` في CI، ومقابل عقد OpenAPI: كل `name` موجود في الكيان بالنوع نفسه.

## تحويل الكتالوج

`tools/catalog-converter`:

1. يقرأ `legacy/data.js` ويطبق `model.js` ليحصل على الحقول الفعلية.
2. يقترح `name` لكل تسمية من `docs/glossary.md`؛ ما لا يجد له اسمًا يخرجه في قائمة للمراجعة، ولا يولّد اسمًا من الترجمة الآلية بصمت.
3. يصنف الشاشة: أ (لها كيان typed)، ب (`SimpleMaster`)، ج (مؤجلة).
4. يخرج `*.screen.json` وتقريرًا: كم شاشة في كل طبقة، وكم حقل بلا مصدر.

المخرجات في `contracts/screens/_legacy-catalog/<module>/<id>.screen.json` (978 ملفًا، حالتها `converted-unreviewed`). هذا ليس عقد شاشة حيًا: له مخططه الصارم `contracts/screens/legacy-screen.schema.json` (كل كائن مغلق) ويتحقق منه CI بـ`python tools/screens/verify_legacy.py` على كل الملفات بلا استثناء. تشغيل المحول: `node tools/catalog-converter/convert.ts ../legacy .` (يتطلب نسخة `legacy/` المجاورة ولا يعمل في CI). التوليد حتمي: نفس المسرد ونفس `legacy/` يعطيان ملفات متطابقة بايتًا ببايت. الكتالوج المحفوظ مولَّد بمسرد المرحلة 0؛ بعد توسيع `docs/glossary.md` أعد التوليد.

## المحركان

| | Angular (`web/src/screen-engine`) | WPF (`Estr.Desktop/ScreenEngine`) |
| --- | --- | --- |
| الرسم | `screen-renderer.ts` + `field-rules.ts` | `ScreenRenderer` + `FieldTemplates.xaml` (`DataTemplateSelector`) |
| الحالة | `record.store.ts` (signals) | `RecordViewModel` (MVVM) |
| الجدول | `grid-editor` بتمرير افتراضي | `GridEditor.xaml` بـ`DataGrid` افتراضي |
| المختار | `picker.component` | `PickerControl` |
| العميل | `libs/api-client` مولَّد | `Estr.ApiClient` مولَّد |

سلوك واحد في الاثنين: تبويبات وأقسام قابلة للطي، تنقل بلوحة المفاتيح، تحذير قبل فقد تعديل، تعارض الإصدار يعرض الفرق، الأخطاء عند حقولها، المسودة المحلية عند انقطاع الشبكة. `tests/Estr.ParityTests` يفتح كل تعريف في المحركين ويقارن الحقول والإجراءات الظاهرة.

WPF يزيد: اختصارات إدخال كثيف، طباعة مباشرة، قراءة من موصل الأجهزة. Angular يزيد: تجاوب مع الجوال.

## لغة التصميم

المطلوب واجهة هادئة وواضحة على طريقة Apple، بحركة مقصودة، وليست بمظهر «مولَّد آليًا».

- رموز تصميم واحدة (`web/libs/ui/src/tokens.scss`) تُولَّد منها موارد WPF (`Themes/*.xaml`). لا لون ولا مسافة خارج الرموز.
- هوية إستر: الكوبالت للفعل، وألوان المنشأة من شعارها بتباين 4.5:1 فاتحًا وداكنًا (`legacy/server/theme.cjs`، `brand.css`).
- خطوط إستر القديم (Kufam، IBM Plex Sans Arabic) ملفات داخل الحزمة؛ لا خط من الإنترنت.
- من اليمين لليسار أصلًا. الأرقام والأكواد بخط ثابت العرض ومحاذاة واحدة.
- سطح واحد، حدود رفيعة، ظل خفيف عند الارتفاع فقط. لا تدرجات ولا زجاج ولا بطاقات داخل بطاقات.
- زر فعل أساسي واحد في الشاشة. الأفعال الهدامة بتأكيد يسمّي ما سيُحذف.
- الحركة قصيرة ولها معنى (دخول لوحة، انتقال حالة)، وتحترم إعداد تقليل الحركة.
- حالات كل شاشة مصممة: فارغة بفعل واضح، تحميل بهيكل، خطأ يقول ما العمل، بلا صلاحية.
- لا شاشة فارغة: تعريف بلا حقول لا يُنشر (في القديم 366 شاشة بالنموذج القياسي فقط).
