using SistemKontrolMerkezi.Services;

namespace SistemKontrolMerkezi.UI;

/// <summary>
/// Yakalanmamış hataların uygulamayı sessizce kapatmasını engelleyen genel hata yakalayıcı.
/// </summary>
internal static class GlobalExceptionHandler
{
    private static int _isShowing;

    /// <summary>
    /// Herhangi bir pencere oluşturulmadan önce çağrılmalıdır.
    /// </summary>
    public static void Register()
    {
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowError(e.Exception, canContinue: true);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex)
            {
                ShowError(ex, canContinue: false);
            }
        };
    }

    private static void ShowError(Exception ex, bool canContinue)
    {
        // Art arda gelen hatalarda üst üste pencere açılmasını önle
        if (Interlocked.Exchange(ref _isShowing, 1) == 1)
        {
            return;
        }

        try
        {
            string header = canContinue
                ? L.T(
                    "Beklenmeyen bir hata oluştu. Uygulama çalışmaya devam edecek.",
                    "An unexpected error occurred. The application will continue running.")
                : L.T(
                    "Kritik bir hata oluştu ve uygulamanın kapanması gerekiyor.",
                    "A critical error occurred and the application needs to close.");

            MessageBox.Show(
                $"{header}{Environment.NewLine}{Environment.NewLine}{ex.GetType().Name}: {ex.Message}",
                L.T("Edict of Obliteration — Hata", "Edict of Obliteration — Error"),
                MessageBoxButtons.OK,
                canContinue ? MessageBoxIcon.Warning : MessageBoxIcon.Error);
        }
        catch
        {
            // Hata penceresi bile gösterilemiyorsa yapılacak başka bir şey yok.
        }
        finally
        {
            Interlocked.Exchange(ref _isShowing, 0);
        }
    }
}
