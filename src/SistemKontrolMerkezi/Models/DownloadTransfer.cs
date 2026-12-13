namespace SistemKontrolMerkezi.Models;

internal enum TransferKind { Move, Rename, Organize }

internal sealed record TransferEntry(DownloadFileItem Source, string Target, string? SkipReason);

internal sealed record TransferPlan(string Root, TransferKind Kind, IReadOnlyList<TransferEntry> Entries)
{
    public int ReadyCount => Entries.Count(e => e.SkipReason == null);
}
