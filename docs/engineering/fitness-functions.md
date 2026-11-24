# دوال اللياقة (بوابات المعمارية)

النوع: ذرية أو شاملة، وعند البناء أو مستمرة (Building Evolutionary Architectures). كل دالة تُضاف في مرحلتها وتبقى بعدها.

| المعرّف | الدالة | النوع | الحد | تبدأ في | الملف |
| --- | --- | --- | --- | --- | --- |
| FF-01 | لا دوائر بين الوحدات | ذرية، بناء | صفر | 0 | `tests/Estr.ArchitectureTests/ComponentMetricsTests.cs` |
| FF-02 | لا `double` ولا `float` في مبلغ أو كمية | ذرية، بناء | صفر | 0 | `MoneyTypeTests.cs` |
| FF-03 | الطبقات تعتمد للداخل، والوحدة لا تلمس جداول أو كود وحدة أخرى | ذرية، بناء | صفر | 0 | `ModuleBoundaryTests.cs` |
| FF-04 | مسافة D لكل وحدة | ذرية، بناء | تنبيه فوق 0.2، وفشل فوق 0.4 (قيم بداية) | 0 | `ComponentMetricsTests.cs` |
| FF-05 | كل جدول مشروع أو إدارة أو سري عليه سياسة RLS | شاملة، بناء | صفر استثناء | 1 | `RlsCoverageTests.cs` |
| FF-06 | كل أمر عابر للوحدات يكتب الصادر في المعاملة نفسها | شاملة، بناء | صفر | 1 | `OutboxSameTransactionTests.cs` |
| FF-07 | لا عتبة اعتماد ولا نسبة مالية حرفية في الكود (مسح للثوابت في وحدات النطاق) | ذرية، بناء | صفر خارج القائمة المسموحة | 1 | `NoHardcodedPolicyTests.cs` |
| FF-08 | كل BR لها حالة ذهبية، وكل حالة تنجح | شاملة، بناء | 100% في نطاق المرحلة | 0 | `golden-runner` |
| FF-09 | كل ناتج قرار يُرجع `ExplainedResult` | ذرية، بناء | صفر | 1 | `ExplainedResultTests.cs` |
| FF-10 | لا مفتاح إطلاق تجاوز تاريخ إزالته | ذرية، بناء | صفر | 1 | `FeatureToggleExpiryTests.cs` |
| FF-11 | أعلى 20 استعلامًا تستعمل الفهرس المتوقع (`EXPLAIN`) | شاملة، بناء | لا Seq Scan على جدول فوق 10 آلاف صف | 2 | `QueryPlanTests.cs` |
| FF-12 | تأخر مزامنة كل موقع، وانحراف مخطط قاعدته عن المركز | شاملة، مستمرة | تنبيه فوق 24 ساعة اتصال بلا مزامنة | 7 | `tests/Estr.FitnessFunctions/SiteSyncLagProbe.cs` |
| FF-13 | فحوص التكامل: مدين = دائن، والأرصدة = الحركات، وسلسلة التجزئة سليمة | شاملة، مستمرة يوميًا | صفر فرق | 2 | `Estr.IntegrityTests` |
| FF-14 | زمن استجابة الواجهة البرمجية وعقودها | ذرية، مستمرة | الشريحة 95 تحت 500 مللي ثانية للقراءة | 6 | مسبار تشغيل |
| FF-15 | خادم الفرع لا يحمل وحدة الهيئة ولا مفاتيح التوقيع | ذرية، بناء | صفر | 7 | `BranchServerCompositionTests.cs` |
| FF-16 | ثنائيات موصل الأجهزة مبنية PIE وNX، ولا `unsafe` إلا في FFI المسجل | ذرية، بناء | صفر | 7 | `device-agent/ci/hardening-check` |
| FF-17 | لا WebView2 ولا متصفح مضمّن في `Estr.Desktop` (قرار المالك) | ذرية، بناء | صفر | 0 | `DesktopNativeOnlyTests.cs` |
| FF-18 | لا لون خارج رموز التصميم في واجهتي Angular وWPF، والملفات المولَّدة من `design/tokens.json` حديثة (`docs/design/identity.md`) | ذرية، بناء | صفر | 0 | `IdentityTokensTests.cs` + `node tools/design-tokens/build.mjs --check` |
| FF-18 | كل شاشة قياسية في محرك WPF ومحرك Angular، أو مسجلة في `desktop-custom-screens.md` | شاملة، بناء | صفر | 1 | `ScreenParityTests.cs` |
| FF-19 | لا `default(Money)` ولا `default` لنوع `Money` ولا `new Money[n]` بلا عناصر (المحلل ESTR0001، خطأ بناء في كل مشروع) | ذرية، بناء | صفر | 0 | `eng/Estr.Analyzers/DefaultMoneyAnalyzer.cs` + `tests/Estr.ArchitectureTests/DefaultMoneyAnalyzerTests.cs` |

تعديل حد في هذا الجدول يحتاج ADR.
