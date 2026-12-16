using System.Drawing.Drawing2D;
using SistemKontrolMerkezi.Services;
using SistemKontrolMerkezi.UI.Themes;

namespace SistemKontrolMerkezi.UI.Controls;

/// <summary>
/// Standart beyaz kaydırma çubuklu TextBox yerine kullanılan, tamamen özel çizimli,
/// koyu kaydırma çubuklu ve kayan tamponlu Cogitator canlı terminal görünümü.
/// </summary>
public sealed class CogitatorLogView : UserControl
{
    private const int MaxStoredLines = 400;
    private const int ScrollBarWidth = 14;
    private const int Pad = 6;

    private readonly CogitatorTheme _theme;
    private readonly HoverToolTip _toolTip;
    // Üreticiler yalnızca sınırlı tampona yazar. Çizim UI kopyasını kilitsiz okur.
    private readonly List<string> _entries = new(MaxStoredLines + 1);
    private readonly List<string> _lines = new(MaxStoredLines);
    private bool _flushPosted;
    private int _removedSinceFlush;
    private readonly int _lineHeight;

    private int _scrollLineOffset;
    private int _lastTooltipLineIndex = -1;
    private bool _stickToBottom = true;
    private bool _isDraggingThumb;
    private int _dragStartY;
    private int _dragStartOffset;
    private bool _isScrollHovered;

    public CogitatorLogView(CogitatorTheme theme)
    {
        _theme = theme;
        _toolTip = new HoverToolTip(theme);

        SetStyle(
            ControlStyles.AllPaintingInWmPaint
            | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw,
            true);

        DoubleBuffered = true;
        BackColor = _theme.InputSurface;
        ForeColor = _theme.PhosphorPrimary;
        Font = _theme.SmallMonoFont;
        _lineHeight = Math.Max(15, _theme.SmallMonoFont.Height + 2);
    }

    public void AppendLine(string line)
    {
        lock (_entries)
        {
            if (IsDisposed || Disposing)
            {
                return;
            }

            _entries.Add($"[{DateTime.Now:HH:mm:ss}] {line}");
            if (_entries.Count > MaxStoredLines)
            {
                int removed = _entries.Count - (MaxStoredLines - 50);
                _entries.RemoveRange(0, removed);
                _removedSinceFlush = Math.Min(MaxStoredLines, _removedSinceFlush + removed);
            }

            if (_flushPosted || !IsHandleCreated)
            {
                return;
            }
            _flushPosted = true;
        }

        try
        {
            BeginInvoke(FlushEntries);
        }
        catch (InvalidOperationException)
        {
            // Pencere kapandıysa veya tanıtıcı yenileniyorsa sonraki turda tekrar dene.
            lock (_entries)
            {
                _flushPosted = false;
            }
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        FlushEntries();
    }

    private void FlushEntries()
    {
        int removed;
        lock (_entries)
        {
            _flushPosted = false;
            if (IsDisposed || Disposing || _entries.Count == 0)
            {
                return;
            }
            _lines.Clear();
            _lines.AddRange(_entries);
            removed = _removedSinceFlush;
            _removedSinceFlush = 0;
        }

        int priorOffset = _scrollLineOffset;
        if (_stickToBottom)
        {
            _scrollLineOffset = MaxScrollOffset;
        }
        else
        {
            _scrollLineOffset = Math.Max(0, _scrollLineOffset - removed);
            ClampScroll();
        }

        if (removed > 0 || priorOffset != _scrollLineOffset)
        {
            _toolTip.ClearHover();
        }
        Invalidate();
    }

    public void Clear()
    {
        lock (_entries)
        {
            _entries.Clear();
            _removedSinceFlush = 0;
        }
        _lines.Clear();
        _scrollLineOffset = 0;
        _lastTooltipLineIndex = -1;
        _stickToBottom = true;
        _toolTip.ClearHover();
        Invalidate();
    }

    public string GetAllText()
    {
        lock (_entries)
        {
            return string.Join(Environment.NewLine, _entries);
        }
    }

    private int VisibleLineCapacity => Math.Max(1, (Height - (Pad * 2)) / _lineHeight);

    private bool NeedsScrollBar => _lines.Count > VisibleLineCapacity;

    private int MaxScrollOffset => Math.Max(0, _lines.Count - VisibleLineCapacity);

    private void ClampScroll()
    {
        _scrollLineOffset = Math.Clamp(_scrollLineOffset, 0, MaxScrollOffset);
        _stickToBottom = _scrollLineOffset >= MaxScrollOffset;
    }

    private Rectangle GetScrollTrackRect()
    {
        return new Rectangle(Width - ScrollBarWidth - 1, 1, ScrollBarWidth, Math.Max(1, Height - 2));
    }

    private Rectangle GetScrollThumbRect()
    {
        if (!NeedsScrollBar || _lines.Count == 0)
        {
            return Rectangle.Empty;
        }

        var track = GetScrollTrackRect();
        int thumbH = Math.Clamp((int)Math.Round(track.Height * ((double)VisibleLineCapacity / _lines.Count)), Math.Min(20, track.Height), track.Height);
        int travel = track.Height - thumbH;
        int thumbY = track.Top + (int)Math.Round(travel * ((double)_scrollLineOffset / Math.Max(1, MaxScrollOffset)));
        return new Rectangle(track.Left + 2, thumbY, track.Width - 4, thumbH);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (_stickToBottom)
        {
            _scrollLineOffset = MaxScrollOffset;
        }
        else
        {
            ClampScroll();
        }
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        _toolTip.ClearHover();
        if (NeedsScrollBar)
        {
            int delta = e.Delta > 0 ? -2 : 2;
            _scrollLineOffset = Math.Clamp(_scrollLineOffset + delta, 0, MaxScrollOffset);
            _stickToBottom = _scrollLineOffset >= MaxScrollOffset;
            Invalidate();
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        _toolTip.ClearHover();
        if (e.Button == MouseButtons.Left && NeedsScrollBar)
        {
            var track = GetScrollTrackRect();
            if (track.Contains(e.Location))
            {
                var thumb = GetScrollThumbRect();
                if (thumb.Contains(e.Location))
                {
                    _isDraggingThumb = true;
                    _dragStartY = e.Y;
                    _dragStartOffset = _scrollLineOffset;
                }
                else
                {
                    int step = Math.Max(1, VisibleLineCapacity - 1);
                    _scrollLineOffset = Math.Clamp(_scrollLineOffset + (e.Y < thumb.Top ? -step : step), 0, MaxScrollOffset);
                    _stickToBottom = _scrollLineOffset >= MaxScrollOffset;
                    Invalidate();
                }
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_isDraggingThumb && NeedsScrollBar)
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
            _scrollLineOffset = Math.Clamp(_dragStartOffset + (int)Math.Round(deltaY * ((double)MaxScrollOffset / travel)), 0, MaxScrollOffset);
            _stickToBottom = _scrollLineOffset >= MaxScrollOffset;
            Invalidate();
            base.OnMouseMove(e);
            return;
        }

        bool over = NeedsScrollBar && GetScrollTrackRect().Contains(e.Location);
        if (over != _isScrollHovered)
        {
            _isScrollHovered = over;
            Invalidate();
        }

        int lineIdx = -1;
        if (!over && _lines.Count > 0 && e.Y >= Pad && e.Y < Height - Pad)
        {
            int candidate = _scrollLineOffset + ((e.Y - Pad) / _lineHeight);
            if (candidate >= 0 && candidate < _lines.Count)
            {
                lineIdx = candidate;
            }
        }

        if (lineIdx != _lastTooltipLineIndex || (lineIdx >= 0 && !_toolTip.HasHover))
        {
            _lastTooltipLineIndex = lineIdx;
            _toolTip.SetHoveredText(this, lineIdx >= 0 ? _lines[lineIdx] : string.Empty);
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
        _lastTooltipLineIndex = -1;
        _toolTip.ClearHover();
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var bounds = ClientRectangle;
        if (bounds.Width < 20 || bounds.Height < 16)
        {
            return;
        }

        using (var bg = new SolidBrush(_theme.InputSurface))
        {
            g.FillRectangle(bg, bounds);
        }

        int textW = NeedsScrollBar ? (bounds.Width - ScrollBarWidth - (Pad * 2) - 2) : (bounds.Width - (Pad * 2));

        if (_lines.Count == 0)
        {
            TextRenderer.DrawText(
                g,
                L.T("İşlem günlüğü boş.", "Output log is empty."),
                _theme.SmallMonoFont,
                new Rectangle(Pad, Pad, Math.Max(10, textW), bounds.Height - (Pad * 2)),
                _theme.PhosphorReadableMuted,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
        else
        {
            GraphicsState clipState = g.Save();
            g.SetClip(new Rectangle(Pad, Pad, Math.Max(10, textW), Math.Max(4, bounds.Height - (Pad * 2))));

            int count = VisibleLineCapacity + 1;
            for (int i = 0; i < count; i++)
            {
                int idx = _scrollLineOffset + i;
                if (idx >= _lines.Count)
                {
                    break;
                }

                int y = Pad + (i * _lineHeight);
                if (y >= bounds.Height - Pad)
                {
                    break;
                }

                string text = _lines[idx];
                Color col = ResolveLineColor(text);

                TextRenderer.DrawText(
                    g,
                    text,
                    _theme.SmallMonoFont,
                    new Rectangle(Pad, y, Math.Max(10, textW), _lineHeight),
                    col,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.PreserveGraphicsClipping);
            }

            g.Restore(clipState);
        }

        if (NeedsScrollBar)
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

        CogitatorPainter.DrawScanlines(g, bounds, _theme);
        if (_theme.IsClassicRetro)
        {
            CogitatorPainter.DrawClassic3DBevel(g, bounds, sunken: true);
        }
        else
        {
            CogitatorPainter.DrawPhosphorFrame(g, bounds, _theme.BrassDark);
        }
    }

    private Color ResolveLineColor(string line)
    {
        if (line.Contains("[Hata]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("[Error]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("[STDERR]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("[GÜVENLİK", StringComparison.OrdinalIgnoreCase)
            || line.Contains("[SECURITY", StringComparison.OrdinalIgnoreCase))
        {
            return _theme.CrimsonBright;
        }

        if (line.Contains("[BİLGİ]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("[INFO]", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Uyarı", StringComparison.OrdinalIgnoreCase)
            || line.Contains("Warning", StringComparison.OrdinalIgnoreCase))
        {
            return _theme.AmberAlert;
        }

        if (line.Contains(">>>", StringComparison.Ordinal) || line.Contains("===", StringComparison.Ordinal))
        {
            return _theme.PhosphorPrimary;
        }

        return _theme.PhosphorSecondary;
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
