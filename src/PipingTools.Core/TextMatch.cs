using System.Text.RegularExpressions;

namespace PipingIso.Core;

/// تطبیق کلمه‌ای روی نام Family/Type. جلوگیری از تطبیق اتفاقی مثل
/// "socket" با "so" یا "swing" با "sw" یا "configured" با "fig".
public static class TextMatch
{
    public static bool Has(string text, string pattern) =>
        !string.IsNullOrEmpty(text) && Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
