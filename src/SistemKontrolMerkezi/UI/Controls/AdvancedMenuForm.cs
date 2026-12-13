using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Gelişmiş Menü için ana merkezden bağımsız, geniş ve okunaklı dahili pencere.
/// </summary>
internal sealed class AdvancedMenuForm : Form
{
    private readonly Label _statusLabel;

    public AdvancedMenuForm(
        IWin32Window owner,
        CogitatorTheme theme,
        IAdvancedSystemService service,
        ITaskQueueService taskQueue)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = L.T("Edict of Obliteration — Gelişmiş Sistem Menüsü", "Edict of Obliteration — Advanced System Menu");
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;
        if (theme.AppIcon is not null) Icon = theme.AppIcon;

        float scale = Math.Max(1f, Font.Height / 15f);
        Rectangle area = owner is Control ownerCtrl
            ? Screen.FromControl(ownerCtrl).WorkingArea
            : (Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768));
        int maxW = Math.Max(640, area.Width - 40);
        int maxH = Math.Max(460, area.Height - 40);
        int minW = Math.Min(maxW, (int)Math.Round(860 * scale));
        int minH = Math.Min(maxH, (int)Math.Round(540 * scale));
        int targetW = Math.Clamp((int)Math.Round(1220 * scale), minW, maxW);
        int targetH = Math.Clamp((int)Math.Round(760 * scale), minH, maxH);
        MinimumSize = new Size(minW, minH);
        ClientSize = new Size(targetW, targetH);

        int barHeight = Math.Max(28, Font.Height + 12);
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(10),
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, barHeight + 6));

        var panel = new AdvancedPanel(theme, service, taskQueue)
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 0, 0, 6)
        };

        var bottomBar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = barHeight,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        bottomBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bottomBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var statusFrame = new CogitatorCrtPanel(theme, enableVignette: false, borderColor: theme.BrassDark)
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(8, 2, 8, 2),
            Margin = new Padding(0, 0, 6, 0)
        };
        _statusLabel = new Label
        {
            Text = L.T("Hazır. Bir ayarın üzerine gelerek ne işe yaradığını ve kapatırsanız ne olacağını okuyabilirsiniz.",
                "Ready. Hover any tweak to read what it does and what happens if you apply or revert it."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = theme.SmallMonoFont,
            ForeColor = theme.PhosphorSecondary,
            BackColor = Color.Transparent,
            AutoEllipsis = true
        };
        statusFrame.Controls.Add(_statusLabel);

        var closeBtn = new CogitatorButton(theme, L.T("Kapat", "Close"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = barHeight,
            MinimumSize = new Size(96, barHeight),
            Margin = Padding.Empty
        };
        closeBtn.Click += (_, _) => Close();

        panel.StatusMessageChanged += msg =>
        {
            if (!IsDisposed)
            {
                _statusLabel.Text = msg;
            }
        };

        bottomBar.Controls.Add(statusFrame, 0, 0);
        bottomBar.Controls.Add(closeBtn, 1, 0);

        root.Controls.Add(panel, 0, 0);
        root.Controls.Add(bottomBar, 0, 1);
        Controls.Add(root);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
