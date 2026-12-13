using System.Text;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

public sealed class WindowsHealthService
{
    private readonly IProcessRunner _processRunner;
    private readonly IDiskService _diskService;
    private readonly Func<bool> _isAdministrator;

    public WindowsHealthService(IProcessRunner processRunner, IDiskService diskService)
        : this(processRunner, diskService, SystemTools.IsRunningAsAdministrator)
    {
    }

    internal WindowsHealthService(IProcessRunner processRunner, IDiskService diskService, Func<bool> isAdministrator)
    {
        _processRunner = processRunner;
        _diskService = diskService;
        _isAdministrator = isAdministrator;
    }

    public bool HasAdministratorAccess => _isAdministrator();

    public async Task<IReadOnlyList<string>> GetNtfsVolumesAsync(CancellationToken cancellationToken = default)
    {
        var disks = await _diskService.GetDisksAsync(cancellationToken).ConfigureAwait(false);
        return disks
            .Where(disk => disk.DriveType is DriveType.Fixed or DriveType.Removable
                && string.Equals(disk.DriveFormat, "NTFS", StringComparison.OrdinalIgnoreCase))
            .Select(disk => disk.Name.TrimEnd('\\'))
            .Where(volume => volume.Length == 2 && char.IsAsciiLetter(volume[0]) && volume[1] == ':')
            .ToArray();
    }

    internal static string GetCommandText(WindowsHealthCheck check, string? volume)
    {
        var (file, args) = GetCommand(check, volume ?? "<NTFS>");
        return $"{Path.GetFileName(file)} {string.Join(' ', args)}";
    }

    public async Task<QueueJobOutcome> RunAsync(
        WindowsHealthCheck check,
        string? volume,
        Action<string>? onOutputLine,
        CancellationToken cancellationToken)
    {
        if (!HasAdministratorAccess)
        {
            return new QueueJobOutcome(false, L.T("Bu denetim yönetici yetkisi gerektirir.", "This check requires administrator privileges."));
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return new QueueJobOutcome(false, L.T("Denetim başlatılmadan iptal edildi.", "Check cancelled before starting."));
        }

        if (check == WindowsHealthCheck.ChkdskScan)
        {
            var volumes = await GetNtfsVolumesAsync(cancellationToken).ConfigureAwait(false);
            volume = volumes.FirstOrDefault(item => string.Equals(item, volume, StringComparison.OrdinalIgnoreCase));
            if (volume is null)
            {
                return new QueueJobOutcome(false, L.T("Seçilen yerel NTFS sürücüsü artık kullanılamıyor.", "The selected local NTFS volume is no longer available."));
            }
        }

        var (file, args) = GetCommand(check, volume);
        string command = $"{Path.GetFileName(file)} {string.Join(' ', args)}";
        onOutputLine?.Invoke($"    {command}");
        var result = await _processRunner.RunAsync(
            file,
            args,
            onOutputLine: line => WriteOutput(line, onOutputLine),
            onErrorLine: line => WriteOutput(line, onOutputLine),
            outputEncoding: check == WindowsHealthCheck.SfcVerifyOnly ? Encoding.Unicode : SystemTools.OemEncoding,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (result.IsCancelled)
        {
            return new QueueJobOutcome(false, L.T("Denetim iptal edildi.", "Check cancelled."));
        }

        if (result.ExitCode == -1)
        {
            WriteOutput(result.StandardError, onOutputLine);
        }

        if (check == WindowsHealthCheck.ChkdskScan)
        {
            return result.ExitCode switch
            {
                0 => new QueueJobOutcome(true, L.T("CHKDSK dosya sistemi hatası bulmadı.", "CHKDSK found no file system errors.")),
                1 => new QueueJobOutcome(true, L.T("CHKDSK hata buldu ve düzeltti. Ayrıntılar canlı günlükte.", "CHKDSK found and fixed errors. See the live log for details.")),
                2 => new QueueJobOutcome(true, L.T("CHKDSK kod 2 ile tamamlandı. Temizleme ayrıntılarına günlükten bakın.", "CHKDSK finished with code 2. See the log for cleanup details.")),
                3 => new QueueJobOutcome(false, L.T("CHKDSK sürücüyü doğrulayamadı veya hatalar kaldı. Ayrıntılar canlı günlükte.", "CHKDSK could not verify the volume or errors remain. See the live log for details.")),
                _ => FailedCommand(command, result.ExitCode)
            };
        }

        if (check == WindowsHealthCheck.WmiVerifyRepository && result.ExitCode is 1358 or unchecked((int)0x8007054e))
        {
            return new QueueJobOutcome(false, L.T("WMI deposunda tutarsızlık bulundu. Ayrıntılar canlı günlükte.", "The WMI repository is inconsistent. See the live log for details."));
        }

        return result.IsSuccess
            ? new QueueJobOutcome(true, L.T("Denetim tamamlandı. Windows'un sonucuna canlı günlükten bakın.", "Check completed. See the live log for the Windows result."))
            : FailedCommand(command, result.ExitCode);
    }

    private static (string File, string[] Args) GetCommand(WindowsHealthCheck check, string? volume) => check switch
    {
        WindowsHealthCheck.DismCheckHealth => (SystemTools.Dism, ["/Online", "/Cleanup-Image", "/CheckHealth"]),
        WindowsHealthCheck.DismScanHealth => (SystemTools.Dism, ["/Online", "/Cleanup-Image", "/ScanHealth"]),
        WindowsHealthCheck.SfcVerifyOnly => (SystemTools.Sfc, ["/verifyonly"]),
        WindowsHealthCheck.ChkdskScan => (SystemTools.Chkdsk, [volume!, "/scan"]),
        WindowsHealthCheck.WmiVerifyRepository => (SystemTools.WinMgmt, ["/verifyrepository"]),
        WindowsHealthCheck.WindowsRecoveryInfo => (SystemTools.ReagentC, ["/info"]),
        _ => throw new ArgumentOutOfRangeException(nameof(check))
    };

    private static QueueJobOutcome FailedCommand(string command, int code) =>
        new(false, L.T($"{command} hata koduyla sonlandı ({code}).", $"{command} exited with an error ({code})."));

    private static void WriteOutput(string line, Action<string>? onOutputLine)
    {
        if (!string.IsNullOrWhiteSpace(line))
        {
            onOutputLine?.Invoke(line.Trim());
        }
    }
}
