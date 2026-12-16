using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

internal sealed class ApplicationUpdateButton : UserControl, IBusyModule
{
    private readonly CogitatorTheme _theme;
    private readonly CogitatorButton _button;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _running;

    private static bool _startupCheckAttempted;
    private static ApplicationRelease? _cachedRelease;

    public bool IsBusy => _running;

    public string BusyWarningMessage => L.T(
        "Uygulama güncellemesi şu anda indiriliyor veya kontrol ediliyor.\nİşlem tamamlanana kadar pencere kapatılamaz.",
        "An application update is currently being checked or downloaded.\nThe window cannot be closed until it completes.");

    internal ApplicationUpdateButton(CogitatorTheme theme)
    {
        _theme = theme;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _button = new CogitatorButton(theme, GetIdleButtonText())
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        if (_cachedRelease is not null)
        {
            _button.BorderColorOverride = _theme.AmberAlert;
        }

        Controls.Add(_button);
        _button.Click += async (_, _) => await RunInteractiveAsync();
    }

    public override Size GetPreferredSize(Size proposedSize) => _button.GetPreferredSize(proposedSize);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_startupCheckAttempted && ApplicationUpdateService.IsConfigured())
        {
            _ = CheckSilentlyOnStartupAsync();
        }
    }

    private string GetIdleButtonText() => _cachedRelease is { } rel
        ? L.T($"Güncelleme: v{rel.Version.ToString(3)}", $"Update: v{rel.Version.ToString(3)}")
        : L.T("Uygulamayı güncelle", "Update application");

    private void SetButtonTextAndRelayout(string text)
    {
        if (_button.ButtonText == text) return;
        _button.ButtonText = text;
        Parent?.PerformLayout();
    }

    private async Task CheckSilentlyOnStartupAsync()
    {
        try
        {
            CancellationToken token = _lifetime.Token;
            using var service = new ApplicationUpdateService();
            var release = await service.CheckAsync(token);
            if (!token.IsCancellationRequested)
            {
                _startupCheckAttempted = true;
            }
            if (release is null || IsDisposed || token.IsCancellationRequested)
            {
                return;
            }

            _cachedRelease = release;
            if (!IsDisposed && IsHandleCreated)
            {
                BeginInvoke(() =>
                {
                    if (IsDisposed || _running) return;
                    SetButtonTextAndRelayout(GetIdleButtonText());
                    _button.BorderColorOverride = _theme.AmberAlert;
                });
            }
        }
        catch
        {
            // Açılışta sessiz kontrol: çevrimdışı veya geçici ağ hatasında kullanıcıyı rahatsız etme.
        }
    }

    private async Task RunInteractiveAsync()
    {
        if (_running) return;
        _running = true;
        _button.Enabled = false;
        CancellationToken token = _lifetime.Token;
        using var service = new ApplicationUpdateService();
        try
        {
            SetButtonTextAndRelayout(L.T("Kontrol ediliyor…", "Checking…"));
            var release = await service.CheckAsync(token);
            if (IsDisposed || token.IsCancellationRequested) return;
            if (release is null)
            {
                _cachedRelease = null;
                _button.BorderColorOverride = null;
                MessageBox.Show(this,
                    L.T("Güncel sürümü kullanıyorsunuz.", "You are using the latest version."),
                    L.T("Güncelleme Kontrolü", "Update Check"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            _cachedRelease = release;

            using var dialog = new ApplicationUpdateDialog(this, _theme, release, service, token);
            dialog.ShowDialog(this);
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                MessageBox.Show(this,
                    L.T("Bağlantı zaman aşımına uğradı.", "The connection timed out."),
                    L.T("Güncelleme Kontrolü", "Update Check"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !token.IsCancellationRequested)
            {
                MessageBox.Show(this, ex.Message, L.T("Güncelleme Kontrolü", "Update Check"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        finally
        {
            _running = false;
            if (!IsDisposed)
            {
                _button.Enabled = true;
                SetButtonTextAndRelayout(GetIdleButtonText());
                _button.BorderColorOverride = _cachedRelease is not null ? _theme.AmberAlert : null;
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed) { _lifetime.Cancel(); _lifetime.Dispose(); }
        base.Dispose(disposing);
    }
}
