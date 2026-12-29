using System;
using System.Runtime.InteropServices;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace GIDE
{
    internal static class Fields
    {
        internal static object Value(this Json obj,string key) {
            object v;
            return obj!=null && obj.TryGetValue(key,out v) ? v : null;
        }
        internal static string Str(this Json obj,string key) { return Convert.ToString(obj.Value(key)); }
        internal static int Num(this Json obj,string key) { return Convert.ToInt32(obj.Value(key)); }
        internal static Json Map(this Json obj,string key) { return obj.Value(key) as Json; }
        internal static object[] Items(this Json obj,string key) { return obj.Value(key) as object[] ?? new object[0]; }
    }

    // LSP and DAP use identical byte-length framing over the server's standard streams.
    internal sealed class Protocol : IDisposable
    {
        readonly Process process;
        readonly bool debug;
        readonly Dictionary<int,TaskCompletionSource<object>> waiting = new Dictionary<int,TaskCompletionSource<object>>();
        readonly JavaScriptSerializer encode = Serializer();
        readonly object gate = new object();
        int seq;
        volatile bool closed;
        ProcessTree tree;
        internal Action<string,Json> Event;
        internal Action<string> Trace;
        internal bool Running { get { return !closed; } }
        static JavaScriptSerializer Serializer() { return new JavaScriptSerializer {MaxJsonLength=16777216}; }

        internal Protocol(string exe,string args,string folder,bool dap)
        {
            debug=dap;
            if (!Path.IsPathRooted(exe) || !File.Exists(exe)) throw new FileNotFoundException("Missing tool: "+exe);
            process = new Process { StartInfo=new ProcessStartInfo(exe,args) {
                WorkingDirectory=folder, UseShellExecute=false, CreateNoWindow=true,
                RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
            }};
            process.ErrorDataReceived += (s,e)=> { var log=Trace; if (log!=null && e.Data!=null) log(e.Data); };
            process.Start();
            tree=ProcessTree.Adopt(process);
            process.BeginErrorReadLine();
            new Thread(ReadLoop) {IsBackground=true}.Start();
        }

        internal static byte[] Frame(string json)
        {
            int length=Encoding.UTF8.GetByteCount(json);
            return Encoding.UTF8.GetBytes("Content-Length: "+length+"\r\n\r\n"+json);
        }

        internal static string Read(Stream stream)
        {
            var header=new StringBuilder();
            int length=-1, count=0;
            while (true) {
                int c=stream.ReadByte();
                if (c<0) throw new EndOfStreamException("Server closed the connection.");
                if (++count>8192) throw new InvalidDataException("Invalid header");
                if (c=='\r') continue;
                if (c!='\n') { header.Append((char)c); continue; }
                if (header.Length==0) break;
                string line=header.ToString();
                if (line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))
                    length=Int32.Parse(line.Substring(15).Trim());
                header.Clear();
            }
            if (length<0 || length>16777216) throw new InvalidDataException("Invalid message size");
            byte[] data=new byte[length];
            for (int i=0;i<length;) {
                int n=stream.Read(data,i,length-i);
                if (n==0) throw new EndOfStreamException();
                i+=n;
            }
            return Encoding.UTF8.GetString(data);
        }

        void Write(object message)
        {
            lock(gate) {
                if (closed) throw new IOException("Server stopped.");
                byte[] data=Frame(encode.Serialize(message));
                var stream=process.StandardInput.BaseStream;
                stream.Write(data,0,data.Length);
                stream.Flush();
            }
        }

        internal void Notify(string method,object args)
        {
            Write(new { jsonrpc="2.0", method=method, @params=args });
        }

        internal async Task<object> Request(string method,object args)
        {
            int id=Interlocked.Increment(ref seq);
            var pending=new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock(waiting) waiting.Add(id,pending);
            try {
                if (debug) Write(new { seq=id,type="request",command=method,arguments=args });
                else Write(new { jsonrpc="2.0",id=id,method=method,@params=args });
                if (await Task.WhenAny(pending.Task,Task.Delay(45000)).ConfigureAwait(false)!=pending.Task)
                    throw new TimeoutException(method+" timed out.");
                return await pending.Task.ConfigureAwait(false);
            } finally { lock(waiting) waiting.Remove(id); }
        }

        void ReadLoop()
        {
            var decode=Serializer();
            try {
                var stream=process.StandardOutput.BaseStream;
                while (!closed) {
                    string raw=Read(stream);
                    var packet=decode.DeserializeObject(raw) as Json;
                    if (packet==null) continue;
                    if (debug && packet.Str("type")=="request") {
                        Write(new { seq=Interlocked.Increment(ref seq),type="response",request_seq=packet.Num("seq"),
                            command=packet.Str("command"),success=false,message="Unsupported reverse request" });
                    } else if (!debug && packet.ContainsKey("method") && packet.ContainsKey("id")) {
                        string method=packet.Str("method");
                        object answer=null;
                        if (method=="workspace/configuration") answer=new object[packet.Map("params").Items("items").Length];
                        if (method=="workspace/configuration" || method.StartsWith("window/") || method.StartsWith("client/"))
                            Write(new {jsonrpc="2.0",id=packet.Value("id"),result=answer});
                        else Write(new {jsonrpc="2.0",id=packet.Value("id"),error=new {code=-32601,message="Unsupported method"}});
                    } else if (debug ? packet.Str("type")=="response" : packet.ContainsKey("id")) {
                        TaskCompletionSource<object> pending;
                        lock(waiting) waiting.TryGetValue(packet.Num(debug?"request_seq":"id"),out pending);
                        if (pending==null) continue;
                        if (debug ? !Convert.ToBoolean(packet.Value("success")) : packet.ContainsKey("error"))
                            pending.TrySetException(new IOException(debug?packet.Str("message"):packet.Map("error").Str("message")));
                        else pending.TrySetResult(packet.Value(debug?"body":"result"));
                    } else {
                        var handler=Event;
                        if (handler!=null) handler(packet.Str(debug?"event":"method"),packet.Map(debug?"body":"params") ?? new Json());
                    }
                }
            } catch (Exception ex) {
                if (!closed && Trace!=null) Trace(ex.Message);
            } finally { Dispose(); }
        }

        public void Dispose()
        {
            lock(waiting) {
                if (closed) return;
                closed=true;
                foreach (var t in waiting.Values) t.TrySetException(new IOException("Server stopped."));
                waiting.Clear();
            }
            // Closing the job ends the server and every helper it started (tsserver, Pyright workers).
            if (tree!=null) tree.Dispose();
            try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) {}
            catch (System.ComponentModel.Win32Exception) {}
            try { process.WaitForExit(3000); } catch (InvalidOperationException) {}
            process.Dispose();
        }
    }

    // Puts a process in a job object that kills all of its descendants when the job
    // handle closes, including when GIDE itself exits or crashes.
    internal sealed class ProcessTree : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct BasicLimits
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IoCounters { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)]
        struct ExtendedLimits
        {
            public BasicLimits Basic;
            public IoCounters Io;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref ExtendedLimits info, int length);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool TerminateJobObject(IntPtr job, uint exitCode);
        [StructLayout(LayoutKind.Sequential)]
        struct Accounting
        {
            public long TotalUserTime, TotalKernelTime, ThisPeriodTotalUserTime, ThisPeriodTotalKernelTime;
            public uint TotalPageFaultCount, TotalProcesses, ActiveProcesses, TotalTerminatedProcesses;
        }
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool QueryInformationJobObject(IntPtr job, int infoClass, out Accounting info, int length, IntPtr returned);

        IntPtr job;

        internal static ProcessTree Adopt(Process process)
        {
            IntPtr handle=CreateJobObject(IntPtr.Zero,null);
            if (handle==IntPtr.Zero) return null;
            var info=new ExtendedLimits();
            info.Basic.LimitFlags=0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            if (!SetInformationJobObject(handle,9,ref info,Marshal.SizeOf(typeof(ExtendedLimits))) ||
                !AssignProcessToJobObject(handle,process.Handle)) { CloseHandle(handle); return null; }
            return new ProcessTree {job=handle};
        }

        // Ends every process in the job and waits briefly until they are gone, so their
        // handles on the project folder are released when this returns.
        public void Dispose()
        {
            IntPtr handle=Interlocked.Exchange(ref job,IntPtr.Zero);
            if (handle==IntPtr.Zero) return;
            TerminateJobObject(handle,1);
            var clock=Stopwatch.StartNew();
            Accounting info;
            while (clock.ElapsedMilliseconds<3000 &&
                QueryInformationJobObject(handle,1,out info,Marshal.SizeOf(typeof(Accounting)),IntPtr.Zero) &&
                info.ActiveProcesses>0)
                Thread.Sleep(25);
            CloseHandle(handle);
        }
    }
}
