using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Gelişmiş Menü'ye ilk kez girilirken gösterilen temalı güvenlik uyarısı ve onay penceresi.
/// </summary>
internal sealed class AdvancedMenuWarningDialog : Form
{
    private readonly CogitatorButton _enterButton;

    public static bool Confirm(IWin32Window owner, CogitatorTheme theme)
    {
        using var dialog = new AdvancedMenuWarningDialog(owner, theme);
        return dialog.ShowDialog(owner) == DialogResult.OK;
    }

    private AdvancedMenuWarningDialog(IWin32Window owner, CogitatorTheme theme)
    {
        AutoScaleMode = AutoScaleMode.None;
        Text = L.T("Gelişmiş Menü — Sistem Uyarısı", "Advanced Menu — System Warning");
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
                "[!] DİKKAT — GELİŞMİŞ SİSTEM AYARLARINA GİRİYORSUNUZ",
                "[!] WARNING — ENTERING ADVANCED SYSTEM SETTINGS"),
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
                "• Bu bölümde Windows Kayıt Defteri (Registry) ince ayarları, isteğe bağlı Windows bileşenleri (WSL, Hyper-V, Sandbox vb.) ve gelişmiş sistem komutları bulunur.\n\n" +
                "• Tüm Kayıt Defteri ince ayarları geri alınabilir; istediğiniz zaman 'Varsayılana Döndür' ile eski hâline getirebilirsiniz.\n\n" +
                "• Değişiklik yapmadan önce 'Gelişmiş Onarımlar' alt sekmesinden bir Sistem Geri Yükleme Noktası oluşturmanız önerilir.",
                "• This section contains Windows Registry tweaks, optional Windows features (WSL, Hyper-V, Sandbox, etc.), and advanced system commands.\n\n" +
                "• All Registry tweaks are reversible; you can restore Windows defaults at any time using 'Restore Defaults'.\n\n" +
                "• Creating a System Restore Point from the 'Advanced Fixes' tab before making changes is strongly recommended."),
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
                "Uyarıyı okudum, Gelişmiş Menü'ye kendi sorumluluğumla girmek istiyorum.",
                "I have read the warning and want to enter the Advanced Menu at my own discretion."),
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

        var enterBtn = new CogitatorButton(theme, L.T("Gelişmiş Menü'yü Aç", "Open Advanced Menu"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Height = btnHeight,
            MinimumSize = new Size(148, btnHeight),
            IsActiveHighlight = true,
            IsPrimaryAction = true,
            BorderColorOverride = theme.AmberAlert,
            Enabled = false,
            Margin = Padding.Empty
        };
        enterBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };

        _enterButton = enterBtn;
        ackCheck.CheckedChanged += (_, _) => _enterButton.Enabled = ackCheck.Checked;

        buttonRow.Controls.Add(cancelBtn, 1, 0);
        buttonRow.Controls.Add(_enterButton, 2, 0);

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
        if (keyData == Keys.Enter && _enterButton.Enabled)
        {
            DialogResult = DialogResult.OK;
            Close();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}
