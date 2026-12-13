using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sol Birleşik Panel — Bölüm 2: Windows güç planlarını (powercfg) listeler ve tek tıkla değiştirir.
/// </summary>
public sealed class PowerPlansPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IPowerService _powerService;

    private readonly CogitatorButton _refreshButton;
    private readonly FlowLayoutPanel _plansFlow;
    private readonly Label _statusLabel;

    private bool _isBusy;
    private bool _initialLoaded;

    public event Action<string>? StatusMessageChanged;

    public PowerPlansPanel(CogitatorTheme theme, IPowerService powerService)
    {
        _theme = theme;
        _powerService = powerService;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Başlık + Yenile
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // Güç planları butonları
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));     // Aktif plan bilgisi

        var headerRow = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        headerRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerRow.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        headerRow.Controls.Add(new Label
        {
            Text = L.T("Güç Planları", "Power Plan Switcher"),
            AutoSize = false,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        }, 0, 0);

        _refreshButton = new CogitatorButton(_theme, L.T("Yenile", "Refresh"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(6, 0, 0, 0)
        };
        _refreshButton.Click += async (_, _) => await LoadPowerPlansAsync();
        headerRow.Controls.Add(_refreshButton, 1, 0);

        _plansFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = false,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            BackColor = _theme.CrtScreenBack,
            Padding = Padding.Empty,
            Margin = new Padding(0, 1, 0, 2)
        };

        _statusLabel = new Label
        {
            Text = L.T("Güç planları yükleniyor...", "Loading power plans..."),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            Font = _theme.SmallMonoFont,
            AutoEllipsis = true,
            Margin = new Padding(0, 1, 0, 0)
        };

        root.Controls.Add(headerRow, 0, 0);
        root.Controls.Add(_plansFlow, 0, 1);
        root.Controls.Add(_statusLabel, 0, 2);
        Controls.Add(root);

        HandleCreated += async (_, _) =>
        {
            if (_initialLoaded)
            {
                return;
            }
            _initialLoaded = true;
            await LoadPowerPlansAsync();
        };
    }

    private async Task LoadPowerPlansAsync()
    {
        if (_isBusy || IsDisposed)
        {
            return;
        }

        SetBusy(true);
        _statusLabel.ForeColor = _theme.PhosphorReadableMuted;
        _statusLabel.Text = L.T("Güç planları okunuyor...", "Reading power plans...");

        try
        {
            var plans = await _powerService.GetPowerPlansAsync();
            if (IsDisposed)
            {
                return;
            }

            RenderPowerPlans(plans);
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T($"Güç planları okunamadı: {ex.Message}", $"Failed to read power plans: {ex.Message}");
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

    private void RenderPowerPlans(IReadOnlyList<PowerPlanInfo> plans)
    {
        _plansFlow.SuspendLayout();
        UiTextHelpers.DisposeChildren(_plansFlow);

        if (plans.Count == 0)
        {
            _statusLabel.ForeColor = _theme.AmberAlert;
            _statusLabel.Text = L.T("Güç planı bulunamadı.", "No power plans found.");
            _plansFlow.ResumeLayout();
            return;
        }

        int minPlanHeight = Math.Max(24, _theme.BodyFont.Height + 9);
        PowerPlanInfo? activePlan = null;
        foreach (var plan in plans)
        {
            if (plan.IsActive)
            {
                activePlan = plan;
            }

            var btn = new CogitatorButton(_theme, plan.IsActive ? $"● {plan.Name}" : plan.Name)
            {
                IsActiveHighlight = plan.IsActive,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(96, minPlanHeight),
                Margin = new Padding(0, 0, 5, 4),
                Tag = plan
            };

            btn.Click += async (_, _) => await ActivatePowerPlanAsync(plan);
            _plansFlow.Controls.Add(btn);
        }

        _plansFlow.ResumeLayout();

        _statusLabel.ForeColor = _theme.PhosphorSecondary;
        _statusLabel.Text = activePlan is not null
            ? L.T($"Aktif plan: {activePlan.Name}", $"Active plan: {activePlan.Name}")
            : L.T($"{plans.Count} güç planı listelendi.", $"{plans.Count} power plans listed.");
    }

    private async Task ActivatePowerPlanAsync(PowerPlanInfo plan)
    {
        if (_isBusy)
        {
            return;
        }

        SetBusy(true);
        _statusLabel.ForeColor = _theme.AmberAlert;
        _statusLabel.Text = L.T($"Uygulanıyor: {plan.Name}...", $"Applying: {plan.Name}...");
        bool applied = false;

        try
        {
            var result = await _powerService.SetActivePowerPlanAsync(plan.Guid);
            if (IsDisposed)
            {
                return;
            }

            if (result.IsSuccess)
            {
                applied = true;
                var updatedPlans = await _powerService.GetPowerPlansAsync();
                if (!IsDisposed)
                {
                    RenderPowerPlans(updatedPlans);
                    StatusMessageChanged?.Invoke(L.T($"Güç planı değiştirildi: {plan.Name}", $"Power plan changed: {plan.Name}"));
                }
            }
            else
            {
                string detail = UiTextHelpers.FirstLine(result.StandardError, result.StandardOutput);
                _statusLabel.ForeColor = _theme.CrimsonBright;
                _statusLabel.Text = L.T($"Plan değiştirilemedi (Kod: {result.ExitCode}).", $"Could not change plan (Code: {result.ExitCode}).");
                StatusMessageChanged?.Invoke(L.T($"Güç planı değiştirme hatası: {detail}", $"Power plan change error: {detail}"));
            }
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _statusLabel.ForeColor = applied ? _theme.AmberAlert : _theme.CrimsonBright;
                _statusLabel.Text = applied
                    ? L.T("Plan değiştirildi, liste yenilenemedi.", "Plan changed, but the list could not be refreshed.")
                    : L.T("Plan değiştirilemedi (beklenmeyen hata).", "Could not change plan (unexpected error).");
                StatusMessageChanged?.Invoke($"{_statusLabel.Text} {ex.Message}");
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

    private void SetBusy(bool busy)
    {
        _isBusy = busy;
        _refreshButton.Enabled = !busy;
        foreach (Control control in _plansFlow.Controls)
        {
            control.Enabled = !busy;
        }
    }
}
