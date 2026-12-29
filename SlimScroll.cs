using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace GIDE
{
    // Tree without a horizontal scrollbar. Long names are cut at the panel edge.
    internal sealed class NavTree : TreeView
    {
        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.Style |= 0x8000; // TVS_NOHSCROLL
                return cp;
            }
        }
    }

    // Hosts a control whose native vertical scrollbar is pushed outside the visible area
    // and draws a slim themed scrollbar over it instead. Windows only offers light or
    // near-black scrollbars, neither of which fits the navy theme.
    internal sealed class SlimScrollHost : Panel
    {
        [StructLayout(LayoutKind.Sequential)]
        struct ScrollInfo { public uint Size, Mask; public int Min, Max; public uint Page; public int Pos, TrackPos; }
        [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr window, int bar, ref ScrollInfo info);
        [DllImport("user32.dll", EntryPoint = "SendMessageW")] static extern IntPtr Send(IntPtr window, int message, IntPtr w, IntPtr l);

        readonly Control inner;
        readonly SlimBar bar;
        readonly Timer poll = new Timer { Interval = 80 };

        internal SlimScrollHost(Control content)
        {
            inner = content;
            BackColor = content.BackColor;
            inner.Dock = DockStyle.None;
            Controls.Add(inner);
            bar = new SlimBar(this) { Dock = DockStyle.Right, Width = 10 };
            Controls.Add(bar);
            bar.BringToFront();
            // Scroll changes come from the wheel, keys, expanding nodes and resizes. Polling the
            // scroll position is simpler than hooking each one, and costs nothing when unchanged.
            poll.Tick += delegate { if (Visible) bar.Sync(); };
            VisibleChanged += delegate { if (Visible) poll.Start(); else poll.Stop(); };
            inner.MouseWheel += delegate { bar.Sync(); };
        }

        protected override void Dispose(bool disposing) { if (disposing) poll.Dispose(); base.Dispose(disposing); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            // Adding the content in the constructor lays out before the bar exists.
            if (inner == null || bar == null) return;
            // One native scrollbar width wider than the host, so its own bar is clipped off.
            inner.SetBounds(0, 0, ClientSize.Width + SystemInformation.VerticalScrollBarWidth, ClientSize.Height);
            bar.Sync();
        }

        internal bool Read(out int min, out int max, out int page, out int pos)
        {
            var info = new ScrollInfo { Size = (uint)Marshal.SizeOf(typeof(ScrollInfo)), Mask = 0x17 }; // RANGE|PAGE|POS|TRACKPOS
            min = max = page = pos = 0;
            if (!inner.IsHandleCreated || !GetScrollInfo(inner.Handle, 1, ref info)) return false;
            min = info.Min; max = info.Max; page = (int)info.Page; pos = info.Pos;
            return page > 0 && max - min + 1 > page;
        }

        internal void ScrollTo(int position)
        {
            if (!inner.IsHandleCreated) return;
            // SB_THUMBPOSITION carries a 16-bit position, enough for 65,535 visible rows.
            int pos = Math.Max(0, Math.Min(0xFFFF, position));
            Send(inner.Handle, 0x115, (IntPtr)(4 | (pos << 16)), IntPtr.Zero); // WM_VSCROLL, SB_THUMBPOSITION
            Send(inner.Handle, 0x115, (IntPtr)8, IntPtr.Zero);                 // SB_ENDSCROLL
            bar.Sync();
        }

        internal void Wheel(int delta)
        {
            if (!inner.IsHandleCreated) return;
            int lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
            for (int i = 0; i < lines; i++) Send(inner.Handle, 0x115, (IntPtr)(delta > 0 ? 0 : 1), IntPtr.Zero); // SB_LINEUP/DOWN
            bar.Sync();
        }

        sealed class SlimBar : Control
        {
            readonly SlimScrollHost host;
            readonly Timer fade = new Timer { Interval = 15 };
            float hover;
            bool over, dragging;
            int dragOffset, lastKey = int.MinValue;

            internal SlimBar(SlimScrollHost owner)
            {
                host = owner;
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                fade.Tick += delegate {
                    float target = over || dragging ? 1 : 0;
                    hover += (target - hover) * .25f;
                    if (Math.Abs(target - hover) < .02f) { hover = target; fade.Stop(); }
                    Invalidate();
                };
            }

            protected override void Dispose(bool disposing) { if (disposing) fade.Dispose(); base.Dispose(disposing); }

            internal void Sync()
            {
                int min, max, page, pos;
                bool needed = host.Read(out min, out max, out page, out pos);
                int key = needed ? (pos * 7919) ^ (max * 31) ^ page : -1;
                if (Visible != needed) Visible = needed;
                if (key != lastKey) { lastKey = key; Invalidate(); }
            }

            Rectangle Thumb(out int min, out int max, out int page, out int pos)
            {
                if (!host.Read(out min, out max, out page, out pos)) return Rectangle.Empty;
                float total = max - min + 1;
                int track = Height - 8;
                int size = Math.Max(28, (int)(track * page / total));
                int travel = Math.Max(1, track - size);
                int range = Math.Max(1, (int)total - page);
                int top = 4 + (int)(travel * (float)(pos - min) / range);
                return new Rectangle(0, top, Width, size);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(host.BackColor);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                int min, max, page, pos;
                var thumb = Thumb(out min, out max, out page, out pos);
                if (thumb.IsEmpty) return;
                // 4 px at rest, widening to 8 px under the mouse.
                float w = 4 + 4 * hover;
                var shape = new RectangleF(Width - w - 2, thumb.Y, w, thumb.Height);
                if (hover > 0)
                    using (var track = RoundedDraw.Path(Rectangle.Round(new RectangleF(shape.X, 4, w, Height - 8)), (int)(w / 2)))
                    using (var brush = new SolidBrush(Color.FromArgb((int)(60 * hover), Theme.BgPanelHi))) g.FillPath(brush, track);
                using (var path = RoundedDraw.Path(Rectangle.Round(shape), (int)Math.Max(2, w / 2)))
                using (var brush = new LinearGradientBrush(Rectangle.Round(shape), 
                    Color.FromArgb((int)(150 + 105 * hover), Theme.AccentLo), Color.FromArgb((int)(150 + 105 * hover), Theme.AccentHi), 90f))
                    g.FillPath(brush, path);
            }

            protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); over = true; fade.Start(); }
            protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); over = false; fade.Start(); }

            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if (e.Button != MouseButtons.Left) return;
                int min, max, page, pos;
                var thumb = Thumb(out min, out max, out page, out pos);
                if (thumb.IsEmpty) return;
                if (e.Y >= thumb.Top && e.Y <= thumb.Bottom) { dragging = true; dragOffset = e.Y - thumb.Top; Capture = true; fade.Start(); }
                else host.ScrollTo(pos + (e.Y < thumb.Top ? -page : page)); // page up or down
            }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if (!dragging) return;
                int min, max, page, pos;
                var thumb = Thumb(out min, out max, out page, out pos);
                if (thumb.IsEmpty) return;
                int travel = Math.Max(1, Height - 8 - thumb.Height);
                float t = Math.Max(0, Math.Min(1, (e.Y - dragOffset - 4) / (float)travel));
                host.ScrollTo(min + (int)Math.Round(t * (max - min + 1 - page)));
            }

            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if (dragging) { dragging = false; Capture = false; fade.Start(); }
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                base.OnMouseWheel(e);
                host.Wheel(e.Delta);
            }
        }
    }
}
