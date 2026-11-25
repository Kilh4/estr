---
name: estr-module-blueprint
description: "Create or extend an ESTR backend module in C#/.NET: project layout, aggregates, commands, queries, endpoints, contracts, and the rules that keep modules independent. Use when adding a module, a command, a query or an endpoint. هيكل الوحدة في إستر."
---

# هيكل الوحدة

## المشاريع

كل وحدة مجلد تحت `src/Modules/` أو `src/Platform/`، بستة مشاريع:

| المشروع | يحتوي | يعتمد على |
| --- | --- | --- |
| `Domain` | كيانات، قيم، أحداث نطاق، قواعد لا تحتاج قاعدة بيانات | `Estr.Kernel` فقط |
| `Application` | أوامر، استعلامات، معالجات، سياسات، DTO | `Domain`، `Estr.Application`، `Contracts` لوحدات أخرى |
| `Infrastructure` | `DbContext` الوحدة، خرائط EF، ترحيلات، نماذج قراءة | `Application`، `Estr.Persistence` |
| `Api` | مسارات، تحويل الطلب والرد | `Application`، `Estr.Web` |
| `Contracts` | أحداث تكامل، واجهات استعلام يجوز لغيرها استخدامها | `Estr.Kernel` و`Estr.Contracts.Abstractions` فقط (الأخيرة فيها `IUnitOfWork` وحده مع `AuditEntry` و`StoredResponse`) |
| `Tests` | وحدة، حالات ذهبية، تكامل | الكل |

`tests/Estr.ArchitectureTests` يفشل البناء إذا: اعتمد `Domain` على EF أو ASP.NET، أو استعملت وحدة مشروعًا غير `Contracts` من وحدة أخرى، أو ظهر SQL يذكر جدول وحدة أخرى.

## الكيان

```csharp
[BusinessRule("BR-FLW-02")] // quantity received never exceeds what the order line left open
public sealed class PurchaseOrder : AggregateRoot<PurchaseOrderId>
{
    private readonly List<PurchaseOrderLine> _lines = [];
    public DocumentState State { get; private set; } = DocumentState.Draft;
    public PartyId Supplier { get; private set; }
    public Money Net => _lines.Select(l => l.Net).Sum(Currency);

    public Result Receive(PurchaseOrderLineId line, Quantity qty) =>
        State != DocumentState.Approved ? Errors.NotApproved
        : Line(line).Open < qty ? Errors.ExceedsOpenQuantity(Line(line).Open)
        : Line(line).AddReceived(qty);
}
```

- الحالة تتغير بدوال الكيان فقط. لا `set` عام.
- القاعدة التي تحتاج بيانات من خارج الكيان (رصيد موازنة، فترة مالية) تُفحص في المعالج عبر واجهة من `Contracts`، لا داخل الكيان.
- الخطأ المتوقع `Result` برمز ثابت ورسالة عربية. الاستثناء للأعطال فقط.

## الأمر والمعالج

```csharp
public sealed record ApprovePurchaseOrder(PurchaseOrderId Id, int ExpectedVersion) : ICommand<ApprovalOutcome>;

[RequiresPermission(Screens.PurchaseOrder, Actions.Approve)]   // AuthorizationBehavior: job × place × limit
internal sealed class ApprovePurchaseOrderHandler(/* repos, IBudgetCheck, IPostingGateway, IClock */)
    : ICommandHandler<ApprovePurchaseOrder, ApprovalOutcome>
{
    public async Task<Result<ApprovalOutcome>> Handle(ApprovePurchaseOrder cmd, CancellationToken ct) { /* … */ }
}
```

خط المعالجة ثابت ومن `Estr.Application`، بهذا الترتيب: التحقق من الشكل ← الصلاحية والمكان وحد الاعتماد ← منع التكرار ← المعاملة ← التدقيق. المعالج لا يفتح معاملة ولا يفحص صلاحية بنفسه.

## الاستعلام

- يقرأ من نماذج قراءة أو SQL مباشر عبر Dapper داخل `Infrastructure`. لا يحمّل كيانات كاملة لعرض قائمة.
- كل استعلام قائمة يمر بـ`PlaceQueryFilter` (أماكن المستخدم) داخل SQL، لا بعد التحميل.
- ترقيم بالصفحات بحد أقصى معلن. لا قائمة بلا حد.

## المسار

```csharp
group.MapPost("/purchase-orders/{id}/approve", (PurchaseOrderId id, ApproveRequest body, ISender s, CancellationToken ct)
    => s.Send(new ApprovePurchaseOrder(id, body.Version), ct).ToHttp());
```

- الأسماء إنجليزية بصيغة الجمع، والإجراءات أفعال فرعية: `/approve`، `/cancel`، `/reverse`.
- كل طلب كاتب يحمل `Idempotency-Key`، وكل تعديل يحمل الإصدار المتوقع؛ التعارض 409 مع الإصدار الحالي.
- الأخطاء `application/problem+json` برمز ثابت و`detail` عربي.
- العقد `contracts/openapi/estr.v1.yaml` يُولَّد ويُراجع فرقه في كل تغيير. تغيير كاسر يحتاج إصدار مسار جديد.

## التواصل بين الوحدات

| الحاجة | الطريقة |
| --- | --- |
| وحدة تحتاج جوابًا فوريًا من أخرى (هل في الموازنة متسع؟) | واجهة في `Contracts` الوحدة المالكة، تنفَّذ داخلها، تُستدعى داخل المعاملة نفسها |
| وحدة تُعلم الأخرى بما حدث (اعتُمد أمر الشراء) | حدث تكامل في صندوق الصادر |
| أثر مالي | `IPostingGateway` من `Finance.GeneralLedger.Contracts` فقط |

التطبيق واحد وقاعدة البيانات واحدة، فالأثر المالي للمستند يُحفظ معه في معاملة واحدة. الأحداث لما يحتمل التأخير: تنبيه، تقرير، تكامل.

## قائمة الإضافة

- [ ] معرّف BR وحالة ذهبية قبل الكود
- [ ] ترحيل مخطط (`estr-data-postgres`)
- [ ] `[RequiresPermission]` على كل أمر واستعلام
- [ ] اختبار رفض لكل صلاحية ولكل قاعدة
- [ ] المسار في OpenAPI، والعميلان مولَّدان من جديد
- [ ] تعريف الشاشة محدَّث (`estr-screen-engine`)
