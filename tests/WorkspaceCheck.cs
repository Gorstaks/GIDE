using System;
using System.IO;
using System.Windows.Forms;
using System.Text;
namespace GIDE {
    public partial class GIDEMainForm {
        private GIDEMainForm(bool test) { InitializeComponent(); }
        [STAThread]
        static int Main() {
            try {
                Application.EnableVisualStyles();
                Control.CheckForIllegalCrossThreadCalls=true;
                using (var window = new GIDEMainForm(true)) {
                    var handle=window.Handle;
                    Exception failure=null;
                    using (var loop=new ApplicationContext()) {
                        window.BeginInvoke(new Action(delegate {
                            try {
                                if (Environment.GetEnvironmentVariable("GIDE_LIVE")=="1") window.CheckLive();
                                if (Environment.GetEnvironmentVariable("GIDE_LANGUAGES")=="1") window.CheckOtherLanguages();
                                window.CheckEditor();
                                window.CheckIntegration();
                                window.CheckWire();
                                window.CheckBackend();
                                window.CheckDownload();
                                if (Environment.GetEnvironmentVariable("GIDE_FULL")=="1") window.CheckServices();
                                Console.WriteLine(window.checks+" assertions passed");
                            } catch (Exception ex) { failure=ex; }
                            finally { loop.ExitThread(); }
                        }));
                        Application.Run(loop);
                    }
                    if (failure!=null) { Console.WriteLine(failure); return 1; }
                }
                Console.WriteLine("Workspace checks passed");
                return 0;
            } catch (Exception ex) { Console.WriteLine(ex); return 1; }
        }
        void CheckEditor() {
            var path = Path.GetTempFileName();
            try {
                File.WriteAllText(path, "alpha\nbeta", new UTF8Encoding(true));
                OpenDocument(path);
                OpenDocument(path);
                if (documents.Count != 1) throw new Exception("Duplicate tab");
                query.Text = "beta";
                NextMatch();
                AttachCode();
                if (!inputBox.Text.Contains("beta") || inputBox.Text.Contains("alpha")) throw new Exception("Context");
                active.Editor.AppendText("!");
                if (!active.Dirty || !SaveDocument(active,false) || active.Dirty ||
                    File.ReadAllText(path) != "alpha\nbeta!" || File.ReadAllBytes(path)[0] != 239)
                    throw new Exception("Save");
                OpenDocument(null);
                CloseActive();
                if (active.FileName != path || !CloseDocuments() || documents.Count != 0)
                    throw new Exception("Close");
            } finally { File.Delete(path); }
        }
    }
}
