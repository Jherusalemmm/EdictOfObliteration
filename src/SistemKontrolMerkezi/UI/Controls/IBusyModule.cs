namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Uzun süren ve yarıda bırakılmaması gereken bir işlem yürütebilen modül sözleşmesi.
/// Kullanıcı ana pencereyi kapatırken bu modüller sorgulanır; işlem bitene kadar kapanış engellenir.
/// </summary>
public interface IBusyModule
{
    bool IsBusy { get; }

    string BusyWarningMessage { get; }
}
