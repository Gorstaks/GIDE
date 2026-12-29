using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Windows.Forms;

namespace GIDE
{
    /// <summary>
    /// GIDE Settings and Model Management Form
    /// A GUI for downloading, selecting, and managing free local AI models
    /// </summary>
    public class GIDESettingsForm : Form
    {
        public string SelectedModelId { get; private set; }
        private Label statusLabel;
        private SoftButton downloadButton;
        private SoftButton selectButton;
        private SoftButton refreshButton;
        private SoftButton closeButton;
        private FlowLayoutPanel hardwarePanel;
        private Panel modelList;
        private ProgressLine downloadProgressBar;
        private FreeModelInfo selectedModel;
        private HardwareDetector.HardwareInfo _hardware;
        private List<FreeModelInfo> _availableModels;
        private Thread _downloadThread;
        private bool _isDownloading = false;

        /// <summary>
        /// Information about available free models
        /// </summary>
        public class FreeModelInfo
        {
            public string Id { get; set; }
            public string Name { get; set; }
            public string Description { get; set; }
            public string Size { get; set; }
            public long SizeBytes { get; set; }
            public string MinRequirements { get; set; }
            public int MinRamGB { get; set; }
            public int MinVramGB { get; set; }
            public string DownloadUrl { get; set; }
            public bool IsDownloaded { get; set; }
            public bool IsRecommended { get; set; }
        }

        public GIDESettingsForm()
        {
            _hardware = HardwareDetector.GetHardwareInfo();
            InitializeAvailableModels();
            InitializeComponent();
            RefreshModelList();
        }

        internal IEnumerable<FreeModelInfo> ListedModels
        {
            // Top-docked cards are stored bottom-up; return them in on-screen order.
            get { return modelList.Controls.OfType<ModelCard>().Reverse().Select(c => c.Model).ToList(); }
        }
        internal int ProgressValue { get { return downloadProgressBar.Value; } }
        internal string StatusText { get { return statusLabel.Text; } }

        private void InitializeComponent()
        {
            Text = "Models";
            // Sizes are scaled here explicitly; automatic scaling would scale them twice.
            AutoScaleMode = AutoScaleMode.None;
            Func<float, int> s = v => Paint2.Px(this, v);
            ClientSize = new Size(s(860), s(660));
            MinimumSize = new Size(s(740), s(580));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.BgDeep;
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            Padding = new Padding(s(28), s(20), s(28), s(20));
            Icon = SystemIcons.Application;
            DarkFrame.Apply(this);

            var title = new Label { Text = "Models", Dock = DockStyle.Top, Height = s(44), ForeColor = Theme.Text,
                Font = Theme.Font(17f, FontStyle.Bold), BackColor = Theme.BgDeep };
            var subtitle = new Label { Text = "Free models that run on this PC. No API keys, no internet after download.",
                Dock = DockStyle.Top, Height = s(28), ForeColor = Theme.TextDim, BackColor = Theme.BgDeep };

            hardwarePanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = s(48), BackColor = Theme.BgDeep,
                WrapContents = true, Padding = new Padding(0, s(6), 0, 0) };
            foreach (string fact in HardwareFacts())
                hardwarePanel.Controls.Add(new Chip(fact) { Ink = Theme.TextDim });

            var listCaption = new Label { Text = "AVAILABLE", Dock = DockStyle.Top, Height = s(30), ForeColor = Theme.TextFaint,
                Font = Theme.Font(8.5f, FontStyle.Bold), BackColor = Theme.BgDeep, TextAlign = ContentAlignment.BottomLeft,
                Padding = new Padding(0, 0, 0, s(6)) };
            modelList = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.BgDeep, Padding = new Padding(0, s(4), s(4), 0) };
            Theme.DarkScroll(modelList);

            var footer = new Panel { Dock = DockStyle.Bottom, Height = s(96), BackColor = Theme.BgDeep };
            statusLabel = new Label { Text = "Select a model.", ForeColor = Theme.TextDim, BackColor = Theme.BgDeep,
                AutoEllipsis = true, Location = new Point(0, s(10)), Height = s(24),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
            downloadProgressBar = new ProgressLine { Location = new Point(0, s(38)), Height = s(6), Visible = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };

            downloadButton = new SoftButton { Text = "Download", Primary = true, Width = s(150), Height = s(40), Enabled = false };
            downloadButton.Click += DownloadButton_Click;
            selectButton = new SoftButton { Text = "Use this model", Width = s(150), Height = s(40), Enabled = false };
            selectButton.Click += SelectButton_Click;
            refreshButton = new SoftButton { Text = "Refresh", Width = s(110), Height = s(40) };
            refreshButton.Click += RefreshButton_Click;
            closeButton = new SoftButton { Text = "Close", Width = s(110), Height = s(40) };
            closeButton.Click += delegate { Close(); };
            footer.Controls.AddRange(new Control[] { statusLabel, downloadProgressBar, downloadButton, selectButton, refreshButton, closeButton });
            footer.Resize += delegate {
                int w = footer.ClientSize.Width, y = footer.ClientSize.Height - s(44);
                statusLabel.Width = w;
                downloadProgressBar.Width = w;
                closeButton.Location = new Point(w - closeButton.Width, y);
                downloadButton.Location = new Point(0, y);
                selectButton.Location = new Point(downloadButton.Right + s(10), y);
                refreshButton.Location = new Point(selectButton.Right + s(10), y);
            };

            Controls.Add(modelList);
            Controls.Add(listCaption);
            Controls.Add(hardwarePanel);
            Controls.Add(subtitle);
            Controls.Add(title);
            Controls.Add(footer);
            AcceptButton = downloadButton;
            CancelButton = closeButton;
        }
        private void InitializeAvailableModels()
        {
            _availableModels = new List<FreeModelInfo>
            {
                new FreeModelInfo
                {
                    Id = "qwen3-30b-a3b",
                    Name = "Qwen3 30B A3B",
                    Description = "Best quality coding. Large context window. Best for complex projects.",
                    Size = "~18 GB",
                    SizeBytes = 18L * 1024 * 1024 * 1024,
                    MinRamGB = 32,
                    MinVramGB = 12,
                    MinRequirements = "32GB RAM or 12GB VRAM",
                    DownloadUrl = ModelManager.GetModelInfo("qwen3-30b-a3b").HuggingFaceUrl
                },
                new FreeModelInfo
                {
                    Id = "qwen3-14b",
                    Name = "Qwen3 14B Q4_K_M",
                    Description = "Great balance of quality and speed. Good for most coding tasks.",
                    Size = "~9 GB",
                    SizeBytes = 9L * 1024 * 1024 * 1024,
                    MinRamGB = 16,
                    MinVramGB = 8,
                    MinRequirements = "16GB RAM or 8GB VRAM",
                    DownloadUrl = ModelManager.GetModelInfo("qwen3-14b").HuggingFaceUrl
                },
                new FreeModelInfo
                {
                    Id = "qwen3-8b",
                    Name = "Qwen3 8B Q4_K_M",
                    Description = "Fast responses. Good quality. Ideal for mid-range systems.",
                    Size = "~5 GB",
                    SizeBytes = 5L * 1024 * 1024 * 1024,
                    MinRamGB = 8,
                    MinVramGB = 0,
                    MinRequirements = "8GB RAM",
                    DownloadUrl = ModelManager.GetModelInfo("qwen3-8b").HuggingFaceUrl
                },
                new FreeModelInfo
                {
                    Id = "qwen3-4b",
                    Name = "Qwen3 4B Q4_K_M",
                    Description = "Lightweight and fast. Works on almost any system.",
                    Size = "~2.5 GB",
                    SizeBytes = 2L * 1024 * 1024 * 1024 + 512L * 1024 * 1024,
                    MinRamGB = 4,
                    MinVramGB = 0,
                    MinRequirements = "4GB RAM",
                    DownloadUrl = ModelManager.GetModelInfo("qwen3-4b").HuggingFaceUrl
                }
            };
        }

        private IEnumerable<string> HardwareFacts()
        {
            long ramGB = (long)Math.Round(_hardware.TotalRAM / (double)(1024 * 1024 * 1024));
            yield return ramGB + " GB RAM";
            yield return _hardware.CpuCores + " CPU threads";
            if (_hardware.BestGPU == null) { yield return "No GPU detected"; yield break; }
            long vramGB = (long)Math.Round(_hardware.BestGPU.DedicatedVRAM / (double)(1024 * 1024 * 1024));
            yield return _hardware.BestGPU.Name;
            yield return vramGB + " GB VRAM" + (_hardware.BestGPU.IsDiscrete ? "" : " (integrated)");
        }
        private void RefreshModelList()
        {
            string keep = selectedModel != null ? selectedModel.Id : null;
            long ramGB = (long)Math.Round(_hardware.TotalRAM / (double)(1024 * 1024 * 1024));
            long vramGB = _hardware.BestGPU != null ? (long)Math.Round(_hardware.BestGPU.DedicatedVRAM / (double)(1024 * 1024 * 1024)) : 0;
            string recommended = GetRecommendedModelId();
            modelList.SuspendLayout();
            foreach (Control old in modelList.Controls.Cast<Control>().ToList()) old.Dispose();
            modelList.Controls.Clear();
            ModelCard pick = null;
            // Docked to the top, so add in reverse to show the catalog order.
            for (int i = _availableModels.Count - 1; i >= 0; i--)
            {
                var model = _availableModels[i];
                model.IsDownloaded = File.Exists(ModelManager.GetModelPath(model.Id));
                bool canRun = ramGB >= model.MinRamGB || (model.MinVramGB > 0 && vramGB >= model.MinVramGB);
                model.IsRecommended = canRun && model.Id == recommended;
                var card = new ModelCard { Model = model, CanRun = canRun, Dock = DockStyle.Top };
                card.Picked += delegate { Pick(card); };
                card.Opened += delegate { Pick(card); if (card.Model.IsDownloaded) SelectModel(card.Model); else StartDownload(card.Model); };
                modelList.Controls.Add(card);
                if (model.Id == keep || (keep == null && model.IsRecommended)) pick = card;
            }
            modelList.ResumeLayout();
            if (pick != null) Pick(pick); else { selectedModel = null; UpdateButtonStates(); }
        }

        private void Pick(ModelCard card)
        {
            foreach (Control c in modelList.Controls)
            {
                var other = c as ModelCard;
                if (other != null) other.Selected = other == card;
            }
            selectedModel = card.Model;
            OnSelectionChanged(card, EventArgs.Empty);
        }
        private string GetRecommendedModelId()
        {
            var rec = HardwareDetector.RecommendModel(_hardware);
            return rec.ModelId;
        }

        private void OnSelectionChanged(object sender, EventArgs e)
        {
            UpdateButtonStates();
        }

        private void UpdateButtonStates()
        {
            var model = selectedModel;
            downloadButton.Enabled = model != null && !model.IsDownloaded && !_isDownloading;
            selectButton.Enabled = model != null && model.IsDownloaded && !_isDownloading;
            downloadButton.Text = model != null && model.IsDownloaded ? "Downloaded" : "Download";
            if (model != null && !_isDownloading)
            {
                statusLabel.ForeColor = Theme.TextDim;
                statusLabel.Text = model.IsDownloaded ? model.Name + " is ready. Choose Use this model." :
                    "Download " + model.Name + " (" + model.Size + ").";
            }
        }

        private void DownloadButton_Click(object sender, EventArgs e)
        {
            if (selectedModel != null) StartDownload(selectedModel);
        }

        private void SelectButton_Click(object sender, EventArgs e)
        {
            if (selectedModel != null) SelectModel(selectedModel);
        }
        private void RefreshButton_Click(object sender, EventArgs e)
        {
            RefreshModelList();
            statusLabel.ForeColor = Theme.TextDim;
            statusLabel.Text = "List refreshed at " + DateTime.Now.ToString("HH:mm:ss");
        }

        private void StartDownload(FreeModelInfo model)
        {
            if (_isDownloading) return;

            _isDownloading = true;
            downloadButton.Enabled = false;
            selectButton.Enabled = false;
            refreshButton.Enabled = false;
            downloadProgressBar.Visible = true;
            downloadProgressBar.Value = 0;

            _downloadThread = new Thread(() => DownloadModelWorker(model));
            _downloadThread.IsBackground = true;
            _downloadThread.Start();
        }

        private void DownloadModelWorker(FreeModelInfo model)
        {
            try
            {
                // Ensure TLS 1.2 is enabled for this thread
                System.Net.ServicePointManager.SecurityProtocol = System.Net.SecurityProtocolType.Tls12;

                SetStatus("Preparing download...");

                string modelsDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".gide", "models");

                if (!Directory.Exists(modelsDir))
                    Directory.CreateDirectory(modelsDir);

                string modelPath = Path.Combine(modelsDir, model.Id + ".gguf");
                string tempPath = modelPath + ".tmp";

                // Clean up temp file if exists
                if (File.Exists(tempPath))
                    File.Delete(tempPath);

                SetStatus("Downloading " + model.Name + "...");

                using (var client = new WebClient())
                {
                    long lastBytes = 0;
                    DateTime lastUpdate = DateTime.Now;

                    client.DownloadProgressChanged += (s, e) =>
                    {
                        int percent = (int)((double)e.BytesReceived / e.TotalBytesToReceive * 100);
                        SetProgress(percent);

                        // Calculate speed every 2 seconds
                        if ((DateTime.Now - lastUpdate).TotalSeconds >= 2)
                        {
                            long bytesPerSecond = (e.BytesReceived - lastBytes) / 2;
                            double mbps = (double)bytesPerSecond / (1024 * 1024);
                            SetStatus(string.Format("Downloading... {0}% | {1:F1} MB/s", percent, mbps));
                            lastBytes = e.BytesReceived;
                            lastUpdate = DateTime.Now;
                        }
                    };

                    client.DownloadFileAsync(new Uri(model.DownloadUrl), tempPath);

                    while (client.IsBusy)
                    {
                        Thread.Sleep(100);
                    }
                }

                // Verify download
                FileInfo fi = new FileInfo(tempPath);
                if (fi.Length < 100 * 1024) // Less than 100KB is error
                {
                    string content = File.ReadAllText(tempPath);
                    File.Delete(tempPath);
                    SetStatus("Download failed: " + content.Substring(0, Math.Min(100, content.Length)));
                    return;
                }

                // Move to final location
                if (File.Exists(modelPath))
                    File.Delete(modelPath);
                File.Move(tempPath, modelPath);

                SetStatus("Download complete! " + model.Name + " is ready to use.");
                model.IsDownloaded = true;

                // Refresh UI on main thread
                this.Invoke(new Action(() =>
                {
                    RefreshModelList();
                    downloadProgressBar.Visible = false;
                }));
            }
            catch (Exception ex)
            {
                SetStatus("Download failed: " + ex.Message);
            }
            finally
            {
                _isDownloading = false;
                this.Invoke(new Action(() =>
                {
                    refreshButton.Enabled = true;
                    downloadProgressBar.Visible = false;
                    UpdateButtonStates();
                }));
            }
        }

        private void SelectModel(FreeModelInfo model)
        {
            // Save current model preference to config
            string configPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".gide", "config.json");

            try
            {
                var config = new System.Collections.Generic.Dictionary<string, object>();
                config.Add("selected_model", model.Id);
                config.Add("model_name", model.Name);

                var serializer = new System.Web.Script.Serialization.JavaScriptSerializer();
                string json = serializer.Serialize(config);

                string dir = Path.GetDirectoryName(configPath);
                if (!Directory.Exists(dir))
                    Directory.CreateDirectory(dir);

                File.WriteAllText(configPath, json);
                SelectedModelId=model.Id;

                statusLabel.Text = "Selected: " + model.Name + " - Restart GIDE to use this model.";
                statusLabel.ForeColor = Theme.AiBubble;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to save model selection: " + ex.Message, "Error",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void SetStatus(string text)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action<string>(SetStatus), text);
                return;
            }
            statusLabel.Text = text;
            statusLabel.ForeColor = text.StartsWith("Download failed") ? Theme.ErrorBubble : Theme.Text;
        }

        private void SetProgress(int percent)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action<int>(SetProgress), percent);
                return;
            }
            downloadProgressBar.Value = percent;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_isDownloading)
            {
                var result = MessageBox.Show(
                    "Download in progress. Close anyway?",
                    "Confirm",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);

                if (result == DialogResult.No)
                {
                    e.Cancel = true;
                    return;
                }
            }

            base.OnFormClosing(e);
        }
    }
}
