using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;
using Microsoft.Web.WebView2.WinForms;
using Microsoft.Web.WebView2.Core;

namespace GIDE
{
    internal sealed class Pty : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Startup {
            public int size;
            public IntPtr reserved, desktop, title;
            public int x,y,width,height,cols,rows,fill,flags;
            public short show, reserved2;
            public IntPtr data,input,output,error,list;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Info { public IntPtr process,thread; public int pid,tid; }
        [DllImport("kernel32",SetLastError=true)] static extern bool CreatePipe(out SafeFileHandle read,out SafeFileHandle write,IntPtr security,int size);
        [DllImport("kernel32")] static extern int CreatePseudoConsole(int size,SafeFileHandle read,SafeFileHandle write,int flags,out IntPtr handle);
        [DllImport("kernel32")] static extern int ResizePseudoConsole(IntPtr handle,int size);
        [DllImport("kernel32")] static extern void ClosePseudoConsole(IntPtr handle);
        [DllImport("kernel32",SetLastError=true)] static extern bool InitializeProcThreadAttributeList(IntPtr list,int count,int flags,ref IntPtr size);
        [DllImport("kernel32",SetLastError=true)] static extern bool UpdateProcThreadAttribute(IntPtr list,int flags,IntPtr key,IntPtr value,IntPtr size,IntPtr prev,IntPtr ret);
        [DllImport("kernel32")] static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32",SetLastError=true,CharSet=CharSet.Unicode)] static extern bool CreateProcess(string app,StringBuilder cmd,IntPtr p,IntPtr t,bool inherit,int flags,IntPtr env,string cwd,ref Startup startup,out Info info);
        [DllImport("kernel32")] static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32")] static extern int WaitForSingleObject(IntPtr h,int time);
        [DllImport("kernel32")] static extern bool TerminateProcess(IntPtr h,int code);

        IntPtr handle,process;
        FileStream input,output;
        internal Action<byte[]> Data;
        internal Action Ended;
        static void Verify(bool ok) { if (!ok) throw new System.ComponentModel.Win32Exception(); }
        internal static int Size(int cols,int rows) { return Math.Min(500,Math.Max(2,cols)) | (Math.Min(300,Math.Max(2,rows))<<16); }

        internal void Start(string folder,string initialCommand=null)
        {
            SafeFileHandle read,write,otherRead,otherWrite;
            Verify(CreatePipe(out read,out write,IntPtr.Zero,0));
            using (read) {
                input=new FileStream(write,FileAccess.Write);
                Verify(CreatePipe(out otherRead,out otherWrite,IntPtr.Zero,0));
                output=new FileStream(otherRead,FileAccess.Read);
                using (otherWrite) Marshal.ThrowExceptionForHR(CreatePseudoConsole(Size(90,24),read,otherWrite,0,out handle));
            }
            // STARTF_USESTDHANDLES with empty slots avoids inheriting a redirected test host's streams.
            var startup=new Startup {size=Marshal.SizeOf(typeof(Startup)),flags=0x100};
            IntPtr length=IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero,1,0,ref length);
            startup.list=Marshal.AllocHGlobal(length);
            bool ready=false;
            try {
                Verify(InitializeProcThreadAttributeList(startup.list,1,0,ref length));
                ready=true;
                Verify(UpdateProcThreadAttribute(startup.list,0,new IntPtr(0x20016),handle,new IntPtr(IntPtr.Size),IntPtr.Zero,IntPtr.Zero));
                string ps=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
                var cmd=new StringBuilder("\""+ps+"\" -NoLogo -NoProfile");
                if (initialCommand!=null) cmd.Append(" -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(initialCommand)));
                Info pi;
                Verify(CreateProcess(ps,cmd,IntPtr.Zero,IntPtr.Zero,false,0x80000,IntPtr.Zero,folder,ref startup,out pi));
                process=pi.process;
                CloseHandle(pi.thread);
            } finally {
                if (ready) DeleteProcThreadAttributeList(startup.list);
                Marshal.FreeHGlobal(startup.list);
            }
            new Thread(Read) {IsBackground=true}.Start();
            new Thread(Wait) {IsBackground=true}.Start();
        }
        void Read()
        {
            try {
                var bytes=new byte[16384];
                int n;
                while ((n=output.Read(bytes,0,bytes.Length))>0) {
                    var copy=new byte[n];
                    Buffer.BlockCopy(bytes,0,copy,0,n);
                    if (Data!=null) Data(copy);
                }
            } catch (IOException) {} catch (ObjectDisposedException) {}
            finally { output.Dispose(); }
        }
        void Wait()
        {
            while (true) {
                lock(this) {
                    if (process==IntPtr.Zero) return;
                    if (WaitForSingleObject(process,0)==0) break;
                }
                Thread.Sleep(100);
            }
            if (Ended!=null) Ended();
        }
        internal void Resize(int cols,int rows) { if (handle!=IntPtr.Zero) ResizePseudoConsole(handle,Size(cols,rows)); }
        internal void Send(string value)
        {
            byte[] data=Encoding.UTF8.GetBytes(value);
            lock(input) {
                try { input.Write(data,0,data.Length); input.Flush(); }
                catch(IOException) {} catch(ObjectDisposedException) {}
            }
        }
        public void Dispose()
        {
            lock(this) {
                if (process!=IntPtr.Zero) {
                    if (WaitForSingleObject(process,120)!=0) TerminateProcess(process,0);
                    WaitForSingleObject(process,1500);
                    CloseHandle(process);
                    process=IntPtr.Zero;
                }
                if (input!=null) input.Dispose();
                if (handle!=IntPtr.Zero) {
                    ClosePseudoConsole(handle);
                    handle=IntPtr.Zero;
                }
                if (output!=null) output.Dispose();
            }
        }
    }

    sealed class NativeTerminal : Panel
    {
        WebView2 web;
        Pty session;
        internal Action<string> Failed;
        internal bool Attached { get { return session!=null; } }
        int generation;
        internal NativeTerminal() { Dock=DockStyle.Fill; BackColor=Theme.BgMid; }

        internal async void Start(string folder,string initialCommand=null)
        {
            if (web!=null) { web.Focus(); return; }
            int id=++generation;
            try {
                web=new WebView2 {Dock=DockStyle.Fill,DefaultBackgroundColor=Theme.BgMid};
                Controls.Add(web);
                var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GIDE","Terminal"));
                if (id!=generation) return;
                await web.EnsureCoreWebView2Async(env);
                if (id!=generation) return;
                var core=web.CoreWebView2;
                core.Settings.AreDevToolsEnabled=false;
                core.Settings.AreBrowserAcceleratorKeysEnabled=false;
                core.Settings.AreDefaultContextMenusEnabled=false;
                core.Settings.AreHostObjectsAllowed=false;
                core.NavigationStarting+=(s,e)=>{ if (e.Uri!="about:blank" && !e.Uri.StartsWith("data:text/html")) e.Cancel=true; };
                core.NewWindowRequested+=(s,e)=>e.Handled=true;
                core.WebMessageReceived+=(s,e)=>{
                    if (id!=generation) return;
                    string msg=e.TryGetWebMessageAsString();
                    if (msg=="ready" && session==null) {
                        try {
                            var pty=session=new Pty();
                            pty.Data=data=>Dispatch(id,()=>core.PostWebMessageAsString(Convert.ToBase64String(data)));
                            pty.Ended=()=>Dispatch(id,()=>{ Stop(); });
                            pty.Start(folder,initialCommand);
                            web.Focus();
                        } catch(Exception ex) { Stop(); Failed(ex.Message); }
                    } else if (session!=null && msg.StartsWith("i")) session.Send(msg.Substring(1));
                    else if (session!=null && msg.StartsWith("r")) {
                        string[] parts=msg.Substring(1).Split(',');
                        session.Resize(Int32.Parse(parts[0]),Int32.Parse(parts[1]));
                    }
                };
                string root=AppDomain.CurrentDomain.BaseDirectory;
                core.NavigateToString("<!doctype html><meta charset=utf-8><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'\"><style>"+
                    File.ReadAllText(Path.Combine(root,"xterm.css"))+"body{margin:0;background:#0d1122}#tty{position:absolute;inset:5px}</style><div id=tty></div><script>"+
                    File.ReadAllText(Path.Combine(root,"xterm.js"))+"\n</script><script>"+File.ReadAllText(Path.Combine(root,"addon-fit.js"))+@"
                    </script><script>
                    const t=new Terminal({cursorBlink:true,fontFamily:'Consolas',fontSize:14,scrollback:8000,theme:{background:'#0d1122',foreground:'#e9ecfa',cursor:'#2dd4f0'}});
                    const fit=new FitAddon.FitAddon(), host=chrome.webview;
                    t.loadAddon(fit);t.open(document.getElementById('tty'));
                    t.onData(s=>host.postMessage('i'+s));
                    t.attachCustomKeyEventHandler(e=>{
                        if(e.type==='keydown' && e.ctrlKey && e.shiftKey && e.code==='KeyC'){
                            document.execCommand('copy');return false;
                        }
                        return true;
                    });
                    host.addEventListener('message',e=>t.write(Uint8Array.from(atob(e.data),c=>c.charCodeAt(0))));
                    function resize(){fit.fit();host.postMessage('r'+t.cols+','+t.rows)}
                    host.postMessage('ready');resize();window.onresize=resize;t.focus();
                    </script>");
            } catch(Exception ex) { if (id==generation) { Stop(); Failed(ex.Message); } }
        }
        void Dispatch(int id,Action work)
        {
            try { BeginInvoke(new Action(()=>{ if (id==generation && !IsDisposed) work(); })); }
            catch (InvalidOperationException) {}
        }
        internal void Stop()
        {
            generation++;
            if (session!=null) { session.Dispose(); session=null; }
            if (web!=null) { web.Dispose(); web=null; }
        }
        protected override void Dispose(bool disposing) { if (disposing) Stop(); base.Dispose(disposing); }
    }
}
