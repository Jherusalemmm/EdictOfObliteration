namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Harici bir Windows komut satırı aracının çalışma sonucunu taşır.
/// </summary>
public sealed record CommandResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool IsCancelled = false)
{
    public bool IsSuccess => ExitCode == 0 && !IsCancelled;
}
