using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        static object Call(object owner,string name,params object[] args)
        {
            var type=owner as Type ?? owner.GetType();
            return type.GetMethod(name,BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance).Invoke(owner is Type ? null : owner,args);
        }
        void CheckBackend()
        {
            Check(Config.LoadApiKey()==null,"local-only API configuration");
            using (var b=(RoundedButton)ActionButton("Action",delegate{})) {
                var args=new MouseEventArgs(MouseButtons.Left,1,1,1,0);
                Call(b,"OnMouseEnter",EventArgs.Empty);
                Call(b,"OnMouseDown",args);
                using (var bitmap=new System.Drawing.Bitmap(b.Width,b.Height)) b.DrawToBitmap(bitmap,b.ClientRectangle);
                Call(b,"OnMouseUp",args);
                Call(b,"OnMouseLeave",EventArgs.Empty);
                Check(b.Radius==8 && b.HoverColor==Theme.BgPanelHi && b.PressColor==Theme.AccentLo,"animated button style");
                b.BorderColor=Theme.Border;
                b.BorderWidth=1;
                Check(b.BorderColor==Theme.Border && b.BorderWidth==1,"button outline");
            }
            using (var pane=new RoundedPanel {Radius=12,BorderColor=Theme.Border,BorderWidth=1}) {
                Check(pane.Radius==12 && pane.BorderColor==Theme.Border && pane.BorderWidth==1,"panel outline");
            }
            var colors=new GideMenuColors();
            Check(colors.MenuItemSelected==Theme.BgPanelHi && colors.ToolStripDropDownBackground==Theme.BgPanel,"menu contrast");
            Check(Installer.EnsureBackendInstalled() && Installer.EnsureBackendRunning(),"legacy service compatibility");
            InitializeModels();
            UpdateModelSelector();
            Check(modelSelector.Items.Count==4 && modelSelector.SelectedIndex>=0,"startup model options");
            foreach (var spec in new[]{"4:0:qwen3-4b","8:0:qwen3-8b","16:0:qwen3-14b","32:0:qwen3-30b-a3b","8:12:qwen3-30b-a3b","8:8:qwen3-14b"}) {
                var fields=spec.Split(':');
                var selection=HardwareDetector.RecommendModel(new HardwareDetector.HardwareInfo {
                    TotalRAM=UInt64.Parse(fields[0])<<30, GpuVram=UInt64.Parse(fields[1])<<30 });
                Check(selection.ModelId==fields[2],"recommendation "+spec);
                Check(ModelManager.GetModelInfo(selection.ModelId).ModelId==fields[2],"catalog "+selection.ModelId);
                Check(Path.GetFileName(ModelManager.GetModelPath(selection.ModelId))==fields[2]+".gguf","model path");
            }
            var gpu=new HardwareDetector.GPUInfo { VendorId=0x10de,DedicatedVRAM=2UL<<30 };
            Check(gpu.IsNvidia && gpu.IsDiscrete && !gpu.IsAMD && !gpu.IsIntel,"graphics classification");
            using (var settings=new GIDESettingsForm()) {
                var listed=settings.ListedModels.ToList();
                Check(listed.Count>=4,"model manager lists available models");
                foreach (var m in listed)
                    Check(_availableModels.Any(x=>x.Id==m.Id && x.DownloadUrl==m.DownloadUrl),"shared model catalog "+m.Id);
                Check(listed.Select(m=>m.Id).SequenceEqual(_availableModels.Select(m=>m.Id).Where(id=>listed.Any(l=>l.Id==id))),"model manager keeps catalog order");
                Call(settings,"RefreshButton_Click",settings,EventArgs.Empty);
                Check(settings.ListedModels.Count()==listed.Count,"refresh rebuilds the list");
                Call(settings,"SetProgress",150);
                Check(settings.ProgressValue==100,"bounded model progress");
                Call(settings,"SetStatus","test ready");
                Check(settings.StatusText=="test ready","model status");
                Call(settings,"OnSelectionChanged",settings,EventArgs.Empty);
                var closing=new FormClosingEventArgs(CloseReason.UserClosing,false);
                Call(settings,"OnFormClosing",closing);
                Check(!closing.Cancel,"idle settings close");
            }
            var engine=new LocalModelEngine();
            Check(!engine.IsReady,"uninitialized engine");
            Check(engine.Generate(new List<ChatMessage>(),"").Contains("Not initialized"),"engine rejects cold requests");
            Check((int)Call(engine,"FindFreePort")>0,"local server port selection");
            engine.Shutdown();
            var user=new ChatMessage {Role="user",Content="question"};
            var array=(object[])Call(engine,"BuildMessagesArray",new List<ChatMessage>{user},"rules");
            Check(array.Length==2 && ((Dictionary<string,object>)array[0]).Str("role")=="system","prompt serialization");
            foreach (string payload in new[]{"{\"choices\":[{\"message\":{\"content\":\"<think>draft</think>answer\"}}]}",
                "{\"choices\":[{\"text\":\"answer\"}]}","{\"content\":\"answer\"}"})
                Check((string)Call(engine,"ParseResponse",payload)=="answer","model response "+payload);
            var client=new GIDEClient();
            client.SetModel(ModelManager.GetModelInfo("qwen3-4b"));
            Check(client.CurrentModel=="qwen3-4b","model selection updates client status");
            client.DetectHardwareAndSelectModel();
            Check(String.IsNullOrEmpty(client.GetStatusMessage()) && String.IsNullOrEmpty(client.GetLastError()),"idle client");
            client.Shutdown();
            Check((string)Call(typeof(Program),"ExtractXmlValue","<TargetFramework>net8.0</TargetFramework>","TargetFramework")=="net8.0","framework detection");
            Check((string)Call(typeof(Program),"ExtractJsonValue","{\"dependencies\":{\"react\":\"18\"}}","dependencies","react")=="18","dependency detection");
            Check((string)Call(typeof(Program),"ExtractTomlValue","name = \"demo\"","name")=="demo","TOML metadata");
            string root=Path.Combine(Path.GetTempPath(),"GIDE-backend-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try {
                var location=typeof(Program).GetField("WorkDir",BindingFlags.Static|BindingFlags.NonPublic);
                var before=location.GetValue(null);
                try {
                    location.SetValue(null,root);
                    File.WriteAllText(Path.Combine(root,"Test.csproj"),"<Project><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>");
                    File.WriteAllText(Path.Combine(root,"package.json"),"{\"dependencies\":{\"typescript\":\"5\"}}");
                    File.WriteAllText(Path.Combine(root,"Cargo.toml"),"[package]\nname = \"example\"");
                    string system=(string)Call(typeof(Program),"BuildSystemPrompt");
                    Check(system.Contains("net8.0") && system.Contains("TypeScript") && system.Contains("Cargo.toml"),"multi-language project context");
                } finally { location.SetValue(null,before); }
                string originalDirectory=Environment.CurrentDirectory;
                try {
                    ApplyTheme();
                    LoadProject(root);
                    using (var app=new GIDEMainForm()) {
                        app.ShowInTaskbar=false;
                        app.StartPosition=FormStartPosition.Manual;
                        app.Location=new System.Drawing.Point(-16000,-16000);
                        app.Show();
                        Pump(()=>app._availableModels.Any(m=>m.IsRecommended),"startup hardware selection");
                        Check(app.projectTree.Nodes[0].Tag.ToString()==root,"startup workspace");
                        app.Close();
                    }
                    Check(projectTree.Nodes[0].Nodes.Count>=3,"project load");
                    var node=projectTree.Nodes[0].Nodes.Cast<TreeNode>().First(n=>n.Text=="Test.csproj");
                    ProjectTree_NodeMouseDoubleClick(projectTree,new TreeNodeMouseClickEventArgs(node,MouseButtons.Left,2,0,0));
                    Check(active!=null && active.FileName==node.Tag.ToString(),"explorer to editor");
                    active.Editor.Select(1,7);
                    FindText();
                    Check(query.Text=="Project","find from selection");
                    Draft("Review");
                    Check(inputBox.Text.Contains("Review") && inputBox.Text.Contains("Project"),"draft includes selection");
                    inputBox.Clear();
                    SendButton_Click(this,EventArgs.Empty);
                    Check(!_isProcessing,"empty message ignored");
                    var enter=new KeyEventArgs(Keys.Enter|Keys.Shift);
                    InputBox_KeyDown(this,enter);
                    Check(!enter.SuppressKeyPress,"multiline prompt");
                    CloseActive();
                    ShowDrawer(true);
                    Pump(()=>!gitBusy,"open Git pane");
                    Check(gitMode && gitLog.Contains("git status"),"Git pane mode");
                    NewChatButton_Click(this,EventArgs.Empty);
                    Check(_history.GetMessages().Count==0,"new conversation");
                    using (var diff=ConsoleBox()) {
                        diff.Text="+ hello\n- goodbye";
                        ColorDiff(diff);
                        diff.Select(0,1);
                        Check(diff.SelectionColor.ToArgb()==Theme.AiBubble.ToArgb(),"addition color");
                    }
                    var exit=new FormClosingEventArgs(CloseReason.UserClosing,false);
                    OnFormClosing(exit);
                    Check(!exit.Cancel,"clean shutdown");
                } finally { Environment.CurrentDirectory=originalDirectory; }
                Check(RuntimeDependencyManager.ValidateLlamaServer(root).Contains("not found"),"missing server diagnostic");
                Check(!RuntimeDependencyManager.EnsureAllDependencies(root).Success,"missing runtime fails validation");
                Check(RuntimeDependencyManager.GetSanitizedPath(root).StartsWith(root),"runtime directory priority");
                Check(RuntimeDependencyManager.GetDllErrorExplanation().Contains("Visual C++"),"runtime repair instructions");
                Check(IsProtectedPath(@"C:\Windows") && !IsProtectedPath(root),"workspace location rules");
                string block="```cs\npublic class Calculator { public int Add(int a,int b) { return a+b; } }\n```";
                Check(ToolParser.TryConvertMarkdownToTools("Save `Calc.cs`:\n"+block,root).Contains("Calc.cs"),"explicit markdown path");
                Check(!String.IsNullOrEmpty(ToolParser.TryConvertMarkdownToTools(block,root)),"inferred markdown path");
                var history=new HistoryManager(root);
                history.AddUserMessage("alpha"); history.AddAssistantMessage("beta");
                var reload=new HistoryManager(root);
                Check(reload.GetMessages().Select(m=>m.Content).SequenceEqual(new[]{"alpha","beta"}),"persistent history");
                reload.Clear();
                Check(new HistoryManager(root).GetMessages().Count==0,"history reset");
                var executor=new ToolExecutor(root);
                var previousInput=Console.In;
                var previousOutput=Console.Out;
                var transcript=new StringWriter();
                try {
                    Console.SetOut(transcript);
                    Console.SetIn(new StringReader("first\nsecond\n\n\n"));
                    string lines=(string)Call(typeof(Program),"ReadMultiLineInput");
                    if (lines!="first"+Environment.NewLine+"second") throw new Exception("multiline console input");
                    Call(typeof(Program),"PrintBanner");
                    Call(typeof(Program),"HandleCommand","/model",reload,client,executor);
                    Call(typeof(Program),"HandleCommand","/help",reload,client,executor);
                    Call(typeof(Program),"HandleCommand","/clear",reload,client,executor);
                    client.PrintModelInfo();
                } finally { Console.SetOut(previousOutput); Console.SetIn(previousInput); }
                Check(transcript.ToString().Contains("qwen3-4b") && transcript.ToString().Contains("History cleared"),"console command routing");
                Check((int)Call(typeof(ToolExecutor),"FuzzyFindPatch"," alpha\n    beta\n","alpha\nbeta")>=0,"indentation tolerant patch");
                Check(ModelManager.GetAvailableModelOrDefault().StartsWith("qwen3-"),"available model lookup");
                Console.WriteLine("Visual C++ runtime detected: "+RuntimeDependencyManager.IsVCRedistInstalled());
                string file="sample.txt";
                var write=new ToolCall { Type="WRITE",Path=file,Content="first\nsecond" };
                executor.Execute(write);
                Check(executor.Execute(new ToolCall {Type="READ",Path=file}).Contains("second"),"console read/write");
                executor.Execute(new ToolCall {Type="PATCH",Path=file,OldText="first",NewText="changed"});
                Check(File.ReadAllText(Path.Combine(root,file)).Contains("changed"),"console patch");
                Check(executor.Execute(new ToolCall{Type="LIST",Path="."}).Contains(file),"console list");
                executor.Execute(new ToolCall{Type="RENAME",Path=file,Destination="new.txt"});
                Check(File.Exists(Path.Combine(root,"new.txt")),"console rename");
                executor.Execute(new ToolCall{Type="DELETE",Path="new.txt"});
                Check(!File.Exists(Path.Combine(root,"new.txt")),"console delete");
                Check(executor.Execute(new ToolCall{Type="RUN",Command="echo GIDE_TEST_OK"}).Contains("GIDE_TEST_OK"),"console command");
                foreach (string kind in new[]{"WRITE","PATCH","READ","DELETE","RENAME","RUN","INVALID"})
                    Check(executor.Execute(new ToolCall{Type=kind,Path=""}).Contains("ERROR"),"invalid "+kind);
                Check(ToolParser.HasUnwrittenCode("Example\n```cs\nclass Test\n{\n    int n;\n}\n```"),"markdown code detection");
            } finally { Directory.Delete(root,true); }
        }
    }
}
