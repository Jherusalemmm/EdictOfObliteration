using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sol Birleşik Panel — Bölüm 4: Açılışta yalnızca 1 kez WMI ile okunan İşletim Sistemi,
/// İşlemci, Anakart, Ekran Kartı ve RAM özeti.
/// </summary>
public sealed class SystemSpecsPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly ISystemInfoService _systemInfoService;
    private readonly HoverToolTip _toolTip;

    private readonly Label _osValue;
    private readonly Label _cpuValue;
    private readonly Label _boardValue;
    private readonly Label _gpuValue;
    private readonly Label _ramValue;

    private bool _loadedOnce;

    public SystemSpecsPanel(CogitatorTheme theme, ISystemInfoService systemInfoService)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _systemInfoService = systemInfoService;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        root.Controls.Add(new Label
        {
            Text = L.T("Sistem Bileşenleri", "System Hardware"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        }, 0, 0);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            BackColor = Color.Transparent
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (int i = 0; i < 5; i++)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 20f));
        }

        _osValue = AddSpecRow(grid, 0, L.T("İşletim Sistemi:", "OS:"));
        _cpuValue = AddSpecRow(grid, 1, L.T("İşlemci:", "CPU:"));
        _boardValue = AddSpecRow(grid, 2, L.T("Anakart:", "Motherboard:"));
        _gpuValue = AddSpecRow(grid, 3, L.T("Ekran Kartı:", "GPU:"));
        _ramValue = AddSpecRow(grid, 4, "RAM:");

        root.Controls.Add(grid, 0, 1);
        Controls.Add(root);

        HandleCreated += async (_, _) => await LoadSpecsOnceAsync();
    }

    private Label AddSpecRow(TableLayoutPanel grid, int row, string title)
    {
        var keyLabel = new Label
        {
            Text = title,
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 8, 0)
        };

        var valueLabel = new Label
        {
            Text = L.T("Okunuyor...", "Reading..."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorPrimary,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        grid.Controls.Add(keyLabel, 0, row);
        grid.Controls.Add(valueLabel, 1, row);
        return valueLabel;
    }

    private async Task LoadSpecsOnceAsync()
    {
        if (_loadedOnce || IsDisposed)
        {
            return;
        }

        _loadedOnce = true;

        try
        {
            var specs = await _systemInfoService.GetSystemSpecsAsync();
            if (IsDisposed)
            {
                return;
            }

            SetSpecValue(_osValue, specs.OsVersion);
            SetSpecValue(_cpuValue, specs.Cpu);
            SetSpecValue(_boardValue, specs.Motherboard);
            SetSpecValue(_gpuValue, specs.Gpu);
            SetSpecValue(_ramValue, specs.Ram);
        }
        catch (Exception ex)
        {
            if (IsDisposed)
            {
                return;
            }

            string err = L.T($"Okunamadı ({ex.Message})", $"Unavailable ({ex.Message})");
            SetSpecValue(_osValue, err);
            SetSpecValue(_cpuValue, "-");
            SetSpecValue(_boardValue, "-");
            SetSpecValue(_gpuValue, "-");
            SetSpecValue(_ramValue, "-");
        }
    }

    private void SetSpecValue(Label label, string text)
    {
        label.Text = text;
        _toolTip.SetToolTip(label, text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
