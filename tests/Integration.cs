using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        int checks;
        void Check(bool ok,string label)
        {
            if (!ok) throw new Exception("FAILED: "+label);
            Console.WriteLine("OK  "+label);
            checks++;
        }
        void Refused(Action work,string label)
        {
            try { work(); } catch(IOException) { Check(true,label); return; }
            Check(false,label);
        }
        void Pump(Func<bool> done,string name)
        {
            var clock = Stopwatch.StartNew();
            while (!done() && clock.ElapsedMilliseconds<10000) {
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Check(done(),name);
        }
        void GitCheck(string args,string expected)
        {
            Git(args,null);
            Pump(()=>!gitBusy,"git "+args);
            Check(gitLog.Split('\n').Skip(1).Any(l=>l.Contains(expected)),expected);
        }
        void CheckIntegration()
        {
            string root = Path.Combine(Path.GetTempPath(),"GIDE-check-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            _currentProjectPath = root;
            _history = new HistoryManager(root);
            var handle = Handle;
            try {
                var yes = new Func<string,string,bool>((title,diff)=>true);
                var read = new ToolCall { Type="READ",Path="Demo.cs" };
                var write = new ToolCall { Type="WRITE",Path=read.Path,Content="public class Demo\n{\n    int count = 42;\n}\n" };
                string path = ProjectFile(read.Path);
                Check(path==Path.Combine(root,read.Path),"relative path");
                foreach (string invalid in new[]{ "../escape", ".git/config", "C:\\outside", "file:stream", "a/../b" })
                    Refused(()=>ProjectFile(invalid),"blocked "+invalid);
                Check(AgentTool(write,(title,diff)=>false)=="Rejected" && !File.Exists(path),"reject before write");
                stopRequested=false;
                AgentTool(write,yes);
                Check(FindInProject(root,"demo",false,CancellationToken.None).Single().FilePath==path,"quick file lookup");
                Check(FindInProject(root,"COUNT",true,CancellationToken.None).Single().Line==2,"project line lookup");
                Check(!FindInProject(root,"",false,new CancellationToken(true)).Any(),"cancel project scan");
                Check(AgentTool(read,yes)==write.Content,"write and read");
                Check(AgentTool(new ToolCall {Type="LIST",Path="."},yes).Contains("Demo.cs"),"list");
                Check(AgentTool(new ToolCall {Type="RUN"},yes).Contains("disabled"),"agent command disabled");
                Check(Diff("a\nb\nc","a\nx\nc").Contains("- b\r\n+ x"),"replacement diff");
                Check(Diff("a","a")=="  a\r\n","identical diff");
                string raw = "<<<TOOL:PATCH>>>\nDemo.cs\n<<<OLD>>>\n42\n<<<NEW>>>\n43\n<<<END_PATCH>>>\n<<<END_TOOL>>>";
                var patch = ToolParser.Parse(raw).Single();
                Check(Patch("42",patch)=="43","patch parser");
                Check(Patch("a\r\nb",new ToolCall {OldText="a\nb", NewText="x\ny"})=="x\r\ny","patch preserves CRLF");
                Check(ToolParser.Parse("ordinary text").Count==0,"prose has no tool calls");
                Check(ToolParser.Parse("<<<TOOL:WRITE>>>\nX.cs\n<<<CONTENT>>>\nint x;\n<<<END_CONTENT>>>\n<<<END_TOOL>>>")
                    .Single().Content=="int x;","write parser");
                Check(ToolParser.Parse("<<<TOOL:RENAME>>>\na.cs\nb.cs\n<<<END_TOOL>>>").Single().Destination=="b.cs","rename parser");
                Check(ToolParser.StripTools("hello "+raw).Trim()=="hello","display text excludes markers");
                Check(GetProjectFileTree().Contains("Demo.cs"),"project tree included in model context");
                Check(GetSystemPrompt().Contains("<<<TOOL:PATCH>>>"),"model edit instructions");
                Refused(()=>Patch("42 42",patch),"ambiguous patch");
                Refused(()=>Patch("41",patch),"missing patch");
                Refused(()=>AgentTool(patch,(t,d)=>{File.AppendAllText(path," ");return true;}),"disk conflict");
                File.WriteAllText(path,write.Content);
                OpenDocument(path);
                var editor = active.Editor;
                editor.SelectedText="x";
                Refused(()=>AgentTool(patch,yes),"dirty tab protected");
                editor.Undo();
                Check(editor.Text==write.Content,"undo typing");
                Check(SaveDocument(active,false),"save clean snapshot");
                AgentTool(patch,yes);
                Check(active.Editor.Text.Contains("43"),"refresh after patch");
                Check(Suggestions("cou",new[]{"count count country customer"}).SequenceEqual(new[]{"count","country"}),"symbol completion");
                Check(Suggestions("pub",new string[0]).Contains("public"),"keyword completion");
                Check(CompletionPrompt("abc",1,1)=="a<INSERT>c","replace selected context");
                Check(CompletionPrompt(new string('x',10000),5000,0).Length==5808,"completion context bound");
                Check(CompletionText("```cs\nreturn 1;\n```")=="return 1;","unwrap generated completion");
                Check(TokenColor("public")!=TokenColor("// test"),"syntax classes");
                editor = active.Editor;
                var editHandle = editor.Handle;
                editor.Select(0,0);
                PaintCode(active);
                Check(!active.Dirty,"highlighting keeps saved state");
                editor.Select(0,1);
                Check(editor.SelectionColor.ToArgb()==TokenColor("public").ToArgb(),"rendered keyword");
                editor.Select(0,0);
                editor.SelectedText="a";
                PaintCode(active);
                editor.Undo();
                Check(editor.Text.StartsWith("public"),"syntax coloring preserves undo");
                Check(SaveDocument(active,false),"save after undo");
                projectPathLabel.Text="Demo";
                projectTree.Nodes[0].Text="Demo";
                position.Text="Ln 1    Col 1     UTF-8   /   Demo.cs";
                if (Environment.GetEnvironmentVariable("GIDE_PREVIEW")=="1") {
                    StartPosition = FormStartPosition.Manual;
                    Location = new Point(-16000,-16000);
                    ShowInTaskbar = false;
                    Show();
                    Application.DoEvents();
                    PaintCode(active);
                    Check(!active.Dirty,"showing form preserves saved state");
                    CloseActive();
                    InitializeModels();
                    UpdateModelSelector();
                    inputBox.Text="Ask GIDE anything...";
                    position.Text="GIDE    /    WORKSPACE";
                    UpdateStatus("Ready");
                    Application.DoEvents();
                    using (var image = new Bitmap(Width,Height)) {
                        DrawToBitmap(image,new Rectangle(0,0,Width,Height));
                        image.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"preview.png"));
                    }
                    OpenDocument(path);
                    Hide();
                }
                int step=0;
                var messages = new List<ChatMessage>{new ChatMessage{Role="user",Content="inspect"}};
                RunAgent(messages,"test",true,(history,prompt)=>{
                    if (++step==1) return "<<<TOOL:READ>>>\nDemo.cs\n<<<END_TOOL>>>";
                    Check(history.Last().Content.Contains("43"),"model receives read result");
                    return "Done";
                },yes);
                Check(step==2,"agent stops without tools");
                int single=0;
                RunAgent(messages,"test",false,(h,p)=>{single++;return "<<<TOOL:LIST>>>\n.\n<<<END_TOOL>>>";},yes);
                Check(single==1,"single response mode");
                stopRequested=true;
                RunAgent(messages,"test",true,(h,p)=>{single++;return "unexpected";},yes);
                Check(single==1,"stop prevents next call");
                stopRequested=false;
                int rounds=0;
                RunAgent(messages,"test",true,(h,p)=>{rounds++;return "<<<TOOL:LIST>>>\n.\n<<<END_TOOL>>>";},yes);
                Check(rounds==6,"agent bounded");
                AgentTool(new ToolCall{Type="RENAME",Path="Demo.cs",Destination="App.cs"},yes);
                Check(active.FileName==ProjectFile("App.cs") && !File.Exists(path),"rename refresh");
                AgentTool(new ToolCall{Type="DELETE",Path="App.cs"},yes);
                Check(active==null && !File.Exists(ProjectFile("App.cs")),"delete refresh");
                Check(startPage.Parent==surface && documents.Count==0,"empty workspace after delete");
                File.WriteAllBytes(path,new byte[262145]);
                Refused(()=>AgentTool(read,yes),"agent file limit");
                File.WriteAllText(path,"a\0b");
                Refused(()=>AgentTool(read,yes),"agent binary protection");
                StartShell();
                shell.StandardInput.WriteLine("$n=40");
                shell.StandardInput.WriteLine("Write-Output ($n+2)");
                Pump(()=>terminalLog.Split('\n').Contains("42"),"persistent PowerShell");
                StopShell();
                Check(shell==null,"terminal cleanup");
                if (Environment.GetEnvironmentVariable("GIDE_FULL")=="1") {
                    console.Failed=reason=>Console.WriteLine(reason);
                    console.Start(root,"Write-Host GIDE_READY; $c=[Console]::ReadKey($true); [IO.File]::WriteAllText((Join-Path $pwd 'key.txt'),[string]$c.KeyChar); Start-Sleep -Seconds 5");
                    Pump(()=>console.Attached,"attached Windows console");
                    string key=Path.Combine(root,"key.txt");
                    var web=console.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().Single();
                    var readScreen=web.ExecuteScriptAsync("t.buffer.active.length");
                    Pump(()=>{
                        if (!readScreen.IsCompleted) return false;
                        if (readScreen.Result.Contains("GIDE_READY")) return true;
                        readScreen=web.ExecuteScriptAsync("Array.from({length:t.buffer.active.length},(_,i)=>t.buffer.active.getLine(i).translateToString(true)).join(' ')");
                        return false;
                    },"terminal renders PowerShell output");
                    Finish(web.ExecuteScriptAsync("t.input('z',true)"),"xterm sends key to host");
                    Pump(()=>File.Exists(key),"raw keyboard input");
                    Check(File.ReadAllText(key)=="z","console reads without Enter");
                    console.Stop();
                    Check(!console.Attached,"interactive terminal shutdown");
                }
                GitCheck("init -q","Done");
                File.WriteAllText(path,"sample");
                GitCheck("status -sb","?? Demo.cs");
                GitCheck("add -A -- . :(exclude).gide_history.json","Done");
                GitCheck("diff --cached","+sample");
                Check(!gitLog.Contains(".gide_history.json"),"stage excludes local chat history");
                File.AppendAllText(path," changed");
                GitCheck("diff","+sample changed");
            } finally {
                StopShell();
                if (Directory.Exists(root)) {
                    foreach (var f in Directory.GetFiles(root,"*",SearchOption.AllDirectories))
                        File.SetAttributes(f,FileAttributes.Normal);
                    Directory.Delete(root,true);
                }
            }
        }
    }
}
