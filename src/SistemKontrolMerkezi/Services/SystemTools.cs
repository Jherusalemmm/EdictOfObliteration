using System.Globalization;
using System.Security.Principal;
using System.Text;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Windows yerleşik araçlarının güvenli tam dosya yollarını ve konsol kod sayfası bilgisini sağlar.
/// Yönetici yetkisiyle çalışan uygulamanın komutları PATH, uygulama klasörü veya
/// çalışma dizini üzerinden aramasını (sahte exe yerleştirme saldırısını) engeller.
/// </summary>
public static class SystemTools
{
    private static readonly Lazy<Encoding> LazyOemEncoding = new(CreateOemEncoding);

    public static string Shutdown { get; } = Path.Combine(Environment.SystemDirectory, "shutdown.exe");

    public static string PowerCfg { get; } = Path.Combine(Environment.SystemDirectory, "powercfg.exe");

    public static string Netsh { get; } = Path.Combine(Environment.SystemDirectory, "netsh.exe");

    public static string IpConfig { get; } = Path.Combine(Environment.SystemDirectory, "ipconfig.exe");

    public static string Dism { get; } = Path.Combine(Environment.SystemDirectory, "dism.exe");

    public static string Sfc { get; } = Path.Combine(Environment.SystemDirectory, "sfc.exe");

    public static string Chkdsk { get; } = Path.Combine(Environment.SystemDirectory, "chkdsk.exe");

    public static string WinMgmt { get; } = Path.Combine(Environment.SystemDirectory, "wbem", "winmgmt.exe");

    public static string ReagentC { get; } = Path.Combine(Environment.SystemDirectory, "reagentc.exe");

    internal static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static string CleanMgr { get; } = Path.Combine(Environment.SystemDirectory, "cleanmgr.exe");

    public static string Rstrui { get; } = Path.Combine(Environment.SystemDirectory, "rstrui.exe");

    public static string Control { get; } = Path.Combine(Environment.SystemDirectory, "control.exe");

    public static string Mmc { get; } = Path.Combine(Environment.SystemDirectory, "mmc.exe");

    public static string W32tm { get; } = Path.Combine(Environment.SystemDirectory, "w32tm.exe");

    public static string BcdEdit { get; } = Path.Combine(Environment.SystemDirectory, "bcdedit.exe");

    public static string Net { get; } = Path.Combine(Environment.SystemDirectory, "net.exe");

    public static string Sc { get; } = Path.Combine(Environment.SystemDirectory, "sc.exe");

    public static string PowerShell { get; } = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    public static string Curl { get; } = Path.Combine(Environment.SystemDirectory, "curl.exe");

    public static string Explorer { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        "explorer.exe");

    /// <summary>
    /// Sistemde resmi NVIDIA sürücüsüyle gelen nvidia-smi.exe varsa tam dosya yolunu döndürür.
    /// Yalnızca System32 ve Program Files\NVIDIA Corporation\NVSMI konumlarına bakar.
    /// </summary>
    public static string? ResolveNvidiaSmiPath()
    {
        string sys32Path = Path.Combine(Environment.SystemDirectory, "nvidia-smi.exe");
        if (File.Exists(sys32Path))
        {
            return sys32Path;
        }

        string programFilesPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "NVIDIA Corporation",
            "NVSMI",
            "nvidia-smi.exe");

        return File.Exists(programFilesPath) ? programFilesPath : null;
    }

    /// <summary>
    /// Windows konsol araçlarının (powercfg, netsh, ipconfig) Türkçe karakterleri
    /// bozmadan okunabilmesi için aktif sistem OEM kod sayfasını döndürür.
    /// </summary>
    public static Encoding OemEncoding => LazyOemEncoding.Value;

    /// <summary>
    /// Windows Paket Yöneticisi'nin resmi yürütme yolunu döndürür.
    /// Yalnızca resmi WindowsApps konumlarına bakar; uygulama klasörüne veya PATH'e asla bakmaz.
    /// </summary>
    public static string ResolveWingetPath()
    {
        string userAlias = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "WindowsApps",
            "winget.exe");

        if (File.Exists(userAlias))
        {
            return userAlias;
        }

        // Ayrı bir yönetici hesabıyla yükseltilmişse yalnızca korumalı Program Files\WindowsApps altına bak
        try
        {
            string systemWindowsApps = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "WindowsApps");

            if (Directory.Exists(systemWindowsApps))
            {
                string? candidate = Directory
                    .EnumerateDirectories(systemWindowsApps, "Microsoft.DesktopAppInstaller_*__8wekyb3d8bbwe")
                    .Select(d => new
                    {
                        Dir = d,
                        Exe = Path.Combine(d, "winget.exe"),
                        Ver = ParsePackageDirVersion(Path.GetFileName(d)),
                        IsX64 = Path.GetFileName(d).Contains("_x64_", StringComparison.OrdinalIgnoreCase)
                    })
                    .Where(x => File.Exists(x.Exe))
                    .OrderByDescending(x => x.IsX64)
                    .ThenByDescending(x => x.Ver)
                    .ThenByDescending(x => x.Dir, StringComparer.OrdinalIgnoreCase)
                    .Select(x => x.Exe)
                    .FirstOrDefault();

                if (!string.IsNullOrWhiteSpace(candidate))
                {
                    return candidate;
                }
            }
        }
        catch
        {
            // WindowsApps dizin listeleme izni yoksa güvenli varsayılana dönülür.
        }

        return userAlias;
    }

    private static Version ParsePackageDirVersion(string dirName)
    {
        int firstUnderscore = dirName.IndexOf('_');
        if (firstUnderscore >= 0)
        {
            int secondUnderscore = dirName.IndexOf('_', firstUnderscore + 1);
            if (secondUnderscore > firstUnderscore + 1)
            {
                string verPart = dirName[(firstUnderscore + 1)..secondUnderscore];
                if (Version.TryParse(verPart, out var parsed))
                {
                    return parsed;
                }
            }
        }
        return new Version(0, 0, 0, 0);
    }

    private static Encoding CreateOemEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            int oemCodePage = CultureInfo.CurrentCulture.TextInfo.OEMCodePage;
            return Encoding.GetEncoding(oemCodePage);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }
}
