using System;
using System.IO;
using System.Net;
using System.Threading;

namespace GIDE
{
    public static class ModelManager
    {
        private static string ModelsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ".gide", "models");

        // Reason for the last failed download, shown in the window.
        public static string LastError = "";

        public static string GetModelPath(string modelId)
        {
            return Path.Combine(ModelsDir, modelId + ".gguf");
        }

        public static bool IsModelDownloaded(string modelId)
        {
            string path = GetModelPath(modelId);
            return File.Exists(path);
        }

        public static bool EnsureModel(HardwareDetector.ModelRecommendation model)
        {
            return EnsureModel(model, null);
        }

        // report receives a one-line status for the window, about once a second.
        public static bool EnsureModel(HardwareDetector.ModelRecommendation model, Action<string> report)
        {
            string modelPath = GetModelPath(model.ModelId);

            if (File.Exists(modelPath))
            {
                // Verify file size is reasonable
                FileInfo fi = new FileInfo(modelPath);
                if (fi.Length > 100 * 1024 * 1024) // At least 100MB
                {
                    Console.WriteLine("   Model already downloaded: " + model.DisplayName);
                    return true;
                }
                else
                {
                    Console.WriteLine("  [!] Model file appears corrupted, re-downloading...");
                    try { File.Delete(modelPath); } catch { }
                }
            }

            return DownloadModel(model, report ?? delegate { });
        }

        internal static string Describe(string name, long received, long total, double bytesPerSecond)
        {
            const double GB = 1024.0 * 1024 * 1024;
            string text = "Downloading " + name + ": " + (received / GB).ToString("F1");
            if (total > 0) text += " of " + (total / GB).ToString("F1") + " GB (" + (int)(100.0 * received / total) + "%)";
            else text += " GB";
            if (bytesPerSecond > 0) {
                text += ", " + (bytesPerSecond / (1024 * 1024)).ToString("F0") + " MB/s";
                if (total > received) {
                    double minutes = (total - received) / bytesPerSecond / 60;
                    text += minutes < 1 ? ", under a minute left" : ", about " + Math.Ceiling(minutes) + " min left";
                }
            }
            return text;
        }

        // A connection that delivers nothing for this long is treated as dead.
        internal static TimeSpan StallLimit = TimeSpan.FromSeconds(60);

        private static bool DownloadModel(HardwareDetector.ModelRecommendation model, Action<string> report)
        {
            // Ensure models directory exists
            if (!Directory.Exists(ModelsDir))
                Directory.CreateDirectory(ModelsDir);

            string modelPath = GetModelPath(model.ModelId);
            string tempPath = modelPath + ".tmp";
            LastError = "";

            Console.WriteLine();
            Console.WriteLine("  === Downloading Model ===");
            Console.WriteLine("  Model: " + model.DisplayName);
            Console.WriteLine("  Size: ~" + (model.ModelSizeBytes / (1024 * 1024 * 1024)) + " GB");
            Console.WriteLine("  This is a one-time download.");
            Console.WriteLine();

            try
            {
                // Enable TLS 1.2
                System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

                using (var client = new WebClient())
                {
                    long received = 0, total = 0, sampleBytes = 0;
                    DateTime sampleTime = DateTime.UtcNow, lastData = DateTime.UtcNow;
                    double speed = 0;
                    Exception failure = null;
                    bool stalled = false;

                    client.DownloadProgressChanged += (sender, e) =>
                    {
                        Interlocked.Exchange(ref received, e.BytesReceived);
                        Interlocked.Exchange(ref total, e.TotalBytesToReceive);
                    };
                    client.DownloadFileCompleted += (sender, e) => { if (e.Error != null && !e.Cancelled) failure = e.Error; };

                    report("Connecting to Hugging Face for " + model.DisplayName + "...");
                    // WebClient raises its events on the starting thread's synchronization context.
                    // This method blocks that thread below, so on a UI thread the events would never
                    // run and a healthy download would look stalled. Start it without a context.
                    var context = SynchronizationContext.Current;
                    SynchronizationContext.SetSynchronizationContext(null);
                    try { client.DownloadFileAsync(new Uri(model.HuggingFaceUrl), tempPath); }
                    finally { SynchronizationContext.SetSynchronizationContext(context); }

                    while (client.IsBusy)
                    {
                        Thread.Sleep(250);
                        var now = DateTime.UtcNow;
                        long got = Interlocked.Read(ref received);
                        if (got > sampleBytes) lastData = now;
                        double seconds = (now - sampleTime).TotalSeconds;
                        if (seconds >= 1)
                        {
                            // Smooth the speed so the time estimate does not jump around.
                            double current = (got - sampleBytes) / seconds;
                            speed = speed == 0 ? current : speed * 0.8 + current * 0.2;
                            sampleBytes = got; sampleTime = now;
                            string line = Describe(model.DisplayName, got, Interlocked.Read(ref total), speed);
                            report(line);
                            Console.Write("  " + line + "    \r");
                        }
                        if (now - lastData > StallLimit && !stalled)
                        {
                            stalled = true;
                            client.CancelAsync();
                        }
                    }

                    Console.WriteLine();
                    if (stalled) throw new IOException("No data received for " + (int)StallLimit.TotalSeconds + " seconds. Check your connection and try again.");
                    if (failure != null) throw failure;

                    // Check if download succeeded
                    if (!File.Exists(tempPath))
                    {
                        Console.WriteLine("   Download failed - no file created");
                        return false;
                    }

                    FileInfo fi = new FileInfo(tempPath);
                    if (fi.Length < 100 * 1024) // Less than 100KB is probably an error
                    {
                        string content = File.ReadAllText(tempPath);
                        Console.WriteLine("   Download failed: " + content.Substring(0, Math.Min(200, content.Length)));
                        File.Delete(tempPath);
                        return false;
                    }

                    // Move temp to final location
                    if (File.Exists(modelPath))
                        File.Delete(modelPath);
                    File.Move(tempPath, modelPath);

                    Console.WriteLine("   Model downloaded successfully!");
                    Console.WriteLine("  Location: " + modelPath);
                    Console.WriteLine();
                    return true;
                }
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                Console.WriteLine("   Download failed: " + ex.Message);
                try
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
                catch { }
                return false;
            }
        }

        public static string GetAvailableModelOrDefault()
        {
            // Check for any downloaded model, return the best one
            var hardware = HardwareDetector.GetHardwareInfo();
            var recommendation = HardwareDetector.RecommendModel(hardware);

            // Check recommended first
            if (IsModelDownloaded(recommendation.ModelId))
                return recommendation.ModelId;

            // Check all models from best to worst
            string[] modelIds = { "qwen3-30b-a3b", "qwen3-14b", "qwen3-8b", "qwen3-4b" };
            foreach (var id in modelIds)
            {
                if (IsModelDownloaded(id))
                    return id;
            }

            // Return recommendation even if not downloaded (will be downloaded)
            return recommendation.ModelId;
        }

        public static HardwareDetector.ModelRecommendation GetModelInfo(string modelId)
        {
            // Return model info for known models
            switch (modelId)
            {
                case "qwen3-30b-a3b":
                    return new HardwareDetector.ModelRecommendation
                    {
                        ModelId = "qwen3-30b-a3b",
                        ModelName = "Qwen3-30B-A3B-Q4_K_M",
                        DisplayName = "Qwen3 30B (High Quality)",
                        HuggingFaceUrl = "https://huggingface.co/Qwen/Qwen3-30B-A3B-GGUF/resolve/main/Qwen3-30B-A3B-Q4_K_M.gguf",
                        ModelSizeBytes = 18L * 1024 * 1024 * 1024,
                        ContextLength = 32768,
                        Description = "Best quality responses, requires high-end hardware",
                        NeedsGpu = true
                    };
                case "qwen3-14b":
                    return new HardwareDetector.ModelRecommendation
                    {
                        ModelId = "qwen3-14b",
                        ModelName = "Qwen3-14B-Q4_K_M",
                        DisplayName = "Qwen3 14B (Balanced)",
                        HuggingFaceUrl = "https://huggingface.co/Qwen/Qwen3-14B-GGUF/resolve/main/Qwen3-14B-Q4_K_M.gguf",
                        ModelSizeBytes = 9L * 1024 * 1024 * 1024,
                        ContextLength = 32768,
                        Description = "Good balance of quality and speed",
                        NeedsGpu = false
                    };
                case "qwen3-8b":
                    return new HardwareDetector.ModelRecommendation
                    {
                        ModelId = "qwen3-8b",
                        ModelName = "Qwen3-8B-Q4_K_M",
                        DisplayName = "Qwen3 8B (Fast)",
                        HuggingFaceUrl = "https://huggingface.co/Qwen/Qwen3-8B-GGUF/resolve/main/Qwen3-8B-Q4_K_M.gguf",
                        ModelSizeBytes = 5L * 1024 * 1024 * 1024,
                        ContextLength = 32768,
                        Description = "Fast responses, good for most coding tasks",
                        NeedsGpu = false
                    };
                case "qwen3-4b":
                    return new HardwareDetector.ModelRecommendation
                    {
                        ModelId = "qwen3-4b",
                        ModelName = "Qwen3-4B-Q4_K_M",
                        DisplayName = "Qwen3 4B (Lightweight)",
                        HuggingFaceUrl = "https://huggingface.co/Qwen/Qwen3-4B-GGUF/resolve/main/Qwen3-4B-Q4_K_M.gguf",
                        ModelSizeBytes = 2L * 1024 * 1024 * 1024,
                        ContextLength = 32768,
                        Description = "Lightweight, works on most systems",
                        NeedsGpu = false
                    };
                default:
                    return HardwareDetector.RecommendModel();
            }
        }
    }
}
