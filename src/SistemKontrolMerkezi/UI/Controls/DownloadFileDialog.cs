using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

internal sealed class DownloadFileDialog : Form
{
    private readonly CogitatorTheme _theme;
    private readonly HoverToolTip _tips;
    private readonly TableLayoutPanel _body;
    private readonly int _line;

    private DownloadFileDialog(CogitatorTheme theme, Control owner, string title, int lines)
    {
        _theme = theme;
        _tips = new HoverToolTip(theme);
        Font = theme.BodyFont;
        _line = Math.Max(Font.Height, theme.BodyBoldFont.Height) + 14;
        Text = title;
        BackColor = theme.CrtScreenBack;
        ForeColor = theme.PhosphorPrimary;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = MaximizeBox = MinimizeBox = false;
        AutoScaleMode = AutoScaleMode.None;
        int gap = Font.Height;
        var work = Screen.FromControl(owner).WorkingArea;
        ClientSize = new Size(Math.Min(42 * gap, work.Width - 2 * gap),
            Math.Min(lines * _line + 2 * gap, work.Height - 4 * gap));
        _body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 0, Padding = new Padding(gap)
        };
        _body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(_body);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData != Keys.Escape)
            return base.ProcessCmdKey(ref msg, keyData);
        DialogResult = DialogResult.Cancel;
        return true;
    }

    private void Add(Control control, int lines = 1)
    {
        int row = _body.RowCount++;
        control.Dock = DockStyle.Fill;
        control.Margin = new Padding(0, 0, 0, 3);
        _body.RowStyles.Add(new RowStyle(SizeType.Percent, lines));
        _body.Controls.Add(control, 0, row);
    }

    private Label Caption(string text, int lines = 1)
    {
        var label = new Label
        {
            Text = text, UseMnemonic = false, AutoEllipsis = lines == 1, ForeColor = _theme.BrassBright,
            Font = _theme.BodyBoldFont, TextAlign = ContentAlignment.MiddleLeft
        };
        Add(label, lines);
        return label;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _tips?.Dispose();
        base.Dispose(disposing);
    }

    private sealed class PathLabel : Label
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.PathEllipsis | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix
                | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
        }
    }

    private Label Field(string value)
    {
        var field = new PathLabel
        {
            BackColor = _theme.InputSurface, ForeColor = _theme.PhosphorPrimary,
            Font = Font, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false, Cursor = Cursors.Hand
        };
        field.TextChanged += (_, _) => _tips.SetToolTip(field,
            field.Text + Environment.NewLine + L.T("Kopyalamak için tıklayın", "Click to copy"));
        field.Click += (_, _) =>
        {
            try
            {
                if (!string.IsNullOrEmpty(field.Text)) Clipboard.SetText(field.Text);
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(this, L.T("Pano kullanılamıyor.", "Clipboard unavailable."));
            }
        };
        field.Text = value;
        Add(field);
        return field;
    }

    private CogitatorButton Button(string text, Action? action = null)
    {
        var button = new CogitatorButton(_theme, text) { Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 0) };
        if (action != null)
            button.Click += (_, _) => action();
        return button;
    }

    private void Buttons(params Control[] controls)
    {
        var bar = new TableLayoutPanel { RowCount = 1, ColumnCount = controls.Length };
        for (int i = 0; i < controls.Length; i++)
        {
            bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 1));
            bar.Controls.Add(controls[i], i, 0);
        }
        Add(bar);
    }

    private CogitatorButton Cancel() => Button(L.T("Vazgeç", "Cancel"), () => DialogResult = DialogResult.Cancel);

    public static string? AskName(Control owner, CogitatorTheme theme, DownloadFileItem file)
    {
        using var dialog = new DownloadFileDialog(theme, owner, L.T("Yeniden adlandır", "Rename"), 5);
        dialog.Caption(L.T("Yeni dosya adı", "New file name"));
        var input = new TextBox
        {
            Text = file.FileName, BackColor = theme.InputSurface, ForeColor = theme.PhosphorPrimary,
            Font = theme.BodyFont, BorderStyle = BorderStyle.FixedSingle, AutoSize = false, MaxLength = 255
        };
        dialog.Add(input);
        var hint = dialog.Caption("", 2);
        var next = dialog.Button(L.T("Önizle", "Preview"), () => dialog.DialogResult = DialogResult.OK);
        void ValidateInput()
        {
            bool valid = DownloadTransferService.ValidName(input.Text);
            next.Enabled = valid && !string.Equals(input.Text, file.FileName, StringComparison.OrdinalIgnoreCase);
            hint.Text = !valid ? L.T("Geçerli bir dosya adı girin.", "Enter a valid file name.")
                : !next.Enabled ? L.T("Mevcut addan farklı bir ad girin.", "Enter a different name.")
                : !string.Equals(Path.GetExtension(input.Text), file.Extension, StringComparison.OrdinalIgnoreCase)
                    ? L.T("Uzantı değişecek. Dosya farklı bir uygulamada açılabilir.", "The extension will change. The file may open in another app.")
                    : L.T("Dosya aynı klasörde kalacak.", "The file will stay in its current folder.");
        }
        input.TextChanged += (_, _) => ValidateInput();
        ValidateInput();
        dialog.Buttons(dialog.Cancel(), next);
        dialog.Shown += (_, _) =>
        {
            input.Focus();
            input.Select(0, Path.GetFileNameWithoutExtension(file.FileName).Length);
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? input.Text : null;
    }

    public static bool Confirm(Control owner, CogitatorTheme theme, TransferPlan plan)
    {
        using var dialog = CreatePreview(owner, theme, plan);
        return dialog.ShowDialog(owner) == DialogResult.OK && plan.ReadyCount > 0;
    }

    private static DownloadFileDialog CreatePreview(Control owner, CogitatorTheme theme, TransferPlan plan)
    {
        var dialog = new DownloadFileDialog(theme, owner, L.T("İşlem önizlemesi", "Operation preview"), 9);
        int ready = plan.ReadyCount;
        int skipped = plan.Entries.Count - ready;
        string size = DiskCleanupService.FormatSize(plan.Entries.Where(e => e.SkipReason == null).Sum(e => e.Source.SizeBytes));
        dialog.Caption(L.T($"{ready} dosya işlenecek · {size} · {skipped} atlanacak",
            $"{ready} files to process · {size} · {skipped} skipped"));
        var page = dialog.Caption("");
        var source = dialog.Field("");
        dialog.Caption(L.T("Hedef", "Destination"));
        var target = dialog.Field("");
        var status = dialog.Caption("", 2);
        int index = 0;
        var back = dialog.Button(L.T("Önceki", "Previous"));
        var forward = dialog.Button(L.T("Sonraki", "Next"));
        var apply = dialog.Button(L.T($"Uygula ({ready})", $"Apply ({ready})"), () => dialog.DialogResult = DialogResult.OK);
        back.Click += (_, _) => ShowEntry(index - 1);
        forward.Click += (_, _) => ShowEntry(index + 1);
        apply.Enabled = ready > 0;
        dialog.Buttons(back, forward);
        dialog.Buttons(dialog.Cancel(), apply);
        void ShowEntry(int number)
        {
            index = number;
            var item = plan.Entries[index];
            back.Enabled = index > 0;
            forward.Enabled = index + 1 < plan.Entries.Count;
            page.Text = L.T("Kaynak", "Source") + $"   {index + 1} / {plan.Entries.Count}   ·   {DiskCleanupService.FormatSize(item.Source.SizeBytes)}";
            source.Text = item.Source.FullPath;
            target.Text = item.Target;
            status.ForeColor = item.SkipReason == null ? theme.PhosphorSecondary : theme.CrimsonBright;
            status.Text = item.SkipReason == null ? L.T("Hazır. Mevcut dosyaların üzerine yazılmaz.", "Ready. Existing files will not be overwritten.")
                : L.T("Atlanacak. ", "Skipped. ") + item.SkipReason;
        }
        ShowEntry(0);
        return dialog;
    }

    internal static bool ConfirmDeletion(Control owner, CogitatorTheme theme,
        IReadOnlyList<DownloadFileItem> files, bool permanent)
    {
        using var dialog = CreateDeletionPreview(owner, theme, files, permanent);
        if (dialog.ShowDialog(owner) != DialogResult.OK)
            return false;
        if (!permanent)
            return true;

        string size = DiskCleanupService.FormatSize(files.Sum(f => f.SizeBytes));
        return MessageBox.Show(owner, L.T(
            $"{files.Count} dosya ({size}) Geri Dönüşüm Kutusu’na gönderilmeden silinecek. Bu işlem geri alınamaz. Kalıcı olarak silinsin mi?",
            $"{files.Count} files ({size}) will bypass the Recycle Bin. This cannot be undone. Permanently delete them?"),
            L.T("Kalıcı silmeyi onayla", "Confirm permanent deletion"),
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private static DownloadFileDialog CreateDeletionPreview(Control owner, CogitatorTheme theme,
        IReadOnlyList<DownloadFileItem> files, bool permanent)
    {
        string title = permanent ? L.T("Kalıcı silme", "Permanent deletion")
            : L.T("Geri Dönüşüm Kutusu’na taşı", "Move to Recycle Bin");
        var dialog = new DownloadFileDialog(theme, owner, title, 9);
        string total = DiskCleanupService.FormatSize(files.Sum(f => f.SizeBytes));
        dialog.Caption(L.T($"{files.Count} dosya · {total}", $"{files.Count} files · {total}"));
        var page = dialog.Caption("");
        var name = dialog.Field("");
        var path = dialog.Field("");
        var details = dialog.Caption("");
        var warning = dialog.Caption(permanent
            ? L.T("Bu işlem geri alınamaz. Sonraki adımda kalıcı silme için tekrar onay istenecek.",
                "This cannot be undone. You will be asked to confirm permanent deletion again.")
            : L.T("Dosyalar Geri Dönüşüm Kutusu’na taşınacak. Taşınamayan dosyalar atlanacak.",
                "Files will be moved to the Recycle Bin. Files that cannot be recycled will be skipped."), 2);
        warning.ForeColor = permanent ? theme.CrimsonBright : theme.PhosphorSecondary;
        var back = dialog.Button(L.T("Önceki", "Previous"));
        var forward = dialog.Button(L.T("Sonraki", "Next"));
        var apply = dialog.Button(permanent ? L.T("Devam et…", "Continue…") : L.T("Kutuya taşı", "Move to bin"),
            () => dialog.DialogResult = DialogResult.OK);
        if (permanent)
            apply.BorderColorOverride = theme.CrimsonAlert;
        int index = 0;
        void Display(int number)
        {
            index = number;
            var file = files[number];
            page.Text = L.T($"Dosya {number + 1} / {files.Count}", $"File {number + 1} / {files.Count}");
            name.Text = file.FileName;
            path.Text = file.FullPath;
            details.Text = $"{DownloadsCleanerService.GetCategoryDisplayName(file.Category)} · {DiskCleanupService.FormatSize(file.SizeBytes)} · {file.LastModifiedLocal:g}";
            back.Enabled = number > 0;
            forward.Enabled = number + 1 < files.Count;
        }
        back.Click += (_, _) => Display(index - 1);
        forward.Click += (_, _) => Display(index + 1);
        dialog.Buttons(back, forward);
        var cancel = dialog.Cancel();
        dialog.Buttons(cancel, apply);
        dialog.Shown += (_, _) => cancel.Focus();
        Display(0);
        return dialog;
    }

    public static void ShowDetails(Control owner, CogitatorTheme theme, DownloadFileItem file, FileInfo info)
    {
        using var dialog = new DownloadFileDialog(theme, owner, L.T("Dosya ayrıntıları", "File details"), 9);
        dialog.Caption(L.T("Dosya adı", "File name"));
        dialog.Field(file.FileName);
        dialog.Caption(L.T("Tam yol", "Full path"));
        dialog.Field(file.FullPath);
        dialog.Caption($"{DownloadsCleanerService.GetCategoryDisplayName(file.Category)}  ·  {file.Extension}  ·  {DiskCleanupService.FormatSize(file.SizeBytes)} ({file.SizeBytes:N0} B)");
        dialog.Caption(L.T($"Oluşturulma   {info.CreationTime:G}", $"Created   {info.CreationTime:G}"));
        dialog.Caption(L.T($"Son değişiklik   {file.LastModifiedLocal:G}", $"Modified   {file.LastModifiedLocal:G}"));
        dialog.Caption(L.T($"Salt okunur   {(info.IsReadOnly ? "Evet" : "Hayır")}", $"Read-only   {(info.IsReadOnly ? "Yes" : "No")}"));
        dialog.Buttons(dialog.Button(L.T("Kapat", "Close"), () => dialog.DialogResult = DialogResult.OK));
        dialog.ShowDialog(owner);
    }
}
