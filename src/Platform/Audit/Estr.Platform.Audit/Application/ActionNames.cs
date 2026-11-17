namespace Estr.Platform.Audit.Application;

/// <summary>What each audit action means, in Arabic, for people reading the log. An action not listed shows its code.</summary>
public static class ActionNames
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["identity.login.succeeded"] = "دخول",
        ["identity.login.failed"] = "محاولة دخول فاشلة",
        ["identity.login.locked"] = "قفل الاسم بعد محاولات فاشلة",
        ["identity.login.refused_locked"] = "محاولة دخول والاسم مقفل",
        ["identity.logout"] = "خروج",
        ["identity.session.expired"] = "انتهاء جلسة",
        ["identity.session.signed_out"] = "إنهاء جلسة من جهاز آخر",
        ["identity.session.signed_out_others"] = "إنهاء الجلسات الأخرى",
        ["identity.password.changed"] = "تغيير كلمة المرور",
        ["identity.password.wrong_current"] = "كلمة مرور حالية خاطئة عند التغيير",
        ["identity.user.created"] = "إنشاء مستخدم",
        ["diagnostics.ping.create"] = "إشارة فحص الاتصال",
        ["organization.legal_entity.create"] = "تسجيل كيان قانوني",
        ["organization.unit.create"] = "إنشاء وحدة",
        ["organization.unit.move"] = "نقل وحدة",
        ["organization.unit.close"] = "إغلاق وحدة",
        ["organization.unit.set_legal_entity"] = "ربط وحدة بكيان قانوني",
        ["access.role.grant"] = "منح دور",
        ["access.role.revoke"] = "سحب دور",
        ["access.role.create"] = "إنشاء دور",
        ["audit.integrity.checked"] = "فحص سلامة سجل التدقيق",
    };

    public static string Of(string action) => Names.TryGetValue(action, out var name) ? name : action;

    public static IReadOnlyCollection<string> Known => Names.Keys;
}
