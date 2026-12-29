using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Threading.Tasks;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        Protocol debugger;
        readonly Dictionary<string,SortedSet<int>> breakpoints = new Dictionary<string,SortedSet<int>>(StringComparer.OrdinalIgnoreCase);
        int stoppedThread,frame,stopVersion;
        string stoppedFile;
        int stoppedLine;
        TextBox debugText;
        string debugTranscript="";
        TextBox watch;
        Panel debugPanel;

        void AddDebugMenu(MenuStrip menu)
        {
            var run=new ToolStripMenuItem("Debug");
            menu.Items.Add(run);
            AddCommand(run,"Launch / Continue",Keys.F5,Launch);
            AddCommand(run,"Toggle breakpoint",Keys.F9,ToggleBreakpoint);
            AddCommand(run,"Step over",Keys.F10,()=>Guard(()=>Step("next")));
            AddCommand(run,"Step into",Keys.F11,()=>Guard(()=>Step("stepIn")));
            AddCommand(run,"Step out",Keys.Shift|Keys.F11,()=>Guard(()=>Step("stepOut")));
            AddCommand(run,"Pause",Keys.Control|Keys.Alt|Keys.P,()=>Guard(Pause));
            AddCommand(run,"Show debug output",Keys.None,ShowDebug);
            AddCommand(run,"Stop",Keys.Shift|Keys.F5,()=>Guard(Disconnect));
            debugPanel=new Panel {Dock=DockStyle.Fill,Visible=false,BackColor=Theme.BgMid};
            debugText=new TextBox {Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,
                WordWrap=false,BackColor=Theme.BgMid,ForeColor=Theme.Text,BorderStyle=BorderStyle.None,Font=Theme.FontMono(10)};
            watch=new TextBox { Dock=DockStyle.Bottom,BackColor=Theme.BgInput,ForeColor=Theme.Text,Font=Theme.FontMono(10) };
            watch.KeyDown+=(s,e)=>{
                if (e.KeyCode!=Keys.Enter || frame<0 || debugger==null || stoppedThread==0) return;
                e.SuppressKeyPress=true;
                string expr=watch.Text;
                Guard(async delegate {
                    var value=await debugger.Request("evaluate",new {expression=expr,frameId=frame,context="watch"}) as Json;
                    DebugLog(expr+" = "+value.Str("result"));
                });
            };
            debugPanel.Controls.Add(debugText);
            debugPanel.Controls.Add(watch);
            var actions=new Panel {Dock=DockStyle.Top,Height=32,BackColor=Theme.BgPanel};
            actions.Controls.Add(ActionButton("Stop",()=>Guard(Disconnect)));
            actions.Controls.Add(ActionButton("Out",()=>Guard(()=>Step("stepOut"))));
            actions.Controls.Add(ActionButton("Into",()=>Guard(()=>Step("stepIn"))));
            actions.Controls.Add(ActionButton("Over",()=>Guard(()=>Step("next"))));
            actions.Controls.Add(ActionButton("Pause",()=>Guard(Pause)));
            actions.Controls.Add(ActionButton("Run",Launch));
            actions.Resize+=delegate { foreach (Control b in actions.Controls) b.Width=Math.Min(80,actions.Width/6); };
            debugPanel.Controls.Add(actions);
            drawer.Controls.Add(debugPanel);
            drawer.Controls.SetChildIndex(debugPanel,0);
        }

        void ShowDebug()
        {
            drawer.Show();
            output.Hide(); console.Hide(); gitActions.Hide(); command.Hide();
            debugPanel.Show();
            var ready=debugText.Handle;
            debugText.Text=debugTranscript;
        }
        void DebugLog(string line)
        {
            if (debugTranscript.Length>100000) debugTranscript=debugTranscript.Substring(debugTranscript.Length-80000);
            debugTranscript+=line+Environment.NewLine;
            debugText.Text=debugTranscript;
            debugText.Select(debugText.TextLength,0);
            debugText.ScrollToCaret();
        }
        bool HasBreakpoint(string path,int line)
        {
            return path!=null && breakpoints.ContainsKey(path) && breakpoints[path].Contains(line);
        }
        void ToggleBreakpoint()
        {
            if (active==null || active.FileName==null) return;
            string file=active.FileName;
            int line=active.Editor.GetLineFromCharIndex(active.Editor.SelectionStart)+1;
            if (!breakpoints.ContainsKey(file)) breakpoints[file]=new SortedSet<int>();
            if (!breakpoints[file].Remove(line)) breakpoints[file].Add(line);
            active.Page.Invalidate(true);
            if (debugger!=null) Guard(()=>SetBreakpoints(debugger,file));
        }
        async Task SetBreakpoints(Protocol client,string path)
        {
            var body=await client.Request("setBreakpoints",new {source=new {path},breakpoints=breakpoints[path].Select(line=>new {line}).ToArray()}) as Json;
            foreach (var b in body.Items("breakpoints").OfType<Json>())
                if (!Convert.ToBoolean(b.Value("verified"))) DebugLog("Pending breakpoint: "+path+" "+b.Str("message"));
        }
        void Launch()
        {
            if (debugger!=null && debugger.Running) { Guard(()=>Step("continue")); return; }
            using (var dialog=new OpenFileDialog {InitialDirectory=_currentProjectPath,RestoreDirectory=true,
                Title="Launch a built .NET program with matching PDBs",Filter=".NET program|*.dll;*.exe|All files|*.*"}) {
                if (dialog.ShowDialog(this)!=DialogResult.OK) return;
                string path=dialog.FileName;
                Guard(()=>StartDebug(path));
            }
        }
        async Task StartDebug(string program)
        {
            StopDebug();
            ShowDebug();
            debugTranscript="";
            debugText.Clear();
            DebugLog("Launching "+program);
            var client=debugger=new Protocol(ToolFile("GIDE_DAP",@"netcoredbg\netcoredbg.exe"),
                Environment.GetEnvironmentVariable("GIDE_DAP_ARGS")??"--interpreter=vscode",_currentProjectPath,true);
            var initialized=new TaskCompletionSource<bool>();
            client.Trace=line=>Post(delegate { if (client==debugger) DebugLog(line); });
            client.Event=(name,body)=>Post(delegate {
                if (client!=debugger) return;
                if (name=="initialized") initialized.TrySetResult(true);
                if (name=="output") DebugLog(body.Str("output").TrimEnd());
                if (name=="stopped") Guard(()=>OnStopped(client,body));
                if (name=="exited") DebugLog("Exit code "+body.Num("exitCode"));
                if (name=="terminated") { DebugLog("Debugging finished"); StopDebug(false); }
            });
            try {
                await client.Request("initialize",new {clientID="gide",adapterID="coreclr",pathFormat="path",
                    linesStartAt1=true,columnsStartAt1=true,supportsVariableType=true,supportsRunInTerminalRequest=false});
                var launched=client.Request("launch",new {program,cwd=_currentProjectPath,args=new string[0],
                    stopAtEntry=!breakpoints.Values.Any(set=>set.Count>0),console="internalConsole"});
                var first=await Task.WhenAny(initialized.Task,launched,Task.Delay(10000));
                if (first==launched) await launched;
                if (await Task.WhenAny(initialized.Task,Task.Delay(10000))!=initialized.Task)
                    throw new IOException("Debug adapter did not initialize.");
                foreach (string path in breakpoints.Keys.ToArray()) await SetBreakpoints(client,path);
                await client.Request("configurationDone",new {});
                await launched;
            } catch { if (client==debugger) StopDebug(); throw; }
        }
        async Task OnStopped(Protocol client,Json body)
        {
            int current=++stopVersion;
            stoppedThread=body.Num("threadId");
            int threadId=stoppedThread;
            var stack=await client.Request("stackTrace",new {threadId,startFrame=0,levels=12}) as Json;
            if (debugger!=client || current!=stopVersion) return;
            var frames=stack.Items("stackFrames").OfType<Json>().ToArray();
            if (frames.Length==0) return;
            var top=frames[0];
            frame=top.Num("id");
            stoppedFile=top.Map("source").Str("path");
            stoppedLine=top.Num("line");
            if (File.Exists(stoppedFile)) GoToSource(stoppedFile,stoppedLine-1,0);
            if (active!=null) active.Page.Invalidate(true);
            ShowDebug();
            DebugLog(body.Str("reason")+"  /  "+String.Join(" ← ",frames.Select(f=>f.Str("name")+":"+f.Num("line"))));
            var scopes=await client.Request("scopes",new {frameId=frame}) as Json;
            if (current!=stopVersion) return;
            foreach (var scope in scopes.Items("scopes").OfType<Json>()) {
                if (Convert.ToBoolean(scope.Value("expensive"))) continue;
                var values=await client.Request("variables",new {variablesReference=scope.Num("variablesReference")}) as Json;
                if (client!=debugger || current!=stopVersion) return;
                foreach (var v in values.Items("variables").OfType<Json>().Take(40)) DebugLog("  "+v.Str("name")+" = "+v.Str("value"));
            }
            DebugLog("Enter an expression below to inspect it.");
        }
        void ClearStop()
        {
            stopVersion++;
            stoppedThread=0; frame=-1; stoppedFile=null; stoppedLine=0;
            if (active!=null && !active.Page.IsDisposed) active.Page.Invalidate(true);
        }
        async Task Step(string commandName)
        {
            if (debugger==null || stoppedThread==0) return;
            int id=stoppedThread;
            ClearStop();
            await debugger.Request(commandName,new {threadId=id});
        }
        async Task Pause()
        {
            if (debugger==null || stoppedThread!=0) return;
            var result=await debugger.Request("threads",new {}) as Json;
            var first=result.Items("threads").OfType<Json>().FirstOrDefault();
            if (first!=null && debugger!=null) await debugger.Request("pause",new {threadId=first.Num("id")});
        }
        async Task Disconnect()
        {
            var client=debugger;
            if (client==null) return;
            try { await client.Request("disconnect",new {terminateDebuggee=true}); }
            finally { if (debugger==client) StopDebug(false); }
        }
        void StopDebug(bool disconnect=true)
        {
            ClearStop();
            var old=debugger;
            debugger=null;
            if (old!=null) {
                if (disconnect && old.Running) {
                    try { old.Request("disconnect",new {terminateDebuggee=true}).Wait(1200); }
                    catch (AggregateException) {}
                }
                old.Dispose();
            }
        }
    }
}
