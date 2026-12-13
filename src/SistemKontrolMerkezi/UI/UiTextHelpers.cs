using SistemKontrolMerkezi.Services;

namespace SistemKontrolMerkezi.UI;

/// <summary>
/// Arayüz panellerinde metin özetleme ve dinamik alt kontrolleri GDI sızıntısı olmadan temizleme yardımcıları.
/// </summary>
internal static class UiTextHelpers
{
    public static string FirstLine(string primary, string fallback)
    {
        string source = !string.IsNullOrWhiteSpace(primary) ? primary : fallback;
        if (string.IsNullOrWhiteSpace(source))
        {
            return L.T("Bilinmeyen hata", "Unknown error");
        }

        return source.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? source;
    }

    /// <summary>
    /// Controls.Clear() alt kontrolleri Dispose etmediği için her yenilemede GDI/HWND sızıntısını önler.
    /// </summary>
    public static void DisposeChildren(Control container)
    {
        while (container.Controls.Count > 0)
        {
            Control child = container.Controls[container.Controls.Count - 1];
            container.Controls.RemoveAt(container.Controls.Count - 1);
            child.Dispose();
        }
    }
}
