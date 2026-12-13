using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

internal static class WingetCommandResults
{
    private const int NoApplicationsFound = unchecked((int)0x8A150014);
    public const int ExitCodeUpdateNotApplicable = unchecked((int)0x8A15002B);
    public const int ExitCodePackageAlreadyInstalled = unchecked((int)0x8A150061);
    public const int ExitCodeInstallAlreadyInstalled = unchecked((int)0x8A15010D);
    private const int RebootRequiredToFinish = unchecked((int)0x8A150109);
    public const int RebootRequiredBeforeInstall = unchecked((int)0x8A15010A);
    private const int RebootInitiated = unchecked((int)0x8A15010B);
    public const int ExitCodeMsiAlreadyRunning = 1618;

    public static bool CompletedWithReboot(int exitCode) =>
        exitCode is RebootRequiredToFinish or RebootInitiated or 3010 or 1641;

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
            string output = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            string? detail = output.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            throw new InvalidOperationException(L.T(
                $"winget taraması başarısız (0x{result.ExitCode:X8}). {detail}".TrimEnd(),
                $"winget scan failed (0x{result.ExitCode:X8}). {detail}".TrimEnd()));
        }

        return result.StandardOutput;
    }
}
