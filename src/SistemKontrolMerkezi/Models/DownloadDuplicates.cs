namespace SistemKontrolMerkezi.Models;

internal sealed record DuplicateGroup(int Number, string RetainedPath);

internal sealed record DuplicateResult(
    IReadOnlyDictionary<string, DuplicateGroup> ByPath,
    int GroupCount,
    long PotentialBytes,
    int Skipped);

internal readonly record struct DuplicateProgress(int Completed, int Candidates, int Percent);
