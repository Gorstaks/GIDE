using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;

namespace GIDE
{
    public partial class GIDEMainForm
    {
        Panel drawer;
        NativeTerminal console;
        RichTextBox output;
        TextBox command;
        Process shell;
        List<string> commands = new List<string>();
        int cursor;
        bool gitMode;
        bool gitBusy;
        FlowLayoutPanel gitActions;
        string terminalLog = "";
        string gitLog = "";

        RichTextBox ConsoleBox()
        {
            var box = new RichTextBox { Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false,
                BorderStyle = BorderStyle.None, DetectUrls = false, BackColor = Theme.BgDeep,
                ForeColor = Theme.Text, Font = new Font("Consolas",10) };
            Theme.DarkScroll(box);
            return box;
        }

        void BuildDrawer(Control parent)
        {
            drawer = new Panel { Dock = DockStyle.Bottom, Height = 248, Visible = false, BackColor = Theme.BgMid };
            var strip = new Panel { Height = 34, Dock = DockStyle.Top };
            strip.Controls.Add(ActionButton("Hide", () => drawer.Hide()));
            strip.Controls.Add(ActionButton("Restart", () => { StopShell(); ShowDrawer(false); }));
            strip.Controls.Add(ActionButton("Git", () => ShowDrawer(true)));
            strip.Controls.Add(ActionButton("Debug",ShowDebug));
            strip.Controls.Add(ActionButton("Terminal", () => ShowDrawer(false)));
            strip.Resize+=delegate { foreach(Control b in strip.Controls) b.Width=Math.Min(86,strip.Width/5); };
            var grip = new Panel { Dock=DockStyle.Top, Height=5, BackColor=Theme.Border, Cursor=Cursors.HSplit };
            int origin=0, height=0;
            grip.MouseDown+=(s,e)=>{origin=Cursor.Position.Y; height=drawer.Height;};
            grip.MouseMove+=(s,e)=>{
                if (e.Button==MouseButtons.Left) drawer.Height=Math.Max(132,Math.Min(parent.Height-170,height+origin-Cursor.Position.Y));
            };
            parent.Resize+=delegate { drawer.Height=Math.Min(drawer.Height,Math.Max(160,parent.Height-170)); };
            output = ConsoleBox();
            command = new TextBox { Dock = DockStyle.Bottom, BackColor = Theme.BgPanel, ForeColor = Theme.Text,
                BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas",11) };
            command.KeyDown += (s,e) => {
                if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) {
                    cursor = Math.Max(0, Math.Min(commands.Count, cursor + (e.KeyCode == Keys.Up ? -1 : 1)));
                    command.Text = cursor == commands.Count ? "" : commands[cursor];
                    command.SelectionStart = command.TextLength;
                } else if (e.KeyCode == Keys.Enter) {
                    string line = command.Text;
                    if (gitMode) {
                        if (line.Trim().Length > 0) Git("commit -F -",line);
                    } else {
                        try {
                            StartShell();
                            shell.StandardInput.WriteLine(line);
                            commands.Add(line);
                            cursor = commands.Count;
                            Log(false, "> " + line);
                            command.Clear();
                        } catch (Exception ex) { Log(false, ex.Message); StopShell(); }
                    }
                } else return;
                e.SuppressKeyPress = true;
            };
            gitActions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, AutoScroll = true, WrapContents = false };
            foreach (var spec in new[] {"Status|status -sb", "Diff|diff", "Staged|diff --cached", "Stage all|add -A -- . :(exclude).gide_history.json",
                "Unstage|restore --staged -- .", "Log|log -12 --oneline", "Commit|commit -F -"}) {
                var parts = spec.Split('|');
                var b = ActionButton(parts[0], delegate {
                    if (parts[0] == "Commit" && command.Text.Trim().Length == 0) {
                        UpdateStatus("Type a commit message in the Git input below."); command.Focus(); return;
                    }
                    Git(parts[1],parts[0] == "Commit" ? command.Text : null);
                });
                b.Dock = DockStyle.None;
                b.Size = new Size(74,27);
                gitActions.Controls.Add(b);
            }
            drawer.Controls.Add(output);
            console = new NativeTerminal { Visible=false };
            console.Failed = reason => {
                console.Hide();
                output.Show();
                command.Show();
                UpdateStatus(reason);
                try { StartShell(); } catch (Exception ex) { Log(false,ex.Message); }
            };
            drawer.Controls.Add(console);
            drawer.Controls.Add(command);
            drawer.Controls.Add(gitActions);
            drawer.Controls.Add(strip);
            drawer.Controls.Add(grip);
            parent.Controls.Add(drawer);
            Disposed += delegate { StopShell(); };
        }

        void ShowDrawer(bool git)
        {
            debugPanel.Hide();
            if (gitMode != git) { command.Clear(); gitMode = git; }
            drawer.Show();
            gitActions.Visible = git;
            output.Text = git ? gitLog : terminalLog;
            console.Visible = !git;
            output.Visible = command.Visible = git;
            if (git) { command.Focus(); Git("status -sb",null); }
            else try { console.Start(_currentProjectPath); } catch (Exception ex) { console.Failed(ex.Message); }
        }

        void Log(bool git,string line)
        {
            string value = (git ? gitLog : terminalLog) + line + "\n";
            if (value.Length > 120000) value = value.Substring(value.Length-100000);
            if (git) gitLog = value; else terminalLog = value;
            if (gitMode != git) return;
            if (output.TextLength > 120000) output.Text = value;
            else output.AppendText(line + "\n");
            output.SelectionStart = output.TextLength;
            output.ScrollToCaret();
        }

        ProcessStartInfo Redirect(string app,string args)
        {
            return new ProcessStartInfo(app,args) { UseShellExecute = false, CreateNoWindow = true,
                WorkingDirectory = _currentProjectPath, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8 };
        }

        void Post(Action action)
        {
            try { if (IsHandleCreated && !IsDisposed) BeginInvoke(action); }
            catch (InvalidOperationException) { }
        }

        void StartShell()
        {
            if (shell != null && !shell.HasExited) return;
            StopShell();
            var process = new Process { StartInfo = Redirect(Path.Combine(Environment.SystemDirectory,
                @"WindowsPowerShell\v1.0\powershell.exe"), "-NoLogo -NoProfile -NonInteractive -Command -") };
            DataReceivedEventHandler receive = (s,e) => {
                if (e.Data != null) Post(delegate { if (shell == process) Log(false,e.Data); });
            };
            process.OutputDataReceived += receive;
            process.ErrorDataReceived += receive;
            process.Start();
            shell = process;
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            process.StandardInput.WriteLine("[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)");
            Log(false,"PowerShell   " + _currentProjectPath);
        }

        void StopShell()
        {
            if (console!=null && !console.IsDisposed) console.Stop();
            var process = shell;
            shell = null;
            if (process == null) return;
            try { if (!process.HasExited) process.Kill(); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
            process.Dispose();
        }

        void Git(string args,string message)
        {
            if (gitBusy) return;
            if (message != null && MessageBox.Show(this,"Commit all staged changes in this repository?\n"+message,
                "Git commit",MessageBoxButtons.OKCancel) != DialogResult.OK) return;
            string executable = Environment.GetEnvironmentVariable("PATH").Split(';')
                .Select(p => p.Trim().Trim('"')).Where(p => Path.IsPathRooted(p))
                .Select(p => Path.Combine(p,"git.exe")).FirstOrDefault(File.Exists);
            if (executable == null) { Log(true,"Install Git for Windows and add it to PATH."); return; }
            var info = Redirect(executable,"--no-pager -c color.ui=false " + args);
            info.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            gitBusy = true;
            gitLog = "";
            output.Clear();
            Log(true,"git " + args + "    |    Enter a commit message below");
            System.Threading.Tasks.Task.Run(delegate {
                string result;
                bool success = false;
                try {
                    using (var p = Process.Start(info)) {
                        var stdout = p.StandardOutput.ReadToEndAsync();
                        var stderr = p.StandardError.ReadToEndAsync();
                        if (message != null) {
                            var bytes = Encoding.UTF8.GetBytes(message);
                            p.StandardInput.BaseStream.Write(bytes,0,bytes.Length);
                        }
                        p.StandardInput.Close();
                        if (!p.WaitForExit(60000)) { p.Kill(); throw new IOException("Git timed out"); }
                        success = p.ExitCode == 0;
                        result = stdout.Result + stderr.Result;
                        if (result.Length > 100000) result = result.Substring(0,100000)+"\n[Output truncated]";
                        if (result.Length == 0) result = success ? "Done" : "Git failed";
                    }
                } catch (Exception ex) { result = ex.Message; }
                Post(delegate {
                    gitBusy = false;
                    if (_currentProjectPath != info.WorkingDirectory) return;
                    if (success && gitMode && command.Text == message) command.Clear();
                    Log(true,result);
                    if (gitMode && (args.StartsWith("diff") || args.StartsWith("status"))) {
                        ColorDiff(output);
                        output.Select(0,0);
                        output.ScrollToCaret();
                    }
                });
            });
        }

        static void ColorDiff(RichTextBox view)
        {
            int offset = 0;
            foreach (string line in view.Lines.Take(4000)) {
                if (line.StartsWith("+") || line.StartsWith("-") || line.StartsWith("@@")) {
                    view.Select(offset,line.Length);
                    view.SelectionColor = line.StartsWith("+") ? Theme.AiBubble :
                        line.StartsWith("-") ? Theme.ErrorBubble : Theme.Accent;
                }
                offset += line.Length + 1;
            }
            view.Select(0,0);
        }
    }
}
