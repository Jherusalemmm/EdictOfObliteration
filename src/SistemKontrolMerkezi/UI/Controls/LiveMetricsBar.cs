using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Üst Telemetri Şeridi: 2 satır × 4 sütun halinde 8 canlı sistem değerini
/// (CPU Hızı, GPU Sıcaklık, CPU/GPU/RAM/Ana SSD Kullanımı, Ağ Hızı ve Sistem Açık Kalma Süresi) gösterir.
/// </summary>
public sealed class LiveMetricsBar : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IPerformanceMonitorService _monitorService;
    private readonly System.Windows.Forms.Timer _pollTimer;

    private readonly Label _cpuClockValue;
    private readonly Label _gpuTempValue;
    private readonly CogitatorProgressBar _ramBar;
    private readonly Label _ramValue;
    private readonly Label _networkValue;

    private readonly CogitatorProgressBar _cpuBar;
    private readonly Label _cpuValue;
    private readonly CogitatorProgressBar _gpuBar;
    private readonly Label _gpuValue;
    private readonly CogitatorProgressBar _ssdBar;
    private readonly Label _ssdValue;
    private readonly Label _uptimeValue;

    private readonly HoverToolTip _toolTip;
    private bool _initialLoaded;
    private bool _isPolling;

    public LiveMetricsBar(CogitatorTheme theme, IPerformanceMonitorService monitorService)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);
        _monitorService = monitorService;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        for (int c = 0; c < 4; c++)
        {
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        }

        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        // Satır 0: CPU Hızı | GPU Sıcaklık | RAM Kullanımı | Ağ Kullanımı
        var (cpuClockCell, cpuClockVal) = CreateValueCell(L.T("CPU Hızı", "CPU Speed"), "-- GHz");
        var (gpuTempCell, gpuTempVal) = CreateValueCell(L.T("GPU Sıcaklığı", "GPU Temp"), "-- °C");
        var (ramCell, ramBar, ramVal) = CreateBarCell(L.T("RAM Kullanımı", "RAM Usage"));
        var (netCell, netVal) = CreateValueCell(L.T("Ağ Kullanımı", "Network"), "0 KB/s");

        // Satır 1: CPU Kullanımı | GPU Kullanımı | Ana SSD Kullanımı | Sistem Açık Kalma
        var (cpuCell, cpuBar, cpuVal) = CreateBarCell(L.T("CPU Kullanımı", "CPU Usage"));
        var inspectProcesses = new EventHandler((_, _) => SystemInspectionPanel.OpenFeature(this, _theme, SystemInspectionPanel.Feature.Processes));
        AttachProcessInspector(cpuCell, inspectProcesses);
        _toolTip.SetToolTip(cpuCell, L.T("Süreçlerin CPU ve bellek kullanımını incelemek için tıklayın.", "Click to inspect process CPU and memory usage."));
        var (gpuCell, gpuBar, gpuVal) = CreateBarCell(L.T("GPU Kullanımı", "GPU Usage"));
        var (ssdCell, ssdBar, ssdVal) = CreateBarCell(L.T("Ana SSD", "Main SSD"));
        var (uptimeCell, uptimeVal) = CreateValueCell(L.T("Açık Kalma", "Uptime"), "--:--:--");

        _toolTip.SetToolTip(cpuClockVal, L.T(
            "Anlık işlemci çalışma frekansı (Windows Görev Yöneticisi ile uyumlu resmi sayaç).",
            "Real-time CPU frequency (official counter matching Windows Task Manager)."));
        _toolTip.SetToolTip(gpuTempVal, L.T(
            "Resmi kullanıcı modu sürücü sensörü (AMD ADL2 / NVIDIA NVML).",
            "Official user-mode driver sensor (AMD ADL2 / NVIDIA NVML)."));

        _cpuClockValue = cpuClockVal;
        _gpuTempValue = gpuTempVal;
        _ramBar = ramBar;
        _ramValue = ramVal;
        _networkValue = netVal;

        _cpuBar = cpuBar;
        _cpuValue = cpuVal;
        _gpuBar = gpuBar;
        _gpuValue = gpuVal;
        _ssdBar = ssdBar;
        _ssdValue = ssdVal;
        _uptimeValue = uptimeVal;

        grid.Controls.Add(cpuClockCell, 0, 0);
        grid.Controls.Add(gpuTempCell, 1, 0);
        grid.Controls.Add(ramCell, 2, 0);
        grid.Controls.Add(netCell, 3, 0);

        grid.Controls.Add(cpuCell, 0, 1);
        grid.Controls.Add(gpuCell, 1, 1);
        grid.Controls.Add(ssdCell, 2, 1);
        grid.Controls.Add(uptimeCell, 3, 1);

        Controls.Add(grid);

        _pollTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _pollTimer.Tick += OnPollTimerTick;

        HandleCreated += async (_, _) =>
        {
            if (_initialLoaded)
            {
                return;
            }
            _initialLoaded = true;
            await StartMonitoringAsync();
        };

        void AttachProcessInspector(Control control, EventHandler click)
        {
            control.Cursor = Cursors.Hand;
            control.Click += click;
            foreach (Control child in control.Controls)
                AttachProcessInspector(child, click);
        }
    }

    private (Control Cell, Label ValueLabel) CreateValueCell(string titleText, string initialText)
    {
        var box = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtPanelBack,
            EnableScanlines = false,
            Margin = new Padding(2),
            Padding = new Padding(6, 2, 6, 2)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = _theme.CrtPanelBack,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));

        var title = new Label
        {
            Text = titleText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.BrassBright,
            BackColor = _theme.CrtPanelBack,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        var value = new Label
        {
            Text = initialText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.TitleFont,
            ForeColor = _theme.PhosphorPrimary,
            BackColor = _theme.CrtPanelBack,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(value, 0, 1);
        box.Controls.Add(layout);

        return (box, value);
    }

    private (Control Cell, CogitatorProgressBar Bar, Label ValueLabel) CreateBarCell(string titleText)
    {
        var box = new CogitatorCrtPanel(_theme, enableVignette: false, borderColor: _theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtPanelBack,
            EnableScanlines = false,
            Margin = new Padding(2),
            Padding = new Padding(6, 2, 6, 2)
        };

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = _theme.CrtPanelBack,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));

        var title = new Label
        {
            Text = titleText,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.BrassBright,
            BackColor = _theme.CrtPanelBack,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        var value = new Label
        {
            Text = "--%",
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorPrimary,
            BackColor = _theme.CrtPanelBack,
            Margin = new Padding(4, 0, 0, 0)
        };

        var bar = new CogitatorProgressBar(_theme)
        {
            Dock = DockStyle.Fill,
            Maximum = 100,
            Value = 0,
            Margin = new Padding(0, 1, 0, 1)
        };

        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(value, 1, 0);
        layout.Controls.Add(bar, 0, 1);
        layout.SetColumnSpan(bar, 2);
        box.Controls.Add(layout);

        return (box, bar, value);
    }

    private async Task StartMonitoringAsync()
    {
        if (IsDisposed)
        {
            return;
        }

        bool ok = await _monitorService.InitializeAsync();
        if (IsDisposed)
        {
            return;
        }

        if (!ok)
        {
            _cpuValue.Text = L.T("Yok", "N/A");
            _ramValue.Text = L.T("Yok", "N/A");
            _cpuValue.ForeColor = _theme.CrimsonBright;
            _ramValue.ForeColor = _theme.CrimsonBright;
            return;
        }

        OnPollTimerTick(this, EventArgs.Empty);
        _pollTimer.Start();
    }

    private async void OnPollTimerTick(object? sender, EventArgs e)
    {
        if (IsDisposed)
        {
            _pollTimer.Stop();
            return;
        }

        if (_isPolling)
        {
            return;
        }

        _isPolling = true;
        try
        {
            // Ağ bağdaştırıcıları ve PerformanceCounter okumaları UI iş parçacığını asla kilitlemez
            var sample = await Task.Run(_monitorService.ReadSample);
            if (IsDisposed || !sample.IsAvailable)
            {
                return;
            }

            UpdateClockDisplay(_cpuClockValue, sample.CpuClockGhz);
            UpdateTempDisplay(_gpuTempValue, sample.GpuTempC, warnAt: 75, critAt: 85);

            UpdatePercentBar(_cpuBar, _cpuValue, sample.CpuPercent, warnAt: 75, critAt: 90);
            UpdatePercentBar(_ramBar, _ramValue, sample.RamPercent, warnAt: 80, critAt: 92);
            UpdatePercentBar(_gpuBar, _gpuValue, sample.GpuPercent, warnAt: 80, critAt: 95);
            UpdatePercentBar(_ssdBar, _ssdValue, sample.MainSsdPercent, warnAt: 80, critAt: 95);

            if (sample.NetworkBytesPerSec is double networkRate)
            {
                SetLabelIfChanged(_networkValue, FormatNetworkRate(networkRate),
                    networkRate >= 1024 * 1024 ? _theme.PhosphorPrimary : _theme.PhosphorSecondary);
            }
            else
            {
                SetLabelIfChanged(_networkValue, "-- KB/s", _theme.PhosphorReadableMuted);
            }

            SetLabelIfChanged(
                _uptimeValue,
                FormatUptime(sample.SystemUptime),
                _theme.PhosphorPrimary);
        }
        catch
        {
            // Arka plan okuma hatası bir sonraki tikte yeniden denenir.
        }
        finally
        {
            _isPolling = false;
        }
    }

    private void UpdateClockDisplay(Label label, double? clockGhz)
    {
        if (clockGhz is null)
        {
            SetLabelIfChanged(label, "-- GHz", _theme.PhosphorReadableMuted);
            return;
        }

        SetLabelIfChanged(label, $"{clockGhz.Value:0.00} GHz", _theme.PhosphorPrimary);
    }

    private void UpdateTempDisplay(Label label, double? tempC, int warnAt, int critAt)
    {
        if (tempC is null)
        {
            SetLabelIfChanged(label, "-- °C", _theme.PhosphorReadableMuted);
            return;
        }

        int rounded = (int)Math.Round(tempC.Value);
        Color color = rounded >= critAt
            ? _theme.CrimsonBright
            : (rounded >= warnAt ? _theme.AmberAlert : _theme.PhosphorPrimary);
        SetLabelIfChanged(label, $"{rounded} °C", color);
    }

    private void UpdatePercentBar(CogitatorProgressBar bar, Label label, double? percent, int warnAt, int critAt)
    {
        if (percent is null)
        {
            bar.Value = 0;
            if (bar.BarColorOverride is not null)
            {
                bar.BarColorOverride = null;
            }
            SetLabelIfChanged(label, "--%", _theme.PhosphorReadableMuted);
            return;
        }

        int pct = Math.Clamp((int)Math.Round(percent.Value), 0, 100);
        bar.Value = pct;
        Color? nextOverride = pct >= critAt
            ? _theme.CrimsonAlert
            : (pct >= warnAt ? _theme.AmberAlert : null);
        if (bar.BarColorOverride != nextOverride)
        {
            bar.BarColorOverride = nextOverride;
        }

        Color textColor = pct >= critAt
            ? _theme.CrimsonBright
            : (pct >= warnAt ? _theme.AmberAlert : _theme.PhosphorPrimary);
        SetLabelIfChanged(label, L.IsEnglish ? $"{pct}%" : $"%{pct}", textColor);
    }

    private static void SetLabelIfChanged(Label label, string text, Color foreColor)
    {
        if (!string.Equals(label.Text, text, StringComparison.Ordinal))
        {
            label.Text = text;
        }

        if (label.ForeColor != foreColor)
        {
            label.ForeColor = foreColor;
        }
    }

    private static string FormatNetworkRate(double bytesPerSec)
    {
        if (bytesPerSec >= 1024d * 1024d * 1024d)
        {
            return $"{bytesPerSec / (1024d * 1024d * 1024d):0.0} GB/s";
        }

        if (bytesPerSec >= 1024d * 1024d)
        {
            return $"{bytesPerSec / (1024d * 1024d):0.0} MB/s";
        }

        return $"{Math.Round(bytesPerSec / 1024d):0} KB/s";
    }

    private static string FormatUptime(TimeSpan uptime)
    {
        if (uptime.Days > 0)
        {
            return L.IsEnglish
                ? $"{uptime.Days}d {uptime.Hours:00}h {uptime.Minutes:00}m"
                : $"{uptime.Days}g {uptime.Hours:00}s {uptime.Minutes:00}d";
        }

        return $"{uptime.Hours:00}:{uptime.Minutes:00}:{uptime.Seconds:00}";
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Stop();
            _pollTimer.Dispose();
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
