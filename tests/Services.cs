using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        void Finish(Task task,string name,int seconds=55)
        {
            var clock=Stopwatch.StartNew();
            while (!task.IsCompleted && clock.Elapsed.TotalSeconds<seconds) {
                Application.DoEvents(); Thread.Sleep(10);
            }
            if (!task.IsCompleted) throw new TimeoutException(name);
            task.GetAwaiter().GetResult();
            Check(true,name);
        }

        void CheckWire()
        {
            byte[] a=Protocol.Frame("λ👋"), b=Protocol.Frame("{}");
            using (var stream=new MemoryStream(a.Concat(b).ToArray())) {
                Check(Protocol.Read(stream)=="λ👋","protocol UTF-8 byte length");
                Check(Protocol.Read(stream)=="{}","consecutive protocol frames");
            }
            Refused(()=>Protocol.Read(new MemoryStream(a.Take(a.Length-1).ToArray())),"truncated frame");
            try { Protocol.Read(new MemoryStream(Encoding.ASCII.GetBytes("Content-Length: 2147483647\r\n\r\n"))); throw new Exception("accepted oversized frame"); }
            catch (InvalidDataException) { Check(true,"frame length bound"); }
            Check(Description(new object[]{"alpha",new Json{{"value","beta"}}})=="alpha\r\nbeta","hover render");
            Check(Pty.Size(80,24)==(80|(24<<16)),"terminal dimensions");
            Check(Pty.Size(-1,500)==(2|(300<<16)),"terminal resize limits");
        }

        void CheckServices()
        {
            string root=Path.Combine(Path.GetTempPath(),"GIDE-services-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            _currentProjectPath=root;
            string source=Path.Combine(root,"Program.cs");
            try {
                string sdk=Environment.GetEnvironmentVariable("GIDE_TEST_TFM")??"net11.0";
                File.WriteAllText(Path.Combine(root,"Demo.csproj"),"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>"+sdk+"</TargetFramework><OutputType>Exe</OutputType><DebugType>portable</DebugType><NuGetAudit>false</NuGetAudit></PropertyGroup></Project>");
                string code="using System;\nclass Demo\n{\n    static int Increment(int x) { return x+1; }\n    static void Main()\n    {\n        int number = 41;\n        int result = Increment(number);\n        Console.WriteLine(result);\n    }\n}\n";
                File.WriteAllText(source,code);
                var info=Redirect(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe"),"build --nologo -c Debug");
                info.EnvironmentVariables["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
                using (var p=Process.Start(info)) {
                    var log=p.StandardOutput.ReadToEndAsync();
                    var err=p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(60000)) { p.Kill(); throw new TimeoutException("fixture build"); }
                    if (p.ExitCode!=0) throw new Exception(log.Result+err.Result);
                }
                Check(true,"built .NET fixture");
                OpenDocument(source);
                Finish(StartLanguage(),"language initialize and didOpen");
                var box=active.Editor;
                box.Select(code.IndexOf("Increment(number)",StringComparison.Ordinal)+2,0);
                var hover=LanguageQuery("hover");
                Finish(hover,"language hover");
                string rendered=Description((hover.Result as Json).Value("contents"));
                Check(rendered.Contains("Increment"),"resolved function signature: "+rendered);
                Finish(Navigate("definition"),"definition request");
                Check(box.GetLineFromCharIndex(box.SelectionStart)==3,"navigated to declaration");
                int write=code.IndexOf("WriteLine",StringComparison.Ordinal);
                box.Select(write,0);
                var complete=LanguageQuery("completion");
                Finish(complete,"language completion");
                var items=complete.Result as object[] ?? (complete.Result as Json).Items("items");
                Check(items.OfType<Json>().Any(x=>x.Str("label").Contains("WriteLine")),"server member suggestions");
                box.Select(write,9);
                box.SelectedText="BadMethod";
                SyncDocument(active);
                Pump(()=>problems.Values.SelectMany(x=>x).Any(m=>m.Contains("BadMethod")),"live compiler diagnostic");
                box.Undo();
                SyncDocument(active);
                Check(box.Text==code,"restore valid code");
                StopLanguage();
                GoToSource(source,7,0);
                ToggleBreakpoint();
                Check(HasBreakpoint(source,8),"source breakpoint");
                Finish(StartDebug(Path.Combine(root,"bin","Debug",sdk,"Demo.dll")),"DAP initialize / launch / configuration");
                Pump(()=>stoppedLine==8 && debugText.Text.Contains("number = 41"),"stopped at line 8 with expected locals");
                var evaluate=debugger.Request("evaluate",new {frameId=frame,context="watch",expression="number"});
                Finish(evaluate,"watch expression");
                Check((evaluate.Result as Json).Str("result")=="41","debugger evaluation");
                Finish(Step("next"),"debug step over");
                Pump(()=>stoppedLine==9 && debugText.Text.Contains("result = 42"),"step updated locals");
                Finish(Step("continue"),"debug continue");
                Pump(()=>debugger==null,"debuggee terminated");
                Check(debugText.Text.Contains("42"),"debug output");
                Finish(StartDebug(Path.Combine(root,"bin","Debug",sdk,"Demo.dll")),"restart debugger");
                Pump(()=>stoppedLine==8 && debugText.Text.Contains("number = 41"),"retained breakpoint");
                Finish(Step("stepIn"),"step inside method");
                Pump(()=>stoppedLine==4 && debugText.Text.Contains("x = 41"),"entered Increment with argument");
                Finish(Step("stepOut"),"step out of method");
                Pump(()=>stoppedLine==8 && debugText.Text.Contains("step  /  Demo.Main():8"),"returned to caller before assignment");
                Check(active.Editor.GetLineFromCharIndex(active.Editor.SelectionStart)==7,"debugger moved editor to caller");
                ToggleBreakpoint();
                Check(!HasBreakpoint(source,8),"remove active breakpoint");
                Finish(Disconnect(),"stop debugger explicitly");
                Check(debugger==null && stoppedThread==0,"debug session reset");
                active.Dirty=false;
                CloseActive();
            } catch {
                Console.WriteLine("transcript "+debugTranscript+" view: "+debugText.Text+" "+statusLabel.Text);
                throw;
            } finally {
                StopLanguage();
                if (debugger!=null) {
                    try { Finish(Disconnect(),"cleanup disconnect",5); } catch(Exception e) { Console.WriteLine(e.Message); }
                }
                StopDebug();
                for (int i=0;i<20;i++) {
                    try { Directory.Delete(root,true); break; }
                    catch(IOException) { if (i==19) throw; Thread.Sleep(100); }
                    catch(UnauthorizedAccessException) { if (i==19) throw; Thread.Sleep(100); }
                }
            }
        }
    }
}
