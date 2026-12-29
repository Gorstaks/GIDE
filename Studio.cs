using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace GIDE
{
    class StudioTabRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var p=new Pen(Theme.BorderSoft)) e.Graphics.DrawLine(p,0,e.ToolStrip.Height-1,e.ToolStrip.Width,e.ToolStrip.Height-1);
        }
        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            bool selected=e.Item.ForeColor==Theme.Accent;
            using(var fill=new SolidBrush(selected?Theme.BgDeep:e.Item.Selected?Theme.BgPanel:Theme.BgMid))
                e.Graphics.FillRectangle(fill,0,0,e.Item.Width,e.Item.Height);
            if (selected) using(var ink=new SolidBrush(Theme.Accent)) e.Graphics.FillRectangle(ink,0,0,e.Item.Width,2);
        }
    }

    internal sealed class InkButton : Button
    {
        internal string IconName, KeyHint;
        internal Color Ink=Theme.TextDim;
        internal bool Primary;
        internal Func<bool> Active;
        bool hot;
        float glow, mark;                       // hover fade and active-bar growth, 0..1
        readonly Timer motion=new Timer {Interval=15};

        internal InkButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
            FlatStyle=FlatStyle.Flat;
            FlatAppearance.BorderSize=0;
            Cursor=Cursors.Hand;
            Font=Theme.Font(9.75f);
            TabStop=true;
            motion.Tick+=delegate {
                bool selected=Active!=null && Active();
                float g2=hot&&Enabled?1:0, m2=selected?1:0;
                glow+=(g2-glow)*.22f; mark+=(m2-mark)*.2f;
                if (Math.Abs(g2-glow)<.02f && Math.Abs(m2-mark)<.02f) { glow=g2; mark=m2; motion.Stop(); }
                Invalidate();
            };
        }
        protected override void Dispose(bool disposing) { if (disposing) motion.Dispose(); base.Dispose(disposing); }
        protected override void OnMouseEnter(EventArgs e) { hot=true; motion.Start(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot=false; motion.Start(); base.OnMouseLeave(e); }
        protected override void OnInvalidated(InvalidateEventArgs e)
        {
            base.OnInvalidated(e);
            // Active state is polled; start the animation when it changes.
            float m2=Active!=null && Active()?1:0;
            if (Math.Abs(m2-mark)>.02f && !motion.Enabled) motion.Start();
        }

        static Color Mix(Color a,Color b,float t)
        {
            t=Math.Max(0,Math.Min(1,t));
            return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            // The double buffer is shared by every control of the same size. Without this clear,
            // each button drew on top of the previous one's text and icon.
            Color under=BackColor==Color.Transparent && Parent!=null ? Parent.BackColor : BackColor;
            g.Clear(under);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.PixelOffsetMode=PixelOffsetMode.HighQuality;
            bool selected=Active!=null && Active();
            bool iconOnly=String.IsNullOrEmpty(Text);
            int pad=iconOnly?5:1;
            var bounds=new Rectangle(pad,3,Width-pad*2-1,Height-7);
            if (bounds.Width<=0 || bounds.Height<=0) return;
            bool search=KeyHint=="Ctrl P";
            using (var path=RoundedDraw.Path(bounds,iconOnly?8:9)) {
                if (Primary && Enabled) {
                    using (var brush=Theme.Gradient(bounds)) g.FillPath(brush,path);
                    if (glow>0) using (var light=new SolidBrush(Color.FromArgb((int)(45*glow),Color.White))) g.FillPath(light,path);
                } else if (IconName=="exit" && glow>0) {
                    using (var brush=new SolidBrush(Color.FromArgb((int)(220*glow),214,64,84))) g.FillPath(brush,path);
                } else if (search || glow>0 || mark>0 || (Focused && ShowFocusCues)) {
                    Color fill=search?Mix(Theme.BgInput,Theme.BgPanel,glow):Mix(under,Theme.BgPanelHi,Math.Max(glow,mark*.8f));
                    using (var brush=new SolidBrush(fill)) g.FillPath(brush,path);
                    if (search) using (var edge=new Pen(Mix(Theme.BorderSoft,Theme.Accent,glow))) g.DrawPath(edge,path);
                }
            }
            // Active rail item: gradient bar that grows from the middle.
            if (iconOnly && mark>0 && Dock==DockStyle.Top) {
                int h=(int)((Height-18)*mark);
                if (h>1) using (var bar=new LinearGradientBrush(new Rectangle(0,9,3,Height-18),Theme.AccentLo,Theme.AccentHi,90f))
                    g.FillRectangle(bar,0,(Height-h)/2,3,h);
            }
            Color color=Primary&&Enabled?Color.White:IconName=="exit"&&glow>.5f?Color.White:
                Mix(selected?Theme.Accent:Ink,selected?Theme.AccentHi:Theme.Text,glow);
            if (!Enabled) color=Theme.TextFaint;
            int x=iconOnly?(Width-20)/2:9;
            if (IconName!=null) Glyph(g,IconName,x,(Height-20)/2,color);
            if (iconOnly) return;
            var flags=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
            int right=Width-10;
            if (!String.IsNullOrEmpty(KeyHint)) {
                using(var small=Theme.Font(9)) {
                    TextRenderer.DrawText(g,KeyHint,small,new Rectangle(0,0,right,Height),Theme.TextFaint,flags|TextFormatFlags.Right);
                    right-=TextRenderer.MeasureText(KeyHint,small).Width+14;
                }
            }            int start=IconName==null?9:40;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(start,0,Math.Max(1,right-start),Height),hot?Theme.Text:ForeColor,flags|TextFormatFlags.EndEllipsis);
        }

        internal static void Glyph(Graphics g,string icon,int x,int y,Color color)
        {
            var state=g.Save();
            g.TranslateTransform(x,y);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using (var p=new Pen(color,1.45f) {StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
            using (var brush=new SolidBrush(color)) {
                switch(icon) {
                case "brand":
                    g.FillPolygon(brush,new[]{new Point(1,10),new Point(6,2),new Point(18,2),new Point(15,6),new Point(8,6),new Point(5,10),new Point(8,15),new Point(13,15),new Point(15,12),new Point(9,12),new Point(11,9),new Point(20,9),new Point(14,19),new Point(6,19)});
                    break;
                case "files":
                    g.DrawRectangle(p,7,5,10,13);g.DrawLines(p,new[]{new Point(4,14),new Point(3,14),new Point(3,2),new Point(12,2)});break;
                case "file":
                    g.DrawPolygon(p,new[]{new Point(4,2),new Point(12,2),new Point(16,6),new Point(16,18),new Point(4,18)});
                    g.DrawLine(p,8,11,12,11);g.DrawLine(p,10,9,10,13);break;
                case "folder":
                    g.DrawPolygon(p,new[]{new Point(2,4),new Point(8,4),new Point(10,6),new Point(18,6),new Point(18,16),new Point(2,16)});break;
                case "search":g.DrawEllipse(p,3,2,11,11);g.DrawLine(p,13,12,18,17);break;
                case "git":
                    g.DrawEllipse(p,3,2,5,5);g.DrawEllipse(p,3,13,5,5);g.DrawEllipse(p,13,3,5,5);
                    g.DrawLine(p,5.5f,7,5.5f,13);g.DrawBezier(p,15,8,15,13,10,9,7,14);break;
                case "run":g.DrawPolygon(p,new[]{new Point(5,2),new Point(17,10),new Point(5,18)});break;
                case "terminal":
                    g.DrawLines(p,new[]{new Point(3,4),new Point(9,10),new Point(3,16)});g.DrawLine(p,10,16,17,16);break;
                case "panel":g.DrawRectangle(p,2,3,16,14);g.DrawLine(p,12,4,12,16);break;
                case "settings":
                    g.DrawEllipse(p,4,4,12,12);g.DrawEllipse(p,8,8,4,4);
                    g.TranslateTransform(10,10);
                    for(int i=0;i<8;i++){g.RotateTransform(45);g.DrawLine(p,0,6,0,8);}break;
                case "spark":
                    g.DrawClosedCurve(p,new[]{new Point(9,3),new Point(11,9),new Point(17,11),new Point(11,13),new Point(9,19),new Point(7,13),new Point(1,11),new Point(7,9)},0.15f,FillMode.Winding);
                    g.DrawLine(p,14,4,18,4);g.DrawLine(p,16,2,16,6);break;
                case "code":
                    g.DrawLines(p,new[]{new Point(6,5),new Point(1,10),new Point(6,15)});
                    g.DrawLines(p,new[]{new Point(14,5),new Point(19,10),new Point(14,15)});break;
                case "check":g.DrawEllipse(p,2,2,16,16);g.DrawLines(p,new[]{new Point(6,10),new Point(9,13),new Point(14,7)});break;
                case "send":
                    p.Width=2;g.DrawLine(p,10,4,10,16);g.DrawLines(p,new[]{new Point(4,10),new Point(10,4),new Point(16,10)});break;
                case "add":g.DrawLine(p,4,10,16,10);g.DrawLine(p,10,4,10,16);break;
                case "max":g.DrawRectangle(p,5,5,10,10);break;
                case "min":g.DrawLine(p,5,10,15,10);break;
                case "exit":case "close":g.DrawLine(p,5,5,15,15);g.DrawLine(p,15,5,5,15);break;
                case "save":g.DrawRectangle(p,3,3,14,14);g.DrawRectangle(p,7,11,6,6);g.DrawLine(p,7,6,12,6);break;
                case "down":g.DrawLines(p,new[]{new Point(6,8),new Point(10,12),new Point(14,8)});break;
                }
            }
            g.Restore(state);
        }
    }

    // Cached landscape drawn at the actual width of the start view.
    internal sealed class Vista : Panel
    {
        Bitmap art;
        readonly Timer twinkle=new Timer {Interval=50};
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        PointF[] stars=new PointF[0];
        float[] phase=new float[0];
        internal Vista()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
            twinkle.Tick+=delegate { if (Visible && FindForm()!=null && FindForm().WindowState!=FormWindowState.Minimized) Invalidate(); };
            VisibleChanged+=delegate { if (Visible) twinkle.Start(); else twinkle.Stop(); };
        }
        protected override void Dispose(bool disposing) { if (disposing) { twinkle.Dispose(); if (art!=null) art.Dispose(); } base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width<20 || Height<20) return;
            if (art==null || art.Size!=Size) {
                if (art!=null) art.Dispose();
                art=new Bitmap(Width,Height);
                using (var g=Graphics.FromImage(art)) Draw(g);
                var rng=new Random(7);
                stars=new PointF[Width/9]; phase=new float[stars.Length];
                for (int i=0;i<stars.Length;i++) { stars[i]=new PointF(rng.Next(Width),rng.Next(Height*45/100)); phase[i]=(float)(rng.NextDouble()*6.28); }
            }
            e.Graphics.DrawImageUnscaled(art,0,0);
            e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
            double t=clock.Elapsed.TotalSeconds;
            for (int i=0;i<stars.Length;i++) {
                int a=(int)(70+150*(0.5+0.5*Math.Sin(t*1.6+phase[i])));
                float r=i%7==0?1.9f:1.2f;
                using (var b=new SolidBrush(Color.FromArgb(a,232,240,255))) e.Graphics.FillEllipse(b,stars[i].X,stars[i].Y,r,r);
            }
        }
        void Draw(Graphics g)
        {
            int w=Width,h=Height;
            var rng=new Random(56);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(Parent!=null?Parent.BackColor:Theme.BgPanel);
            using (var border=RoundedDraw.Path(ClientRectangle,12)) g.SetClip(border);
            using (var sky=new LinearGradientBrush(ClientRectangle,Color.FromArgb(14,19,48),Color.FromArgb(112,96,214),90f))
                g.FillRectangle(sky,ClientRectangle);
            int sun=w*68/100,sy=h*41/100;
            for (int i=80;i>=20;i-=2)
                using(var halo=new SolidBrush(Color.FromArgb(6,120,226,255))) g.FillEllipse(halo,sun-i,sy-i,i*2,i*2);
            using (var moon=new LinearGradientBrush(new Rectangle(sun-17,sy-17,34,34),Color.FromArgb(236,246,255),Color.FromArgb(150,225,255),45f))
                g.FillEllipse(moon,sun-17,sy-17,34,34);
            for (int layer=0;layer<5;layer++) {
                Color c=new[]{Color.FromArgb(86,88,176),Color.FromArgb(60,64,140),Color.FromArgb(42,47,108),Color.FromArgb(28,33,80),Color.FromArgb(18,23,56)}[layer];
                var edge=new Point[w+2];
                double noise=0;
                for(int x=0;x<w;x++){
                    double t=x/(double)w;
                    noise=noise*.91+(rng.NextDouble()-.5)*(layer<3?2.8:1);
                    double curve=.54+.115*layer-.48*Math.Abs(t-.57)+.08*Math.Sin(t*10+layer*2.7)+.035*Math.Cos(t*28+layer*3.1);
                    if (layer==0) curve+=.16*Math.Exp(-100*(t-.68)*(t-.68));
                    edge[x]=new Point(x,(int)(curve*h+noise));
                }
                edge[w]=new Point(w,h);edge[w+1]=new Point(0,h);
                using(var b=new SolidBrush(c)) {
                    g.FillPolygon(b,edge);
                    if(layer>=2) for(int x=0;x<w;x+=rng.Next(2,6)){
                        int y=edge[x].Y+4;
                        int size=rng.Next(6,12)+(layer-2)*rng.Next(2,11);
                        if(layer==4 && (x<w*.18 || x>w*.84)) size+=rng.Next(6,45);
                        for(int k=0;k<6;k++){
                            int baseY=y-size+(k+1)*size/6;
                            int half=Math.Max(1,(k+2)*size/44);
                            g.FillPolygon(b,new[]{new Point(x-half,baseY),new Point(x,baseY-size/3),new Point(x+half,baseY)});
                        }
                    }
                }
            }
            using(var shade=new LinearGradientBrush(ClientRectangle,Color.FromArgb(150,12,16,40),Color.Transparent,0f))
                g.FillRectangle(shade,ClientRectangle);
            using(var title=Theme.Font(26,FontStyle.Bold))
                g.DrawString("GIDE",title,Brushes.White,23,h-70);
            using(var sub=Theme.Font(9))
            using(var ink=new SolidBrush(Color.FromArgb(196,206,240)))
                g.DrawString("Local AI workspace",sub,ink,27,h-29);
        }
    }

    // Page background with two softly glowing orbs that drift, as in DriversGet.
    // Pauses while hidden or minimized so it costs nothing in the background.
    internal sealed class OrbPanel : Panel
    {
        readonly Timer frame=new Timer {Interval=33};
        readonly System.Diagnostics.Stopwatch clock=System.Diagnostics.Stopwatch.StartNew();
        internal OrbPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.UserPaint|ControlStyles.ResizeRedraw,true);
            frame.Tick+=delegate {
                var form=FindForm();
                if (Visible && form!=null && form.WindowState!=FormWindowState.Minimized) Invalidate(false);
            };
            VisibleChanged+=delegate { if (Visible) frame.Start(); else frame.Stop(); };
        }
        protected override void Dispose(bool disposing) { if (disposing) frame.Dispose(); base.Dispose(disposing); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g=e.Graphics;
            using (var sky=new LinearGradientBrush(ClientRectangle.Width>0?ClientRectangle:new Rectangle(0,0,1,1),Theme.BgDeep,Theme.BgMid,90f))
                g.FillRectangle(sky,ClientRectangle);
            double t=clock.Elapsed.TotalSeconds;
            int w=Width,h=Height;
            Orb(g,(float)(w*.82+Math.Sin(t*.23)*w*.06),(float)(h*.18+Math.Cos(t*.19)*h*.07),Math.Max(w,h)*.42f,Theme.AccentLo,.26f);
            Orb(g,(float)(w*.14+Math.Cos(t*.17)*w*.06),(float)(h*.9+Math.Sin(t*.21)*h*.06),Math.Max(w,h)*.48f,Theme.AccentHi,.14f);
        }
        static void Orb(Graphics g,float x,float y,float r,Color color,float alpha)
        {
            if (r<2) return;
            using (var path=new GraphicsPath()) {
                path.AddEllipse(x-r,y-r,r*2,r*2);
                using (var brush=new PathGradientBrush(path)) {
                    brush.CenterColor=Color.FromArgb((int)(255*alpha),color);
                    brush.SurroundColors=new[]{Color.FromArgb(0,color)};
                    g.FillPath(brush,path);
                }
            }
        }
        protected override void OnPaint(PaintEventArgs e) { }
    }
    public partial class GIDEMainForm
    {
        readonly ToolTip studioTips=new ToolTip {ShowAlways=true,InitialDelay=380};
        void ShowModels()
        {
            var popup=new ContextMenuStrip { BackColor=Theme.BgPanel,ForeColor=Theme.Text,
                Renderer=new ToolStripProfessionalRenderer(new GideMenuColors()) };
            foreach (var m in _availableModels) {
                var model=m;
                var item=new ToolStripMenuItem(model.DisplayName+(m.IsDownloaded?"":"   ·   "+m.Size));
                item.Checked=_availableModels.IndexOf(model)==modelSelector.SelectedIndex;
                item.Click+=delegate {
                    modelSelector.SelectedIndex=_availableModels.IndexOf(model);
                    ModelSelector_SelectedIndexChanged(modelSelector,EventArgs.Empty);
                };
                popup.Items.Add(item);
            }
            popup.Items.Add(new ToolStripSeparator());
            popup.Items.Add("Manage models…",null,delegate {OpenModelManager();});
            popup.Closed+=delegate {Post(popup.Dispose);};
            popup.Show(modelPicker,new Point(0,0),ToolStripDropDownDirection.AboveRight);
        }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr WindowMessage(IntPtr h,int m,IntPtr w,IntPtr l);
        protected override void WndProc(ref Message m)
        {
            if (m.Msg==0x84 && WindowState==FormWindowState.Normal && FormBorderStyle==FormBorderStyle.None) {
                var pt=PointToClient(new Point(unchecked((int)m.LParam.ToInt64())));
                bool l=pt.X<5,r=pt.X>=Width-5,t=pt.Y<5,b=pt.Y>=Height-5;
                int hit=t?(l?13:r?14:12):b?(l?16:r?17:15):l?10:r?11:0;
                if (hit!=0) { m.Result=(IntPtr)hit; return; }
            }
            base.WndProc(ref m);
        }
        void ToggleMaximize()
        {
            if (WindowState==FormWindowState.Maximized) WindowState=FormWindowState.Normal;
            else {
                var screen=Screen.FromControl(this);
                var rect=screen.WorkingArea;
                rect.Offset(-screen.Bounds.X,-screen.Bounds.Y);
                MaximizedBounds=rect;
                WindowState=FormWindowState.Maximized;
            }
        }
        Panel TitleBar(MenuStrip menu)
        {
            FormBorderStyle=FormBorderStyle.None;
            Padding=new Padding(4);
            BackColor=Theme.BgStatus;
            var top=new Panel {Dock=DockStyle.Top,Height=41,BackColor=Theme.BgStatus};
            top.Paint+=(s,e)=> {
                InkButton.Glyph(e.Graphics,"brand",12,9,Theme.AccentHi);
                using(var pen=new Pen(Theme.BorderSoft)) e.Graphics.DrawLine(pen,0,40,top.Width,40);
            };
            top.MouseDown+=(s,e)=>{
                if (e.Button!=MouseButtons.Left) return;
                if (e.Clicks==2) {ToggleMaximize();return;}
                ReleaseCapture();
                WindowMessage(Handle,0xA1,(IntPtr)2,IntPtr.Zero);
            };
            menu.Dock=DockStyle.None;
            menu.AutoSize=false;
            menu.BackColor=Theme.BgStatus;
            menu.SetBounds(44,4,326,31);
            top.Controls.Add(menu);
            var quick=new InkButton {IconName="search",Text="Find a file",KeyHint="Ctrl P",BackColor=Theme.BgInput,
                ForeColor=Theme.TextDim,Ink=Theme.TextFaint,Font=Theme.Font(9),Height=28};
            quick.Click+=delegate {ProjectSearch(false);};
            top.Controls.Add(quick);
            top.Resize+=delegate {
                int width=Math.Min(390,Math.Max(160,top.Width-778));
                quick.SetBounds((top.Width-width)/2,2,width,35);
                using (var path=RoundedDraw.Path(quick.ClientRectangle,7)) quick.Region=new Region(path);
            };
            // Right-docked controls stack from the edge inward in the order they are added,
            // so the close button goes first to end up in the corner: [terminal][panel]  [-][box][x]
            top.Controls.Add(IconAction("exit","Close",Close));
            top.Controls.Add(IconAction("max","Maximize or restore",ToggleMaximize));
            top.Controls.Add(IconAction("min","Minimize",()=>WindowState=FormWindowState.Minimized));
            top.Controls.Add(new Panel {Width=16,Dock=DockStyle.Right});
            top.Controls.Add(IconAction("panel","Toggle assistant   Ctrl+J",()=>workspace.Panel2Collapsed=!workspace.Panel2Collapsed));
            top.Controls.Add(IconAction("terminal","Terminal",()=>ShowDrawer(false)));
            return top;
        }
        InkButton IconAction(string icon,string tip,Action click)
        {
            var b=new InkButton {IconName=icon,AccessibleName=tip,Width=36,Height=42,Dock=DockStyle.Right};
            studioTips.SetToolTip(b,tip);
            b.Click+=delegate { click(); };
            return b;
        }
        void Row(Panel target,string icon,string text,string keys,Action click)
        {
            var b=new InkButton {IconName=icon,Text=text,KeyHint=keys,Dock=DockStyle.Top,Height=40,
                BackColor=target.BackColor,ForeColor=Theme.Text,Ink=Theme.Accent};
            b.Click+=delegate { click(); };
            target.Controls.Add(b);
        }

        Control StartView()
        {
            var parent=new OrbPanel {Dock=DockStyle.Fill,BackColor=Theme.BgDeep,AutoScroll=true};
            Theme.DarkScroll(parent);
            var start=new RoundedPanel {BackColor=Theme.BgPanel,Height=360,Radius=16,BorderColor=Theme.BorderSoft,BorderWidth=1,Padding=new Padding(10)};
            parent.Controls.Add(start);
            parent.Resize+=delegate {
                int w=Math.Min(508,Math.Max(260,parent.ClientSize.Width-64));
                start.SetBounds(Math.Max(0,(parent.ClientSize.Width-w)/2),Math.Max(10,(parent.ClientSize.Height-392)/2),w,360);
            };
            Row(start,"terminal","Open terminal","Ctrl + \u0060",()=>ShowDrawer(false));
            Row(start,"search","Find a file","Ctrl + P",()=>ProjectSearch(false));
            Row(start,"file","New file","Ctrl + N",()=>OpenDocument(null));
            Row(start,"folder","Open folder","Ctrl + K",()=>ProjectButton_Click(this,EventArgs.Empty));
            start.Controls.Add(new Panel {Dock=DockStyle.Top,Height=14,BackColor=Theme.BgPanel});
            start.Controls.Add(new Vista {Dock=DockStyle.Top,Height=156});
            return parent;
        }

        void AssistantIntro(Panel welcome)
        {
            welcome.BackColor=Theme.BgMid;
            welcome.Padding=new Padding(20,0,20,0);
            welcome.AutoScroll=true;
            var actions=new Panel {BackColor=Theme.BgMid,Height=240,Dock=DockStyle.Top};
            Row(actions,"check","Write tests",null,()=>Draft("Write tests for this code."));
            Row(actions,"search","Review code",null,()=>Draft("Review this code for bugs. Suggest improvements without changing files."));
            Row(actions,"code","Explain code",null,()=>Draft("Explain this code and its dependencies."));
            var hint=Caption("Select code and press Ctrl+L to add context.",52);
            hint.Padding=new Padding(9,0,0,0);
            hint.Font=Theme.Font(9); hint.ForeColor=Theme.TextDim;
            actions.Controls.Add(hint);
            var heading=Caption("How can I help?",38);
            heading.Padding=new Padding(9,0,0,0);
            heading.Font=Theme.Font(15,FontStyle.Bold);
            heading.ForeColor=Theme.Text;
            actions.Controls.Add(heading);
            var emblem=new Panel {Dock=DockStyle.Top,Height=38};
            emblem.Paint+=(s,e)=>{ e.Graphics.ScaleTransform(1.42f,1.42f); InkButton.Glyph(e.Graphics,"spark",7,1,Theme.Accent); };
            actions.Controls.Add(emblem);
            welcome.Controls.Add(actions);
            welcome.Resize+=delegate { welcome.Padding=new Padding(18,Math.Max(15,(welcome.Height-260)/2),18,0); };
        }

        Panel Rail()
        {
            var rail=new Panel {Dock=DockStyle.Left,Width=49,BackColor=Theme.BgStatus,Padding=new Padding(3,7,4,7)};
            rail.Paint+=(s,e)=>{ using (var p=new Pen(Theme.BorderSoft)) e.Graphics.DrawLine(p,48,0,48,rail.Height); };
            var explorer=IconAction("files","Explorer  Ctrl+B",()=>projectPanel.Visible=!projectPanel.Visible);
            explorer.Active=()=>projectPanel.Visible;
            projectPanel.VisibleChanged+=delegate { explorer.Invalidate(); };
            foreach(var b in new[]{IconAction("terminal","Terminal",()=>ShowDrawer(false)),IconAction("run","Run or debug  F5",Launch),
                IconAction("git","Source control  Ctrl+Shift+G",()=>ShowDrawer(true)),
                IconAction("search","Search in files  Ctrl+Shift+F",()=>ProjectSearch(true)),explorer}) {
                b.Dock=DockStyle.Top;rail.Controls.Add(b);
            }
            var settings=IconAction("settings","Model settings",OpenModelManager);
            settings.Dock=DockStyle.Bottom;rail.Controls.Add(settings);
            return rail;
        }
    }
}
