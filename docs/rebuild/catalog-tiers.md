# تصنيف كتالوج الشاشات (978 شاشة) — مُولَّد

> ولّده `tools/catalog-converter/convert.ts` من `legacy/data.js` و`legacy/model.js`. لا يُعدَّل يدويًا؛ يُعاد توليده.
> التصنيف **اقتراح آلي بقاعدة مكتوبة** ويحتاج مراجعة المالك قبل اعتماده.

## القاعدة
1. وحدة خارج نطاق المقاولات (القرار المحسوم 9، المعمارية §6): `hospital، education، travel، cars، freight، realestate، manufacturing، ecommerce، pos، crm، service` ← **ج مؤجل**.
2. مستند أو حركة (D/T/X) في وحدة أعمال داخل النطاق (`accounting، banks، inventory، purchasing، sales، contracting، projects، assets، payroll، hr، gov`) ← **أ منطق كامل**.
3. ملف رئيسي أو إعداد في وحدة داخل النطاق واسمه مستعمل في منطق الخادم القديم (`server/*.cjs` أو `calc.js`) ← **أ**.
4. مستند في وحدة منصة (basic، admin، ai، mobile) ← **أ** مع علامة مراجعة.
5. الباقي (ملفات رئيسية بسيطة، إعدادات، تقارير) ← **ب محرك شاشات**.

## النتيجة
| الوحدة | الاسم | أ منطق كامل | ب محرك شاشات | ج مؤجل | المجموع |
| --- | --- | --- | --- | --- | --- |
| accounting | الحسابات | 33 | 33 | 0 | 66 |
| admin | إدارة النظام | 3 | 46 | 0 | 49 |
| ai | الذكاء الاصطناعي | 0 | 3 | 0 | 3 |
| assets | الأصول | 35 | 15 | 0 | 50 |
| banks | البنوك | 30 | 15 | 0 | 45 |
| basic | الأساسيات | 11 | 90 | 0 | 101 |
| cars | السيارات | 0 | 0 | 21 | 21 |
| contracting | المقاولات | 42 | 15 | 0 | 57 |
| crm | خدمة العملاء | 0 | 0 | 62 | 62 |
| ecommerce | التجارة الإلكترونية | 0 | 0 | 12 | 12 |
| education | التعليم | 0 | 0 | 18 | 18 |
| freight | إدارة الشحن | 0 | 0 | 11 | 11 |
| gov | التكاملات الحكومية | 2 | 4 | 0 | 6 |
| hospital | إدارة المستشفيات | 0 | 0 | 53 | 53 |
| hr | الموارد البشرية | 23 | 10 | 0 | 33 |
| inventory | المخازن | 42 | 39 | 0 | 81 |
| manufacturing | التصنيع | 0 | 0 | 31 | 31 |
| mobile | تطبيقات الجوال | 0 | 6 | 0 | 6 |
| payroll | الرواتب | 43 | 31 | 0 | 74 |
| pos | نقاط البيع | 0 | 0 | 33 | 33 |
| projects | إدارة المشاريع | 10 | 7 | 0 | 17 |
| purchasing | المشتريات | 12 | 6 | 0 | 18 |
| realestate | العقارات والممتلكات | 0 | 0 | 48 | 48 |
| sales | المبيعات | 21 | 15 | 0 | 36 |
| service | مركز الخدمة | 0 | 0 | 38 | 38 |
| travel | السفر والرحلات | 0 | 0 | 9 | 9 |
| **المجموع** | | **307** | **335** | **336** | **978** |

## الحقول
- الحقول المحوَّلة: 18807. لها اسم من المسرد بمطابقة تامة: 36. بلا اسم (للمراجعة): 18771، بـ4369 تسمية مختلفة في `catalog-unnamed-fields.csv`.
- حقول مرجعية: 8930، كلها `source: null` حتى يُربط كل مرجع بكيان جديد؛ `legacySource` يحفظ هدفها في `server/links.cjs` حيث وُجد.
- حقول `num` قُسمت إلى money/quantity/percent/number بتخمين من التسمية: 1658، كلها معلَّمة `typeGuessed: true`.

## الملفات
- التعريفات: `contracts/screens/_legacy-catalog/<module>/<id>.screen.json` (حالتها `converted-unreviewed`)، ومخططها الصارم `contracts/screens/legacy-screen.schema.json`، والتحقق `python tools/screens/verify_legacy.py`.
- الجدول الكامل لكل شاشة: `docs/rebuild/catalog-tiers.csv`.
