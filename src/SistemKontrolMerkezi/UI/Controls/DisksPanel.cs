using System.Drawing.Drawing2D;
using SistemKontrolMerkezi.Models;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Sol Birleşik Panel — Bölüm 3: DriveInfo üzerinden takılı diskleri [||||||....] parçalı bloklarla
/// ve standart beyaz Win32 scrollbar olmadan (özel çizimli koyu kaydırma çubuğuyla) gösterir.
/// </summary>
public sealed class DisksPanel : UserControl
{
    private readonly CogitatorTheme _theme;
    private readonly IDiskService _diskService;

    private readonly CogitatorButton _refreshButton;
    private readonly Label _summaryLabel;
    private readonly CogitatorDiskList _diskList;
    private bool _isLoading;
    private bool _initialLoaded;

    public event Action<string>? StatusMessageChanged;

    public DisksPanel(CogitatorTheme theme, IDiskService diskService)
    {
        _theme = theme;
        _diskService = diskService;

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

        var headerGrid = new TableLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 0, 4)
        };
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        headerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        headerGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        headerGrid.Controls.Add(new Label
        {
            Text = L.T("Diskler", "Drives"),
            AutoSize = true,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.BodyBoldFont,
            ForeColor = _theme.BrassBright,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 0, 8, 0)
        }, 0, 0);

        _summaryLabel = new Label
        {
            Text = L.T("Taranıyor...", "Scanning..."),
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = _theme.SmallMonoFont,
            ForeColor = _theme.PhosphorReadableMuted,
            BackColor = Color.Transparent,
            AutoEllipsis = true,
            Margin = Padding.Empty
        };

        _refreshButton = new CogitatorButton(_theme, L.T("Yenile", "Refresh"))
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding(6, 0, 0, 0)
        };
        _refreshButton.Click += async (_, _) => await RefreshDisksAsync();

        headerGrid.Controls.Add(_summaryLabel, 1, 0);
        headerGrid.Controls.Add(_refreshButton, 2, 0);

        _diskList = new CogitatorDiskList(_theme)
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };

        root.Controls.Add(headerGrid, 0, 0);
        root.Controls.Add(_diskList, 0, 1);
        Controls.Add(root);

        HandleCreated += async (_, _) =>
        {
            if (_initialLoaded)
            {
                return;
            }
            _initialLoaded = true;
            await RefreshDisksAsync();
        };
    }

    private async Task RefreshDisksAsync()
    {
        if (_isLoading || IsDisposed)
        {
            return;
        }

        _isLoading = true;
        _refreshButton.Enabled = false;
        _summaryLabel.ForeColor = _theme.PhosphorReadableMuted;
        _summaryLabel.Text = L.T("Diskler okunuyor...", "Reading drives...");

        try
        {
            var disks = await _diskService.GetDisksAsync();
            if (IsDisposed)
            {
                return;
            }

            if (disks.Count == 0)
            {
                _summaryLabel.ForeColor = _theme.AmberAlert;
                _summaryLabel.Text = L.T("Hazır disk bulunamadı.", "No ready drives found.");
            }
            else
            {
                double totalAllGb = disks.Sum(d => d.TotalGb);
                double freeAllGb = disks.Sum(d => d.FreeGb);
                _summaryLabel.ForeColor = _theme.PhosphorReadableMuted;
                _summaryLabel.Text = L.T(
                    $"({disks.Count} disk • {freeAllGb:0.0} GB boş / {totalAllGb:0.0} GB)",
                    $"({disks.Count} drives • {freeAllGb:0.0} GB free / {totalAllGb:0.0} GB)");
            }

            _diskList.SetDisks(disks);
            StatusMessageChanged?.Invoke(L.T($"{disks.Count} hazır disk listelendi.", $"{disks.Count} ready drive(s) listed."));
        }
        catch (Exception ex)
        {
            if (!IsDisposed)
            {
                _summaryLabel.ForeColor = _theme.CrimsonBright;
                _summaryLabel.Text = L.T($"Okunamadı: {ex.Message}", $"Read error: {ex.Message}");
            }
        }
        finally
        {
            if (!IsDisposed)
            {
                _isLoading = false;
                _refreshButton.Enabled = true;
            }
        }
    }

    /// <summary>
    /// Standart beyaz Win32 kaydırma çubuğu olmadan, çift tamponlu ve özel koyu pirinç/fosfor
    /// kaydırma çubuğuyla disk satırlarını ve [||||||....] doluluk barlarını çizer.
    /// </summary>
    private sealed class CogitatorDiskList : Control
    {
        private const int ScrollBarWidth = 10;
        private const int RowGap = 4;

        private readonly CogitatorTheme _theme;
        private readonly List<DiskStatusInfo> _disks = [];
        private readonly int _rowHeight;

        private int _scrollY;
        private bool _isDraggingThumb;
        private int _dragStartY;
        private int _dragStartScrollY;
        private bool _isScrollHovered;

        public CogitatorDiskList(CogitatorTheme theme)
        {
            _theme = theme;
            SetStyle(
                ControlStyles.AllPaintingInWmPaint
                | ControlStyles.UserPaint
                | ControlStyles.OptimizedDoubleBuffer
                | ControlStyles.ResizeRedraw,
                true);

            DoubleBuffered = true;
            BackColor = theme.CrtScreenBack;
            ForeColor = theme.PhosphorPrimary;
            Font = theme.BodyFont;

            _rowHeight = Math.Max(36, theme.BodyBoldFont.Height + Math.Max(14, theme.SmallMonoFont.Height) + 8);
        }

        public void SetDisks(IReadOnlyList<DiskStatusInfo> disks)
        {
            _disks.Clear();
            _disks.AddRange(disks);
            ClampScroll();
            Invalidate();
        }

        private int TotalContentHeight => _disks.Count == 0
            ? 0
            : (_disks.Count * _rowHeight) + (Math.Max(0, _disks.Count - 1) * RowGap) + 2;

        private bool NeedsScroll => TotalContentHeight > Height;

        private int MaxScrollY => Math.Max(0, TotalContentHeight - Height);

        private void ClampScroll() => _scrollY = Math.Clamp(_scrollY, 0, MaxScrollY);

        private Rectangle GetScrollTrackRect() =>
            new(Width - ScrollBarWidth, 0, ScrollBarWidth, Math.Max(1, Height));

        private Rectangle GetScrollThumbRect()
        {
            if (!NeedsScroll || TotalContentHeight <= 0)
            {
                return Rectangle.Empty;
            }

            var track = GetScrollTrackRect();
            int thumbH = Math.Clamp((int)Math.Round(track.Height * ((double)Height / TotalContentHeight)), Math.Min(20, track.Height), track.Height);
            int travel = track.Height - thumbH;
            int thumbY = track.Top + (int)Math.Round(travel * ((double)_scrollY / Math.Max(1, MaxScrollY)));
            return new Rectangle(track.Left + 2, thumbY, track.Width - 4, thumbH);
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            ClampScroll();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (NeedsScroll)
            {
                int step = Math.Max(16, (_rowHeight + RowGap) / 2);
                int next = Math.Clamp(_scrollY + (e.Delta > 0 ? -step : step), 0, MaxScrollY);
                if (next != _scrollY)
                {
                    _scrollY = next;
                    Invalidate();
                }
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && NeedsScroll)
            {
                var track = GetScrollTrackRect();
                if (track.Contains(e.Location))
                {
                    var thumb = GetScrollThumbRect();
                    if (thumb.Contains(e.Location))
                    {
                        _isDraggingThumb = true;
                        _dragStartY = e.Y;
                        _dragStartScrollY = _scrollY;
                    }
                    else
                    {
                        int page = Math.Max(_rowHeight, Height - _rowHeight);
                        _scrollY = Math.Clamp(_scrollY + (e.Y < thumb.Top ? -page : page), 0, MaxScrollY);
                        Invalidate();
                    }
                }
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_isDraggingThumb)
            {
                if (e.Button != MouseButtons.Left)
                {
                    _isDraggingThumb = false;
                    base.OnMouseMove(e);
                    return;
                }

                var track = GetScrollTrackRect();
                var thumb = GetScrollThumbRect();
                int travel = Math.Max(1, track.Height - thumb.Height);
                int deltaY = e.Y - _dragStartY;
                int next = Math.Clamp(_dragStartScrollY + (int)Math.Round(deltaY * ((double)MaxScrollY / travel)), 0, MaxScrollY);
                if (next != _scrollY)
                {
                    _scrollY = next;
                    Invalidate();
                }
                base.OnMouseMove(e);
                return;
            }

            bool over = NeedsScroll && GetScrollTrackRect().Contains(e.Location);
            if (over != _isScrollHovered)
            {
                _isScrollHovered = over;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _isDraggingThumb = false;
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _isScrollHovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var bounds = ClientRectangle;
            if (bounds.Width < 30 || bounds.Height < 16)
            {
                return;
            }

            using (var bg = new SolidBrush(_theme.CrtScreenBack))
            {
                g.FillRectangle(bg, bounds);
            }

            if (_disks.Count == 0)
            {
                TextRenderer.DrawText(
                    g,
                    L.T("Erişilebilir disk yok.", "No accessible drives."),
                    _theme.SmallMonoFont,
                    bounds,
                    _theme.PhosphorReadableMuted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                return;
            }

            bool hasScroll = NeedsScroll;
            int contentW = hasScroll ? (bounds.Width - ScrollBarWidth - 4) : bounds.Width;

            GraphicsState clipState = g.Save();
            g.SetClip(new Rectangle(0, 0, Math.Max(1, contentW), bounds.Height));

            for (int i = 0; i < _disks.Count; i++)
            {
                int y = (i * (_rowHeight + RowGap)) - _scrollY;
                if (y + _rowHeight < 0 || y > bounds.Height)
                {
                    continue;
                }

                DrawDiskRow(g, _disks[i], new Rectangle(0, y, contentW, _rowHeight));
            }

            g.Restore(clipState);

            if (hasScroll)
            {
                var track = GetScrollTrackRect();
                using (var trackBg = new SolidBrush(_theme.ScrollbarTrack))
                {
                    g.FillRectangle(trackBg, track);
                }
                using (var sep = new Pen(_theme.PhosphorDim, 1f))
                {
                    g.DrawLine(sep, track.Left, track.Top, track.Left, track.Bottom);
                }

                var thumb = GetScrollThumbRect();
                if (thumb.Height > 0)
                {
                    using var thumbBrush = new SolidBrush(_isDraggingThumb || _isScrollHovered ? _theme.ScrollbarThumbActive : _theme.ScrollbarThumb);
                    g.FillRectangle(thumbBrush, thumb);
                }
            }
        }

        private void DrawDiskRow(Graphics g, DiskStatusInfo disk, Rectangle rect)
        {
            string labelPart = string.IsNullOrWhiteSpace(disk.VolumeLabel)
                ? (disk.DriveType == DriveType.Removable ? L.T("Çıkarılabilir", "Removable") : L.T("Yerel Disk", "Local Disk"))
                : disk.VolumeLabel;

            string leftText = $"{disk.Name} ({labelPart}) [{disk.DriveFormat}]";
            string rightText = L.T(
                $"{disk.FreeGb:0.0} GB boş / {disk.TotalGb:0.0} GB (%{disk.UsedPercent})",
                $"{disk.FreeGb:0.0} GB free / {disk.TotalGb:0.0} GB ({disk.UsedPercent}%)");

            Color usageColor = disk.UsedPercent >= 92
                ? _theme.CrimsonBright
                : (disk.UsedPercent >= 80 ? _theme.AmberAlert : _theme.PhosphorSecondary);

            int textH = Math.Max(16, _theme.BodyBoldFont.Height + 2);
            int minLeftW = Math.Max(68, (int)(rect.Width * 0.36));
            int measuredRightW = TextRenderer.MeasureText(rightText, _theme.SmallMonoFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + 4;
            if (measuredRightW > rect.Width - minLeftW - 6)
            {
                rightText = L.T(
                    $"{disk.FreeGb:0.0}/{disk.TotalGb:0.0} GB (%{disk.UsedPercent})",
                    $"{disk.FreeGb:0.0}/{disk.TotalGb:0.0} GB ({disk.UsedPercent}%)");
                measuredRightW = TextRenderer.MeasureText(rightText, _theme.SmallMonoFont, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width + 4;
            }
            int rightW = Math.Min(measuredRightW, Math.Max(60, rect.Width - minLeftW - 4));
            int leftW = Math.Max(40, rect.Width - rightW - 4);

            var leftRect = new Rectangle(rect.Left, rect.Top, leftW, textH);
            var rightRect = new Rectangle(rect.Right - rightW, rect.Top, rightW, textH);

            TextRenderer.DrawText(
                g,
                leftText,
                _theme.BodyBoldFont,
                leftRect,
                _theme.PhosphorPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

            TextRenderer.DrawText(
                g,
                rightText,
                _theme.SmallMonoFont,
                rightRect,
                usageColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);

            int barTop = rect.Top + textH + 2;
            int barH = Math.Max(11, rect.Bottom - barTop - 1);
            DrawSegmentedBar(g, new Rectangle(rect.Left, barTop, rect.Width, barH), disk.UsedPercent);
        }

        private void DrawSegmentedBar(Graphics g, Rectangle rect, int percent)
        {
            if (rect.Width < 24 || rect.Height < 8)
            {
                return;
            }

            int bracketW = Math.Max(7, _theme.SmallMonoFont.Height / 2 + 2);
            TextRenderer.DrawText(
                g,
                "[",
                _theme.SmallMonoFont,
                new Rectangle(rect.Left, rect.Top, bracketW, rect.Height),
                _theme.BrassBright,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);

            TextRenderer.DrawText(
                g,
                "]",
                _theme.SmallMonoFont,
                new Rectangle(rect.Right - bracketW, rect.Top, bracketW, rect.Height),
                _theme.BrassBright,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);

            var track = new Rectangle(rect.Left + bracketW + 1, rect.Top + 1, rect.Width - (bracketW * 2) - 2, rect.Height - 2);
            if (track.Width <= 6 || track.Height <= 2)
            {
                return;
            }

            const int cellStep = 6;
            int totalCells = Math.Max(1, track.Width / cellStep);
            int clampedPct = Math.Clamp(percent, 0, 100);
            int filledCells = clampedPct <= 0 ? 0 : Math.Clamp((int)Math.Round(totalCells * (clampedPct / 100d)), 1, totalCells);

            Color activeColor = clampedPct >= 92
                ? _theme.CrimsonAlert
                : (clampedPct >= 80 ? _theme.AmberAlert : _theme.PhosphorPrimary);

            using var activeBrush = new SolidBrush(activeColor);
            using var emptyBrush = new SolidBrush(_theme.PhosphorDim);

            int dotY = track.Top + (track.Height - 2) / 2;
            for (int i = 0; i < totalCells; i++)
            {
                int cellX = track.Left + (i * cellStep);
                if (i < filledCells)
                {
                    g.FillRectangle(activeBrush, cellX, track.Top + 1, 4, Math.Max(2, track.Height - 2));
                }
                else
                {
                    g.FillRectangle(emptyBrush, cellX + 1, dotY, 2, 2);
                }
            }
        }
    }
}
