using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sağ Ana Alan — Kurulum Merkezi (InstallHubPanel):
/// Yazılım kurulum kaynaklarını (Winget Kataloğu, Microsoft Store ve Kurulu &amp; Yedekleme)
/// temiz alt geçiş çubuğu altında toplar; güncelleme taramaları ayrı Güncelleme sekmesinde tutulur.
/// </summary>
public sealed class InstallHubPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly CogitatorButton _wingetSubTabBtn;
    private readonly CogitatorButton _storeSubTabBtn;
    private readonly CogitatorButton _installedSubTabBtn;
    private readonly Control _wingetPanel;
    private readonly Control _storePanel;
    private readonly Control _installedPanel;

    public event Action<string>? StatusMessageChanged;

    public InstallHubPanel(
        CogitatorTheme theme,
        WingetAppsPanel wingetPanel,
        MsStorePanel storePanel,
        InstalledAppsPanel installedAppsPanel)
    {
        _theme = theme;
        _wingetPanel = wingetPanel;
        _storePanel = storePanel;
        _installedPanel = installedAppsPanel;

        DoubleBuffered = true;
        BackColor = _theme.CrtScreenBack;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.BodyFont;

        wingetPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);
        storePanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);
        installedAppsPanel.StatusMessageChanged += msg => StatusMessageChanged?.Invoke(msg);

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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 6)); // Alt kaynak seçici
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));           // Seçili kurulum paneli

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

        _wingetSubTabBtn = new CogitatorButton(_theme, L.T("Winget Kataloğu", "Winget Catalog"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 5, 0)
        };
        _wingetSubTabBtn.Click += (_, _) => SelectSubTab(0);

        _storeSubTabBtn = new CogitatorButton(_theme, "Microsoft Store")
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 5, 0)
        };
        _storeSubTabBtn.Click += (_, _) => SelectSubTab(1);

        _installedSubTabBtn = new CogitatorButton(_theme, L.T("Kurulu & Yedekleme", "Installed & Backup"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(0, barHeight),
            Margin = new Padding(0, 0, 8, 0)
        };
        _installedSubTabBtn.Click += (_, _) => SelectSubTab(2);
        installedAppsPanel.InstalledCountChanged += UpdateInstalledBadge;

        var hintLabel = new Label
        {
            Text = L.T(
                "Resmi kaynaklardan kurulum ve yedekleme — güncellemeler 'Güncelleme' sekmesindedir.",
                "Install & back up from official sources — updates live in the 'Updates' tab."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        subTabBar.Controls.Add(_wingetSubTabBtn, 0, 0);
        subTabBar.Controls.Add(_storeSubTabBtn, 1, 0);
        subTabBar.Controls.Add(_installedSubTabBtn, 2, 0);
        subTabBar.Controls.Add(hintLabel, 3, 0);

        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _theme.CrtScreenBack,
            Margin = Padding.Empty
        };

        wingetPanel.Dock = DockStyle.Fill;
        storePanel.Dock = DockStyle.Fill;
        installedAppsPanel.Dock = DockStyle.Fill;
        contentHost.Controls.Add(wingetPanel);
        contentHost.Controls.Add(storePanel);
        contentHost.Controls.Add(installedAppsPanel);

        root.Controls.Add(subTabBar, 0, 0);
        root.Controls.Add(contentHost, 0, 1);
        Controls.Add(root);

        SelectSubTab(0);
    }

    private void SelectSubTab(int index)
    {
        _wingetPanel.Visible = index == 0;
        _storePanel.Visible = index == 1;
        _installedPanel.Visible = index == 2;

        _wingetSubTabBtn.IsActiveHighlight = index == 0;
        _storeSubTabBtn.IsActiveHighlight = index == 1;
        _installedSubTabBtn.IsActiveHighlight = index == 2;
    }

    private void UpdateInstalledBadge(int count)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            try
            {
                BeginInvoke(() => UpdateInstalledBadge(count));
            }
            catch
            {
                // Form kapanıyorsa geçilir.
            }
            return;
        }

        string baseTitle = L.T("Kurulu & Yedekleme", "Installed & Backup");
        _installedSubTabBtn.ButtonText = count > 0 ? $"{baseTitle} ({count})" : baseTitle;
    }
}
