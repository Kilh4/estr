# قواعد المبلغ والكمية والسعر والتقريب (النواة)

المصدر: الدستور 2 (التقريب نصف إلى الأعلى لكل سطر ثم الجمع)، و`docs/target-architecture.md` §7 (المبلغ numeric(19,4) مع char(3)، والكمية وسعر الوحدة numeric(19,6))، و`.claude/skills/estr-accounting-kernel/SKILL.md`.

**الفكرة:** لا يُقرَّب شيء بصمت. القيمة التي تتجاوز الدقة المسموحة **تُرفض** برمز ثابت ورسالة عربية تقول ماذا يفعل المستخدم. التقريب فعل صريح (`Rounded()` أو `RoundingPolicy`) يُستدعى حيث تُحسب القيمة لا حيث تُخزَّن. إستر 5.0 كان يقرّب خانة زائدة بصمت (`dec()` في `calc.js`)؛ هذا سلوك جديد مقصود، وحالاته الذهبية بانتظار توقيع المحاسب.

| المعرّف | القاعدة | التنفيذ | الاختبار | الحالة |
| --- | --- | --- | --- | --- |
| BR-MNY01 | المبلغ حتى 4 خانات عشرية؛ الخانة الخامسة تُرفض (`money.precision`) ولا تُقرَّب. المقدار المطلق حتى 999,999,999,999,999.9999 (`money.range`). النص على الأسلاك (`ToAmountText`) بخانات العملة فقط، وقيمة غير مقرَّبة تُرفض (`money.not_rounded`) فيقرّب المنادي صراحةً بـ`Rounded()` | `Money.Of`، `Money.Parse`، `Money.ToAmountText` | `MoneyTests`، `golden/kernel/BR-MNY01-money-precision.case.yaml` | منفّذ، الحالة الذهبية بانتظار توقيع المحاسب |
| BR-MNY02 | الكمية حتى 6 خانات عشرية؛ السابعة تُرفض (`quantity.precision`). المقدار المطلق حتى 999,999,999,999.999999 (`quantity.range`). السالب مسموح | `Quantity.Of` | `QuantityTests`، `golden/kernel/BR-MNY02-quantity-precision.case.yaml` | منفّذ، الحالة الذهبية بانتظار توقيع المحاسب |
| BR-MNY03 | سعر الوحدة حتى 6 خانات عشرية؛ السابعة تُرفض (`unit_price.precision`). قاعدة في `RoundingPolicy` لا نوع (YAGNI حتى تصل المشتريات والعقود) | `RoundingPolicy.UnitPriceScale`، `RoundingPolicy.LineTotal` | `RoundingPolicyTests`، `golden/kernel/BR-MNY03-unit-price-precision.case.yaml` | منفّذ، الحالة الذهبية بانتظار توقيع المحاسب |
| BR-MNY04 | إجمالي السطر = الكمية × سعر الوحدة مقرَّبًا نصفًا إلى الأعلى (بعيدًا عن الصفر) إلى خانات العملة، لكل سطر؛ وإجمالي المستند = مجموع الأسطر المقرَّبة لا تقريب المجموع غير المقرَّب | `RoundingPolicy.LineTotal`، `RoundingPolicy.SumOfLines` | `RoundingPolicyTests` (قيم مسجَّلة من `calc.js` في 2026-11-17)، `golden/kernel/BR-MNY04-line-total.case.yaml` | منفّذ، الحالة الذهبية بانتظار توقيع المحاسب |

## المحلل ESTR0001
`default(Money)` و`default` المكتوب لنوع `Money` و`default!` و`new Money[n]` بلا تهيئة تُفشل البناء (الصنف `Money` قيمته الافتراضية `null`، وليست «صفر بعملة مجهولة»). الدالة: FF-19 في `docs/engineering/fitness-functions.md`.
