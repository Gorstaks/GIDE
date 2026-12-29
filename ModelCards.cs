using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GIDE
{
    // Controls for the Model Manager, painted in the same style as the main window.

    internal static class DarkFrame
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        // Dark title bar only. 20 on Windows 10 2004+ and 11, 19 on earlier Windows 10 builds.
        internal static void Apply(Form form)
        {
            form.HandleCreated += delegate {
                try {
                    int on = 1;
                    if (DwmSetWindowAttribute(form.Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(form.Handle, 19, ref on, 4);
                } catch (Exception) { }
            };
        }
    }

    internal static class Paint2
    {
        // Pixel size for a 96 dpi design value. GIDE is DPI-unaware today (Windows scales it),
        // but this keeps the layout right if it becomes DPI-aware.
        // Control.DeviceDpi stays 96 on .NET Framework unless per-monitor mode is configured,
        // so read the DPI that this process actually draws at from the screen device context.
        static float scale;
        internal static float Scale
        {
            get
            {
                if (scale == 0)
                    using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = Math.Max(1f, g.DpiX / 96f);
                return scale;
            }
        }

        internal static int Px(Control c, float value)
        {
            return (int)Math.Round(value * Scale);
        }

        internal static Color Mix(Color a, Color b, float t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        internal static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        internal static Rectangle Inset(Rectangle r, int by)
        {
            return new Rectangle(r.X + by, r.Y + by, Math.Max(1, r.Width - by * 2 - 1), Math.Max(1, r.Height - by * 2 - 1));
        }
    }

    // Rounded button with a fading hover. Primary is filled with the accent color.
    internal sealed class SoftButton : Button
    {
        readonly Timer timer = new Timer { Interval = 15 };
        float hover;
        bool over, down;
        internal bool Primary;

        internal SoftButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            Font = Theme.Font(9.75f, FontStyle.Bold);
            timer.Tick += delegate {
                float target = over && Enabled ? 1 : 0;
                hover += (target - hover) * 0.25f;
                if (Math.Abs(hover - target) < 0.02f) { hover = target; timer.Stop(); }
                Invalidate();
            };
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; timer.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = down = false; timer.Start(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgDeep);
            Paint2.Smooth(g);
            var r = Paint2.Inset(ClientRectangle, down ? 2 : 1);
            Color ink;
            using (var path = RoundedDraw.Path(r, Paint2.Px(this, 9)))
            {
                if (Primary && Enabled)
                {
                    using (var fill = Theme.Gradient(r)) g.FillPath(fill, path);
                    if (hover > 0) using (var light = new SolidBrush(Color.FromArgb((int)(45 * hover), Color.White))) g.FillPath(light, path);
                    ink = Color.White;
                }
                else
                {
                    using (var fill = new SolidBrush(Enabled ? Paint2.Mix(Theme.BgPanel, Theme.BgPanelHi, hover) : Theme.BgInput)) g.FillPath(fill, path);
                    using (var edge = new Pen(Enabled ? Paint2.Mix(Theme.Border, Theme.AccentLo, hover) : Theme.BorderSoft)) g.DrawPath(edge, path);
                    ink = Enabled ? Theme.Text : Theme.TextFaint;
                }
                if (Focused && ShowFocusCues)
                    using (var focus = new Pen(Theme.Accent, 1.5f)) g.DrawPath(focus, path);
            }
            TextRenderer.DrawText(g, Text, Font, r, ink,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    // Small rounded label, used for hardware facts and model status.
    internal sealed class Chip : Control
    {
        internal Color Ink = Theme.TextDim, Fill = Theme.BgPanel;

        internal Chip(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Font = Theme.Font(9f);
            Text = text;
            Margin = new Padding(0, 0, 8, 8);
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            Width = TextRenderer.MeasureText(Text, Font).Width + Paint2.Px(this, 26);
            Height = Paint2.Px(this, 30);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgDeep);
            Paint2.Smooth(g);
            var r = Paint2.Inset(ClientRectangle, 0);
            using (var path = RoundedDraw.Path(r, r.Height / 2))
            {
                using (var fill = new SolidBrush(Fill)) g.FillPath(fill, path);
                using (var edge = new Pen(Theme.BorderSoft)) g.DrawPath(edge, path);
            }
            TextRenderer.DrawText(g, Text, Font, r, Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }
    }

    // One selectable model row.
    internal sealed class ModelCard : Control
    {
        internal GIDESettingsForm.FreeModelInfo Model;
        internal bool CanRun = true;
        bool selected, over;
        float glow;
        readonly Timer timer = new Timer { Interval = 15 };
        internal event EventHandler Picked, Opened;

        internal ModelCard()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            timer.Tick += delegate {
                float target = selected ? 1 : over ? 0.45f : 0;
                glow += (target - glow) * 0.22f;
                if (Math.Abs(glow - target) < 0.02f) { glow = target; timer.Stop(); }
                Invalidate();
            };
        }

        internal bool Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; timer.Start(); }
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; timer.Start(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; timer.Start(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (Picked != null) Picked(this, EventArgs.Empty); }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); if (Opened != null) Opened(this, EventArgs.Empty); }
        protected override void OnParentChanged(EventArgs e) { base.OnParentChanged(e); Height = Paint2.Px(this, 84); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override bool IsInputKey(Keys key)
        {
            return key == Keys.Up || key == Keys.Down || base.IsInputKey(key);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter && Opened != null) { Opened(this, EventArgs.Empty); return; }
            if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) return;
            var parent = Parent;
            if (parent == null) return;
            // Cards are docked to the top, so visual order is the reverse of the control order.
            int index = parent.Controls.GetChildIndex(this) + (e.KeyCode == Keys.Up ? 1 : -1);
            if (index < 0 || index >= parent.Controls.Count) return;
            var next = parent.Controls[index] as ModelCard;
            if (next == null) return;
            next.Focus();
            if (next.Picked != null) next.Picked(next, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Model == null) return;
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgDeep);
            Paint2.Smooth(g);
            Func<float, int> s = v => Paint2.Px(this, v);
            var r = new Rectangle(0, 0, Width - 1, Height - s(9));
            using (var path = RoundedDraw.Path(r, s(12)))
            {
                using (var fill = new SolidBrush(Paint2.Mix(Theme.BgPanel, Theme.BgPanelHi, glow * 0.8f))) g.FillPath(fill, path);
                using (var edge = new Pen(Paint2.Mix(Theme.BorderSoft, Theme.Accent, glow), selected ? 1.6f : 1f)) g.DrawPath(edge, path);
            }

            // selection ring
            var ring = new Rectangle(s(18), r.Height / 2 - s(10), s(20), s(20));
            using (var pen = new Pen(selected ? Theme.Accent : Theme.Border, 1.6f)) g.DrawEllipse(pen, ring);
            if (glow > 0.5f)
                using (var dot = new SolidBrush(Color.FromArgb((int)(255 * Math.Min(1, (glow - 0.5f) * 2)), Theme.Accent)))
                    g.FillEllipse(dot, ring.X + s(5), ring.Y + s(5), s(10), s(10));

            Color ink = CanRun || Model.IsDownloaded ? Theme.Text : Theme.TextFaint;
            using (var bold = Theme.Font(11f, FontStyle.Bold))
            {
                TextRenderer.DrawText(g, Model.Name, bold, new Point(s(54), s(13)), ink, TextFormatFlags.NoPrefix);
                int x = s(54) + TextRenderer.MeasureText(Model.Name, bold).Width + s(6);
                string badge = Model.IsDownloaded ? "Downloaded" : Model.IsRecommended ? "Recommended" : !CanRun ? "Needs more memory" : null;
                if (badge != null)
                {
                    Color tone = Model.IsDownloaded ? Theme.UserBubble : Model.IsRecommended ? Theme.AiBubble : Theme.TextFaint;
                    using (var small = Theme.Font(8f, FontStyle.Bold))
                    {
                        var size = TextRenderer.MeasureText(badge, small);
                        var pill = new Rectangle(x, s(15), size.Width + s(14), s(20));
                        using (var path = RoundedDraw.Path(pill, s(10)))
                        using (var fill = new SolidBrush(Color.FromArgb(38, tone))) g.FillPath(fill, path);
                        TextRenderer.DrawText(g, badge, small, pill, tone, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    }
                }
            }
            int right = s(210);
            using (var text = Theme.Font(9f))
                TextRenderer.DrawText(g, Model.Description, text, new Rectangle(s(54), s(40), Math.Max(10, Width - s(54) - right - s(16)), s(24)), Theme.TextDim,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            using (var size = Theme.Font(11f, FontStyle.Bold))
                TextRenderer.DrawText(g, Model.Size, size, new Rectangle(Width - right, s(12), right - s(20), s(26)), ink, TextFormatFlags.Right);
            using (var need = Theme.Font(8.5f))
                TextRenderer.DrawText(g, Model.MinRequirements, need, new Rectangle(Width - right, s(40), right - s(20), s(24)), Theme.TextFaint, TextFormatFlags.Right | TextFormatFlags.EndEllipsis);
        }
    }

    // Thin progress line with a moving shine while active.
    internal sealed class ProgressLine : Control
    {
        readonly Timer timer = new Timer { Interval = 16 };
        float shown, shine;
        int value;

        internal ProgressLine()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            timer.Tick += delegate {
                shown += (value - shown) * 0.15f;
                shine = (shine + 0.012f) % 1.4f;
                Invalidate();
            };
            VisibleChanged += delegate { if (Visible) timer.Start(); else timer.Stop(); };
        }

        internal int Value
        {
            get { return value; }
            set { this.value = Math.Max(0, Math.Min(100, value)); if (Visible) timer.Start(); }
        }

        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgDeep);
            Paint2.Smooth(g);
            var track = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = RoundedDraw.Path(track, Height / 2))
            using (var fill = new SolidBrush(Theme.BgPanelHi)) g.FillPath(fill, path);
            int width = (int)(track.Width * shown / 100f);
            if (width < Height) return;
            var bar = new Rectangle(0, 0, width, Height - 1);
            using (var path = RoundedDraw.Path(bar, Height / 2))
            {
                using (var fill = new LinearGradientBrush(new Rectangle(0, 0, Math.Max(1, Width), Height), Theme.AccentLo, Theme.Accent, 0f)) g.FillPath(fill, path);
                var clip = g.Clip;
                g.SetClip(path);
                float x = (shine - 0.2f) * Width;
                using (var light = new LinearGradientBrush(new RectangleF(x, 0, 90, Height), Color.FromArgb(0, Color.White), Color.FromArgb(110, Color.White), 0f))
                {
                    light.SetBlendTriangularShape(0.5f);
                    g.FillRectangle(light, x, 0, 90, Height);
                }
                g.Clip = clip;
            }
        }
    }
}
