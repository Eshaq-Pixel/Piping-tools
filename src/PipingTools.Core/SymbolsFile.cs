namespace PipingIso.Core;

/// نسخهٔ قابل ویرایش نمادها در پروشه کاربر. Revit و ISO از همین فایل می‌خوانند (اگر موجود باشد).
public static class SymbolsFile
{
    public static string UserPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PipingIso", "symbols.json");

    /// اگر فایل نبود، نسخهٔ پیش‌فرض را می‌سازد تا کاربر بتواند ویرایش کند
    public static void EnsureDefault()
    {
        try
        {
            if (File.Exists(UserPath)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(UserPath));
            File.WriteAllText(UserPath, SymbolDefaults.Json);
        }
        catch { }
    }
}
