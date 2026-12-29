using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        private class Document
        {
            public string FileName;
            public string Eol = Environment.NewLine;
            public byte[] Original;
            public bool Dirty;
            public bool Formatting;
            public Panel Page;
            public RichTextBox Editor;
            public ToolStripButton Tab;
        }

        private readonly List<Document> documents = new List<Document>();
        private Document active;
        private ToolStrip tabs;
        private Panel surface;
        private Panel startPage;
        private Label position;
        private TextBox query;
        private SplitContainer workspace;

        private Label Caption(string text, int height)
        {
            return new Label { Text = text, Dock = DockStyle.Top, Height = height,
                Padding = new Padding(14, 0, 0, 0), TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Theme.Accent, Font = Theme.Font(10f), AutoEllipsis = true };
        }

        private Button ActionButton(string name, Action action)
        {
            var button = new RoundedButton { Text = name, Radius = 8, HoverColor = Theme.BgPanelHi, PressColor = Theme.AccentLo,
                BackColor = Theme.BgMid, ForeColor = Theme.Text, Dock = DockStyle.Right,
                Width = 90, Cursor = Cursors.Hand };
            button.FlatAppearance.BorderSize = 0;
            button.Click += delegate { action(); };
            return button;
        }

        private Control BuildWorkspace()
        {
            projectPanel.Visible = true;
            workspace = new SplitContainer { Dock = DockStyle.Fill, Width = 960,
                SplitterDistance = 596, FixedPanel = FixedPanel.Panel2, SplitterWidth = 4,
                BackColor = Theme.Border, Panel1MinSize = 300, Panel2MinSize = 290 };
            workspace.Panel2.BackColor = Theme.BgDeep;
            workspace.Panel2.Controls.Add(centerArea);
            var header = Caption("", 38);
            agentMode = new CheckBox { Text = "Agent", Checked = true, Dock = DockStyle.Left, Width = 84, ForeColor = Theme.Accent };
            stopButton = ActionButton("Stop", () => { stopRequested = true; UpdateStatus("Stopping after the current model call"); });
            stopButton.Enabled = false;
            header.Controls.Add(agentMode);
            header.Controls.Add(stopButton);
            header.Controls.Add(ActionButton("Add code", AttachCode));
            workspace.Panel2.Controls.Add(header);
            var left = workspace.Panel1;
            left.BackColor = Theme.BgDeep;
            tabs = new ToolStrip { Dock = DockStyle.Top, AutoSize = false, Height = 36,
                GripStyle = ToolStripGripStyle.Hidden, BackColor = Theme.BgMid,
                Renderer = new ToolStripProfessionalRenderer(new GideMenuColors()) };
            tabs.Items.Add(" + ", null, delegate { OpenDocument(null); });
            var bar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = Theme.BgMid };
            bar.Controls.Add(ActionButton("Close", CloseActive));
            bar.Controls.Add(ActionButton("Save", delegate { SaveDocument(active, false); }));
            bar.Controls.Add(ActionButton("Find", FindText));
            bar.Controls.Add(ActionButton("Git", () => ShowDrawer(true)));
            bar.Controls.Add(ActionButton("Terminal", () => ShowDrawer(false)));
            bar.Controls.Add(ActionButton("Debug",ShowDebug));
            bar.Controls.Add(ActionButton("Code",()=>Guard(StartLanguage)));
            bar.Resize+=delegate { foreach (Control item in bar.Controls) item.Width = Math.Min(78,bar.Width/7); };
            position = Caption("GIDE    /    WORKSPACE", 30);
            position.Dock = DockStyle.Bottom;
            surface = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
            var start = new GradientPanel { Dock = DockStyle.Fill, GradientTop = Theme.BgPanel, GradientBottom = Theme.BgDeep,
                Padding = new Padding(24,28,24,16) };
            start.AutoScroll=true;
            QuickAction(start,"Search in files","Ctrl+Shift+F",()=>ProjectSearch(true));
            QuickAction(start,"Quick open","Ctrl+P",()=>ProjectSearch(false));
            QuickAction(start,"New document","Ctrl+N",()=>OpenDocument(null));
            QuickAction(start,"Open folder","Ctrl+K",()=>ProjectButton_Click(this,EventArgs.Empty));
            var title = Caption("GIDE", 78);
            title.BackColor = Color.Transparent;
            title.Font = Theme.Font(32, FontStyle.Bold);
            title.ForeColor=Theme.Text;
            title.Paint+=(s,e)=>{
                e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                int x=title.Width-84;
                using(var brush=new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(x,10,75,60),Theme.AccentLo,Theme.Accent,20f))
                using(var pen=new Pen(brush,5)) {
                    pen.StartCap=pen.EndCap=System.Drawing.Drawing2D.LineCap.Round;
                    e.Graphics.DrawLines(pen,new[]{new Point(x+21,24),new Point(x+6,39),new Point(x+21,54)});
                    e.Graphics.DrawLine(pen,x+45,16,x+30,62);
                    e.Graphics.DrawLines(pen,new[]{new Point(x+54,24),new Point(x+69,39),new Point(x+54,54)});
                }
            };
            var subtitle = Caption("WORKSPACE", 40);
            subtitle.BackColor = Color.Transparent;
            subtitle.ForeColor = Theme.TextDim;
            start.Controls.Add(subtitle);
            start.Controls.Add(title);
            surface.Controls.Add(start);
            startPage = start;
            query = new TextBox { Dock = DockStyle.Top, Visible = false, BackColor = Theme.BgPanel,
                ForeColor = Theme.Text, Font = Theme.Font(11), BorderStyle = BorderStyle.FixedSingle };
            query.KeyDown += (s,e) => {
                if (e.KeyCode == Keys.Escape) { query.Hide(); if (active != null) active.Editor.Focus(); }
                else if (e.KeyCode == Keys.Enter) NextMatch();
                else return;
                e.SuppressKeyPress = true;
            };
            left.Controls.Add(surface);
            BuildDrawer(left);
            left.Controls.Add(position);
            left.Controls.Add(query);
            left.Controls.Add(bar);
            left.Controls.Add(tabs);
            var pulse = new Panel { Dock = DockStyle.Top, Height = 3, BackColor = Theme.Border };
            workspace.Panel2.Controls.Add(pulse);
            var animation = new Timer { Interval = 24 };
            int phase = 0;
            animation.Tick += delegate { phase = (phase+1)%90; pulse.Invalidate(); };
            pulse.Paint += (s,e) => {
                if (!stopButton.Enabled) return;
                int width = Math.Max(1,pulse.Width);
                int x = (int)((width*0.68)*(1-Math.Cos(phase*Math.PI/45))/2);
                var area = new Rectangle(x,0,Math.Max(1,width/3),3);
                using (var brush = new System.Drawing.Drawing2D.LinearGradientBrush(area,Theme.AccentLo,Theme.Accent,0f))
                    e.Graphics.FillRectangle(brush,area);
            };
            stopButton.EnabledChanged += delegate {
                animation.Enabled = stopButton.Enabled && SystemInformation.IsMenuAnimationEnabled;
                pulse.Invalidate();
            };
            pulse.Disposed += delegate { animation.Dispose(); };
            return workspace;
        }

        void QuickAction(Panel target,string text,string keys,Action action)
        {
            var b=(RoundedButton)ActionButton(text,action);
            b.Shortcut=keys;
            b.TextAlign=ContentAlignment.MiddleLeft;
            b.Dock=DockStyle.Top;
            b.Height=44;
            b.BackColor=Theme.BgInput;
            b.BorderColor=Theme.Border;
            b.BorderWidth=1;
            target.Controls.Add(new Panel {Dock=DockStyle.Top,Height=7,BackColor=Color.Transparent});
            target.Controls.Add(b);
        }

        private void AddWorkspaceMenus(MenuStrip menu, ToolStripMenuItem file)
        {
            var edit = new ToolStripMenuItem("Editor");
            menu.Items.Add(edit);
            AddCommand(file, "New file", Keys.Control | Keys.N, () => OpenDocument(null));
            AddCommand(file, "Open file...", Keys.Control | Keys.O, ChooseFile);
            AddCommand(file, "Save", Keys.Control | Keys.S, () => SaveDocument(active, false));
            AddCommand(file, "Save as...", Keys.Control | Keys.Shift | Keys.S, () => SaveDocument(active, true));
            AddCommand(file, "Close file", Keys.Control | Keys.W, CloseActive);
            ((ToolStripMenuItem)file.DropDownItems[0]).ShortcutKeys = Keys.Control | Keys.K;
            AddCommand(edit, "Reload from disk", Keys.Control | Keys.Shift | Keys.R, delegate {
                if (active == null || active.FileName == null) return;
                var previous = active;
                if (previous.Dirty && MessageBox.Show(this, "Discard edits and reload from disk?",
                    "Reload", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                string path = previous.FileName;
                previous.FileName = null;
                try { OpenDocument(path); }
                finally { previous.FileName = path; }
                if (active != previous) {
                    var current = active;
                    RemoveDocument(previous);
                    ActivateDocument(current);
                }
            });
            AddCommand(edit, "Find", Keys.Control | Keys.F, FindText);
            AddCommand(edit, "Quick open", Keys.Control | Keys.P, () => ProjectSearch(false));
            AddCommand(edit, "Search in files", Keys.Control | Keys.Shift | Keys.F, () => ProjectSearch(true));
            AddCommand(edit, "Find next", Keys.F3, NextMatch);
            AddCommand(edit, "Complete", Keys.Control | Keys.Space, RequestCompletion);
            AddCommand(edit, "AI completion", Keys.Control | Keys.Alt | Keys.Space, SuggestCode);
            AddCommand(edit, "Add code to chat", Keys.Control | Keys.L, AttachCode);
            AddCommand(edit, "Toggle chat", Keys.Control | Keys.J, () => workspace.Panel2Collapsed = !workspace.Panel2Collapsed);
            AddCommand(edit, "Toggle explorer", Keys.Control | Keys.B, () => projectPanel.Visible = !projectPanel.Visible);
            AddCommand(edit, "Terminal", Keys.Control | Keys.Oemtilde, () => ShowDrawer(false));
            AddCommand(edit, "Source control", Keys.Control | Keys.Shift | Keys.G, () => ShowDrawer(true));
            AddCommand(edit, "External PowerShell", Keys.None, delegate {
                try {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"), "-NoProfile")
                        { WorkingDirectory = _currentProjectPath, UseShellExecute = false });
                } catch (Exception ex) { MessageBox.Show(this, ex.Message); }
            });
        }

        private void AddCommand(ToolStripMenuItem menu, string name, Keys keys, Action action)
        {
            var item = new ToolStripMenuItem(name) { ShortcutKeys = keys };
            item.Click += delegate { action(); };
            menu.DropDownItems.Add(item);
        }

        private void ChooseFile()
        {
            using (var dialog = new OpenFileDialog { InitialDirectory = _currentProjectPath, RestoreDirectory = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) OpenDocument(dialog.FileName);
        }

        private void OpenDocument(string path)
        {
            var existing = documents.FirstOrDefault(d => path != null &&
                String.Equals(d.FileName, path, StringComparison.OrdinalIgnoreCase));
            if (existing != null) { ActivateDocument(existing); return; }
            var doc = new Document { FileName = path };
            string content = "";
            try {
                if (path != null) {
                    if (new FileInfo(path).Length > 2097152) throw new IOException("Editor limit is 2 MiB.");
                    doc.Original = File.ReadAllBytes(path);
                    content = new UTF8Encoding(false, true).GetString(doc.Original);
                    if (content.StartsWith("\uFEFF", StringComparison.Ordinal)) content = content.Substring(1);
                    if (content.Contains("\0")) throw new IOException("Open a UTF-8 text file.");
                    if (!content.Contains("\r\n") && content.Contains("\n")) doc.Eol = "\n";
                }
            } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Cannot open file"); return; }
            var box = doc.Editor = new RichTextBox { Dock = DockStyle.Fill, WordWrap = false,
                AcceptsTab = true, DetectUrls = false, HideSelection = false, BorderStyle = BorderStyle.None,
                Font = new Font("Consolas", 11.5f), BackColor = surface.BackColor,
                ForeColor = Color.FromArgb(220, 227, 240), Text = content };
            box.ClearUndo();
            BindCodeEditor(doc);
            doc.Tab = new ToolStripButton { ForeColor = Theme.Text, AutoToolTip = false };
            doc.Tab.Click += delegate { ActivateDocument(doc); };
            box.TextChanged += delegate { if (!doc.Formatting) { doc.Dirty = true; Describe(doc); ScheduleSync(); } };
            box.SelectionChanged += delegate { if (doc == active && !doc.Formatting) Describe(doc); };
            documents.Add(doc);
            tabs.Items.Add(doc.Tab);
            doc.Page = new Panel { Dock = DockStyle.Fill };
            var gutter = new Panel { Width = 60, Dock = DockStyle.Left };
            gutter.Cursor=Cursors.Hand;
            gutter.Click+=delegate {
                var pt=gutter.PointToClient(Cursor.Position);
                box.Select(box.GetCharIndexFromPosition(new Point(0,pt.Y)),0);
                ToggleBreakpoint();
                box.Focus();
            };
            gutter.Paint += (sender, args) => {
                int first = box.GetLineFromCharIndex(box.GetCharIndexFromPosition(Point.Empty));
                for (int line = first; line < first + gutter.Height / 4 + 2; line++) {
                    int index = box.GetFirstCharIndexFromLine(line);
                    if (index < 0) break;
                    int y = box.GetPositionFromCharIndex(index).Y;
                    if (y >= gutter.Height) break;
                    if (HasBreakpoint(doc.FileName,line+1)) args.Graphics.FillEllipse(Brushes.Coral,3,y+3,10,10);
                    if (doc.FileName==stoppedFile && stoppedLine==line+1) args.Graphics.FillRectangle(Brushes.Gold,16,y,4,box.Font.Height);
                    TextRenderer.DrawText(args.Graphics, (line + 1).ToString(), box.Font,
                        new Rectangle(0, y, gutter.Width - 8, box.Font.Height + 2),
                        Theme.TextFaint, TextFormatFlags.Right | TextFormatFlags.NoPadding);
                }
            };
            box.VScroll += delegate { gutter.Invalidate(); };
            box.TextChanged += delegate { gutter.Invalidate(); };
            box.Resize += delegate { gutter.Invalidate(); };
            doc.Page.Controls.Add(box);
            doc.Page.Controls.Add(gutter);
            surface.Controls.Add(doc.Page);
            ActivateDocument(doc);
        }

        private void ActivateDocument(Document doc)
        {
            if (active != null && active != doc) {
                active.Tab.ForeColor = Theme.TextDim;
                active.Page.Hide();
            }
            startPage.Hide();
            active = doc;
            doc.Page.Show();
            doc.Tab.ForeColor = Theme.Accent;
            doc.Page.BringToFront();
            doc.Editor.Focus();
            Describe(doc);
            ScheduleSync();
        }

        private void Describe(Document doc)
        {
            doc.Tab.Text = (doc.Dirty ? "● " : "") + (Path.GetFileName(doc.FileName) ?? "Untitled").Replace("&","&&");
            doc.Tab.ToolTipText = doc.FileName;
            if (active != doc) return;
            var box = doc.Editor;
            int line = box.GetLineFromCharIndex(box.SelectionStart);
            position.Text = String.Format("Ln {0}   Col {1}     UTF-8    /    {2}", line + 1,
                box.SelectionStart - box.GetFirstCharIndexOfCurrentLine() + 1, doc.FileName ?? "Untitled");
        }

        private bool SaveDocument(Document doc, bool saveAs)
        {
            if (doc == null) return false;
            string path = doc.FileName;
            if (path == null || saveAs) {
                using (var dialog = new SaveFileDialog { InitialDirectory = _currentProjectPath,
                    FileName = Path.GetFileName(path), RestoreDirectory = true }) {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                    path = dialog.FileName;
                }
            }
            try {
                if (documents.Any(d => d != doc && String.Equals(d.FileName,path,StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("That file is already open in another tab.");
                if (String.Equals(path, doc.FileName, StringComparison.OrdinalIgnoreCase) &&
                    (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(doc.Original)) &&
                    MessageBox.Show(this, "File changed or was removed on disk. Overwrite?\n" + path,
                        "Save conflict", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button2) != DialogResult.Yes) return false;
                bool bom = doc.Original != null && doc.Original.Take(3).SequenceEqual(Encoding.UTF8.GetPreamble());
                var encoding = new UTF8Encoding(bom, true);
                string content = doc.Editor.Text.Replace("\r\n","\n").Replace("\n",doc.Eol);
                var bytes = encoding.GetPreamble().Concat(encoding.GetBytes(content)).ToArray();
                if (bytes.Length > 2097152) throw new IOException("Editor limit is 2 MiB.");
                File.WriteAllBytes(path, bytes);
                bool refresh = doc.FileName != path;
                if (refresh) Forget(doc);
                doc.Original = bytes;
                doc.FileName = path;
                doc.Dirty = false;
                ScheduleSync();
                Describe(doc);
                UpdateStatus("Saved " + path);
                if (refresh && projectTree.Nodes.Count > 0) LoadProjectTree(_currentProjectPath);
                return true;
            } catch (Exception ex) { MessageBox.Show(this, ex.Message, "Cannot save file"); return false; }
        }

        private bool CanClose(Document doc)
        {
            if (!doc.Dirty) return true;
            ActivateDocument(doc);
            var choice = MessageBox.Show(this, "Save changes to " + (doc.FileName ?? "Untitled") + "?",
                "Unsaved changes", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            return choice == DialogResult.No || (choice == DialogResult.Yes && SaveDocument(doc, false));
        }

        private void CloseActive()
        {
            if (active != null && CanClose(active)) RemoveDocument(active);
        }

        private bool CloseDocuments()
        {
            if (!documents.All(CanClose)) return false;
            while (active != null) RemoveDocument(active);
            return true;
        }

        private void RemoveDocument(Document doc)
        {
            active = null;
            documents.Remove(doc);
            Forget(doc);
            doc.Page.Dispose();
            doc.Tab.Dispose();
            if (documents.Count > 0) ActivateDocument(documents.Last());
            else { startPage.Show(); position.Text = "GIDE    /    WORKSPACE"; query.Hide(); }
        }

        class SearchHit
        {
            public string FilePath;
            public string Display;
            public int Line;
            public override string ToString() { return Display; }
        }

        static IEnumerable<SearchHit> FindInProject(string root,string term,bool content, System.Threading.CancellationToken cancel)
        {
            var pending = new Queue<string>();
            pending.Enqueue(root);
            while (pending.Count > 0 && !cancel.IsCancellationRequested) {
                string[] entries;
                try { entries = Directory.GetFileSystemEntries(pending.Dequeue()); }
                catch (IOException) { continue; }
                catch (UnauthorizedAccessException) { continue; }
                foreach (string path in entries) {
                    if (cancel.IsCancellationRequested) yield break;
                    string name = Path.GetFileName(path);
                    if (name == ".git" || name == "node_modules" || name == "bin" || name == "obj" ||
                        name == ".gide_history.json") continue;
                    string relative = path.Substring(root.Length).TrimStart('\\');
                    string[] lines = null;
                    try {
                        var attr = File.GetAttributes(path);
                        if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                        if ((attr & FileAttributes.Directory) != 0) { pending.Enqueue(path); continue; }
                        if (content) {
                            if (new FileInfo(path).Length > 2097152) continue;
                            string data = File.ReadAllText(path,new UTF8Encoding(false,true));
                            if (data.Contains("\0")) continue;
                            lines = data.Split('\n');
                        }
                    } catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }
                    catch (DecoderFallbackException) { continue; }
                    if (!content) {
                        if (relative.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)
                            yield return new SearchHit { FilePath=path, Display=relative };
                    } else for (int i=0;i<lines.Length && !cancel.IsCancellationRequested;i++) {
                        if (lines[i].IndexOf(term,StringComparison.OrdinalIgnoreCase)<0) continue;
                        string sample = lines[i].Trim();
                        yield return new SearchHit { FilePath=path, Line=i, Display=relative+"  :  "+(i+1)+"    "+
                            sample.Substring(0,Math.Min(120,sample.Length)) };
                    }
                }
            }
        }

        void ProjectSearch(bool content)
        {
            using (var dialog = new Form { Width=760,Height=510,BackColor=Theme.BgMid,Padding=new Padding(14),
                StartPosition=FormStartPosition.CenterParent,Text=content ? "Search in files" : "Quick open" }) {
                var input = new TextBox { Dock=DockStyle.Top,Font=Theme.Font(13),ForeColor=Theme.Text,BackColor=Theme.BgPanel };
                var hits = new ListBox { Dock=DockStyle.Fill,Font=Theme.Font(11),BorderStyle=BorderStyle.None,
                    BackColor=Theme.BgDeep,ForeColor=Theme.Text,HorizontalScrollbar=true,IntegralHeight=false };
                dialog.Controls.Add(hits);
                dialog.Controls.Add(input);
                System.Threading.CancellationTokenSource request = null;
                EventHandler search = async delegate {
                    if (request!=null) request.Cancel();
                    request = new System.Threading.CancellationTokenSource();
                    var token=request.Token;
                    string term=input.Text, root=_currentProjectPath;
                    hits.Items.Clear();
                    if (content && term.Length==0) return;
                    await System.Threading.Tasks.Task.Delay(160);
                    if (token.IsCancellationRequested) return;
                    var found=await System.Threading.Tasks.Task.Run(()=>FindInProject(root,term,content,token).Take(200).ToArray());
                    if (token.IsCancellationRequested || dialog.IsDisposed) return;
                    hits.Items.AddRange(found);
                    if (found.Length>0) hits.SelectedIndex=0;
                    dialog.Text=(content ? "Search in files" : "Quick open")+"   /   "+found.Length+(found.Length==200 ? "+" : "");
                };
                dialog.Shown += search;
                input.TextChanged += search;
                hits.DoubleClick += delegate { if (hits.SelectedItem!=null) dialog.DialogResult=DialogResult.OK; };
                dialog.KeyPreview=true;
                dialog.KeyDown += (s,e) => {
                    if (e.KeyCode==Keys.Escape) dialog.Close();
                    else if (e.KeyCode==Keys.Enter && hits.SelectedItem!=null) dialog.DialogResult=DialogResult.OK;
                    else if (e.KeyCode==Keys.Down && hits.SelectedIndex+1<hits.Items.Count) hits.SelectedIndex++;
                    else if (e.KeyCode==Keys.Up && hits.SelectedIndex>0) hits.SelectedIndex--;
                    else return;
                    e.SuppressKeyPress=true;
                };
                dialog.ActiveControl=input;
                var outcome=dialog.ShowDialog(this);
                if (request!=null) request.Cancel();
                if (outcome!=DialogResult.OK) return;
                var hit=(SearchHit)hits.SelectedItem;
                OpenDocument(hit.FilePath);
                if (content && active!=null && active.FileName==hit.FilePath) {
                    int start=active.Editor.GetFirstCharIndexFromLine(hit.Line);
                    if (start>=0) { active.Editor.Select(start,0); query.Text=input.Text; NextMatch(); }
                }
            }
        }

        private void FindText()
        {
            if (active == null) return;
            query.Show();
            if (active.Editor.SelectionLength > 0) query.Text = active.Editor.SelectedText;
            query.SelectAll();
            query.Focus();
        }

        private void NextMatch()
        {
            if (active == null || query.TextLength == 0) { FindText(); return; }
            var box = active.Editor;
            int start = box.SelectionStart + box.SelectionLength;
            int match = box.Text.IndexOf(query.Text, start, StringComparison.OrdinalIgnoreCase);
            if (match < 0) match = box.Text.IndexOf(query.Text, StringComparison.OrdinalIgnoreCase);
            if (match < 0) { UpdateStatus("No matches"); return; }
            box.Select(match, query.TextLength);
            box.ScrollToCaret();
            UpdateStatus("Found " + query.Text);
        }

        private void AttachCode()
        {
            if (active == null) { UpdateStatus("Open a document to add code."); return; }
            var box = active.Editor;
            string code = box.SelectionLength > 0 ? box.SelectedText : box.Text;
            if (code.Length > 12000) { UpdateStatus("Select up to 12,000 characters to add to chat."); return; }
            workspace.Panel2Collapsed = false;
            inputBox.Focus();
            if (inputBox.Text == "Ask GIDE anything...") inputBox.Clear();
            inputBox.AppendText("\r\n" + (active.FileName ?? "Untitled") + "\r\n```\r\n" +
                code.Replace("\r\n","\n").Replace("\n","\r\n") + "\r\n```\r\n");
        }
    }
}
