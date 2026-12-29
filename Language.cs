using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading.Tasks;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        Protocol language;
        bool languageReady;
        string languageExtension,languageId;
        readonly Dictionary<Document,string> synced=new Dictionary<Document,string>();
        readonly Dictionary<string,string[]> problems=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
        int revision;
        Timer sync;
        static string ToolFile(string env,string relative)
        {
            string path=Environment.GetEnvironmentVariable(env);
            if (!String.IsNullOrEmpty(path)) return path;
            string local=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"tools",relative);
            return File.Exists(local) ? local : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GIDE","tools",relative);
        }

        static string UriOf(string path) { return new Uri(Path.GetFullPath(path)).AbsoluteUri; }
        static object At(string text,int offset)
        {
            string part=text.Substring(0,offset);
            return new {line=part.Count(c=>c=='\n'),character=offset-part.LastIndexOf('\n')-1};
        }
        bool Supports(Document doc)
        {
            return languageReady && language!=null && language.Running && doc!=null && doc.FileName!=null &&
                String.Equals(Path.GetExtension(doc.FileName),languageExtension,StringComparison.OrdinalIgnoreCase);
        }
        void ScheduleSync()
        {
            if (!languageReady) return;
            sync.Stop(); sync.Start();
        }
        void SyncDocument(Document doc)
        {
            if (!Supports(doc)) return;
            string uri=UriOf(doc.FileName), text=doc.Editor.Text,old;
            if (!synced.TryGetValue(doc,out old))
                language.Notify("textDocument/didOpen",new {textDocument=new {uri,languageId,version=++revision,text}});
            else if (old!=text)
                language.Notify("textDocument/didChange",new {textDocument=new {uri,version=++revision},
                    contentChanges=new[]{new {text}}});
            synced[doc]=text;
        }
        void Forget(Document doc)
        {
            if (!synced.Remove(doc)) return;
            if (Supports(doc)) {
                problems.Remove(doc.FileName);
                try { language.Notify("textDocument/didClose",new {textDocument=new {uri=UriOf(doc.FileName)}}); }
                catch(IOException) {}
            }
        }

        async Task StartLanguage()
        {
            if (active==null || active.FileName==null) throw new IOException("Open a saved source file first.");
            string ext=Path.GetExtension(active.FileName).ToLowerInvariant();
            string env="GIDE_LSP_"+ext.TrimStart('.').ToUpperInvariant();
            string exe=Environment.GetEnvironmentVariable(env);
            string args=Environment.GetEnvironmentVariable(env+"_ARGS")??"";
            var ids=new Dictionary<string,string> {
                {".cs","csharp"},{".py","python"},{".pyi","python"},
                {".js","javascript"},{".jsx","javascriptreact"},{".mjs","javascript"},{".cjs","javascript"},
                {".ts","typescript"},{".tsx","typescriptreact"},{".mts","typescript"},{".cts","typescript"}
            };
            if (String.IsNullOrEmpty(exe)) {
                if (!ids.ContainsKey(ext)) throw new IOException("Set "+env+" to a stdio language server executable.");
                if (ext==".cs") exe=ToolFile(env,"csharp-ls.exe");
                else {
                    exe=ToolFile(env,@"node_modules\node-win-x64\bin\node.exe");
                    string server=ids[ext]=="python" ? @"pyright\langserver.index.js" : @"typescript-language-server\lib\cli.mjs";
                    args="\""+Path.Combine(Path.GetDirectoryName(exe),@"..\..",server)+"\" --stdio";
                }
            }
            if (!File.Exists(exe)) throw new IOException("Run setup-tools.ps1 to install language tools.");
            StopLanguage();
            languageExtension=ext;
            languageId=Environment.GetEnvironmentVariable(env+"_ID") ?? (ids.ContainsKey(ext)?ids[ext]:ext.TrimStart('.'));
            var client=language=new Protocol(exe,args,_currentProjectPath,false);
            UpdateStatus("Starting "+Path.GetFileName(exe));
            client.Trace=line=>Post(delegate { if (language==client && !client.Running) UpdateStatus(line); });
            client.Event=(method,data)=>Post(delegate {
                if (language!=client || method!="textDocument/publishDiagnostics") return;
                Uri uri;
                if (!Uri.TryCreate(data.Str("uri"),UriKind.Absolute,out uri) || !uri.IsFile) return;
                problems[uri.LocalPath]=data.Items("diagnostics").OfType<Json>().Select(d=>
                    uri.LocalPath+" ("+(1+d.Map("range").Map("start").Num("line"))+")  "+d.Str("message")).ToArray();
                UpdateStatus(languageId+"   /   "+problems.Values.Sum(items=>items.Length)+" diagnostics   •   Ctrl+Shift+M");
            });
            string root=UriOf(_currentProjectPath);
            await client.Request("initialize",new {processId=System.Diagnostics.Process.GetCurrentProcess().Id,
                rootUri=root,rootPath=_currentProjectPath,workspaceFolders=new[]{new {uri=root,name=Path.GetFileName(_currentProjectPath)}},
                capabilities=new {textDocument=new {completion=new {completionItem=new {snippetSupport=false}},
                    hover=new {contentFormat=new[]{"plaintext","markdown"}},publishDiagnostics=new {relatedInformation=true}}}});
            if (language!=client) return;
            client.Notify("initialized",new {});
            languageReady=true;
            foreach (var doc in documents) SyncDocument(doc);
            UpdateStatus(languageId+" ready   /   F12 definition    Ctrl+Shift+I info    Ctrl+Space suggestions");
        }
        void StopLanguage()
        {
            languageReady=false;
            if (sync!=null) sync.Stop();
            if (language!=null) language.Dispose();
            language=null;
            synced.Clear(); problems.Clear();
        }
        async Task<object> LanguageQuery(string method)
        {
            if (!Supports(active)) throw new IOException("Start a language server from Code for the current file.");
            SyncDocument(active);
            var box=active.Editor;
            return await language.Request("textDocument/"+method,new {textDocument=new {uri=UriOf(active.FileName)},
                position=At(box.Text,box.SelectionStart)});
        }
        static string Description(object value)
        {
            if (value is object[]) return String.Join("\r\n",((object[])value).Select(Description));
            if (value is Json) return ((Json)value).Str("value");
            return Convert.ToString(value);
        }

        async Task Navigate(string method)
        {
            var doc=active;
            var result=await LanguageQuery(method);
            if (doc!=active) return;
            if (method=="hover") { ShowReport("Symbol",Description((result as Json).Value("contents"))); return; }
            var loc=result as Json ?? ((result as object[])??new object[0]).OfType<Json>().FirstOrDefault();
            Uri uri;
            string address=loc.Str("uri");
            if (address=="") address=loc.Str("targetUri");
            address=address.Replace("%3A",":").Replace("%3a",":");
            if (!Uri.TryCreate(address,UriKind.Absolute,out uri) || !uri.IsFile || !File.Exists(uri.LocalPath))
                throw new IOException("No local definition.");
            var start=(loc.Map("range")??loc.Map("targetSelectionRange")).Map("start");
            GoToSource(uri.LocalPath,start.Num("line"),start.Num("character"));
        }
        void GoToSource(string path,int line,int col)
        {
            OpenDocument(path);
            if (active==null || !String.Equals(active.FileName,path,StringComparison.OrdinalIgnoreCase)) return;
            var box=active.Editor;
            int index=box.GetFirstCharIndexFromLine(Math.Max(0,line));
            if (index<0) return;
            box.Select(Math.Min(box.TextLength,index+col),0);
            box.ScrollToCaret();
            box.Focus();
        }
        async void RequestCompletion()
        {
            var doc=active;
            if (doc==null) return;
            var box=doc.Editor;
            if (!Supports(doc)) { Complete(box); return; }
            int caret=box.SelectionStart;
            string original=box.Text;
            try {
                object response=await LanguageQuery("completion");
                if (active!=doc || caret!=box.SelectionStart || original!=box.Text) return;
                var items=response as object[] ?? (response as Json).Items("items");
                int begin=caret;
                while (begin>0 && (Char.IsLetterOrDigit(original[begin-1]) || original[begin-1]=='_')) begin--;
                string prefix=original.Substring(begin,caret-begin);
                var menu=new ContextMenuStrip {BackColor=Theme.BgMid,ForeColor=Theme.Text,ShowImageMargin=false};
                foreach (var suggestion in items.OfType<Json>().Where(v=>v.Str("label").StartsWith(prefix,StringComparison.OrdinalIgnoreCase)).Take(25)) {
                    string label=suggestion.Str("label");
                    string value=suggestion.Map("textEdit").Str("newText");
                    if (value=="") value=suggestion.Str("insertText");
                    if (value=="" || suggestion.Num("insertTextFormat")==2) value=label;
                    menu.Items.Add(label,null,delegate {
                        if (box.IsDisposed || box.Text!=original) return;
                        box.Select(begin,caret-begin); box.SelectedText=value;
                    });
                }
                if (menu.Items.Count==0) { menu.Dispose(); Complete(box); return; }
                var pt=box.GetPositionFromCharIndex(caret);
                menu.Closed+=delegate { Post(menu.Dispose); };
                menu.Show(box,pt.X,pt.Y+box.Font.Height);
                menu.Items[0].Select();
            } catch(Exception ex) { UpdateStatus(ex.Message); if (doc==active) Complete(box); }
        }

        void ShowReport(string title,string text)
        {
            using (var dialog=new Form { Text=title,Width=740,Height=420,StartPosition=FormStartPosition.CenterParent,
                BackColor=Theme.BgMid,ForeColor=Theme.Text,Padding=new Padding(12) }) {
                DarkFrame.Apply(dialog);
                var report=ConsoleBox();
                report.WordWrap=true;
                report.Text=String.IsNullOrWhiteSpace(text)?"No results.":text;
                dialog.Controls.Add(report);
                dialog.ShowDialog(this);
            }
        }

        async void Guard(Func<Task> work)
        {
            try { await work(); }
            catch(Exception ex) { if (!IsDisposed) UpdateStatus(ex.Message); }
        }
        void AddCodeMenu(MenuStrip menu)
        {
            var code=new ToolStripMenuItem("Code");
            menu.Items.Add(code);
            AddCommand(code,"Start language server",Keys.None,()=>Guard(StartLanguage));
            AddCommand(code,"Go to definition",Keys.F12,()=>Guard(()=>Navigate("definition")));
            AddCommand(code,"Symbol info",Keys.Control|Keys.Shift|Keys.I,()=>Guard(()=>Navigate("hover")));
            AddCommand(code,"Problems",Keys.Control|Keys.Shift|Keys.M,()=>ShowReport("Problems",
                String.Join("\r\n",problems.Values.SelectMany(v=>v))));
            AddCommand(code,"Stop language server",Keys.None,()=>{ StopLanguage(); UpdateStatus("Language server stopped"); });
            sync=new Timer {Interval=360};
            sync.Tick+=delegate {
                sync.Stop();
                try { foreach (var doc in documents) SyncDocument(doc); }
                catch(Exception ex) { StopLanguage(); UpdateStatus(ex.Message); }
            };
            Disposed+=delegate { StopLanguage(); sync.Dispose(); StopDebug(); };
        }
    }
}
