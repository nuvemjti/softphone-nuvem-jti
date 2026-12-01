using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal static class PhoneChrome
{
    internal static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        var shape = new GraphicsPath();
        if (diameter < 2) { shape.AddRectangle(bounds); return shape; }
        shape.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        shape.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        shape.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        shape.CloseFigure();
        return shape;
    }
}

internal sealed class PhoneButton : Button
{
    internal string Glyph = "";
    internal string Hint = "";
    internal bool Stacked;
    internal bool DrawBorder = true;
    internal Color Stroke = Color.FromArgb(232, 225, 236);
    private bool hovered;

    internal PhoneButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Opaque |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 2 || Height < 2) return;
        // Draw every pixel, including the corners, even when WinForms skips the background pass.
        using (var background = new SolidBrush(Parent == null ? BackColor : Parent.BackColor))
            e.Graphics.FillRectangle(background, ClientRectangle);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var path = PhoneChrome.Rounded(bounds, 9))
        using (var fill = new SolidBrush(hovered && Enabled ? ControlPaint.Light(BackColor, .22f) : BackColor))
        {
            e.Graphics.FillPath(fill, path);
            if (DrawBorder || (Focused && ShowFocusCues))
                using (var border = new Pen(Focused && ShowFocusCues ? Color.FromArgb(137, 23, 178) : Stroke))
                    e.Graphics.DrawPath(border, path);
        }
        Color text = Enabled || (Tag as string) == "primary" ? ForeColor : ControlPaint.Light(ForeColor, .22f);
        var center = TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        if (Stacked)
        {
            using (var icon = new Font("Segoe MDL2 Assets", 11))
                TextRenderer.DrawText(e.Graphics, Glyph, icon, new Rectangle(0, 5, Width, 19), text, center);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, 26, Width, Height - 28), text, center);
        }
        else if (Hint.Length > 0)
        {
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(0, 5, Width, 21), text, center);
            using (var caption = new Font("Segoe UI", 7))
                TextRenderer.DrawText(e.Graphics, Hint, caption, new Rectangle(0, 26, Width, Height - 29), text, center);
        }
        else if (Glyph.Length != 0)
        {
            using (var icon = new Font("Segoe MDL2 Assets", 11))
            {
                int labelWidth = Text.Length == 0 ? 0 : TextRenderer.MeasureText(e.Graphics, Text, Font).Width;
                int left = Math.Max(3, (Width - labelWidth - 16 - (labelWidth > 0 ? 5 : 0)) / 2);
                TextRenderer.DrawText(e.Graphics, Glyph, icon, new Rectangle(left, 0, 16, Height), text, center);
                if (labelWidth > 0)
                    TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(left + 21, 0, labelWidth, Height), text, center);
            }
        }
        else TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, text, center);
    }
}

internal sealed class PhoneCard : Panel
{
    internal Color Stroke = Color.FromArgb(232, 225, 236);
    internal int Radius = 12;
    internal PhoneCard() { DoubleBuffered = true; ResizeRedraw = true; }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        using (var background = new SolidBrush(Parent == null ? BackColor : Parent.BackColor))
            e.Graphics.FillRectangle(background, ClientRectangle);
        if (Width < 2 || Height < 2) return;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shape = PhoneChrome.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Radius))
        using (var fill = new SolidBrush(BackColor))
        using (var border = new Pen(Stroke))
        {
            e.Graphics.FillPath(fill, shape);
            e.Graphics.DrawPath(border, shape);
        }
    }
}

internal sealed class BrandMark : PictureBox
{
    protected override void OnPaint(PaintEventArgs e)
    {
        if (Image == null || Width == 0 || Height == 0) return;
        float scale = Math.Min((float)Width / Image.Width, (float)Height / Image.Height);
        float width = Image.Width * scale, height = Image.Height * scale;
        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        e.Graphics.DrawImage(Image, new RectangleF((Width - width) / 2, (Height - height) / 2, width, height),
            new RectangleF(0, 0, Image.Width, Image.Height), GraphicsUnit.Pixel);
    }
}
