namespace SistemKontrolMerkezi.UI.Themes;

internal static class ThemeTaskbarIcon
{
    internal static Icon Create(ThemePreset preset)
    {
        string fileName = preset switch
        {
            ThemePreset.RetroClassic => "old.ico",
            ThemePreset.Yuki => "YUki.ico",
            ThemePreset.Sade => "Modern.ico",
            _ => "warhammer.ico"
        };
        using Stream stream = typeof(ThemeTaskbarIcon).Assembly.GetManifestResourceStream(
            $"SistemKontrolMerkezi.Assets.{fileName}")
            ?? throw new InvalidOperationException($"Embedded icon was not found: {fileName}");
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }
}
