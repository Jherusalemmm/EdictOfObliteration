using System.Text.RegularExpressions;
using SistemKontrolMerkezi.Models;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// Windows yerleşik shutdown.exe ve powercfg.exe araçlarını asenkron olarak yönetir.
/// </summary>
public sealed partial class PowerService : IPowerService
{
    public const int NoShutdownInProgress = 1116;

    private readonly IProcessRunner _processRunner;
    private long _scheduledShutdownUtcTicks;

    public event Action? PowerPlansChanged;

    public void NotifyPowerPlansChanged() => PowerPlansChanged?.Invoke();

    public DateTimeOffset? ScheduledShutdownAt
    {
        get
        {
            long ticks = Interlocked.Read(ref _scheduledShutdownUtcTicks);
            return ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
    }

    [GeneratedRegex(
        @"([0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12})\s*\((.+)\)\s*(\*)?\s*$",
        RegexOptions.Compiled)]
    private static partial Regex PowerPlanLineRegex();

    public PowerService(IProcessRunner processRunner)
    {
        _processRunner = processRunner;
    }

    public async Task<CommandResult> ScheduleShutdownAsync(int delaySeconds, CancellationToken cancellationToken = default)
    {
        if (delaySeconds < 1 || delaySeconds > 315_360_000)
        {
            throw new ArgumentOutOfRangeException(nameof(delaySeconds), "Kapatma süresi 1 saniye ile 10 yıl arasında olmalıdır.");
        }

        var result = await _processRunner.RunAsync(
            SystemTools.Shutdown,
            ["/s", "/t", delaySeconds.ToString(System.Globalization.CultureInfo.InvariantCulture)],
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            Interlocked.Exchange(ref _scheduledShutdownUtcTicks, DateTimeOffset.UtcNow.AddSeconds(delaySeconds).UtcTicks);
        }

        return result;
    }

    public async Task<CommandResult> CancelShutdownAsync(CancellationToken cancellationToken = default)
    {
        var result = await _processRunner.RunAsync(
            SystemTools.Shutdown,
            ["/a"],
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess || (!result.IsCancelled && result.ExitCode == NoShutdownInProgress))
        {
            Interlocked.Exchange(ref _scheduledShutdownUtcTicks, 0);
        }

        return result;
    }

    public async Task<IReadOnlyList<PowerPlanInfo>> GetPowerPlansAsync(CancellationToken cancellationToken = default)
    {
        var result = await _processRunner.RunAsync(
            SystemTools.PowerCfg,
            ["/list"],
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        if (result.IsCancelled)
        {
            throw new OperationCanceledException(L.T("Güç planı sorgusu iptal edildi.", "Power plan query cancelled."));
        }

        if (!result.IsSuccess)
        {
            string output = string.IsNullOrWhiteSpace(result.StandardError) ? result.StandardOutput : result.StandardError;
            string? detail = output.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            throw new InvalidOperationException(L.T(
                $"powercfg /list başarısız (kod {result.ExitCode}). {detail}".TrimEnd(),
                $"powercfg /list failed (code {result.ExitCode}). {detail}".TrimEnd()));
        }

        return ParsePowerPlans(result.StandardOutput);
    }

    public Task<CommandResult> SetActivePowerPlanAsync(Guid planGuid, CancellationToken cancellationToken = default)
    {
        return _processRunner.RunAsync(
            SystemTools.PowerCfg,
            ["/setactive", planGuid.ToString("D")],
            outputEncoding: SystemTools.OemEncoding,
            cancellationToken: cancellationToken);
    }

    public static IReadOnlyList<PowerPlanInfo> ParsePowerPlans(string output)
    {
        var plans = new List<PowerPlanInfo>();

        using var reader = new StringReader(output);
        while (reader.ReadLine() is { } line)
        {
            var match = PowerPlanLineRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }

            if (!Guid.TryParse(match.Groups[1].Value, out var guid))
            {
                continue;
            }

            string name = match.Groups[2].Value.Trim();
            bool isActive = match.Groups[3].Success;
            plans.Add(new PowerPlanInfo(guid, name, isActive));
        }

        return plans;
    }
}
