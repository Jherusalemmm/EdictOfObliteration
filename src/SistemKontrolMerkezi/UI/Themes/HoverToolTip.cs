namespace SistemKontrolMerkezi.UI.Themes;

internal sealed class HoverToolTip : ToolTip
{
    private const TextFormatFlags TipFlags = TextFormatFlags.NoPrefix | TextFormatFlags.WordBreak
        | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis;
    private readonly CogitatorTheme _theme;
    private int Inset => Math.Max(4, _theme.BodyFont.Height / 3);
    private Control? _hoverSurface;
    private Control? _shownControl;
    private readonly List<Control> _shownAncestors = [];
    private Form? _host;

    public HoverToolTip(CogitatorTheme theme)
    {
        _theme = theme;
        OwnerDraw = true;
        BackColor = theme.CrtPanelBack;
        ForeColor = theme.PhosphorPrimary;
        Popup += CheckPointer;
        Draw += DrawTip;
    }

    private Size MeasureTip(string text, Size area)
    {
        int padding = 2 * Inset;
        int width = Math.Max(1, Math.Min(area.Width - padding, _theme.BodyFont.Height * 32));
        Size measured = TextRenderer.MeasureText(text, _theme.BodyFont, new Size(width, int.MaxValue), TipFlags);
        return new Size(Math.Min(width, measured.Width) + padding, Math.Min(area.Height, measured.Height + padding));
    }

    private void DrawTip(object? sender, DrawToolTipEventArgs e)
    {
        using var background = new SolidBrush(BackColor);
        using var border = new Pen(_theme.BrassBright);
        e.Graphics.FillRectangle(background, e.Bounds);
        e.Graphics.DrawRectangle(border, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
        var content = Rectangle.Inflate(e.Bounds, -Inset, -Inset);
        TextRenderer.DrawText(e.Graphics, e.ToolTipText, _theme.BodyFont, content, ForeColor, TipFlags);
    }

    public bool HasHover => _hoverSurface is not null;

    public void SetHoveredText(Control surface, string? text)
    {
        ClearHover();
        if (string.IsNullOrWhiteSpace(text) || surface.IsDisposed)
        {
            return;
        }

        _hoverSurface = surface;
        surface.MouseLeave += Dismiss;
        surface.VisibleChanged += Dismiss;
        surface.SizeChanged += Dismiss;
        surface.HandleDestroyed += Dismiss;
        BindHost(surface.FindForm());
        SetToolTip(surface, text);
    }

    public void ClearHover()
    {
        if (_hoverSurface is not { } surface)
        {
            return;
        }

        _hoverSurface = null;
        surface.MouseLeave -= Dismiss;
        surface.VisibleChanged -= Dismiss;
        surface.SizeChanged -= Dismiss;
        surface.HandleDestroyed -= Dismiss;
        if (_shownControl == surface)
        {
            TrackShownControl(null);
        }
        if (surface.IsHandleCreated && !surface.IsDisposed)
        {
            Hide(surface);
        }
        SetToolTip(surface, string.Empty);
    }

    private void CheckPointer(object? sender, PopupEventArgs e)
    {
        if (e.AssociatedControl is not { Visible: true, IsDisposed: false } control
            || Control.MouseButtons != MouseButtons.None)
        {
            e.Cancel = true;
            return;
        }

        Rectangle target = control is Label label ? GetLabelTextBounds(label) : control.ClientRectangle;
        if (!target.Contains(control.PointToClient(Cursor.Position)))
        {
            e.Cancel = true;
            return;
        }

        e.ToolTipSize = MeasureTip(GetToolTip(control) ?? string.Empty, Screen.FromControl(control).WorkingArea.Size);
        TrackShownControl(control);
        BindHost(control.FindForm());
    }

    private static Rectangle GetLabelTextBounds(Label label)
    {
        Rectangle client = label.ClientRectangle;
        var area = new Rectangle(label.Padding.Left, label.Padding.Top,
            Math.Max(0, client.Width - label.Padding.Horizontal),
            Math.Max(0, client.Height - label.Padding.Vertical));
        if (area.Width == 0 || area.Height == 0 || string.IsNullOrWhiteSpace(label.Text))
        {
            return Rectangle.Empty;
        }

        var flags = TextFormatFlags.WordBreak;
        if (!label.UseMnemonic)
        {
            flags |= TextFormatFlags.NoPrefix;
        }
        var measured = TextRenderer.MeasureText(label.Text, label.Font, new Size(area.Width, int.MaxValue), flags);
        int width = Math.Min(area.Width, measured.Width);
        int height = Math.Min(area.Height, measured.Height);
        var alignment = label.TextAlign;
        int x = alignment switch
        {
            ContentAlignment.TopCenter or ContentAlignment.MiddleCenter or ContentAlignment.BottomCenter => (area.Width - width) / 2,
            ContentAlignment.TopRight or ContentAlignment.MiddleRight or ContentAlignment.BottomRight => area.Width - width,
            _ => 0
        };
        int y = alignment switch
        {
            ContentAlignment.MiddleLeft or ContentAlignment.MiddleCenter or ContentAlignment.MiddleRight => (area.Height - height) / 2,
            ContentAlignment.BottomLeft or ContentAlignment.BottomCenter or ContentAlignment.BottomRight => area.Height - height,
            _ => 0
        };
        return new Rectangle(area.X + x, area.Y + y, width, height);
    }

    private void BindHost(Form? host)
    {
        if (_host == host)
        {
            return;
        }

        if (_host is not null)
        {
            _host.ResizeBegin -= Dismiss;
            _host.Move -= Dismiss;
            _host.Deactivate -= Dismiss;
        }
        _host = host;
        if (_host is not null)
        {
            _host.ResizeBegin += Dismiss;
            _host.Move += Dismiss;
            _host.Deactivate += Dismiss;
        }
    }

    private void Dismiss(object? sender, EventArgs e)
    {
        ClearHover();
        if (_shownControl is not null)
        {
            TrackShownControl(null);
            Active = false;
            Active = true;
        }
    }

    private void TrackShownControl(Control? control)
    {
        if (_shownControl == control)
        {
            return;
        }

        if (_shownControl is not null)
        {
            _shownControl.MouseLeave -= Dismiss;
            _shownControl.MouseDown -= Dismiss;
            _shownControl.VisibleChanged -= Dismiss;
        }
        foreach (var ancestor in _shownAncestors)
        {
            ancestor.LocationChanged -= Dismiss;
        }
        _shownAncestors.Clear();

        _shownControl = control;
        if (control is null)
        {
            return;
        }

        control.MouseLeave += Dismiss;
        control.MouseDown += Dismiss;
        control.VisibleChanged += Dismiss;
        for (Control? ancestor = control; ancestor is not null and not Form; ancestor = ancestor.Parent)
        {
            ancestor.LocationChanged += Dismiss;
            _shownAncestors.Add(ancestor);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            BindHost(null);
            ClearHover();
            TrackShownControl(null);
        }
        base.Dispose(disposing);
    }
}
