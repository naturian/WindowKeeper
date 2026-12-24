using System.Drawing.Drawing2D;

namespace WindowKeeper;

// A check box drawn as a Windows 11 switch. Keyboard handling and
// accessibility come from the base class.
internal sealed class ToggleSwitch : CheckBox
{
    private readonly Theme theme;

    public ToggleSwitch(Theme theme)
    {
        this.theme = theme;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = false;
        Size = new Size(46, 26);
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        float unit = Height / 26f;
        Graphics graphics = e.Graphics;
        graphics.Clear(BackColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;

        var track = new RectangleF(3 * unit, 3 * unit, Width - 6 * unit, Height - 6 * unit);
        using (GraphicsPath path = Shapes.Rounded(track, track.Height / 2))
        {
            if (Checked)
            {
                using var fill = new SolidBrush(theme.Accent);
                graphics.FillPath(fill, path);
            }
            else
            {
                using var outline = new Pen(theme.ToggleOff, unit);
                graphics.DrawPath(outline, path);
            }
        }

        float knob = 12 * unit;
        float x = Checked ? track.Right - knob - 4 * unit : track.Left + 4 * unit;
        using (var brush = new SolidBrush(Checked ? theme.OnAccent : theme.ToggleOff))
            graphics.FillEllipse(brush, x, (Height - knob) / 2, knob, knob);

        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(theme.Text, unit);
            var ring = new RectangleF(unit / 2, unit / 2, Width - unit - 1, Height - unit - 1);
            using GraphicsPath path = Shapes.Rounded(ring, ring.Height / 2);
            graphics.DrawPath(pen, path);
        }
    }
}

// A flat button; without text it shows a cross for removing an entry. It does
// not derive from Button, which ignores custom painting in dark mode.
internal sealed class ThemedButton : Control
{
    private readonly Theme theme;
    private bool hovered;

    public ThemedButton(Theme theme)
    {
        this.theme = theme;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable
            | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        AccessibleRole = AccessibleRole.PushButton;
        BackColor = theme.Window;
        ForeColor = theme.Text;
        Margin = Padding.Empty;
        Cursor = Cursors.Hand;
    }

    public void PerformClick() => OnClick(EventArgs.Empty);

    protected override AccessibleObject CreateAccessibilityInstance() => new ButtonAccessibleObject(this);

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Enter or Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            PerformClick();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        Size text = TextRenderer.MeasureText(Text, Font);
        return new Size(text.Width + LogicalToDeviceUnits(22), text.Height + LogicalToDeviceUnits(12));
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        hovered = true;
        base.OnMouseEnter(e);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        hovered = false;
        base.OnMouseLeave(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics graphics = e.Graphics;
        graphics.Clear(BackColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        bool isCross = Text.Length == 0;
        bool focused = Focused && ShowFocusCues;
        using (GraphicsPath path = Shapes.Rounded(
            new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), LogicalToDeviceUnits(4)))
        {
            if (hovered || !isCross)
            {
                using var fill = new SolidBrush(hovered ? theme.Border : theme.Card);
                graphics.FillPath(fill, path);
            }
            if (focused || !isCross)
            {
                using var border = new Pen(focused ? theme.Text : theme.Border);
                graphics.DrawPath(border, path);
            }
        }

        if (!isCross)
        {
            TextRenderer.DrawText(graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        float half = LogicalToDeviceUnits(4);
        float x = Width / 2f;
        float y = Height / 2f;
        using var pen = new Pen(theme.SecondaryText, Math.Max(1.2f, LogicalToDeviceUnits(12) / 10f));
        graphics.DrawLine(pen, x - half, y - half, x + half, y + half);
        graphics.DrawLine(pen, x - half, y + half, x + half, y - half);
    }

    private sealed class ButtonAccessibleObject(ThemedButton owner) : ControlAccessibleObject(owner)
    {
        public override string? Name => owner.AccessibleName ?? owner.Text;

        public override string DefaultAction => Loc.T("Common.Press");

        public override void DoDefaultAction() => owner.PerformClick();
    }
}

// A bordered area with rounded corners.
internal sealed class CardPanel : TableLayoutPanel
{
    private readonly Theme theme;

    public CardPanel(Theme theme)
    {
        this.theme = theme;
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = theme.Card;
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(theme.Window);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using GraphicsPath path = Shapes.Rounded(
            new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), LogicalToDeviceUnits(6));
        using var fill = new SolidBrush(theme.Card);
        using var border = new Pen(theme.Border);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(border, path);
    }
}

internal static class Shapes
{
    public static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        float diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
