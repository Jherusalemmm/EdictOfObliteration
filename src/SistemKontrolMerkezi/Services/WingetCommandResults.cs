using System.Text;
using System.Text.RegularExpressions;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

internal static partial class WingetCommandResults
{
    public const int ExitCodeSourceDataMissing = unchecked((int)0x8A15000F);
    public const int ExitCodeNoApplicableInstaller = unchecked((int)0x8A150010);
    public const int NoApplicationsFound = unchecked((int)0x8A150014);
    public const int ExitCodeMultipleApplicationsFound = unchecked((int)0x8A150016);
    public const int ExitCodeCommandRequiresAdmin = unchecked((int)0x8A150019);
    public const int ExitCodeMsStoreBlockedByPolicy = unchecked((int)0x8A15001B);
    public const int ExitCodeMsStoreInstallFailed = unchecked((int)0x8A15001E);
    public const int ExitCodeUpdateNotApplicable = unchecked((int)0x8A15002B);
    public const int ExitCodeInstallerHashMismatch = unchecked((int)0x8A15002D);
    public const int ExitCodeInstallerProhibitsElevation = unchecked((int)0x8A150056);
    public const int ExitCodeUnsupportedArgument = unchecked((int)0x8A150059);
    public const int ExitCodePinnedCertificateMismatch = unchecked((int)0x8A15005E);
    public const int ExitCodeInstallLocationRequired = unchecked((int)0x8A15005F);
    public const int ExitCodePackageAlreadyInstalled = unchecked((int)0x8A150061);
    public const int ExitCodeInstallPackageInUse = unchecked((int)0x8A150101);
    public const int ExitCodeInstallFileInUse = unchecked((int)0x8A150103);
    public const int ExitCodeInstallDiskFull = unchecked((int)0x8A150105);
    public const int ExitCodeInstallNoNetwork = unchecked((int)0x8A150107);
    public const int RebootRequiredToFinish = unchecked((int)0x8A150109);
    public const int RebootRequiredBeforeInstall = unchecked((int)0x8A15010A);
    public const int RebootInitiated = unchecked((int)0x8A15010B);
    public const int ExitCodeInstallAlreadyInstalled = unchecked((int)0x8A15010D);
    public const int ExitCodeInstallDowngrade = unchecked((int)0x8A15010E);
    public const int ExitCodePackageIsPinned = unchecked((int)0x8A150111);
    public const int ExitCodeInstallSystemNotSupported = unchecked((int)0x8A150113);
    public const int ExitCodeMsiAlreadyRunning = 1618;

    [GeneratedRegex(@"\x1B\[[0-9;?]*[ -/]*[@-~]", RegexOptions.Compiled)]
    private static partial Regex AnsiEscapeRegex();

    [GeneratedRegex(@"^(\d+([.,]\d+)?\s*(B|KB|MB|GB|KiB|MiB|GiB)\s*/\s*\d+([.,]\d+)?\s*(B|KB|MB|GB|KiB|MiB|GiB)|%?\d{1,3}%?)$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex DownloadProgressLineRegex();

    public static bool CompletedWithReboot(int exitCode) =>
        exitCode is RebootRequiredToFinish or RebootInitiated or 3010 or 1641;

    public static bool IsAlreadyInstalledOrUpToDate(int exitCode) =>
        exitCode is ExitCodeUpdateNotApplicable
            or ExitCodePackageAlreadyInstalled
            or ExitCodeInstallAlreadyInstalled
            or ExitCodeInstallDowngrade;

    public static string StripAnsi(string? text) =>
        string.IsNullOrEmpty(text) ? string.Empty : AnsiEscapeRegex().Replace(text, string.Empty);

    public static bool IsProgressOrSpinnerFrame(string line)
    {
        string cleaned = StripAnsi(line).Trim();
        if (string.IsNullOrEmpty(cleaned))
        {
            return true;
        }

        if (cleaned.Length <= 2 && cleaned.All(c => c is '-' or '\\' or '|' or '/'))
        {
            return true;
        }

        if (cleaned.Any(c => c is '█' or '▓' or '▒' or '░' or '■' or '□'))
        {
            return true;
        }

        return DownloadProgressLineRegex().IsMatch(cleaned);
    }

    public static string ExtractReadableProgress(string progressLine)
    {
        string stripped = StripAnsi(progressLine);
        var cleaned = new StringBuilder(stripped.Length);
        foreach (char c in stripped)
        {
            if (c is not ('█' or '▓' or '▒' or '░' or '■' or '□'))
            {
                cleaned.Append(c);
            }
        }

        string text = cleaned.ToString().Trim();
        return string.IsNullOrEmpty(text) ? L.T("İndiriliyor...", "Downloading...") : text;
    }

    public static string? ExtractLastMeaningfulLine(string stdout, string stderr)
    {
        static string? LastLineFrom(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            return raw
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .Select(l => StripAnsi(l).Trim())
                .LastOrDefault(l => l.Length > 2 && !IsProgressOrSpinnerFrame(l));
        }

        // Winget gerçek hata satırlarının çoğunu stdout'a yazar; stderr yalnızca ek bilgi veya boş olabilir.
        return LastLineFrom(stderr) ?? LastLineFrom(stdout);
    }

    public static bool TryGetFriendlyError(int exitCode, out string message)
    {
        message = exitCode switch
        {
            ExitCodeSourceDataMissing => L.T(
                "Winget kaynak verisi eksik/güncel değil. Gelişmiş Menü veya terminalden 'winget source update' çalıştırın.",
                "Winget source index is missing/stale. Refresh Winget sources and try again."),
            ExitCodeNoApplicableInstaller => L.T(
                "Bu sistem veya mimari/kapsam için uygun yükleyici bulunamadı.",
                "No applicable installer was found for this system/scope."),
            NoApplicationsFound => L.T(
                "Eşleşen veya kurulu paket bulunamadı.",
                "No matching or installed package was found."),
            ExitCodeMultipleApplicationsFound => L.T(
                "Birden fazla eşleşen kurulum bulundu (farklı kapsam veya sürümler).",
                "Multiple matching installations were found across scopes/versions."),
            ExitCodeCommandRequiresAdmin => L.T(
                "Bu paket kurulumu için yönetici yetkisi gerekiyor.",
                "This package requires administrator privileges."),
            ExitCodeMsStoreBlockedByPolicy => L.T(
                "Microsoft Store bu cihazda Windows ilkesiyle engellenmiş.",
                "Microsoft Store is blocked by Windows policy on this device."),
            ExitCodeMsStoreInstallFailed => L.T(
                "Microsoft Store kurulumu başarısız oldu (oturum veya Store hizmeti hazır olmayabilir).",
                "Microsoft Store installation failed (account or Store service may be unavailable)."),
            ExitCodeInstallerHashMismatch => L.T(
                "Güvenlik doğrulaması: Yükleyici SHA-256 özeti eşleşmedi; kurulum güvenlik gereği durduruldu.",
                "Security verification: Installer SHA-256 hash mismatch; aborted for safety."),
            ExitCodeInstallerProhibitsElevation => L.T(
                "Yükleyici yönetici yetkisiyle çalışmayı reddediyor.",
                "Installer refuses to run under administrator elevation."),
            ExitCodeUnsupportedArgument => L.T(
                "Yükleyici belirtilen parametreyi desteklemiyor.",
                "Installer does not support the supplied argument."),
            ExitCodePinnedCertificateMismatch => L.T(
                "Microsoft Store sertifika doğrulaması başarısız (Uygulama Yükleyicisi güncel olmayabilir veya proxy araya giriyor).",
                "Microsoft Store certificate mismatch (App Installer may be outdated or a proxy is intercepting HTTPS)."),
            ExitCodeInstallLocationRequired => L.T(
                "Bu paket açık bir kurulum klasörü (--location) gerektiriyor.",
                "This package requires an explicit installation folder (--location)."),
            ExitCodeInstallPackageInUse or ExitCodeInstallFileInUse => L.T(
                "Uygulama veya dosyaları şu an kullanımda; açık uygulamayı kapatıp tekrar deneyin.",
                "The application or its files are currently in use; close the app and retry."),
            ExitCodeInstallDiskFull => L.T(
                "Kurulum için diskte yeterli boş alan yok.",
                "Not enough free disk space to complete installation."),
            ExitCodeInstallNoNetwork => L.T(
                "İndirme için ağ bağlantısı kurulamadı.",
                "No network connection available to download the package."),
            ExitCodePackageIsPinned => L.T(
                "Paket Winget üzerinde sabitlenmiş (pin); güncelleme atlandı.",
                "Package is pinned in Winget; upgrade skipped."),
            ExitCodeInstallSystemNotSupported => L.T(
                "Bu Store paketi mevcut yönetici/sistem bağlamında kurulamıyor.",
                "This Store package cannot be installed in the current admin/system context."),
            ExitCodeMsiAlreadyRunning => L.T(
                "Başka bir Windows kurulumu çalışıyor, lütfen bitmesini bekleyin (Kod: 1618).",
                "Another Windows installer is already running; please wait (Code: 1618)."),
            _ => string.Empty
        };
        return !string.IsNullOrEmpty(message);
    }

    public static string FormatFailureSummary(CommandResult result)
    {
        if (TryGetFriendlyError(result.ExitCode, out string friendly))
        {
            return $"{friendly} (0x{result.ExitCode:X8})";
        }

        string? lastLine = ExtractLastMeaningfulLine(result.StandardOutput, result.StandardError);
        return string.IsNullOrWhiteSpace(lastLine)
            ? L.T($"Hata (Kod: 0x{result.ExitCode:X8})", $"Error (Code: 0x{result.ExitCode:X8})")
            : L.T($"{lastLine} (Kod: 0x{result.ExitCode:X8})", $"{lastLine} (Code: 0x{result.ExitCode:X8})");
    }

    public static string ReadScanOutput(CommandResult result, CancellationToken cancellationToken, bool isUpgrade = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsCancelled)
        {
            throw new OperationCanceledException(L.T("Tarama iptal edildi.", "Scan cancelled."));
        }

        if (result.ExitCode == NoApplicationsFound || (isUpgrade && result.ExitCode == ExitCodeUpdateNotApplicable))
        {
            return string.Empty;
        }

        if (!result.IsSuccess)
        {
            if (TryGetFriendlyError(result.ExitCode, out string friendly))
            {
                throw new InvalidOperationException(L.T(
                    $"winget taraması başarısız (0x{result.ExitCode:X8}): {friendly}",
                    $"winget scan failed (0x{result.ExitCode:X8}): {friendly}"));
            }

            string? detail = ExtractLastMeaningfulLine(result.StandardOutput, result.StandardError);
            throw new InvalidOperationException(L.T(
                $"winget taraması başarısız (0x{result.ExitCode:X8}). {detail}".TrimEnd(),
                $"winget scan failed (0x{result.ExitCode:X8}). {detail}".TrimEnd()));
        }

        return result.StandardOutput;
    }
}