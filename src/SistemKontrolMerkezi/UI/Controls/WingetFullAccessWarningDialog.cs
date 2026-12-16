using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Küratörlü katalog dışındaki tüm Winget deposuna erişim açılmadan önce gösterilen temalı onay ve uyarı ekranı.
/// </summary>
internal sealed class WingetFullAccessWarningDialog : Form
{
    private readonly CogitatorButton _unlockButton;

    public static bool Confirm(IWin32Window owner, CogitatorTheme theme)
    {
        using var dialog = new WingetFullAccessWarningDialog(owner, theme);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    private WingetFullAccessWarningDialog(IWin32Window owner, CogitatorTheme theme)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = L.T("Tüm Winget Deposu — Güvenlik Uyarısı", "Full Winget Repository — Security Warning");
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        Font = theme.BodyFont;
        if (theme.AppIcon is not null) Icon = theme.AppIcon;

        Rectangle area = owner is Control ownerCtrl
            ? Screen.FromControl(ownerCtrl).WorkingArea
            : (Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768));
        int unit = Math.Max(14, theme.BodyFont.Height);
        int w = Math.Min(area.Width - 40, Math.Max(580, unit * 40));
        int h = Math.Min(area.Height - 40, Math.Max(380, unit * 25));
        ClientSize = new Size(w, h);
        int maxTextWidth = Math.Max(260, ClientSize.Width - 36);

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(16, 14, 16, 14),
            BackColor = Color.Transparent
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var header = new Label
        {
            Text = L.T(
                "[!] DİKKAT — TÜM WINGET DEPOSUNA ERİŞİM AÇILIYOR",
                "[!] WARNING — UNLOCKING FULL WINGET REPOSITORY"),
            AutoSize = true,
            MaximumSize = new Size(maxTextWidth, 0),
            Font = theme.BodyBoldFont,
            ForeColor = theme.AmberAlert,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 10)
        };

        var bodyFrame = new CogitatorCrtPanel(theme, enableVignette: false, borderColor: theme.AmberAlert)
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = theme.InputSurface,
            Padding = new Padding(12, 10, 12, 10),
            Margin = new Padding(0, 0, 0, 10)
        };

        var bodyText = new Label
        {
            Text = L.T(
                "• Bu mod, doğrulanmış 98 uygulamalık katalog dışındaki tüm genel Winget paketlerinde arama ve kurulum yapmanıza izin verir.\n\n" +
                "• Katalog dışındaki üçüncü parti paketler Edict of Obliteration tarafından tek tek incelenmemiştir. Kurmadan önce Paket ID ve yayıncı adını mutlaka doğrulayın.\n\n" +
                "• Güvenlik kuralları geçerliliğini korur: kurulumlar yalnızca '--exact --source winget' ile merkezi kuyruk üzerinden yapılır; '--force' ve doğrulama atlama kullanılmaz.",
                "• This mode lets you search and install packages from the entire public Winget repository beyond the curated 98-app catalog.\n\n" +
                "• Third-party packages outside the curated catalog have not been individually vetted by Edict of Obliteration. Always verify the Package ID and publisher before installing.\n\n" +
                "• Safety guardrails still apply: installs strictly use '--exact --source winget' through the central queue; '--force' and hash bypasses are never used."),
            AutoSize = true,
            MaximumSize = new Size(Math.Max(220, maxTextWidth - 28), 0),
            Location = Point.Empty,
            Font = theme.BodyFont,
            ForeColor = theme.PhosphorPrimary,
            BackColor = Color.Transparent
        };
        void SyncBodyWrap()
        {
            int wMax = Math.Max(200, bodyFrame.ClientSize.Width - bodyFrame.Padding.Horizontal - 4);
            if (bodyText.MaximumSize.Width != wMax)
                bodyText.MaximumSize = new Size(wMax, 0);
        }
        bodyFrame.ClientSizeChanged += (_, _) => SyncBodyWrap();
        bodyFrame.HandleCreated += (_, _) => SyncBodyWrap();
        bodyFrame.Controls.Add(bodyText);

        var ackCheck = new CheckBox
        {
            Text = L.T(
                "Riskleri anladım, tüm Winget deposuna erişmek istiyorum.",
                "I understand the risks and want to unlock full Winget access."),
            AutoSize = true,
            MaximumSize = new Size(maxTextWidth, 0),
            Font = theme.BodyBoldFont,
            ForeColor = theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 12)
        };

        int btnHeight = Math.Max(30, unit + 12);
        var buttonRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Height = btnHeight,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttonRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var cancelBtn = new CogitatorButton(theme, L.T("Vazgeç", "Cancel"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = btnHeight,
            MinimumSize = new Size(96, btnHeight),
            Margin = new Padding(0, 0, 8, 0)
        };
        cancelBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        var unlockBtn = new CogitatorButton(theme, L.T("Erişimi Aç", "Unlock Access"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = btnHeight,
            MinimumSize = new Size(124, btnHeight),
            IsActiveHighlight = true,
            IsPrimaryAction = true,
            BorderColorOverride = theme.AmberAlert,
            Enabled = false,
            Margin = Padding.Empty
        };
        unlockBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };

        _unlockButton = unlockBtn;
        ackCheck.CheckedChanged += (_, _) => _unlockButton.Enabled = ackCheck.Checked;

        buttonRow.Controls.Add(cancelBtn, 1, 0);
        buttonRow.Controls.Add(_unlockButton, 2, 0);

        root.Controls.Add(header, 0, 0);
        root.Controls.Add(bodyFrame, 0, 1);
        root.Controls.Add(ackCheck, 0, 2);
        root.Controls.Add(buttonRow, 0, 3);
        Controls.Add(root);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return true;
        }
        if (keyData == Keys.Enter && _unlockButton.Enabled)
        {
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
