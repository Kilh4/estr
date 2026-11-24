using System.Collections.ObjectModel;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Estr.ApiClient;
using Estr.Desktop.ScreenEngine;

namespace Estr.Desktop;

/// <summary>Where the desktop program finds the server. Read from the environment until the installer writes a settings file (phase 8).</summary>
public sealed record ServerSettings(Uri BaseAddress, string TenantHost)
{
    public static ServerSettings FromEnvironment() => new(
        new Uri(Environment.GetEnvironmentVariable("ESTR_API_URL") ?? "http://localhost:5080/"),
        Environment.GetEnvironmentVariable("ESTR_TENANT_HOST") ?? "shabeel.localhost");
}

/// <summary>One line of the company tree as the window shows it.</summary>
public sealed record OrgTreeItem(string Title, string Detail, IReadOnlyList<OrgTreeItem> Children)
{
    public static OrgTreeItem From(OrgTreeNode node)
    {
        var entity = node.LegalEntity is null
            ? "بلا كيان قانوني"
            : node.LegalEntityInherited ? $"يتبع {node.LegalEntity.Name} (موروث)" : $"يتبع {node.LegalEntity.Name}";
        var function = node.FunctionName is null ? string.Empty : $" · {node.FunctionName}";
        var closed = node.Status == "closed" ? " · مغلقة" : string.Empty;
        return new OrgTreeItem($"{node.Code} — {node.Name}", $"{node.KindName}{function} · {entity}{closed}", node.Children.Select(From).ToList());
    }
}

/// <summary>A list in the picker.</summary>
public sealed record ListChoice(string Code, string Title, string Note)
{
    public static ListChoice From(ChoiceListSummary s)
    {
        var adding = s.List.CanAddItems ? string.Empty : " لا تُضاف لها عناصر لأن البرنامج يعمل على عناصرها.";
        return new ListChoice(s.List.Code, $"{s.List.Name} — {s.List.LevelName}", $"{s.List.Description} {s.InForce} عنصرًا ساريًا من {s.Items}.{adding}".Trim());
    }
}

/// <summary>One item of a list as the window shows it.</summary>
public sealed record ChoiceItemRow(string Title, string Detail)
{
    public static ChoiceItemRow From(ChoiceItemInfo i, IReadOnlyDictionary<string, string> names)
    {
        static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var origin = i.IsProduct ? "من البرنامج" : "أضافته المنشأة";
        var state = i.State switch
        {
            "upcoming" => $"يبدأ في {Day(i.ValidFrom)}",
            "ended" => $"انتهى في {Day(i.ValidTo!.Value)}",
            _ => i.ValidTo is { } end ? $"سارٍ حتى {Day(end)}" : "سارٍ",
        };
        var like = i.BehavesLike is { } b ? $" · يُعامَل مثل «{names.GetValueOrDefault(b, b)}»" : string.Empty;
        return new ChoiceItemRow(i.Name, $"{i.Code} · {origin} · {state}{like}");
    }
}

/// <summary>A unit a request can be sent in.</summary>
public sealed record UnitChoice(Guid Id, string Title)
{
    public static IEnumerable<UnitChoice> Flatten(OrgTreeNode node, int depth = 0)
    {
        if (node.Status == "active")
        {
            yield return new UnitChoice(node.Id, new string(' ', depth * 2) + $"{node.Code} — {node.Name}");
        }

        foreach (var child in node.Children.SelectMany(c => Flatten(c, depth + 1)))
        {
            yield return child;
        }
    }
}

/// <summary>An approval request in a list.</summary>
public sealed record ApprovalRow(Guid Id, int? Step, string Title, string Detail, Guid DocumentId, string Status, string DocumentType = "")
{
    public static ApprovalRow From(ApprovalSummary a) => new(
        a.Id, a.PendingStep, $"{a.DocumentRef} — {a.Amount} {a.CurrencyName}",
        $"{a.DocumentTypeName} · {a.StatusName}{(a.PendingStepName is { } step ? $" · الخطوة: {step}" : string.Empty)} · أُرسل {a.RequestedAt.ToLocalTime():yyyy-MM-dd HH:mm}", a.DocumentId, a.Status, a.DocumentType);
}

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly HttpClient http;
    private readonly EstrApiClient client;

    // One key per intended ping: a retry after a timeout reuses it, so the server answers once (constitution 4).
    private string pendingKey = Guid.NewGuid().ToString();

    [ObservableProperty]
    private string message = "مرحبًا من برنامج ويندوز";

    partial void OnMessageChanged(string value) => pendingKey = Guid.NewGuid().ToString();

    [ObservableProperty]
    private string status = string.Empty;

    [ObservableProperty]
    private string username = string.Empty;

    [ObservableProperty]
    private string signedInAs = string.Empty;

    [ObservableProperty]
    private Visibility signInVisibility = Visibility.Visible;

    [ObservableProperty]
    private Visibility pingVisibility = Visibility.Collapsed;

    [ObservableProperty]
    private Brush statusBrush = Brushes.Black;

    [ObservableProperty]
    private string treeWarning = string.Empty;

    [ObservableProperty]
    private string myAccess = string.Empty;

    [ObservableProperty]
    private string recentActivity = string.Empty;

    [ObservableProperty]
    private Brush recentActivityBrush = Brushes.Black;

    public ObservableCollection<OrgTreeItem> Tree { get; } = [];

    public ObservableCollection<ListChoice> Lists { get; } = [];

    public ObservableCollection<UnitChoice> Units { get; } = [];

    public ObservableCollection<ApprovalRow> Inbox { get; } = [];

    public ObservableCollection<ApprovalRow> MyRequests { get; } = [];

    [ObservableProperty]
    private ApprovalRow? selectedInbox;

    [ObservableProperty]
    private ScreenForm? decisionForm;

    private readonly Dictionary<(Guid Request, int Step), ScreenForm> decisionDrafts = [];

    [ObservableProperty]
    private string approvalDetail = string.Empty;

    [ObservableProperty]
    private UnitChoice? newRequestUnit;

    [ObservableProperty]
    private string newRequestSubject = string.Empty;

    [ObservableProperty]
    private string newRequestAmount = string.Empty;

    [ObservableProperty]
    private string newRequestDetails = string.Empty;

    [ObservableProperty]
    private string approvalsNote = string.Empty;

    [ObservableProperty]
    private string myExceptions = string.Empty;

    [ObservableProperty]
    private ApprovalRow? selectedMine;

    [ObservableProperty]
    private string responseText = string.Empty;

    [ObservableProperty]
    private string myRequestDetail = string.Empty;

    [ObservableProperty]
    private bool mayRespond;

    private (Guid Unit, string Subject, string Details, string Amount)? lastRequest;
    private string requestKey = string.Empty;
    private (Guid Request, string Text)? lastResponse;
    private string responseKey = string.Empty;

    partial void OnSelectedMineChanged(ApprovalRow? value)
    {
        ResponseText = string.Empty;
        _ = ShowMyRequestCommand.ExecuteAsync(null);
    }

    partial void OnSelectedInboxChanged(ApprovalRow? value) => _ = ShowApprovalCommand.ExecuteAsync(null);

    public ObservableCollection<ChoiceItemRow> Items { get; } = [];

    [ObservableProperty]
    private ListChoice? selectedList;

    [ObservableProperty]
    private bool showAllItems;

    [ObservableProperty]
    private string listNote = string.Empty;

    partial void OnSelectedListChanged(ListChoice? value) => _ = LoadItemsCommand.ExecuteAsync(null);

    partial void OnShowAllItemsChanged(bool value) => _ = LoadItemsCommand.ExecuteAsync(null);

    public MainViewModel(ServerSettings settings)
        : this(settings, new HttpClientHandler())
    {
    }

    internal MainViewModel(ServerSettings settings, HttpMessageHandler handler)
    {
        http = new HttpClient(handler) { BaseAddress = settings.BaseAddress, Timeout = TimeSpan.FromSeconds(15) };
        client = new EstrApiClient(http, settings.TenantHost);
    }

    /// <summary>Never throws: every failure becomes an Arabic status line (called from a UI event handler).</summary>
    public async Task SignInAsync(string password, CancellationToken cancellationToken)
    {
        Status = "جارٍ الدخول…";
        StatusBrush = (Brush)Application.Current.Resources["Estr.Muted"];
        try
        {
            var user = await client.SignInAsync(Username, password, cancellationToken);
            decisionDrafts.Clear();
            lastRequest = null;
            lastResponse = null;
            SelectedMine = null;
            SelectedInbox = null;
            DecisionForm = null;
            SignedInAs = $"مرحبًا {user.DisplayName}";
            SignInVisibility = Visibility.Collapsed;
            PingVisibility = Visibility.Visible;
            Status = string.Empty;
            await RefreshTreeAsync(cancellationToken);
            await RefreshListsAsync(cancellationToken);
            await RefreshApprovalsAsync(cancellationToken);
        }
        catch (EstrApiException ex)
        {
            Status = ex.Message;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (HttpRequestException)
        {
            Status = "تعذّر الوصول إلى الخادم. تأكد أن خادم إستر يعمل وأن عنوانه صحيح ثم أعد المحاولة.";
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (TaskCanceledException)
        {
            Status = "انتهت مهلة الانتظار ولم يصل رد. أعد المحاولة.";
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (System.Text.Json.JsonException)
        {
            Status = "وصل من الخادم رد غير مفهوم. تواصل مع مسؤول النظام.";
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
    }

    [RelayCommand]
    private async Task SendAsync(CancellationToken cancellationToken)
    {
        Status = "جارٍ الإرسال…";
        StatusBrush = (Brush)Application.Current.Resources["Estr.Muted"];
        try
        {
            var result = await client.CreatePingAsync(Message, pendingKey, cancellationToken);
            Status = result.Replayed
                ? $"وصلت الإشارة من قبل، ولم تُكرَّر. المعرّف {result.Id}، سطر التدقيق رقم {result.AuditSeq}."
                : $"وصلت الإشارة. المعرّف {result.Id}، سطر التدقيق رقم {result.AuditSeq}.";
            pendingKey = Guid.NewGuid().ToString();
            StatusBrush = (Brush)Application.Current.Resources["Estr.Ink"];
        }
        catch (EstrApiException ex) when (ex.Status == 401)
        {
            Status = ex.Message;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
            SignInVisibility = Visibility.Visible;
            PingVisibility = Visibility.Collapsed;
        }
        catch (EstrApiException ex)
        {
            Status = ex.Message;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Status = "انتهت مهلة الانتظار ولم يصل رد. اضغط الزر مرة أخرى: لن تُسجَّل الإشارة مرتين.";
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (System.Text.Json.JsonException)
        {
            Status = "وصل من الخادم رد غير مفهوم. تواصل مع مسؤول النظام.";
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (HttpRequestException)
        {
            Status = "تعذّر الوصول إلى الخادم. تأكد أن خادم إستر يعمل وأن عنوانه صحيح ثم أعد المحاولة.";
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
    }

    /// <summary>Loads the company tree. Never throws: a failure becomes the status line.</summary>
    [RelayCommand]
    private async Task RefreshTreeAsync(CancellationToken cancellationToken)
    {
        try
        {
            var tree = await client.GetOrganizationTreeAsync(cancellationToken);
            var access = await client.GetMyAccessAsync(cancellationToken);
            var activity = await client.GetMyActivityAsync(7, cancellationToken);
            RecentActivity = activity.FailedSignIns > 0 || activity.Lockouts > 0
                ? $"تنبيه: خلال {activity.Days} أيام جرت {activity.FailedSignIns} محاولة دخول فاشلة على اسمك. إن لم تكن أنت فغيّر كلمة المرور وأبلغ مسؤول النظام."
                : $"خلال آخر {activity.Days} أيام باسمك: {activity.SignIns} دخول، و{activity.Changes} عملية، ولا محاولات دخول فاشلة.";
            RecentActivityBrush = (Brush)Application.Current.Resources[activity.FailedSignIns > 0 || activity.Lockouts > 0 ? "Estr.Danger" : "Estr.Muted"];
            MyAccess = access.Assignments.Count == 0
                ? "لا أدوار لك بعد. اطلبها ممن يدير الصلاحيات في مشروعك."
                : "أدوارك: " + string.Join("، ", access.Assignments.Select(a => a.ValidTo is { } end
                    ? $"{a.RoleName} في {a.UnitCode} حتى {end.ToLocalTime():yyyy-MM-dd HH:mm}"
                    : $"{a.RoleName} في {a.UnitCode}"));
            Tree.Clear();
            Tree.Add(OrgTreeItem.From(tree.Root));
            var keepUnit = NewRequestUnit?.Id;
            Units.Clear();
            foreach (var u in UnitChoice.Flatten(tree.Root))
            {
                Units.Add(u);
            }

            NewRequestUnit = Units.FirstOrDefault(u => u.Id == keepUnit) ?? Units.FirstOrDefault();
            TreeWarning = string.Join(Environment.NewLine, tree.Warnings);
        }
        catch (EstrApiException ex) when (ex.Status == 401)
        {
            Status = ex.Message;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
            SignInVisibility = Visibility.Visible;
            PingVisibility = Visibility.Collapsed;
        }
        catch (EstrApiException ex)
        {
            Status = ex.Message;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Status = "تعذّر تحميل هيكل الشركة. تأكد أن الخادم يعمل ثم اضغط «حدّث الشجرة».";
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
    }

    /// <summary>Loads the lists. Never throws: a failure becomes the status line.</summary>
    [RelayCommand]
    private async Task RefreshListsAsync(CancellationToken cancellationToken)
    {
        await GuardAsync(async () =>
        {
            var keep = SelectedList?.Code;
            var lists = await client.GetListsAsync(cancellationToken);
            Lists.Clear();
            foreach (var l in lists)
            {
                Lists.Add(ListChoice.From(l));
            }

            SelectedList = Lists.FirstOrDefault(l => l.Code == keep) ?? Lists.FirstOrDefault();
        }, "تعذّر تحميل القوائم. تأكد أن الخادم يعمل ثم اضغط «حدّث القوائم».");
    }

    [RelayCommand]
    private async Task LoadItemsAsync(CancellationToken cancellationToken)
    {
        if (SelectedList is not { } list)
        {
            Items.Clear();
            ListNote = string.Empty;
            return;
        }

        await GuardAsync(async () =>
        {
            var detail = await client.GetListAsync(list.Code, ShowAllItems, cancellationToken);
            var names = detail.Items.ToDictionary(i => i.Code, i => i.Name, StringComparer.Ordinal);
            Items.Clear();
            foreach (var item in detail.Items)
            {
                Items.Add(ChoiceItemRow.From(item, names));
            }

            ListNote = Items.Count == 0 ? list.Note + " لا عناصر سارية اليوم." : list.Note;
        }, "تعذّر تحميل عناصر القائمة. اضغط «حدّث القوائم» وأعد المحاولة.");
    }

    /// <summary>Loads the steps waiting for the user and the user's own requests.</summary>
    [RelayCommand]
    private async Task RefreshApprovalsAsync(CancellationToken cancellationToken)
    {
        await GuardAsync(async () =>
        {
            var inbox = await client.GetInboxAsync(cancellationToken);
            var mine = await client.GetMyRequestsAsync(cancellationToken);
            var keep = SelectedInbox?.Id;
            var activeSteps = inbox.Select(entry => (entry.Id, entry.PendingStep)).ToHashSet();
            foreach (var key in decisionDrafts.Keys.Where(k => !activeSteps.Contains((k.Request, k.Step))).ToList())
            {
                decisionDrafts.Remove(key);
            }

            SelectedInbox = null;
            Inbox.Clear();
            foreach (var a in inbox)
            {
                Inbox.Add(ApprovalRow.From(a));
            }

            SelectedInbox = Inbox.FirstOrDefault(entry => entry.Id == keep);

            var selectedRequest = SelectedMine?.Id;
            var responseDraft = ResponseText;
            SelectedMine = null;
            MyRequests.Clear();
            foreach (var a in mine)
            {
                MyRequests.Add(ApprovalRow.From(a));
            }

            SelectedMine = MyRequests.FirstOrDefault(entry => entry.Id == selectedRequest);
            if (SelectedMine is { Status: "returned" })
            {
                ResponseText = responseDraft;
            }

            ApprovalsNote = Inbox.Count == 0 ? "لا طلبات بانتظار قرارك." : $"{Inbox.Count} طلب بانتظار قرارك.";
            var items = await client.GetMyExceptionsAsync(cancellationToken);
            MyExceptions = items.Count == 0 ? string.Empty
                : "بنود الاستثناءات لك:" + Environment.NewLine + string.Join(Environment.NewLine, items.Select(e =>
                    $"• {e.Title} — {(e.Overdue ? "متأخر" : "مستحق")} {e.DueAt.ToLocalTime():yyyy-MM-dd HH:mm}. {e.Detail}"));
        }, "تعذّر تحميل الاعتمادات. تأكد أن الخادم يعمل ثم اضغط «حدّث الاعتمادات».");
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ShowApprovalAsync(CancellationToken cancellationToken)
    {
        DecisionForm = null;
        ApprovalDetail = string.Empty;
        if (SelectedInbox is not { } row)
        {
            return;
        }

        await GuardAsync(async () =>
        {
            var detail = await client.GetApprovalAsync(row.Id, cancellationToken);
            if (!ReferenceEquals(SelectedInbox, row))
            {
                return;
            }

            ApprovalDetail = FormatApproval(detail);
            if (!detail.YouCanDecide || row.Step is not { } step || step != detail.Request.PendingStep)
            {
                ApprovalsNote = "تغيّرت حالة الطلب. حدّث الاعتمادات للاطلاع على الخطوة الحالية.";
                return;
            }

            var key = (row.Id, step);
            if (!decisionDrafts.TryGetValue(key, out var draft))
            {
                var definition = await client.GetScreenAsync("workflow.decision", cancellationToken);
                if (!ReferenceEquals(SelectedInbox, row))
                {
                    return;
                }

                if (definition.Id != "workflow.decision")
                {
                    throw new System.Text.Json.JsonException("Unexpected screen.");
                }

                draft = new ScreenForm(definition);
                decisionDrafts.Add(key, draft);
            }

            DecisionForm = draft;
        }, "تعذّر فتح نموذج القرار. حدّث الاعتمادات ثم اختر الطلب مرة أخرى.");
    }

    private static string FormatApproval(ApprovalDetail detail)
    {
        var lines = new List<string> { $"مقدّم الطلب: {detail.RequestedBy}" };
        foreach (var step in detail.Steps)
        {
            var actor = step.ActedBy is { } by ? " — " + by : string.Empty;
            var amount = step.ApprovedAmount is { } approved ? $" — المبلغ المعتمد {approved} {detail.Request.CurrencyName}" : string.Empty;
            var comment = string.IsNullOrEmpty(step.Comment) ? string.Empty : " — " + step.Comment;
            lines.Add($"{step.No}. {step.Name} ({step.RoleName}، {step.Range}): {step.StatusName}{actor}{amount}{comment}");
        }

        if (detail.Notes is { Count: > 0 } notes)
        {
            lines.Add("سجل الاستيضاح");
            lines.AddRange(notes.OrderBy(note => note.Seq).Select(note =>
                $"{note.KindName} — {note.Actor}، الخطوة {note.StepNo} ({note.At.ToLocalTime():yyyy-MM-dd HH:mm}): {note.Text}"));
        }

        return string.Join(Environment.NewLine, lines);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ShowMyRequestAsync(CancellationToken cancellationToken)
    {
        MyRequestDetail = string.Empty;
        MayRespond = false;
        if (SelectedMine is not { } row)
        {
            return;
        }

        await GuardAsync(async () =>
        {
            var detail = await client.GetApprovalAsync(row.Id, cancellationToken);
            if (ReferenceEquals(SelectedMine, row))
            {
                MyRequestDetail = FormatApproval(detail);
                MayRespond = detail.YouMustRespond && row.DocumentType == "workflow.general_request";
            }
        }, "تعذّر فتح تفاصيل طلبك. حدّث الاعتمادات ثم أعد اختياره.");
    }

    /// <summary>Answers a return of one of the user's general requests.</summary>
    [RelayCommand]
    private async Task RespondAsync(CancellationToken cancellationToken)
    {
        if (!MayRespond || SelectedMine is not { Status: "returned" } row || row.DocumentType != "workflow.general_request")
        {
            ApprovalsNote = "اختر من «طلباتي» طلبًا مُرجَعًا إليك للرد.";
            return;
        }

        await GuardAsync(async () =>
        {
            var intent = (row.DocumentId, ResponseText);
            if (lastResponse != intent)
            {
                lastResponse = intent;
                responseKey = Guid.NewGuid().ToString();
            }

            var answered = await client.RespondToGeneralRequestAsync(row.DocumentId, intent.ResponseText, responseKey, cancellationToken);
            lastResponse = null;
            if (SelectedMine?.Id == row.Id && ResponseText == intent.ResponseText)
            {
                ResponseText = string.Empty;
            }
            await RefreshApprovalsAsync(cancellationToken);
            ApprovalsNote = $"أُرسل ردك على «{answered.Subject}»، وعاد الطلب إلى خطوة «{answered.Approval.Request.PendingStepName}».";
        }, "تعذّر إرسال الرد.");
    }

    [RelayCommand]
    private async Task SubmitDecisionAsync(CancellationToken cancellationToken)
    {
        if (SelectedInbox is not { Step: { } step } row || DecisionForm is not { } form)
        {
            return;
        }

        if (!form.TrySubmit(out var fields, out var key))
        {
            ApprovalsNote = "أكمل الحقول المطلوبة ثم أرسل القرار.";
            return;
        }

        await GuardAsync(async () =>
        {
            var result = await client.SubmitDecisionAsync(row.Id, fields, step, key, cancellationToken);
            decisionDrafts.Remove((row.Id, step));
            if (ReferenceEquals(DecisionForm, form))
            {
                DecisionForm = null;
            }

            await RefreshApprovalsAsync(cancellationToken);
            ApprovalsNote = $"«{result.Request.DocumentRef}»: {result.Request.StatusName}{(result.Request.PendingStepName is { } next ? " — الخطوة التالية: " + next : string.Empty)}.";
        }, "تعذّر تأكيد وصول القرار. أعد إرسال القيم نفسها للتحقق من النتيجة.");
    }

    /// <summary>Shows what sending would do, without sending: the path, the approvers, and what would stall it.</summary>
    [RelayCommand]
    private async Task PreviewRequestAsync(CancellationToken cancellationToken)
    {
        if (NewRequestUnit is not { } unit)
        {
            ApprovalsNote = "اختر الوحدة التي يُقدَّم فيها الطلب.";
            return;
        }

        await GuardAsync(async () =>
        {
            var p = await client.PreviewAsync("workflow.general_request", unit.Id, NewRequestAmount, cancellationToken);
            var steps = p.Steps.Where(s => s.Applies).Select(s => $"{s.No}. {s.Name}: {(s.Approvers.Count == 0 ? "لا أحد" : string.Join("، ", s.Approvers))}");
            var problems = p.Problems.Select(x => "تنبيه: " + x.Message);
            ApprovalsNote = string.Join(Environment.NewLine, new[] { p.RouteName is { } r ? $"المسار: {r} (النسخة {p.Version})" : "لا مسار." }.Concat(steps).Concat(problems));
        }, "تعذّر التحقق قبل الإرسال.");
    }

    [RelayCommand]
    private async Task SendRequestAsync(CancellationToken cancellationToken)
    {
        if (NewRequestUnit is not { } unit)
        {
            ApprovalsNote = "اختر الوحدة التي يُقدَّم فيها الطلب.";
            return;
        }

        await GuardAsync(async () =>
        {
            var intent = (Unit: unit.Id, Subject: NewRequestSubject, Details: NewRequestDetails, Amount: NewRequestAmount);
            if (lastRequest != intent)
            {
                lastRequest = intent;
                requestKey = Guid.NewGuid().ToString();
            }

            var created = await client.CreateGeneralRequestAsync(intent.Unit, intent.Subject, intent.Details, intent.Amount, requestKey, cancellationToken);
            lastRequest = null;
            if (intent == (NewRequestUnit?.Id, NewRequestSubject, NewRequestDetails, NewRequestAmount))
            {
                NewRequestSubject = string.Empty;
                NewRequestAmount = string.Empty;
                NewRequestDetails = string.Empty;
            }
            await RefreshApprovalsAsync(cancellationToken);
            ApprovalsNote = $"أُرسل «{created.Subject}». الخطوة الآن: {created.Approval.Request.PendingStepName}، ويقررها: {string.Join("، ", created.Approval.CanDecideNow)}.";
            Status = string.Empty;
        }, "تعذّر إرسال الطلب. أعد المحاولة.");
    }

    /// <summary>Runs a read; a failure becomes an Arabic status line, a lost session shows the sign-in again.</summary>
    private async Task GuardAsync(Func<Task> read, string unreachable)
    {
        try
        {
            await read();
        }
        catch (EstrApiException ex) when (ex.Status == 401)
        {
            Status = ex.Message;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
            SignInVisibility = Visibility.Visible;
            PingVisibility = Visibility.Collapsed;
        }
        catch (EstrApiException ex)
        {
            Status = ex.Message;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            Status = unreachable;
            StatusBrush = (Brush)Application.Current.Resources["Estr.Danger"];
        }
    }

    public void Dispose() => http.Dispose();
}
