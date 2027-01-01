using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace SammiBridgeEvolution
{
    public class Form1 : Form
    {
        private WebView2 webView;
        private SpeechSynthesizer speechSynthesizer;
        private Dictionary<string, string> voiceMapping = new Dictionary<string, string>();
        private NotifyIcon trayIcon;
        private Process? voiceProcess;
        private string voiceFolder = "";
        private readonly ToolStripMenuItem voiceStatus = new ToolStripMenuItem("Voice: off") { Enabled = false };
        private readonly ToolStripMenuItem voiceToggle = new ToolStripMenuItem("Voice Control") { Checked = true, CheckOnClick = true };
        private readonly ToolStripMenuItem microphoneMenu = new ToolStripMenuItem("Microphone");

        private readonly List<string> voiceLog = new List<string>(); // JSON entries, so the window can be opened later
        private const string EmptyVoiceQueue = "{\"action\":\"voiceQueue\",\"count\":0}";
        private string voiceQueue = EmptyVoiceQueue; // last count sent by the listener
        private Form? voiceLogWindow;
        private WebView2? voiceLogView;

        public Form1()
        {
            this.Text = "Sammi Bridge Evolution";
            this.Width = 1280;
            this.Height = 720;
            this.StartPosition = FormStartPosition.CenterScreen;

            // --- 1. SYSTEM TRAY INITIALIZATION ---
            trayIcon = new NotifyIcon();
            trayIcon.Text = "Sammi Bridge Evolution (Running in background)";

            string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            if (File.Exists(iconPath))
            {
                trayIcon.Icon = new Icon(iconPath);
                this.Icon = new Icon(iconPath);
            }
            else
            {
                trayIcon.Icon = SystemIcons.Application;
            }

            // Tray Context Menu
            ContextMenuStrip trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Show Fullscreen", null, (s, e) => ShowFullscreenWindow());
            trayMenu.Items.Add("Hide to Tray", null, (s, e) => MinimizeToTray());
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(voiceStatus);
            trayMenu.Items.Add(voiceToggle);
            trayMenu.Items.Add(microphoneMenu);
            trayMenu.Items.Add("Voice Logs", null, async (s, e) => await OpenVoiceLogAsync());
            trayMenu.Items.Add(new ToolStripSeparator());
            voiceStatus.TextChanged += (s, e) => PostVoiceStatus();
            voiceToggle.Click += async (s, e) => await RestartVoiceAsync();
            TrayMenuStyle.Apply(trayMenu);
            TrayMenuStyle.Apply(microphoneMenu.DropDown);
            trayMenu.Opening += (s, e) =>
            {
                FillMicrophoneMenu();
                TrayMenuStyle.SetSize(trayMenu, Cursor.Position);
            };
            // The size can still change right after opening on a monitor with another scale
            Point pointer = Point.Empty;
            trayMenu.Opening += (s, e) => pointer = Cursor.Position;
            trayMenu.Opened += (s, e) => TrayMenuStyle.PlaceAt(trayMenu, pointer);
            trayMenu.SizeChanged += (s, e) => { if (trayMenu.Visible) TrayMenuStyle.PlaceAt(trayMenu, pointer); };
            trayMenu.Items.Add("Exit", null, (s, e) => ExitApplication());

            trayIcon.ContextMenuStrip = trayMenu;
            trayIcon.DoubleClick += (s, e) => ToggleWindowState();
            trayIcon.Visible = true;

            // --- 2. SPEECH SYNTHESIZER INITIALIZATION ---
            speechSynthesizer = new SpeechSynthesizer();

            // --- 3. WEBVIEW2 CONTROL INITIALIZATION ---
            webView = new WebView2();
            webView.Dock = DockStyle.Fill;
            this.Controls.Add(webView);

            // Load WebView after the form is fully rendered
            this.Load += async (s, e) => await InitializeWebViewAsync();
        }

        private async System.Threading.Tasks.Task InitializeWebViewAsync()
        {
            try
            {
                string sammiDirectory = GetBridgeFolder();
                if (sammiDirectory == "") return;

                voiceFolder = Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(sammiDirectory)) ?? "", "SAMMI Voz BR");

                // Dedicated user data folder for Chromium cache (old name kept: it holds the data the Bridge already saved)
                string userDataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SammiLauncherCache");

                // Chromium environment options to prevent background throttling and allow CORS/WebSockets
                var environmentOptions = new CoreWebView2EnvironmentOptions(
                    "--disable-background-timer-throttling " +
                    "--disable-backgrounding-occluded-windows " +
                    "--disable-renderer-backgrounding " +
                    "--autoplay-policy=no-user-gesture-required " +
                    "--disable-web-security " +
                    "--allow-running-insecure-content"
                );

                var environment = await CoreWebView2Environment.CreateAsync(null, userDataFolder, environmentOptions);

                // Ensure the core WebView2 engine is initialized
                await webView.EnsureCoreWebView2Async(environment);

                webView.CoreWebView2.Settings.IsWebMessageEnabled = true;
                webView.CoreWebView2.Settings.AreDevToolsEnabled = true;

                // Event listener for messages sent from JavaScript
                webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

                // Map virtual host name to the local directory
                webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "sammi.local",
                    sammiDirectory,
                    CoreWebView2HostResourceAccessKind.Allow
                );

                // Navigate directly to bridge.html
                webView.CoreWebView2.Navigate("https://sammi.local/bridge.html");

                // After the Bridge, so a voice problem never keeps it from loading
                await RestartVoiceAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Critical error initializing WebView2:\n{ex.Message}", "Initialization Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Reads the Bridge folder from config.json. When it is missing or wrong, asks for bridge.html and saves the choice.
        private string GetBridgeFolder()
        {
            string configPath = Path.Combine(AppContext.BaseDirectory, "config.json");
            string configured = "";
            try
            {
                configured = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(configPath))?.sammiPath ?? "";
            }
            catch (Exception ex) when (ex is FileNotFoundException or JsonException) { }

            string folder = Path.GetFullPath(configured, AppContext.BaseDirectory);
            if (File.Exists(Path.Combine(folder, "bridge.html"))) return folder;

            using var dialog = new OpenFileDialog { Title = "Select bridge.html (inside SAMMI's 'bridge' folder)", Filter = "SAMMI Bridge|bridge.html" };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                MessageBox.Show($"The Bridge was not loaded because its folder is not set.\nOpen the program again to choose it, or set 'sammiPath' in:\n{configPath}", "Bridge not found", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return "";
            }

            folder = Path.GetDirectoryName(dialog.FileName)!;
            File.WriteAllText(configPath, JsonSerializer.Serialize(new AppConfig { sammiPath = folder }, new JsonSerializerOptions { WriteIndented = true }));
            return folder;
        }

        // --- WINDOW MANAGEMENT METHODS ---

        public void ShowFullscreenWindow()
        {
            this.Show();
            this.ShowInTaskbar = true;
            this.WindowState = FormWindowState.Maximized;
            this.BringToFront();
            this.Activate();
        }

        public void MinimizeToTray()
        {
            // Suspend layout updates to prevent visual ghost frames during transition
            this.SuspendLayout();
            
            // Revert state to Normal before hiding to prevent maximized ghost window bug
            this.WindowState = FormWindowState.Normal;
            this.Hide();
            this.ShowInTaskbar = false;

            this.ResumeLayout();
        }

        private void ToggleWindowState()
        {
            if (this.Visible && this.WindowState != FormWindowState.Minimized)
            {
                MinimizeToTray();
            }
            else
            {
                ShowFullscreenWindow();
            }
        }

        private void ExitApplication()
        {
            trayIcon.Visible = false;
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true; // Cancel destruction and safely hide to system tray
                MinimizeToTray();
            }
            else
            {
                base.OnFormClosing(e);
            }
        }

        // --- VOICE CONTROL ---
        // The pt-BR recognizer (Microsoft.Speech 11) only runs on .NET Framework, so it lives in a hidden PowerShell process.
        // That process exits by itself when its standard input closes, including when this launcher exits or crashes.

        private async System.Threading.Tasks.Task RestartVoiceAsync()
        {
            Process? previous = voiceProcess;
            voiceProcess = null;
            if (previous != null)
            {
                previous.StandardInput.Close();
                await System.Threading.Tasks.Task.WhenAny(previous.WaitForExitAsync(), System.Threading.Tasks.Task.Delay(8000));
            }

            string script = Path.Combine(voiceFolder, "ouvinte.ps1");
            if (!voiceToggle.Checked || voiceProcess != null || !File.Exists(script))
            {
                if (voiceProcess == null) voiceStatus.Text = File.Exists(script) ? "Voice: off" : "Voice: 'SAMMI Voz BR' folder not found";
                return;
            }

            var startInfo = new ProcessStartInfo("powershell.exe")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            foreach (string argument in new[] { "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", script, "-Servico" })
            {
                startInfo.ArgumentList.Add(argument);
            }

            voiceStatus.Text = "Voice: starting...";
            SetVoiceQueue(EmptyVoiceQueue);
            Process current = voiceProcess = Process.Start(startInfo)!;
            current.OutputDataReceived += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(e.Data) || !IsHandleCreated) return;
                BeginInvoke(() =>
                {
                    if (voiceProcess != current) return;
                    // A line of JSON is a log entry; anything else is the status
                    if (!e.Data.StartsWith('{')) { voiceStatus.Text = "Voice: " + e.Data.Trim(); return; }
                    if (e.Data.StartsWith("{\"action\":\"voiceQueue\"")) { SetVoiceQueue(e.Data); return; }
                    voiceLog.Add(e.Data);
                    if (voiceLog.Count > 200) voiceLog.RemoveAt(0);
                    voiceLogView?.CoreWebView2?.PostWebMessageAsJson(e.Data);
                });
            };
            current.BeginOutputReadLine();
            _ = RetryVoiceWhenItStopsAsync(current);
        }

        private void SetVoiceQueue(string message)
        {
            voiceQueue = message;
            voiceLogView?.CoreWebView2?.PostWebMessageAsJson(message);
        }

        private void ClearVoiceLog()
        {
            voiceLog.Clear();
            try { voiceProcess?.StandardInput.WriteLine("clear"); }
            catch (IOException) { } // the listener just stopped, so its queue is gone too
        }

        private void PostVoiceStatus() =>
            voiceLogView?.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { action = "voiceStatus", text = voiceStatus.Text }));

        private async System.Threading.Tasks.Task OpenVoiceLogAsync()
        {
            if (voiceLogWindow != null)
            {
                if (voiceLogWindow.WindowState == FormWindowState.Minimized) voiceLogWindow.WindowState = FormWindowState.Normal;
                voiceLogWindow.Activate();
                return;
            }
            if (webView.CoreWebView2 == null) return; // the Bridge is still starting

            var view = new WebView2 { Dock = DockStyle.Fill };
            var window = new Form { Text = "Voice Logs", Icon = this.Icon, Size = LogicalToDeviceUnits(new Size(1000, 600)), StartPosition = FormStartPosition.CenterScreen };
            window.Controls.Add(view);
            window.FormClosed += (s, e) => { voiceLogWindow = null; voiceLogView = null; };
            voiceLogWindow = window;
            voiceLogView = view;
            window.Show();
            window.Activate();
            try
            {
                await view.EnsureCoreWebView2Async(webView.CoreWebView2.Environment);
                view.CoreWebView2.WebMessageReceived += (s, e) =>
                {
                    if (e.TryGetWebMessageAsString() == "clear") { ClearVoiceLog(); return; }
                    PostVoiceStatus();
                    SetVoiceQueue(voiceQueue);
                    foreach (string entry in voiceLog) view.CoreWebView2.PostWebMessageAsJson(entry);
                };
                using var page = new StreamReader(typeof(Form1).Assembly.GetManifestResourceStream("VoiceLog.html")!);
                view.CoreWebView2.NavigateToString(page.ReadToEnd());
            }
            catch (Exception ex)
            {
                if (window.IsDisposed) return; // closed while it was still opening
                window.Close();
                MessageBox.Show($"Could not open the voice log:\n{ex.Message}", "Voice Logs", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Covers SAMMI not being open yet and a microphone that was unplugged
        private async System.Threading.Tasks.Task RetryVoiceWhenItStopsAsync(Process current)
        {
            await current.WaitForExitAsync();
            await System.Threading.Tasks.Task.Delay(10000);
            if (voiceProcess == current)
            {
                voiceProcess = null;
                await RestartVoiceAsync();
            }
        }

        private void FillMicrophoneMenu()
        {
            string choiceFile = Path.Combine(voiceFolder, "microfone.txt");
            string selected = File.Exists(choiceFile) ? File.ReadAllText(choiceFile).Trim() : "";
            microphoneMenu.DropDownItems.Clear();
            for (int id = 0; id < waveInGetNumDevs(); id++)
            {
                waveInGetDevCapsW((IntPtr)id, out WaveInCaps caps, Marshal.SizeOf<WaveInCaps>());
                string name = caps.Name;
                microphoneMenu.DropDownItems.Add(new ToolStripMenuItem(name, null, async (s, e) =>
                {
                    File.WriteAllText(choiceFile, name);
                    await RestartVoiceAsync();
                }) { Checked = name == selected });
            }
            microphoneMenu.Enabled = Directory.Exists(voiceFolder) && microphoneMenu.DropDownItems.Count > 0;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WaveInCaps
        {
            public short ManufacturerId, ProductId;
            public int DriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
            public int Formats;
            public short Channels, Reserved;
        }

        [DllImport("winmm.dll")] private static extern int waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] private static extern int waveInGetDevCapsW(IntPtr id, out WaveInCaps caps, int size);

        // --- TTS & SAPI5 SPEECH SYNTHESIS LOGIC ---

        private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                string jsonString = e.WebMessageAsJson;
                using var jsonDocument = JsonDocument.Parse(jsonString);
                var rootElement = jsonDocument.RootElement;

                string action = rootElement.GetProperty("action").GetString() ?? "";

                if (action == "getVoices")
                {
                    var installedVoices = speechSynthesizer.GetInstalledVoices();
                    var voiceList = new List<string>();
                    voiceMapping.Clear();

                    foreach (var voice in installedVoices)
                    {
                        if (voice.Enabled)
                        {
                            string originalName = voice.VoiceInfo.Name;
                            string formattedName = FormatVoiceName(voice.VoiceInfo);

                            if (!voiceMapping.ContainsKey(formattedName))
                            {
                                voiceMapping.Add(formattedName, originalName);
                            }

                            voiceList.Add(formattedName);
                        }
                    }

                    string response = JsonSerializer.Serialize(new { action = "voicesResult", voices = voiceList });
                    webView.CoreWebView2.PostWebMessageAsJson(response);
                }
                else if (action == "speak")
                {
                    string text = rootElement.GetProperty("text").GetString() ?? "";
                    string selectedVoiceName = rootElement.GetProperty("voice").GetString() ?? "";
                    double rate = rootElement.TryGetProperty("rate", out var rateElement) ? rateElement.GetDouble() : 1.0;

                    speechSynthesizer.SpeakAsyncCancelAll();

                    if (!string.IsNullOrEmpty(selectedVoiceName))
                    {
                        string realVoiceName = voiceMapping.ContainsKey(selectedVoiceName) 
                            ? voiceMapping[selectedVoiceName] 
                            : selectedVoiceName;

                        try
                        {
                            speechSynthesizer.SelectVoice(realVoiceName);
                        }
                        catch
                        {
                            foreach (var installedVoice in speechSynthesizer.GetInstalledVoices())
                            {
                                if (installedVoice.VoiceInfo.Name.Contains(selectedVoiceName) || selectedVoiceName.Contains(installedVoice.VoiceInfo.Name))
                                {
                                    speechSynthesizer.SelectVoice(installedVoice.VoiceInfo.Name);
                                    break;
                                }
                            }
                        }
                    }

                    // Map JavaScript rate (e.g., 0.5 to 2.0) to C# SAPI5 scale (-10 to 10)
                    int csharpRate = (int)((rate - 1.0) * 5);
                    speechSynthesizer.Rate = Math.Max(-10, Math.Min(10, csharpRate));

                    EventHandler<SpeakCompletedEventArgs>? completionHandler = null;
                    completionHandler = (s, args) =>
                    {
                        speechSynthesizer.SpeakCompleted -= completionHandler;
                        string response = JsonSerializer.Serialize(new { action = "speechEnded" });
                        
                        if (!webView.IsDisposed && webView.CoreWebView2 != null)
                        {
                            webView.Invoke((MethodInvoker)delegate
                            {
                                webView.CoreWebView2.PostWebMessageAsJson(response);
                            });
                        }
                    };

                    speechSynthesizer.SpeakCompleted += completionHandler;
                    speechSynthesizer.SpeakAsync(text);
                }
                else if (action == "stop")
                {
                    speechSynthesizer.SpeakAsyncCancelAll();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"TTS Error: {ex.Message}");
            }
        }

        private string FormatVoiceName(VoiceInfo voiceInfo)
        {
            string rawName = voiceInfo.Name;
            string cleanName = Regex.Replace(rawName, @"\s+(Desktop|Online)", "", RegexOptions.IgnoreCase);

            if (cleanName.Contains(" - "))
            {
                return cleanName.Trim();
            }

            string cultureDisplay = voiceInfo.Culture.DisplayName;
            return $"{cleanName} - {cultureDisplay}".Trim();
        }
    }

    public class AppConfig
    {
        public string? sammiPath { get; set; }
    }
}