using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Collections.Generic;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        void CheckDownload()
        {
            const long GB = 1024L * 1024 * 1024;
            Check(ModelManager.Describe("Qwen3 30B", 7 * GB + GB / 2, 17 * GB + GB * 3 / 10, 25 * 1024 * 1024) ==
                "Downloading Qwen3 30B: 7.5 of 17.3 GB (43%), 25 MB/s, about 7 min left", "download progress text");
            Check(ModelManager.Describe("M", GB, 0, 0) == "Downloading M: 1.0 GB", "progress text without size or speed");
            Check(ModelManager.Describe("M", GB - 1024, GB, 50 * 1024 * 1024).EndsWith("under a minute left"), "progress text near the end");

            // A server that announces 10 MB, sends 300 KB, then goes silent.
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = new Thread(() => {
                try {
                    using (var client = listener.AcceptTcpClient())
                    using (var stream = client.GetStream()) {
                        var buffer = new byte[4096];
                        var request = new StringBuilder();
                        while (!request.ToString().Contains("\r\n\r\n")) {
                            int n = stream.Read(buffer, 0, buffer.Length);
                            if (n <= 0) return;
                            request.Append(Encoding.ASCII.GetString(buffer, 0, n));
                        }
                        byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: 10485760\r\n\r\n");
                        stream.Write(head, 0, head.Length);
                        stream.Write(new byte[300 * 1024], 0, 300 * 1024);
                        stream.Flush();
                        Thread.Sleep(8000);
                    }
                } catch (Exception) { }
            }) { IsBackground = true };
            server.Start();

            var dirField = typeof(ModelManager).GetField("ModelsDir", BindingFlags.NonPublic | BindingFlags.Static);
            string before = (string)dirField.GetValue(null);
            TimeSpan limit = ModelManager.StallLimit;
            string folder = Path.Combine(Path.GetTempPath(), "GIDE-download-" + Guid.NewGuid().ToString("N"));
            var lines = new List<string>();
            try {
                dirField.SetValue(null, folder);
                ModelManager.StallLimit = TimeSpan.FromSeconds(2);
                var model = new HardwareDetector.ModelRecommendation { ModelId = "stall-test", DisplayName = "Test model",
                    HuggingFaceUrl = "http://127.0.0.1:" + port + "/model.gguf" };
                var clock = System.Diagnostics.Stopwatch.StartNew();
                bool ok = ModelManager.EnsureModel(model, line => { lock (lines) lines.Add(line); });
                Check(!ok, "stalled download fails");
                Check(clock.Elapsed < TimeSpan.FromSeconds(7), "stall detected without waiting for the server");
                Check(ModelManager.LastError.StartsWith("No data received"), "stall reason reported: " + ModelManager.LastError);
                Check(!File.Exists(Path.Combine(folder, "stall-test.gguf.tmp")) && !File.Exists(Path.Combine(folder, "stall-test.gguf")),
                    "stalled download leaves no partial file");
                lock (lines) Check(lines.Any(l => l.StartsWith("Downloading Test model: ") && l.Contains("of 0.0 GB")), "progress reported to the window");
            } finally {
                dirField.SetValue(null, before);
                ModelManager.StallLimit = limit;
                listener.Stop();
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); } catch (IOException) { }
            }
        }
    }
}
