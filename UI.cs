using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GIDE
{
    /// <summary>
    /// Shared DriversGet-inspired palette and typography.
    /// </summary>
    public static class Theme
    {
        // DriversGet palette: navy surfaces (no black), purple-to-cyan accents.
        public static readonly Color BgDeep = ColorTranslator.FromHtml("#121830");     // editor and page surface
        public static readonly Color BgMid = ColorTranslator.FromHtml("#161C38");      // side panels, tabs
        public static readonly Color BgPanel = ColorTranslator.FromHtml("#1E2547");    // cards, hover
        public static readonly Color BgPanelHi = ColorTranslator.FromHtml("#283059");  // stronger hover
        public static readonly Color BgInput = ColorTranslator.FromHtml("#1A2042");    // text fields
        public static readonly Color BgStatus = ColorTranslator.FromHtml("#0F1428");   // title bar, rail, status bar
        public static readonly Color Accent = ColorTranslator.FromHtml("#8391FF");     // purple, readable as text
        public static readonly Color AccentHi = ColorTranslator.FromHtml("#2DD4F0");   // cyan end of the gradient
        public static readonly Color AccentLo = ColorTranslator.FromHtml("#6C7BFF");   // purple start of the gradient
        public static readonly Color Text = ColorTranslator.FromHtml("#ECEFFC");
        public static readonly Color TextDim = ColorTranslator.FromHtml("#A3ACD0");
        public static readonly Color TextFaint = ColorTranslator.FromHtml("#7A83AD");
        public static readonly Color Border = ColorTranslator.FromHtml("#323B6B");
        public static readonly Color BorderSoft = ColorTranslator.FromHtml("#242B52");
        public static readonly Color UserBubble = ColorTranslator.FromHtml("#91A0FF");
        public static readonly Color AiBubble = ColorTranslator.FromHtml("#3DDC97");
        public static readonly Color ErrorBubble = ColorTranslator.FromHtml("#FF6B6B");

        public static readonly string FontFamily      = "Segoe UI";
        public static readonly string FontFamilyMono  = "Consolas";
        public static readonly string FontFamilyFallback = "Segoe UI";

        public static Font Font(float size, FontStyle style = FontStyle.Regular)
        {
            try { return new Font(FontFamily, size, style); }
            catch { return new Font(FontFamilyFallback, size, style); }
        }

        public static Font FontMono(float size, FontStyle style = FontStyle.Regular)
        {
            try { return new Font(FontFamilyMono, size, style); }
            catch { return new Font("Consolas", size, style); }
        }

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr window, string app, string idList);

        // Dark scrollbars on standard controls (Windows 10 1809 and newer). No effect elsewhere.
        public static void DarkScroll(Control control)
        {
            EventHandler apply = delegate { try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); } catch (Exception) { } };
            if (control.IsHandleCreated) apply(control, EventArgs.Empty);
            control.HandleCreated += apply;
        }

        // Purple-to-cyan brush used by primary buttons and highlights.
        public static LinearGradientBrush Gradient(Rectangle area)
        {
            return new LinearGradientBrush(new Rectangle(area.X, area.Y, Math.Max(1, area.Width), Math.Max(1, area.Height)), AccentLo, AccentHi, 0f);
        }
    }

    /// <summary>
    /// A panel that paints a smooth vertical (or diagonal) gradient background.
    /// Used as the root background instead of a flat color for visual depth.
    /// </summary>
    public class GradientPanel : Panel
    {
        public Color GradientTop    { get; set; }
        public Color GradientBottom { get; set; }
        public float Angle          { get; set; }
        public bool  ShowGlow       { get; set; }

        public GradientPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint
                   | ControlStyles.ResizeRedraw
                   | ControlStyles.SupportsTransparentBackColor, true);
            DoubleBuffered  = true;
            BackColor       = Theme.BgDeep;
            GradientTop     = Theme.BgDeep;
            GradientBottom  = Theme.BgMid;
            Angle           = 90f;
            ShowGlow        = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            using (var brush = new LinearGradientBrush(ClientRectangle, GradientTop, GradientBottom, Angle))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
            PaintAmbientGlow(e.Graphics);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            // Background-only panel
        }

        // Subtle radial-style glow centered roughly where the input card will sit.
        // Gives the form an atmospheric "spotlight" feel without needing real Mica.
        private void PaintAmbientGlow(Graphics g)
        {
            if (!ShowGlow) return;
            try
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                int cx = Width / 2;
                int cy = (int)(Height * 0.45f);
                int r  = (int)(Math.Max(Width, Height) * 0.55f);

                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(cx - r, cy - r, r * 2, r * 2);
                    using (var pgb = new PathGradientBrush(path))
                    {
                        pgb.CenterColor = Color.FromArgb(34, Theme.AccentLo);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, Theme.BgDeep) };
                        pgb.CenterPoint = new PointF(cx, cy);
                        g.FillPath(pgb, path);
                    }
                }
            }
            catch { }
        }
    }

    /// <summary>
    /// Helper to draw rounded rectangles.
    /// </summary>
    public static class RoundedDraw
    {
        public static GraphicsPath Path(Rectangle rect, int radius)
        {
            var path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(rect);
                path.CloseFigure();
                return path;
            }

            int d = radius * 2;
            if (d > rect.Width)  d = rect.Width;
            if (d > rect.Height) d = rect.Height;

            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>
    /// A panel with rounded corners and optional subtle border.
    /// </summary>
    public class RoundedPanel : Panel
    {
        private int _radius = 14;
        private Color _borderColor = Color.Empty;
        private int _borderWidth = 0;

        public int Radius
        {
            get { return _radius; }
            set { _radius = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public int BorderWidth
        {
            get { return _borderWidth; }
            set { _borderWidth = value; Invalidate(); }
        }

        public RoundedPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint
                   | ControlStyles.ResizeRedraw
                   | ControlStyles.SupportsTransparentBackColor, true);
            DoubleBuffered = true;
            BackColor = Theme.BgPanel;
        }

        // Setting Region inside OnPaint made the panel repaint itself continuously.
        // The clip only changes with size, so set it there.
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width <= 0 || Height <= 0) return;
            using (var path = RoundedDraw.Path(new Rectangle(0, 0, Width, Height), _radius)) Region = new Region(path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgDeep);

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = RoundedDraw.Path(rect, _radius))
            {
                using (var brush = new SolidBrush(BackColor))
                    g.FillPath(brush, path);

                if (_borderWidth > 0 && _borderColor != Color.Empty)
                {
                    using (var pen = new Pen(_borderColor, _borderWidth))
                    {
                        pen.Alignment = PenAlignment.Inset;
                        g.DrawPath(pen, path);
                    }
                }
            }
        }
    }

    /// <summary>
    /// A flat button with rounded corners, hover/press states, optional border.
    /// </summary>
    public class RoundedButton : Button
    {
        public string Shortcut {get;set;}
        private int _radius = 12;
        private Color _hoverColor = Color.Empty;
        private Color _pressColor = Color.Empty;
        private Color _borderColor = Color.Empty;
        private int _borderWidth = 0;
        private bool _hover = false;
        private float hoverAmount;
        private readonly Timer transition = new Timer { Interval = 15 };

        protected override void Dispose(bool disposing)
        {
            if (disposing) transition.Dispose();
            base.Dispose(disposing);
        }
        private Size regionSize;
        private bool _press = false;

        public int Radius
        {
            get { return _radius; }
            set { _radius = value; Invalidate(); }
        }

        public Color HoverColor
        {
            get { return _hoverColor; }
            set { _hoverColor = value; Invalidate(); }
        }

        public Color PressColor
        {
            get { return _pressColor; }
            set { _pressColor = value; Invalidate(); }
        }

        public Color BorderColor
        {
            get { return _borderColor; }
            set { _borderColor = value; Invalidate(); }
        }

        public int BorderWidth
        {
            get { return _borderWidth; }
            set { _borderWidth = value; Invalidate(); }
        }

        public RoundedButton()
        {
            transition.Tick += delegate {
                float target = _hover ? 1f : 0f;
                hoverAmount += (target - hoverAmount) * 0.26f;
                if (Math.Abs(target - hoverAmount) < .02f || !SystemInformation.IsMenuAnimationEnabled) {
                    hoverAmount = target;
                    transition.Stop();
                }
                Invalidate();
            };
            SetStyle(ControlStyles.AllPaintingInWmPaint
                   | ControlStyles.OptimizedDoubleBuffer
                   | ControlStyles.UserPaint
                   | ControlStyles.ResizeRedraw
                   | ControlStyles.SupportsTransparentBackColor, true);
            DoubleBuffered = true;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Cursor = Cursors.Hand;
            BackColor = Theme.BgPanel;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true; transition.Start(); base.OnMouseEnter(e);
        }
        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false; _press = false; transition.Start(); base.OnMouseLeave(e);
        }
        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            _press = true; Invalidate(); base.OnMouseDown(mevent);
        }
        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _press = false; Invalidate(); base.OnMouseUp(mevent);
        }

        protected override void OnPaint(PaintEventArgs pe)
        {
            var g = pe.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            // The double buffer is shared between controls; clear it or old pixels show through.
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgDeep);

            var rect = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = BackColor;
            if (!Enabled)
                fill = Color.FromArgb(180, BackColor);
            else if (_press && _pressColor != Color.Empty)
                fill = _pressColor;
            else if (hoverAmount > 0 && _hoverColor != Color.Empty)
                fill = Color.FromArgb(
                    (int)(fill.R + (_hoverColor.R-fill.R)*hoverAmount),
                    (int)(fill.G + (_hoverColor.G-fill.G)*hoverAmount),
                    (int)(fill.B + (_hoverColor.B-fill.B)*hoverAmount));

            using (var path = RoundedDraw.Path(rect, _radius))
            {
                // Clip to rounded shape so no corner artifacts appear
                if (Region == null || regionSize != Size) { Region = new Region(path); regionSize = Size; }

                using (var brush = new SolidBrush(fill))
                    g.FillPath(brush, path);

                if (_borderWidth > 0 && _borderColor != Color.Empty)
                {
                    using (var pen = new Pen(_borderColor, _borderWidth))
                    {
                        pen.Alignment = PenAlignment.Inset;
                        g.DrawPath(pen, path);
                    }
                }
            }

            // Text
            bool left=TextAlign==ContentAlignment.MiddleLeft;
            var area=ClientRectangle;
            if (left) area.Inflate(-16,0);
            if (!String.IsNullOrEmpty(Shortcut)) {
                TextRenderer.DrawText(g,Shortcut,Font,area,Theme.TextDim,TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                area.Width-=TextRenderer.MeasureText(Shortcut,Font).Width+6;
            }
            TextRenderer.DrawText(g, Text, Font, area,
                Enabled ? ForeColor : Color.FromArgb(160, ForeColor),
                (left?TextFormatFlags.Left:TextFormatFlags.HorizontalCenter) | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>
    /// Win11 Mica + dark title-bar enabler via DWM API. Falls back gracefully on older Windows.
    /// </summary>
    public static class MicaHelper
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct MARGINS
        {
            public int cxLeftWidth;
            public int cxRightWidth;
            public int cyTopHeight;
            public int cyBottomHeight;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

        // Win11 22H2+
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

        // DWM_SYSTEMBACKDROP_TYPE
        private const int DWMSBT_AUTO = 0;
        private const int DWMSBT_NONE = 1;
        private const int DWMSBT_MAINWINDOW = 2;        // Mica
        private const int DWMSBT_TRANSIENTWINDOW = 3;   // Acrylic
        private const int DWMSBT_TABBEDWINDOW = 4;      // Mica Alt

        public static void Apply(Form form)
        {
            try
            {
                IntPtr h = form.Handle;
                int dark = 1;
                DwmSetWindowAttribute(h, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

                int backdrop = DWMSBT_MAINWINDOW;
                DwmSetWindowAttribute(h, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));

                // Extend frame so the backdrop shows through
                MARGINS m = new MARGINS { cxLeftWidth = -1, cxRightWidth = -1, cyTopHeight = -1, cyBottomHeight = -1 };
                DwmExtendFrameIntoClientArea(h, ref m);
            }
            catch
            {
                // Older Windows - silently no-op. The dark theme still looks great as a flat color.
            }
        }
    }
}
