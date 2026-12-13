namespace SistemKontrolMerkezi.Models;

public sealed record DnsApplyStep(string Name, CommandResult Result);

public sealed record DnsApplyResult(
    IReadOnlyList<DnsApplyStep> Settings,
    CommandResult? CacheFlush = null,
    string? ValidationError = null)
{
    public bool SettingsApplied => Settings.Count > 0 && Settings.All(step => step.Result.IsSuccess);
    public bool AnySettingApplied => Settings.Any(step => step.Result.IsSuccess);
    public DnsApplyStep? FailedSetting => Settings.FirstOrDefault(step => !step.Result.IsSuccess);
}
