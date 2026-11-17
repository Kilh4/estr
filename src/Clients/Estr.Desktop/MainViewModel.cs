using System.Collections.ObjectModel;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Estr.ApiClient;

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
    {
        http = new HttpClient { BaseAddress = settings.BaseAddress, Timeout = TimeSpan.FromSeconds(15) };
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
            SignedInAs = $"مرحبًا {user.DisplayName}";
            SignInVisibility = Visibility.Collapsed;
            PingVisibility = Visibility.Visible;
            Status = string.Empty;
            await RefreshTreeAsync(cancellationToken);
            await RefreshListsAsync(cancellationToken);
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
