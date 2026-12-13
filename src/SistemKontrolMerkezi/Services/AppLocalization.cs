using System.Globalization;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Desteklenen arayüz dilleri.
/// </summary>
public enum AppLanguage
{
    Turkish,
    English
}

/// <summary>
/// Dil tercihini Kayıt Defteri kullanmadan %LocalAppData%\SistemKontrolMerkezi\lang.txt içinde saklar.
/// </summary>
public static class LanguagePreferenceStore
{
    private static readonly string PreferencePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SistemKontrolMerkezi",
        "lang.txt");

    public static AppLanguage Load()
    {
        try
        {
            if (File.Exists(PreferencePath))
            {
                string raw = File.ReadAllText(PreferencePath).Trim();
                if (string.Equals(raw, "en", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(raw, "english", StringComparison.OrdinalIgnoreCase))
                {
                    return AppLanguage.English;
                }
            }
        }
        catch
        {
            // Tercih okunamazsa varsayılan Türkçe açılır.
        }

        return AppLanguage.Turkish;
    }

    public static void Save(AppLanguage language)
    {
        try
        {
            string? dir = Path.GetDirectoryName(PreferencePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(PreferencePath, language == AppLanguage.English ? "en" : "tr");
        }
        catch
        {
            // Tercih yazılamasa da geçerli oturumda dil değişimi çalışmaya devam eder.
        }
    }
}

/// <summary>
/// Derleme zamanında güvenli, sıfır-hata Türkçe / İngilizce yerelleştirme yardımcısı.
/// </summary>
public static class L
{
    private static volatile int _currentLanguage = (int)AppLanguage.Turkish;

    public static AppLanguage Current => (AppLanguage)_currentLanguage;
    public static bool IsEnglish => Current == AppLanguage.English;

    public static void Apply(AppLanguage language)
    {
        _currentLanguage = (int)language;
        try
        {
            CultureInfo culture = language == AppLanguage.English
                ? CultureInfo.GetCultureInfo("en-US")
                : CultureInfo.GetCultureInfo("tr-TR");
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Thread.CurrentThread.CurrentUICulture = culture;
        }
        catch
        {
            // Sistem kültürü atanamasa da metin seçimi etkilenmez.
        }
    }

    public static string T(string turkish, string english) => IsEnglish ? english : turkish;

    /// <summary>
    /// Harici JSON kataloglarındaki Türkçe kategori adlarını şemayı bozmadan aktif dile çevirir.
    /// </summary>
    public static string Category(string categoryName)
    {
        if (!IsEnglish)
        {
            return categoryName;
        }

        return categoryName.Trim() switch
        {
            "Tarayıcılar" => "Browsers",
            "Araçlar" => "Utilities",
            "Oyun Başlatıcıları" => "Game Launchers",
            "Uygulamalar" => "Apps",
            "Tümü" => "All",
            _ => categoryName
        };
    }
}
