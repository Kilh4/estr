# دوال اللياقة (بوابات المعمارية)

النوع: ذرية أو شاملة، وعند البناء أو مستمرة (Building Evolutionary Architectures). كل دالة تُضاف في مرحلتها وتبقى بعدها.

| المعرّف | الدالة | النوع | الحد | تبدأ في | الملف |
| --- | --- | --- | --- | --- | --- |
| FF-01 | لا دوائر بين الوحدات | ذرية، بناء | صفر | 0 | `tests/Estr.ArchitectureTests/ComponentMetricsTests.cs` |
| FF-02 | لا `double` ولا `float` ولا `Half` ولا حرفي عشري عائم في كود الإنتاج: المحلل ESTR0002 (خطأ بناء في كل مشروع، بلا استثناء) يفحص الأجسام والتصريحات والتحويلات والوسائط العامة و`typeof` والـlambda والأنماط و`var` المستنتج وأعضاء مثل `Math.Sqrt` و`TimeSpan.TotalSeconds`؛ ويفحص `MoneyTypeTests.cs` توقيعات الأنواع بالانعكاس، ويمنع أي إيقاف لـESTR0002 | ذرية، بناء | صفر | 0 | `eng/Estr.Analyzers/FloatingPointAnalyzer.cs` + `FloatingPointAnalyzerTests.cs` + `FloatingPointPolicyTests.cs` + `MoneyTypeTests.cs` |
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
| FF-17 | لا WebView2 ولا متصفح مضمّن في أي ملف `.csproj` أو `.xaml` أو `.cs` أو `project.assets.json` تحت `src/` ولا في `Directory.Packages.props`، و`Estr.Desktop` مشروع `<UseWPF>true</UseWPF>` (قرار المالك) | ذرية، بناء | صفر | 0 | `DesktopNativeOnlyTests.cs` |
| FF-18a | لا لون خارج رموز التصميم في واجهتي Angular وWPF، والملفات المولَّدة من `design/tokens.json` حديثة (`docs/design/identity.md`) | ذرية، بناء | صفر | 0 | `IdentityTokensTests.cs` + `node tools/design-tokens/build.mjs --check` |
| FF-18b | كل شاشة قياسية في محرك WPF ومحرك Angular، أو مسجلة في `desktop-custom-screens.md` | شاملة، بناء | صفر | 1 | `ScreenParityTests.cs` |
| FF-19 | لا `default(Money)` ولا `default` لنوع `Money` ولا `new Money[n]` بلا عناصر (المحلل ESTR0001 فقط، خطأ بناء في كل مشروع؛ لا علاقة له بـFF-02 الذي صار ESTR0002) | ذرية، بناء | صفر | 0 | `eng/Estr.Analyzers/DefaultMoneyAnalyzer.cs` + `tests/Estr.ArchitectureTests/DefaultMoneyAnalyzerTests.cs` |

تعديل حد في هذا الجدول يحتاج ADR.

## ملاحظات

- **FF-18a وFF-18b:** صفّان مختلفان (رموز التصميم، وتكافؤ الشاشات) كانا يحملان المعرّف نفسه FF-18، فليسا مكررين بل متصادمين. المراجع الخارجية القديمة (`ADR-ui-stack-review.md` و`desktop-custom-screens.md`) تقصد FF-18b، وتُحدَّث عند أول تعديل لها.
- **اختبارات ذاتية (self-tests):** كل دالة تُنفَّذ أيضًا على رسم بياني مصطنع مكسور وتُثبت أنها تفشل، وعلى رسم سليم وتبقى صامتة (`FitnessRulesSelfTests.cs`). القواعد دوال نقية في `FitnessRules.cs` على رسم في الذاكرة؛ الاختبارات الحقيقية تغذّيها بالتجميعات المحمّلة، والاختبارات الذاتية بالرسم المصطنع، فالدالة واحدة.
  - FF-01: دورة A→B→A، ودورة أطول، وحلقة ذاتية.
  - FF-03: وحدة تلمس تنفيذ وحدة أخرى؛ كتلة بناء تصل إلى وحدة أو مضيف أو عميل؛ النواة تعتمد على شيء؛ Contracts تعتمد على غير `Estr.Kernel`؛ تجميعة غير مصنفة؛ و`Domain` يعتمد على `Estr.Application` أو طبقاته اللاحقة (تجميعات حقيقية تُترجم وتُحمَّل وتُفحص بالدالة نفسها).
  - FF-04: وحدة ملموسة مستقرة D=1 تفشل؛ الحد 0.4 شامل (0.4 ينجح)؛ وحدة بلا ترابط (Ca+Ce=0) نتيجتها `n/a` ولا تفشل. الأرقام decimal لا double.
  - FF-17: الماسح يلتقط المتصفح في كل أنواع الملفات ويتجاهل التعليقات.
  - ESTR0002: عشرات المقاطع الموجبة والسالبة، منها عينة الأرشيف (التعليق والنص لا يُعدّان، والاستعمالات الأربعة الحقيقية تُعدّ).
- **FF-03 الجديدة:** `Domain` لا يرجع إلى كتلة `Estr.Application`؛ تجميعات `*.Contracts` لا تشير إلا إلى `Estr.Kernel`؛ كل تجميعة `Estr.*` إنتاجية يجب أن تكون كتلة بناء أو مضيفًا أو عميلًا أو وحدة (Platform أو Modules) أو Contracts، وإلا فشل الاختبار.
- **Contracts والنواة:** تجميعات `*.Contracts` لا تشير إلا إلى `Estr.Kernel` و`Estr.Contracts.Abstractions` (كتلة بناء تعتمد على النواة وحدها وفيها `IUnitOfWork` مع `AuditEntry` و`StoredResponse`). `ICommandContext` و`IIntegrationEvent` في `Estr.Kernel`، ولا واجهة في النواة تُرجع `Task` (دالة FF-03 للنقاء). `Domain` يعتمد على `Estr.Kernel` وBCL ونفسه فقط (قائمة سماح بدل قائمة منع). `IAccessGuard` وسباكة التطبيق (`IUnitOfWorkFactory` و`SystemContext` و`IdempotentCommand`) تبقى في `Estr.Application` لأن `Estr.Web` تستهلكها.
- **سجل التجميعات:** ما نوع كل تجميعة `Estr.*` (كتلة بناء، مضيف، عميل، تكامل، وحدة، Contracts) مكتوب في جدول واحد `tests/Estr.ArchitectureTests/AssemblyRegistry.cs` يشمل المخطط لها (`Estr.Messaging` و`Estr.AiWorker` و`Estr.Hub` و`Estr.Integrations.*`). تجميعة جديدة تُصنَّف بإضافة سطر واحد هناك لا بتعديل القواعد، والتي لا سطر لها تفشل. وهناك قاعدة: وحدة أو Contracts أو تكامل لا تشير إلى مضيف أو عميل.
- **تجميعات الاختبار الذاتي:** تُبنى في الذاكرة (لا ملفات مؤقتة) وتُفحص بالدوال نفسها.
- **سياسة ESTR0001 وESTR0002:** لا استثناء ولا التفاف. المحللان يفحصان الكود المولَّد أيضًا (`Analyze | ReportDiagnostics`)، فلا يُخفي ملفًا رأس `auto-generated` ولا `[GeneratedCode]` ولا `[CompilerGenerated]` ولا `generated_code = true`. ويفشل `FloatingPointPolicyTests` عند: أي `#pragma warning disable` بلا أرقام أو بأرقام ESTR (بما فيها القوائم الممتدة على أسطر)؛ `SuppressMessage` لقاعدة ESTR أو فئة `Estr.Money`؛ علامات التوليد في أي `.cs` (يُحلَّل النص بـRoslyn فلا تلتبس النصوص داخل السلاسل)؛ أي ذكر لـESTR0001 أو ESTR0002 في ملف بناء (`.props` `.targets` `.csproj` `.editorconfig` `.globalconfig` وDirectory.Build.*) عدا سطر `WarningsAsErrors` الوحيد في `eng/analyzers.props`؛ `NoWarn` عبر خاصية أخرى؛ `WarningsNotAsErrors`؛ `RunAnalyzers` أو `RunAnalyzersDuringBuild` بقيمة false؛ `<Analyzer Remove=`؛ شرط على مرجع مشروع المحلل غير الشرط الوحيد الذي يمنع المحلل من الإشارة إلى نفسه؛ `dotnet_analyzer_diagnostic` و`generated_code` في ملفات الإعداد؛ و`-p:NoWarn` و`/nowarn` و`RunAnalyzers` وESTR في مسارات `.github/workflows`. والاستثناء الوحيد سطر `typeof(double)` في `MoneyTypeTests.cs` لأن اختبار الانعكاس يجب أن يسمّي الأنواع. ويشغّل الاختبار نفسه المحللين الحقيقيين على كل ملف `.cs` في `src` و`tests` مع إعلان كل الملفات مولَّدة، ويزرع انتهاكًا ليثبت أنه لا يمر فارغًا.
- **ما يحظره ESTR0002 فوق ما سبق:** `dynamic` كليًا (يخفي `double`)، وأنواع `System.Numerics` العائمة (`Vector2` وVector3 وVector4 وQuaternion وComplex وPlane وMatrix3x2 وMatrix4x4)، و`TypeCode.Double` وTypeCode.Single، ومجموعات الطرق التي تُرجع عائمًا أو تأخذه، و`out _` من نوع عائم. وتحويل عدد صحيح إلى `double` ضمنيًا في وسيط دقيق فلا يُبلَّغ عنه (نتيجة الاستدعاء العائمة هي التي تُبلَّغ)، وهذا القرار مكتوب في نص القاعدة.
- **فترة فحص السلامة:** `AuditModule.IntegrityInterval` يرفض عند بدء التشغيل (برسالة عربية تسمّي الإعداد `Estr:Audit:IntegrityEveryHours` وما يُفعل) القيمة غير الرقمية وما لا يزيد عن صفر وما دون دقيقة وما فوق 168 ساعة (أسبوع).
- **`System.IO` كلها محظورة في Domain** (ملفات ومسارات و`Stream` و`StreamReader` و`StringReader`): القاعدة تستلم مدخلاتها بيانات. قائمة كلمات المرور الشائعة صارت `CommonPasswords` يحمّلها `CommonPasswordsFile` في Infrastructure مرة واحدة ويمررها المعالج إلى `PasswordRules.Validate`. ويبقى `CollectionsMarshal` و`MemoryMarshal` مسموحين (مساعدات مُدارة).
