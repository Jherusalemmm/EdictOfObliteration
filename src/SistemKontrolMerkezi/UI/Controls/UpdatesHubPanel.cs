using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Güncelleme Merkezi (UpdatesHubPanel):
/// Tüm güncelleme kaynaklarını (Winget, Microsoft Store ve Windows Update) tek çatı altında
/// toplar. Her kaynak yalnızca kendi manuel "Güncellemeleri Tara" butonuyla denetlenir ve tarama
/// sonrasında alt sekme rozeti dinamik olarak (N) ile güncellenir.
/// </summary>
public sealed class UpdatesHubPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly CogitatorButton _wingetSubTabBtn;
    private readonly CogitatorButton _storeSubTabBtn;
    private readonly CogitatorButton _windowsSubTabBtn;

    private readonly Control _wingetUpgradesPanel;
    private readonly Control _storeUpgradesPanel;
    private readonly Control _windowsUpdatePanel;

    public event Action<string>? StatusMessageChanged;

    public UpdatesHubPanel(
        CogitatorTheme theme,
        WingetUpgradesPanel wingetUpgradesPanel,
        MsStoreUpgradesPanel storeUpgradesPanel,
        WindowsUpdatePanel windowsUpdatePanel)
    {
        _theme = theme;
        _wingetUpgradesPanel = wingetUpgradesPanel;
        _storeUpgradesPanel = storeUpgradesPanel;
        _windowsUpdatePanel = windowsUpdatePanel;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        wingetUpgradesPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);
        storeUpgradesPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);
        windowsUpdatePanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);

        int barHeight = Math.Max(26, _theme.BodyFont.Height + 11);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 6)); // Güncelleme kaynak sekmeleri
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Seçili güncelleme paneli

        var subTabBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 5)
        };
        subTabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        subTabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        subTabBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        subTabBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        subTabBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _wingetSubTabBtn = CreateSubTabButton("Winget", barHeight, 0);
        _storeSubTabBtn = CreateSubTabButton("MS Store", barHeight, 1);
        _windowsSubTabBtn = CreateSubTabButton("Windows Update", barHeight, 2);

        var hintLabel = new Label
        {
            Text = L.T(
                "Her kaynağı kendi 'Güncellemeleri Tara' düğmesiyle denetleyin.",
                "Scan each source with its own 'Check Updates' button."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = new Padding(6, 0, 0, 0)
        };

        subTabBar.Controls.Add(_wingetSubTabBtn, 0, 0);
        subTabBar.Controls.Add(_storeSubTabBtn, 1, 0);
        subTabBar.Controls.Add(_windowsSubTabBtn, 2, 0);
        subTabBar.Controls.Add(hintLabel, 3, 0);

        wingetUpgradesPanel.AvailableCountChanged += count => UpdateSubTabBadge(_wingetSubTabBtn, "Winget", count);
        storeUpgradesPanel.AvailableCountChanged += count => UpdateSubTabBadge(_storeSubTabBtn, "MS Store", count);
        windowsUpdatePanel.AvailableCountChanged += count => UpdateSubTabBadge(_windowsSubTabBtn, "Windows Update", count);

        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtScreenBack,
            Margin = Padding.Empty
        };

        wingetUpgradesPanel.Dock = DockStyle.Fill;
        storeUpgradesPanel.Dock = DockStyle.Fill;
        windowsUpdatePanel.Dock = DockStyle.Fill;

        contentHost.Controls.Add(wingetUpgradesPanel);
        contentHost.Controls.Add(storeUpgradesPanel);
        contentHost.Controls.Add(windowsUpdatePanel);

        root.Controls.Add(subTabBar, 0, 0);
        root.Controls.Add(contentHost, 0, 1);
        Controls.Add(root);

        SelectSubTab(0);
    }

    private CogitatorButton CreateSubTabButton(string title, int height, int index)
    {
        var btn = new CogitatorButton(_theme, title)
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = height,
            MinimumSize = new Size(0, height),
            Margin = new Padding(0, 0, 5, 0)
        };
        btn.Click += (_, _) => SelectSubTab(index);
        return btn;
    }

    private void SelectSubTab(int index)
    {
        _wingetUpgradesPanel.Visible = index == 0;
        _storeUpgradesPanel.Visible = index == 1;
        _windowsUpdatePanel.Visible = index == 2;

        _wingetSubTabBtn.IsActiveHighlight = index == 0;
        _storeSubTabBtn.IsActiveHighlight = index == 1;
        _windowsSubTabBtn.IsActiveHighlight = index == 2;
    }

    private void UpdateSubTabBadge(CogitatorButton button, string baseTitle, int count)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateSubTabBadge(button, baseTitle, count));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        button.ButtonText = count > 0 ? $"{baseTitle} ({count})" : baseTitle;
    }
}
