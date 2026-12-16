using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sol Birleşik Panel — Bölüm 1: Zamanlı bilgisayar kapatma (shutdown /s /t ve /a).
/// </summary>
public sealed class ShutdownTimerPanel : UserControl, IBusyModule
{
    private readonly CogitatorTheme _theme;
    private readonly IPowerService _powerService;

    private readonly CogitatorSpinBox _minutesInput;
    private readonly CogitatorButton _scheduleButton;
    private readonly CogitatorButton _cancelButton;
    private readonly Label _statusLabel;

    private readonly System.Windows.Forms.Timer _countdownTimer;
    private bool _isBusy;

    public event Action<string>? StatusMessageChanged;
    public bool IsBusy => _isBusy;
    public string BusyWarningMessage => L.T(
        "Kapanma komutunun sonucu bekleniyor.",
        "Waiting for the shutdown command to finish.");

    public ShutdownTimerPanel(CogitatorTheme theme, IPowerService powerService)
    {
        _theme = theme;
        _powerService = powerService;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        _countdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _countdownTimer.Tick += (_, _) => UpdateCountdownLabel();

        int titleH = _theme.BodyBoldFont.Height + 4;
        int spinH = Math.Max(26, _theme.BodyFont.Height + 10);
        int presetH = Math.Max(24, _theme.SmallMonoFont.Height + 10);
        int btnHeight = Math.Max(26, _theme.BodyFont.Height + 10);
        int statusH = Math.Max(18, _theme.SmallMonoFont.Height + 4);
        MinimumSize = new Size(0, titleH + spinH + presetH + btnHeight + statusH + 18);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Başlık
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Dk + SpinBox
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // 15 / 30 / 60 / 120
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Başlat / İptal
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Durum / geri sayım

        root.Controls.Add(new Label
        {
            Text = L.T("Kapatma Zamanlayıcısı", "Shutdown Timer"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        }, 0, 0);

        var timeRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = spinH,
            MinimumSize = new Size(0, spinH),
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4),
            Padding = Padding.Empty
        };
        timeRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        timeRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        timeRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        timeRow.Controls.Add(new Label
        {
            Text = L.T("Süre (Dk):", "Minutes:"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 6, 0)
        }, 0, 0);

        _minutesInput = new CogitatorSpinBox(_theme, initialValue: 30, min: 1, max: 1440)
        {
            Dock = DockStyle.Fill,
            Height = spinH,
            Margin = Padding.Empty
        };
        timeRow.Controls.Add(_minutesInput, 1, 0);

        var presetRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = presetH,
            MinimumSize = new Size(0, presetH),
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4),
            Padding = Padding.Empty
        };
        for (int i = 0; i < 4; i++)
        {
            presetRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        }
        presetRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        int[] presets = [15, 30, 60, 120];
        for (int i = 0; i < presets.Length; i++)
        {
            int presetMinutes = presets[i];
            var presetBtn = new CogitatorButton(_theme, $"{presetMinutes} dk")
            {
                Dock = DockStyle.Fill,
                Height = presetH,
                Font = _theme.SmallMonoFont,
                Margin = new Padding(0, 0, i == presets.Length - 1 ? 0 : 4, 0)
            };
            presetBtn.Click += (_, _) => _minutesInput.Value = presetMinutes;
            presetRow.Controls.Add(presetBtn, i, 0);
        }

        var actionRow = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 3)
        };
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62f));
        actionRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38f));
        actionRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _scheduleButton = new CogitatorButton(_theme, L.T("Kapatmayı Başlat", "Start Shutdown"))
        {
            Dock = DockStyle.Fill,
            Height = btnHeight,
            BorderColorOverride = _theme.AmberAlert,
            HoverFillOverride = _theme.AmberAlert,
            HoverTextOverride = _theme.ButtonHoverText,
            ForeColor = _theme.AmberAlert,
            Margin = new Padding(0, 0, 4, 0)
        };
        _scheduleButton.Click += async (_, _) => await ScheduleShutdownAsync();

        _cancelButton = new CogitatorButton(_theme, L.T("İptal Et", "Cancel"))
        {
            Dock = DockStyle.Fill,
            Height = btnHeight,
            Margin = new Padding(4, 0, 0, 0)
        };
        _cancelButton.Click += async (_, _) => await CancelShutdownAsync();

        actionRow.Controls.Add(_scheduleButton, 0, 0);
        actionRow.Controls.Add(_cancelButton, 1, 0);

        _statusLabel = new Label
        {
            Text = L.T("Zamanlı kapatma aktif değil.", "No scheduled shutdown active."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = _theme.CrtScreenBack,
            Font = _theme.SmallMonoFont,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        root.Controls.Add(timeRow, 0, 1);
        root.Controls.Add(presetRow, 0, 2);
        root.Controls.Add(actionRow, 0, 3);
        root.Controls.Add(_statusLabel, 0, 4);
        Controls.Add(root);

        if (_powerService.ScheduledShutdownAt is { } shutdownAt && shutdownAt > DateTimeOffset.UtcNow)
        {
            _countdownTimer.Start();
            UpdateCountdownLabel();
        }
    }

    private async Task ScheduleShutdownAsync()
    {
        if (_isBusy)
        {
            return;
        }

        int minutes = _minutesInput.Value;
        var confirmation = MessageBox.Show(
            this,
            L.T(
                $"Bilgisayar {minutes} dakika sonra kapanacak. Windows açık uygulamaları zorla kapatabilir ve kaydedilmemiş çalışmalar kaybolabilir.\n\nKapatma planlansın mı?",
                $"The computer will shut down in {minutes} minute(s). Windows may force open apps to close, and unsaved work could be lost.\n\nSchedule the shutdown?"),
            L.T("Kapatma Onayı", "Confirm Shutdown"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (confirmation != DialogResult.Yes || IsDisposed)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var result = await _powerService.ScheduleShutdownAsync(minutes * 60);
            if (IsDisposed)
            {
                return;
            }

            if (result.IsSuccess)
            {
                _countdownTimer.Start();
                UpdateCountdownLabel();
                StatusMessageChanged?.Invoke(L.T($"Zamanlı kapatma ayarlandı: {minutes} dakika sonra.", $"Shutdown scheduled in {minutes} minute(s)."));
            }
            else if (result.ExitCode == 1190)
            {
                _statusLabel.ForeColor = _theme.AmberAlert;
                _statusLabel.Text = L.T("Zaten aktif bir kapatma planı var. Önce iptal edin.", "A shutdown is already scheduled. Cancel it first.");
                StatusMessageChanged?.Invoke(L.T("Zaten aktif bir kapatma planı mevcut (Kod: 1190).", "A shutdown is already scheduled (Code: 1190)."));
            }
            else
            {
                string detail = UiTextHelpers.FirstLine(result.StandardError, result.StandardOutput);
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T($"Kapatma planlanamadı (Kod: {result.ExitCode}).", $"Could not schedule shutdown (Code: {result.ExitCode}).");
                StatusMessageChanged?.Invoke(L.T($"Kapatma planlanamadı: {detail}", $"Shutdown failed: {detail}"));
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T("Kapatma planlanamadı (beklenmeyen hata).", "Could not schedule shutdown (unexpected error).");
                StatusMessageChanged?.Invoke(L.T($"Kapatma planlanamadı: {ex.Message}", $"Shutdown failed: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private async Task CancelShutdownAsync()
    {
        if (_isBusy)
        {
            return;
        }

        SetBusy(true);
        try
        {
            var result = await _powerService.CancelShutdownAsync();
            if (IsDisposed)
            {
                return;
            }

            if (result.IsSuccess)
            {
                _countdownTimer.Stop();
                _statusLabel.ForeColor = _theme.PhosphorSecondary;
                _statusLabel.Text = L.T("Zamanlı kapatma iptal edildi.", "Scheduled shutdown cancelled.");
                StatusMessageChanged?.Invoke(L.T("Zamanlı kapatma iptal edildi.", "Scheduled shutdown cancelled."));
            }
            else if (!result.IsCancelled && result.ExitCode == PowerService.NoShutdownInProgress)
            {
                _countdownTimer.Stop();
                _statusLabel.ForeColor = _theme.PhosphorReadableMuted;
                _statusLabel.Text = L.T("İptal edilecek aktif bir kapatma planı yok.", "No active shutdown to cancel.");
                StatusMessageChanged?.Invoke(L.T("Aktif kapatma planı bulunamadı.", "No active shutdown found."));
            }
            else
            {
                string detail = UiTextHelpers.FirstLine(result.StandardError, result.StandardOutput);
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T($"İptal edilemedi (Kod: {result.ExitCode}).", $"Cancel failed (Code: {result.ExitCode}).");
                StatusMessageChanged?.Invoke(L.T($"Kapatma iptal hatası: {detail}", $"Shutdown cancel error: {detail}"));
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T("İptal edilemedi (beklenmeyen hata).", "Cancel failed (unexpected error).");
                StatusMessageChanged?.Invoke(L.T($"Kapatma iptal hatası: {ex.Message}", $"Shutdown cancel error: {ex.Message}"));
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                SetBusy(false);
            }
        }
    }

    private void UpdateCountdownLabel()
    {
        if (IsDisposed || _powerService.ScheduledShutdownAt is not { } shutdownAt)
        {
            _countdownTimer.Stop();
            return;
        }

        var remaining = shutdownAt - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            _countdownTimer.Stop();
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T("Planlanan kapanma süresi doldu.", "The scheduled shutdown time has passed.");
            return;
        }

        int totalHours = (int)remaining.TotalHours;
        _statusLabel.ForeColor = _theme.AmberAlert;
        _statusLabel.Text = L.T(
            $"Kapatmaya kalan süre: {totalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}",
            $"Shutdown in: {totalHours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}");
    }

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        _minutesInput.Enabled = !busy;
        _scheduleButton.Enabled = !busy;
        _cancelButton.Enabled = !busy;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _countdownTimer.Stop();
            _countdownTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
