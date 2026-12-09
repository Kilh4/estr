# تكلفة المشروع: الالتزام والعهدة

المصدر: `legacy/docs/business-rules.md` (إستر 5.0) و`docs/rebuild/MASTER-PLAN-2026-11-25.md` البند A2. أمر الشراء يلتزم بموازنة البند والاستلام يفكّه، والعهدة النقدية (المرحلة 3). BR-F06 وBR-F07 لا يسمّيهما اختبار قديم باسمهما فاستُخرجتا بالمعنى وتُعرضان على المحاسب أولًا ثم مدير المشروع.

لا قيمة متوقعة في الحالات تُكتب باليد (AGENTS.md): كلها من `golden/_recorded` أو من `estr_ref.py`، وتوقيع `approved_by` ينتظر المحاسب.

<!-- golden-rules:begin (tools/golden-extractor/emit-docs.cjs) -->
قرار المالك 2026-11-26 (مُلزِم): BR-WF04 «لا يقرر صاحب الطلب في طلبه، ولا مسؤول النظام» يسري على كل اعتماد في هذه القواعد، ومنها القيود وأوامر الشراء والاستلام وفواتير المشتريات والمصروف المقدم وإغلاق العهدة (`docs/business-rules/workflow.md`). حيث اعتمد منشئ المستند مستنده في إستر 5.0، تحمل الحالة الذهبية معتمدًا ثانيًا معلنًا (`substitute_for`) ورفض محاولة المنشئ، والنتيجة القديمة في `difference.legacy_actual` وحدها.

| المعرّف | القاعدة (نص إستر 5.0) | الاختبار القديم | الحالة الذهبية | الحالة |
| --- | --- | --- | --- | --- |
| BR-F01 | لكل بند: المتبقي حتى الإكمال `ETC = الالتزام المفتوح + المتبقي غير الملتزم`، و`EAC = الفعلي (مع العُهد) + ETC`، و`الانحراف = الموازنة المعتمدة − EAC`. بلا تقدير من الفريق يُعرض المتبقي من الموازنة مع علامة «budget». | `legacy/test/control5.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-F01-estimate-to-complete-and-at-completion.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-F02 | الإنجاز بالتكلفة = الفعلي المؤهل ÷ EAC؛ المكتسب = قيمة العقد (مع التغييرات المعتمدة) × الإنجاز؛ الفرق مع المفوتر قبل الضريبة = فوترة زائدة أو مكتسب غير مفوتر. | `legacy/test/control5.test.cjs` (بالمعنى) | `golden/project-cost/BR-F02-progress-by-cost-and-earned-value.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-F03 | تقرير WIP «يتطلب مراجعة» عند EAC صفري، أو قيمة عقد غير معروفة، أو تكلفة دون فوترة، أو تحصيل يتجاوز المفوتر. | `legacy/test/control5.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-F03-wip-report-status.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-F04 | كل تعديل للموازنة إصدار مرقّم بسبب إلزامي (عدا الأول)، والمبلغ الأصلي يبقى ظاهرًا بجانب المعتمد. | `legacy/test/control5.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-F04-budget-versions-with-reason.case.yaml` | مسجَّلة؛ بانتظار المرحلة |
| BR-F05 | مصروف العهدة المعتمد وصرفها وردها تُرحَّل مرة واحدة بقيد متوازن عبر سند قيد معتمد؛ الحساب الناقص يجعل الحالة «بحاجة لربط الحسابات» ولا يُخمَّن حساب. | `legacy/test/control5.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-F05-custody-posted-once-balanced.case.yaml` | مسجَّلة؛ بانتظار المرحلة |
| BR-F06 | أمر الشراء المعتمد يلتزم بالموازنة حسب البند، والاستلام والفاتورة يفكّان الالتزام بحد المفتوح؛ التجاوز تنبيه أو منع حسب الإعداد. | `legacy/test/costs4.test.cjs` (بالمعنى) | `golden/project-cost/BR-F06-purchase-order-commits-budget-by-cost-code.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-F07 | لا يعتمد صاحب العهدة مصروفاته، ولا صرف فوق الرصيد المتاح بعد المعلّق، ولا إغلاق برصيد. | `legacy/test/costs4.test.cjs` (بالمعنى) | `golden/project-cost/BR-F07-custody-holder-never-approves-own-expenses.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-PC01 | صفحة المشروع تجمع العقد والفوترة والتحصيل والمحتجز، الموازنة والالتزام والفعلي والمتوقع، الأوامر المفتوحة، الموقع والعُهد وإعادة العمل، وتنبيهاته؛ لا تخزّن شيئًا. | `legacy/test/control6.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-PC01-project-centre-gathers-everything.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-PC02 | ضوء لكل بُعد (تكلفة، تحصيل، موقع، جودة، برنامج): سليم/انتبه/خطر، و«لا بيانات» حين لا يملك النظام ما يحكم به. | `legacy/test/control6.test.cjs` (بالمعنى) | `golden/project-cost/BR-PC02-project-centre-health-lights.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-PC03 | من خارج مواقع المشروع لا يراه (404)؛ من لا يرى المبالغ يرى الكميات والساعات دونها. | `legacy/test/control6.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-PC03-project-centre-visibility.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-PT01 | مرحلة كل أمر شراء من الاستلامات والفواتير المرتبطة: صدر، جزئي، استُلم، فوتر؛ ومتأخر إذا مضى أكثر من الحد بلا استلام كامل. | `legacy/test/control6.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-PT01-purchase-order-stage-and-lateness.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-PT02 | سجل المورد: عدد الأوامر وقيمتها، نسبة الاكتمال، المتأخر، متوسط أيام حتى أول استلام، والمطالبات عليه؛ تقييم A/B/C ولا تقييم بأقل من أمرين. | `legacy/test/control6.test.cjs` (بالمعنى) | `golden/project-cost/BR-PT02-supplier-record-and-rating.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
| BR-PT03 | تاريخ سعر الصنف من الأوامر المعتمدة: آخر، أدنى، أعلى، متوسط، ولكل مورد. | `legacy/test/control6.test.cjs` (باسمها في الاختبار) | `golden/project-cost/BR-PT03-item-price-history.case.yaml` | سلوك جديد بفرق موثّق؛ بانتظار المرحلة |
<!-- golden-rules:end -->
