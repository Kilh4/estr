# المسرد: اللغة الموحدة لإستر

يُعتمد هذا المسرد مع المحاسب ومدير مشروع ومسؤول المشتريات. أسماء الكود من العمود الإنجليزي حرفيًا. مصطلح جديد يدخل هنا قبل أن يدخل الكود (Domain-Driven Design).

| العربي | الكود | التعريف | الوحدة |
| --- | --- | --- | --- |
| كيان قانوني | LegalEntity | الشركة أو الفرع المسجل الذي تصدر باسمه القيود والفواتير | Organization |
| وحدة أعمال | BusinessUnit | تعالج معاملات كيان قانوني | Organization |
| مشروع | Project | عقد أو مجموعة عقود لعميل في موقع، له خطة تكلفة | ProjectControl |
| إدارة | Department | مشتريات، معدات، كميات، سلامة، موارد بشرية، داخل مشروع أو المركز | Organization |
| وظيفة | JobPosition | دور في إدارة في مشروع؛ الصلاحية لها لا للشخص | Organization |
| تفويض اعتماد | ApprovalAuthority | حد مالي لفئة مال لشخص بفترة، موقّع | Workflow |
| مسار اعتماد | ApprovalPath | مراحل ومشاركون وقواعد مؤرخة | Workflow |
| إرجاع | Return | إعادة المستند لصاحبه بسبب من قائمة | Workflow |
| قرار جزئي | PartialDecision | قبول جزء بمبلغ أو كمية والباقي يُعكس | Workflow |
| استثناء | ExceptionItem | ما خرج عن قاعدة، له مالك ومهلة ولا يُغلق إلا بقرار | Automation |
| قيد | JournalEntry | مدين = دائن، يُرحَّل مرة ولا يُحذف | GeneralLedger |
| قيد عكسي | ReversalEntry | التصحيح الوحيد لقيد مرحَّل | GeneralLedger |
| فترة | FiscalPeriod | مفتوحة أو مقفلة؛ الإقفال بمراجعة | Close |
| حساب تحكم | ControlAccount | تقاطع WBS مع المسؤول؛ مستوى الميزانية وEVM | ProjectControl |
| هيكل تقسيم العمل | WbsNode | تسليم ← نظام فرعي ← حزمة عمل ← نشاط | ProjectControl |
| رمز التكلفة | CostCode | مشروع-منطقة-نوع عمل-رمز توزيع | ProjectControl |
| رمز التوزيع | DistributionCode | 1 عمالة، 2 مواد دائمة، 3 مؤقتة، 4 معدات مركبة، 5 معدات إنشاء، 8 باطن، 9 غير مباشر | ProjectControl |
| خطة التكلفة | CostPlan | ميزانية المشروع بإصداراتها، والإصدار النشط واحد | ProjectControl |
| بند خطة التكلفة | CostPlanItem | مسودة ← تسعير ← معتمد؛ بعد الاعتماد لا تعديل إلا بأمر تغيير | ProjectControl |
| التزام | Commitment | مبلغ أمر شراء معتمد لم يُفوتر بعد على البند | ProjectControl |
| ارتباط موازنة | BudgetEncumbrance | حجز من الميزانية منذ طلب الشراء | GeneralLedger |
| تكلفة مؤقتة | ProvisionalCost | تكلفة سجلها موقع بلا شبكة، تظهر في EVM لا في القوائم المالية | ProjectControl |
| القيمة المخططة | PlannedValue (PV) | ميزانية العمل المجدول حتى تاريخ | ProjectControl |
| القيمة المكتسبة | EarnedValue (EV) | ميزانية العمل المنجز فعلًا | ProjectControl |
| التكلفة الفعلية | ActualCost (AC) | ما صُرف فعلًا ومؤقتًا | ProjectControl |
| العائم الكلي | TotalFloat | ما يمكن تأخير النشاط به دون تأخير المشروع | ProjectControl |
| المسار الحرج | CriticalPath | سلسلة الأنشطة بعائم صفر | ProjectControl |
| خط الأساس | ScheduleBaseline | البرنامج المعتمد الذي يُقاس عليه، لا يُعدَّل | ProjectControl |
| أمر شراء العميل | ClientPurchaseOrder | التزام العميل داخل المشروع، له أوامر تغيير | Contracting |
| أمر تغيير | VariationOrder | تعديل نطاق أو كمية أو سعر بتقييم مرتب | Contracting |
| مستخلص | ProgressCertificate | تقييم الأعمال المنفذة للعميل، تراكميًا | Contracting |
| مستخلص باطن | SubcontractCertificate | تقييم أعمال مقاول الباطن | Contracting |
| محتجز | Retention | نسبة تُحجز من المستخلص حتى الاستلام والضمان | Contracting |
| دفعة مقدمة | AdvancePayment | تُسترد بنسبة من المستخلصات | Contracting |
| غرامة تأخير | LiquidatedDamages | معدل يومي بسقف بعد شهادة عدم الإنجاز | Contracting |
| تمديد مدة | ExtensionOfTime | يحرك تاريخ الإنجاز ويعفي من الغرامة عنه | Contracting |
| مطالبة | DelayClaim | طلب تعويض بإشعار في المهلة وسجل معاصر | Contracting |
| طلب شراء | PurchaseRequisition | حاجة داخلية قبل اختيار المورد | Procurement |
| مصدر التوريد | SourceOfSupply | فائض مشروع، قائمة مصادر، اتفاقية، منافسة | Procurement |
| مطابقة ثلاثية | ThreeWayMatch | أمر × استلام × فاتورة | Procurement |
| استلام غير مفوتر | GoodsReceiptNotInvoiced | ما استُلم ولم تصل فاتورته | Inventory |
| نوع حركة | StockMovementType | رمز الحركة ومصفوفة أثرها | Inventory |
| ورقة تشغيل | EquipmentTimesheet | ساعات المعدة اليومية ومشغّلها وموقعها | Equipment |
| سعر الساعة الداخلي | HourlyRate | ملكية + تشغيل لمعدة مملوكة | Equipment |
| سجل القيود | ConstraintLog | ما يمنع نشاطًا من دخول الخطة الأسبوعية | SiteOperations |
| نسبة الخطة المنجزة | PercentPlanComplete (PPC) | المنجز من المخطط أسبوعيًا | SiteOperations |
| خادم الفرع | BranchServer | خادم الموقع الذي يعمل بلا شبكة | SiteSync |
| مالك السجل | RecordOwner | الموقع أو المركز الوحيد الذي يكتب السجل | SiteSync |
| وحدة EGS | EgsUnit | وحدة توليد الفواتير ذات الشهادة والعدّاد وسلسلة التجزئة | Integrations.Zatca |
| سياسة مؤرخة | DatedPolicy | قاعدة أو نسبة تسري من تاريخ إلى تاريخ، لا تُعدَّل بل تُستبدل | Configuration |
| جلسة | Session | دخول مستخدم من متصفح أو جهاز؛ تنتهي بعدم النشاط أو بحد أقصى أو بالخروج | Identity |
| رمز الجهاز | DeviceToken | رمز يحمله برنامج ويندوز والجوال بدل الكوكي؛ يُحفظ مجزّأً في الخادم | Identity |
| قفل الحساب | Lockout | منع الدخول باسم بعد محاولات فاشلة لمدة تتضاعف | Identity |
| سياسة الأمان | SecurityPolicy | قيم المنشأة للطول والقفل والجلسات، بيانات لا كود | Identity |
| مشترك | Tenant | منشأة تستعمل إستر ولها مخططها وعنوانها؛ شبيل العربية أول مشترك | Tenancy |
| كيان قانوني | LegalEntity | الجهة التي تصدر الفاتورة الضريبية وتملك الدفاتر، برقمها الضريبي وعنوانها الوطني | Organization |
| وحدة تنظيمية | OrgUnit | عقدة في الهيكل الإداري: المركز الرئيسي أو مديرية أو مشروع أو إدارة | Organization |
| مديرية | Directorate | مستوى إقليمي اختياري بين المركز والمشاريع، يُضاف متى احتيج | Organization |
| وظيفة الإدارة | OrgFunction | ما تعمله الإدارة (مشتريات، معدات، مالية...)؛ المحور الوظيفي | Organization |
| الكيان الفعلي | Effective legal entity | كيان الوحدة نفسها، أو كيان أقرب وحدة فوقها | Organization |
| صلاحية | Permission | فعل واحد مسمّى في الكتالوج (`organization.structure.manage`)، على وحدة أو على المنشأة كلها | Access |
| دور | Role | وصف وظيفة بصلاحيات؛ الجاهز لا يتغير، والمخصص لا يُعدَّل بعد إنشائه | Access |
| إسناد | Assignment | مستخدم × دور × وحدة، مع بداية ونهاية اختيارية؛ يغطي الوحدة وما تحتها | Access |
| لا تصعيد | No escalation | لا يمنح أحد ما لا يملكه هو على تلك الوحدة | Access |
| مسؤول النظام | System administrator | الدور `system_administrator` في المركز الرئيسي | Access |
| سلسلة التجزئة | Hash chain | كل سطر تدقيق يحمل تجزئة السطر قبله، فالتعديل يكسر ما بعده | Audit |
| نقطة تثبيت | Audit anchor | ملف موقّع خارج القاعدة يقول: سجل هذا المشترك بلغ السطر كذا بتجزئة كذا في وقت كذا | Audit |
| فحص السلامة | Integrity run | إعادة حساب السلسلة ومقارنتها بنقاط التثبيت؛ يومي وعند الطلب، ويُحفظ | Audit |
| مراجع | Auditor | دور جاهز يقرأ السجل ويفحصه ولا يغيّر شيئًا | Access |
| قائمة | Choice list | مجموعة خيارات برموز ثابتة يختار منها المستخدم؛ المستند يحفظ الرمز | Lists |
| قائمة نظام | System list | قائمة عناصرها للبرنامج وحده لأنه يحسب بكل عنصر | Lists |
| قائمة قابلة للإضافة | Extensible list | عناصر البرنامج وتضيف المنشأة عناصرها في مساحتها | Lists |
| قائمة المنشأة | Tenant list | قائمة تنشئها المنشأة لنفسها، رمزها يبدأ بـ`x_` | Lists |
| يُعامَل مثل | Behaves like | عنصر المنشأة الذي يأخذ منطق عنصر من عناصر البرنامج | Lists |
| تاريخ العمل | Business date | اليوم بتوقيت السعودية، بلا وقت | Kernel |
| مسار اعتماد | Approval route | خطوات اعتماد لنوع مستند في وحدة وما تحتها، بنسخ مؤرخة | Workflow |
| خطوة اعتماد | Approval step | دور ونطاق مبلغ؛ يقررها حامل الدور على وحدة الطلب | Workflow |
| طلب اعتماد | Approval request | مستند أُرسل للاعتماد بخطوات مجمّدة من النسخة السارية | Workflow |
| طلب اعتماد عام | General request | موضوع ومبلغ في وحدة يُرسل للاعتماد بلا وحدة أعمال | Workflow |
| فصل المهام | Separation of duties | لا يقرر صاحب الطلب ولا يعتمد شخص خطوتين | Workflow |
| قائمة الاستثناءات | Exceptions list | ما تعذّر إكماله وحده، بمالك وموعد استحقاق، يُغلق بسبب مكتوب | Workflow |
| مالك المسار | Route owner | من يتسلم بنود الاستثناء لمسار اعتماد | Workflow |
| المدقق قبل الإرسال | Pre-send check | يعرض المسار والأسماء والمشكلات قبل الإرسال دون كتابة | Workflow |
| إرجاع للاستيضاح | Return for answer | يعيد من يقرر الطلبَ لصاحبه بسبب، فيرد ويعود للخطوة نفسها | Workflow |
| اعتماد جزئي | Partial approval | اعتماد مبلغ أقل من المطلوب بسبب، ولا ترفعه خطوة بعده | Workflow |
