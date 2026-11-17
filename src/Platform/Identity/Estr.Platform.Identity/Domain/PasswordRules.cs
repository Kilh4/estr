using System.Text.RegularExpressions;
using Estr.Kernel;

namespace Estr.Platform.Identity.Domain;

/// <summary>BR-SEC05: length, common passwords, repetition and sequences, the user name, character classes. History is checked by the caller.</summary>
public static partial class PasswordRules
{
    private static readonly Lazy<HashSet<string>> Common = new(() =>
    {
        using var stream = typeof(PasswordRules).Assembly.GetManifestResourceStream("common-passwords.txt")
            ?? throw new InvalidOperationException("common-passwords.txt is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
    });

    private const string Digits = "0123456789012345678901234567890";
    private const string Letters = "abcdefghijklmnopqrstuvwxyzabcdefghijklmnopqrstuvwxyz";

    public static void Validate(string? password, string username, SecurityPolicy policy)
    {
        if (password is null || password.Length < policy.MinLength || password.Length > SecurityPolicy.MaxPasswordLength || string.IsNullOrWhiteSpace(password))
        {
            throw new DomainException("identity.password_length", $"كلمة المرور يجب أن تكون بين {policy.MinLength} و{SecurityPolicy.MaxPasswordLength} حرفًا.");
        }

        var lower = password.ToLowerInvariant();
        if (Common.Value.Contains(lower))
        {
            throw new DomainException("identity.password_common", "كلمة المرور شائعة جدًا وسهلة التخمين. اختر عبارة لا يعرفها غيرك.");
        }

        if (Repeated().IsMatch(password) || Digits.Contains(password, StringComparison.Ordinal) || Letters.Contains(lower, StringComparison.Ordinal))
        {
            // ESTR 5.0 answers a repetition or a sequence with the same code as a common password.
            throw new DomainException("identity.password_common", "كلمة المرور تكرار أو تسلسل؛ اختر عبارة لا يعرفها غيرك.");
        }

        var name = username.ToLowerInvariant();
        if (name.Length >= 3 && (lower == name || TrailingDigitsOrSymbols().Replace(lower, string.Empty) == name))
        {
            throw new DomainException("identity.password_username", "كلمة المرور لا تكون اسم المستخدم نفسه.");
        }

        if (policy.Classes > 0)
        {
            var classes = new[] { LowerOrArabic(), Upper(), AnyDigit(), Symbol() }.Count(r => r.IsMatch(password));
            if (classes < policy.Classes)
            {
                throw new DomainException("identity.password_classes", $"كلمة المرور تحتاج {policy.Classes} أنواع على الأقل من: حروف صغيرة، حروف كبيرة، أرقام، رموز.");
            }
        }
    }

    [GeneratedRegex(@"^(.)\1+$", RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex Repeated();

    [GeneratedRegex(@"[\d\W_]+$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingDigitsOrSymbols();

    [GeneratedRegex(@"[a-z؀-ۿ]", RegexOptions.CultureInvariant)]
    private static partial Regex LowerOrArabic();

    [GeneratedRegex("[A-Z]", RegexOptions.CultureInvariant)]
    private static partial Regex Upper();

    [GeneratedRegex(@"[0-9٠-٩]", RegexOptions.CultureInvariant)]
    private static partial Regex AnyDigit();

    [GeneratedRegex(@"[^\p{L}\p{N}]", RegexOptions.CultureInvariant)]
    private static partial Regex Symbol();
}
