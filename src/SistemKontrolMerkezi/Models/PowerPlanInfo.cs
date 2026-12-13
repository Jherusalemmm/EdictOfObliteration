namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Windows güç planı (powercfg /list) bilgisini temsil eder.
/// </summary>
public sealed record PowerPlanInfo(
    Guid Guid,
    string Name,
    bool IsActive);
