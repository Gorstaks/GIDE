using System;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Collections.Generic;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        const string Words = "abstract async await bool break case catch class const continue def default delegate do double else enum export extends false finally float for foreach from function if implements import in int interface internal let long namespace new null object override partial private protected public readonly return static string struct switch this throw true try using var virtual void while yield self None True False elif lambda with pass raise and or not type package func go defer match fn pub mut impl record";
        static readonly HashSet<string> Keywords = new HashSet<string>(Words.Split(' '));
        static readonly Regex Tokens = new Regex(@"//[^\n]*|#[^\n]*|/\*[\s\S]*?\*/|""(?:\\.|[^""\\\n])*""|'(?:\\.|[^'\\\n])*'|\b\w+\b",RegexOptions.Compiled);
        static readonly Regex Names = new Regex(@"\b[A-Za-z_]\w*",RegexOptions.Compiled);

        [DllImport("user32.dll", EntryPoint="SendMessageW")]
        static extern IntPtr RichMessage(IntPtr handle,int message,IntPtr w,ref IntPtr l);

        // ITextDocument exposes Undo(tomSuspend/tomResume) to exclude formatting from text undo.
        [ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface TextDocument
        {
            void GetName(); void GetSelection(); void GetStoryCount(); void GetStoryRanges();
            void GetSaved(); void SetSaved(); void GetDefaultTabStop(); void SetDefaultTabStop();
            void New(); void Open(); void Save(); void Freeze(); void Unfreeze();
            void BeginEditCollection(); void EndEditCollection();
            void Undo(int count,out int result);
        }

        static Color TokenColor(string word)
        {
            if (word[0]=='/' || word[0]=='#') return Color.FromArgb(119,163,138);
            if (word[0]=='"' || word[0]=='\'') return Color.FromArgb(239,190,135);
            if (Char.IsDigit(word[0])) return Color.FromArgb(190,166,255);
            if (Keywords.Contains(word)) return Color.FromArgb(139,181,255);
            if (Char.IsUpper(word[0])) return Color.FromArgb(117,215,203);
            return Color.FromArgb(220,227,240);
        }

        static void PaintCode(Document doc)
        {
            doc.Formatting = true;
            try { PaintTokens(doc.Editor); }
            finally { doc.Formatting = false; }
        }

        static void PaintTokens(RichTextBox box)
        {
            if (!box.IsHandleCreated || box.TextLength == 0 || box.SelectionLength != 0) return;
            int first = box.GetFirstCharIndexFromLine(box.GetLineFromCharIndex(box.GetCharIndexFromPosition(Point.Empty)));
            int end = box.GetCharIndexFromPosition(new Point(box.Width-1,box.Height-1)) + 1;
            if (first < 0 || end <= first) return;
            string part = box.Text.Substring(first,Math.Min(12000,Math.Min(end,box.TextLength)-first));
            int caret = box.SelectionStart;
            IntPtr ole = IntPtr.Zero, scroll = IntPtr.Zero, zero = IntPtr.Zero;
            RichMessage(box.Handle,0x43c,zero,ref ole);
            if (ole == zero) return;
            try {
                var tom = Marshal.GetObjectForIUnknown(ole) as TextDocument;
                if (tom == null) return;
                int ignored;
                tom.Undo(-9999995,out ignored);
                RichMessage(box.Handle,0x4dd,zero,ref scroll);
                RichMessage(box.Handle,11,zero,ref zero);
                try {
                    box.Select(first,part.Length);
                    box.SelectionColor = box.ForeColor;
                    foreach (Match m in Tokens.Matches(part)) {
                        Color color = TokenColor(m.Value);
                        if (color == box.ForeColor) continue;
                        box.Select(first+m.Index,m.Length);
                        box.SelectionColor = color;
                    }
                } finally {
                    box.Select(caret,0);
                    box.SelectionColor = box.ForeColor;
                    RichMessage(box.Handle,0x4de,zero,ref scroll);
                    RichMessage(box.Handle,11,new IntPtr(1),ref zero);
                    tom.Undo(-9999994,out ignored);
                    box.Invalidate();
                }
            } finally { Marshal.Release(ole); }
        }

        static string[] Suggestions(string prefix,IEnumerable<string> sources)
        {
            return sources.SelectMany(s => Names.Matches(s).Cast<Match>().Select(m => m.Value))
                .Concat(Keywords).Where(w => w.Length>prefix.Length && w.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                .Distinct().OrderBy(w => w.StartsWith(prefix,StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(w => w.Length).ThenBy(w => w).Take(12).ToArray();
        }

        void Complete(RichTextBox box)
        {
            int end = box.SelectionStart;
            string text = box.Text;
            int start = end;
            while (start>0 && (Char.IsLetterOrDigit(text[start-1]) || text[start-1]=='_')) start--;
            string prefix = text.Substring(start,end-start);
            var menu = new ContextMenuStrip { BackColor=Theme.BgMid, ForeColor=Theme.Text, ShowImageMargin=false };
            foreach (string suggestion in Suggestions(prefix,documents.Select(d => d.Editor.Text).Take(12)
                .Select(s => s.Substring(0,Math.Min(100000,s.Length))))) {
                string value = suggestion;
                menu.Items.Add(value,null,delegate {
                    box.Focus();
                    box.Select(start,end-start);
                    box.SelectedText = value;
                });
            }
            if (menu.Items.Count == 0) { menu.Dispose(); UpdateStatus("No suggestions"); return; }
            var pt = box.GetPositionFromCharIndex(end);
            menu.Closed += delegate { Post(() => menu.Dispose()); };
            menu.Show(box,pt.X,pt.Y+box.Font.Height);
            menu.Items[0].Select();
        }

        static string CompletionPrompt(string text,int caret,int selection)
        {
            int start = Math.Max(0,caret-4000);
            int end = caret+selection;
            return text.Substring(start,caret-start)+"<INSERT>"+text.Substring(end,Math.Min(1800,text.Length-end));
        }

        static string CompletionText(string value)
        {
            var fenced = Regex.Match(value,@"```[^\n]*\n([\s\S]*?)\r?\n```");
            if (fenced.Success) value = fenced.Groups[1].Value;
            if (value.Contains("<<<TOOL:") || value.Contains("<INSERT>") || value.StartsWith("[Local Engine Error]"))
                throw new InvalidOperationException("The model did not return an insertion.");
            return value;
        }

        async void SuggestCode()
        {
            if (active == null || _isProcessing || _isDownloading || modelSelector.SelectedIndex < 0) return;
            var doc = active;
            var box = doc.Editor;
            string text = box.Text;
            int start = box.SelectionStart, length = box.SelectionLength;
            string prompt = CompletionPrompt(text,start,length);
            var model = _availableModels[modelSelector.SelectedIndex];
            if (!System.IO.File.Exists(ModelManager.GetModelPath(model.Id))) {
                UpdateStatus("Download the selected model before using AI completion.");
                return;
            }
            stopRequested = false;
            _isProcessing = stopButton.Enabled = true;
            modelSelector.Enabled = sendButton.Enabled = false;
            UpdateStatus("Generating code for " + doc.Tab.Text);
            try {
                string result = await System.Threading.Tasks.Task.Run(delegate {
                    _client.SetModel(ModelManager.GetModelInfo(model.Id));
                    if (!_client.InitializeLocalEngine()) throw new InvalidOperationException(_client.GetLastError());
                    return _client.Generate(new List<ChatMessage> { new ChatMessage { Role="user",Content=prompt } },
                        "Complete the code at <INSERT>. Return only the missing code, no surrounding code, prose or tool calls.");
                });
                if (stopRequested || IsDisposed) return;
                if (box.IsDisposed || box.Text != text) { UpdateStatus("Completion discarded because the document changed."); return; }
                string replacement = CompletionText(result ?? "");
                if (String.IsNullOrWhiteSpace(replacement)) { UpdateStatus("No completion returned."); return; }
                if (Review("Insert in "+doc.Tab.Text+"   /   Unsaved",Diff(text.Substring(start,length),replacement))) {
                    ActivateDocument(doc);
                    box.Select(start,length);
                    box.SelectedText = replacement;
                }
                UpdateStatus("Ready");
            } catch (Exception ex) { if (!IsDisposed) UpdateStatus(ex.Message); }
            finally {
                _isProcessing = false;
                if (!IsDisposed) {
                    stopButton.Enabled = false;
                    modelSelector.Enabled = sendButton.Enabled = true;
                    if (stopRequested) UpdateStatus("Stopped");
                }
            }
        }

        void BindCodeEditor(Document doc)
        {
            var box = doc.Editor;
            var timer = new Timer { Interval=220 };
            bool painting = false;
            EventHandler schedule = delegate { if (!painting) { timer.Stop(); timer.Start(); } };
            timer.Tick += delegate {
                timer.Stop();
                if (!box.Visible || active == null || active.Editor != box) return;
                painting = true;
                try { PaintCode(doc); }
                catch (COMException) { UpdateStatus("Syntax colors unavailable"); }
                finally { painting = false; }
            };
            box.TextChanged += schedule;
            box.VScroll += schedule;
            box.Resize += schedule;
            box.GotFocus += schedule;
            box.Disposed += delegate { timer.Dispose(); };
            box.KeyDown += (s,e) => {
                if (e.Control && e.KeyCode == Keys.Space) {
                    e.SuppressKeyPress = true;
                    RequestCompletion();
                } else if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None) {
                    int start = box.GetFirstCharIndexOfCurrentLine();
                    if (start<0 || start>box.SelectionStart) return;
                    string line = box.Text.Substring(start,box.SelectionStart-start);
                    string indent = Regex.Match(line,@"^[ \t]*").Value;
                    if (line.TrimEnd().EndsWith("{") || line.TrimEnd().EndsWith(":")) indent += "    ";
                    box.SelectedText = "\n"+indent;
                    e.SuppressKeyPress = true;
                }
            };
        }
    }
}
