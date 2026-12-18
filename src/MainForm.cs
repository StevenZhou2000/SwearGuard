using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace SwearGuard
{
    public class MainForm : Form
    {
        public const string WindowTitle = "别骂了 - 中文语音脏话提醒器";

        private const int HOTKEY_ID = 0xB001;
        private const uint MOD_ALT = 0x0001;
        private const uint MOD_CONTROL = 0x0002;
        private const uint MOD_NOREPEAT = 0x4000;

        private static readonly Color BgColor = Color.FromArgb(21, 23, 31);
        private static readonly Color PanelNormal = Color.FromArgb(31, 34, 48);
        private static readonly Color PanelFlash = Color.FromArgb(63, 34, 42);
        private static readonly Color PanelBorder = Color.FromArgb(46, 50, 69);
        private static readonly Color TextPrimary = Color.FromArgb(233, 235, 243);
        private static readonly Color TextMuted = Color.FromArgb(139, 144, 166);
        private static readonly Color TextDim = Color.FromArgb(111, 117, 136);
        private static readonly Color ListenGreen = Color.FromArgb(61, 220, 151);
        private static readonly Color ErrorOrange = Color.FromArgb(255, 176, 32);
        private static readonly Color GrayDot = Color.FromArgb(139, 144, 166);
        private static readonly Color AccentRed = Color.FromArgb(255, 107, 107);

        private SettingsData settings;
        private ProfanityMatcher matcher;
        private SpeechRecognitionEngine engine;
        private SpeechSynthesizer synth;
        private NotifyIcon tray;
        private ContextMenuStrip trayMenu;
        private ToolStripMenuItem trayToggleItem;
        private System.Windows.Forms.Timer restartTimer;
        private System.Windows.Forms.Timer flashTimer;
        private Process asrProcess;
        private bool asrStarting;
        private bool asrHadError;
        private bool usingQwen;
        private bool qwenFailed;
        private static readonly object asrLogLock = new object();

        private Panel statusPanel;
        private Label lblStatus;
        private Label lblCount;
        private Label lblHint;
        private Label lblLastHeard;
        private ListBox lstLog;
        private Button btnToggle;
        private Button btnTestVoice;
        private Button btnSettings;
        private TextBox txtTest;

        private bool listening;
        private bool reallyExit;
        private bool balloonShown;
        private bool startMinimized;
        private Color statusDotColor = GrayDot;
        private string lastError;

        private DateTime lastAlertTime = DateTime.MinValue;
        private int alertCount;
        private string lastReminder = "";
        private Random random = new Random();

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public MainForm(bool startMinimized)
        {
            this.startMinimized = startMinimized;
            settings = SettingsData.Load();
            matcher = new ProfanityMatcher();
            matcher.Load(settings.Words);

            BuildUi();
            InitSpeech();
            InitTimers();
            InitTray();
            UpdateUi();
        }

        private Font UiFont(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style);
        }

        private void BuildUi()
        {
            this.Text = WindowTitle;
            this.AutoScaleDimensions = new SizeF(96F, 96F);
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.ClientSize = new Size(600, 606);
            this.FormBorderStyle = FormBorderStyle.FixedSingle;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = BgColor;
            this.Font = UiFont(9F, FontStyle.Regular);
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Label lblTitle = new Label();
            lblTitle.Text = "别骂了";
            lblTitle.Font = UiFont(22F, FontStyle.Bold);
            lblTitle.ForeColor = TextPrimary;
            lblTitle.BackColor = Color.Transparent;
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(24, 12);
            this.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "中文语音脏话提醒器 · 大肥鱼同款萌系语音提醒";
            lblSub.Font = UiFont(9F, FontStyle.Regular);
            lblSub.ForeColor = Color.FromArgb(160, 166, 188);
            lblSub.BackColor = Color.Transparent;
            lblSub.AutoSize = true;
            lblSub.Location = new Point(28, 58);
            this.Controls.Add(lblSub);

            Label lblBadge = new Label();
            lblBadge.Text = "本地离线 · 不录音";
            lblBadge.Font = UiFont(8.5F, FontStyle.Regular);
            lblBadge.ForeColor = TextDim;
            lblBadge.BackColor = Color.Transparent;
            lblBadge.AutoSize = false;
            lblBadge.Size = new Size(170, 20);
            lblBadge.TextAlign = ContentAlignment.MiddleRight;
            lblBadge.Location = new Point(406, 22);
            this.Controls.Add(lblBadge);

            statusPanel = new Panel();
            statusPanel.Location = new Point(24, 92);
            statusPanel.Size = new Size(552, 108);
            statusPanel.BackColor = PanelNormal;
            statusPanel.Paint += StatusPanel_Paint;
            this.Controls.Add(statusPanel);

            lblStatus = new Label();
            lblStatus.Text = "已暂停监听";
            lblStatus.Font = UiFont(14F, FontStyle.Bold);
            lblStatus.ForeColor = TextPrimary;
            lblStatus.BackColor = Color.Transparent;
            lblStatus.AutoSize = true;
            lblStatus.Location = new Point(48, 14);
            statusPanel.Controls.Add(lblStatus);

            lblCount = new Label();
            lblCount.Text = "";
            lblCount.Font = UiFont(9F, FontStyle.Regular);
            lblCount.ForeColor = TextMuted;
            lblCount.BackColor = Color.Transparent;
            lblCount.AutoSize = true;
            lblCount.Location = new Point(48, 48);
            statusPanel.Controls.Add(lblCount);

            lblHint = new Label();
            lblHint.Text = "";
            lblHint.Font = UiFont(8.5F, FontStyle.Regular);
            lblHint.ForeColor = TextDim;
            lblHint.BackColor = Color.Transparent;
            lblHint.AutoSize = false;
            lblHint.Size = new Size(500, 34);
            lblHint.Location = new Point(48, 72);
            statusPanel.Controls.Add(lblHint);

            btnToggle = MakeButton("开始监听", 24, 214, 176, 44);
            btnToggle.Font = UiFont(11F, FontStyle.Bold);
            btnToggle.Click += delegate { ToggleListening(); };

            btnTestVoice = MakeButton("试听语音提醒", 212, 214, 164, 44);
            btnTestVoice.Click += delegate { TestVoice(); };

            btnSettings = MakeButton("设置", 388, 214, 188, 44);
            btnSettings.Click += delegate { OpenSettings(); };

            Label lblSection = new Label();
            lblSection.Text = "提醒记录";
            lblSection.Font = UiFont(10F, FontStyle.Bold);
            lblSection.ForeColor = Color.FromArgb(201, 205, 220);
            lblSection.BackColor = Color.Transparent;
            lblSection.AutoSize = true;
            lblSection.Location = new Point(24, 276);
            this.Controls.Add(lblSection);

            lblLastHeard = new Label();
            lblLastHeard.Text = "最近识别：—";
            lblLastHeard.Font = UiFont(9F, FontStyle.Regular);
            lblLastHeard.ForeColor = TextMuted;
            lblLastHeard.BackColor = Color.Transparent;
            lblLastHeard.AutoSize = false;
            lblLastHeard.Size = new Size(326, 22);
            lblLastHeard.TextAlign = ContentAlignment.MiddleRight;
            lblLastHeard.AutoEllipsis = true;
            lblLastHeard.Location = new Point(250, 277);
            this.Controls.Add(lblLastHeard);

            lstLog = new ListBox();
            lstLog.Location = new Point(24, 304);
            lstLog.Size = new Size(552, 176);
            lstLog.BackColor = Color.FromArgb(26, 29, 41);
            lstLog.ForeColor = Color.FromArgb(214, 218, 230);
            lstLog.BorderStyle = BorderStyle.None;
            lstLog.Font = UiFont(9.5F, FontStyle.Regular);
            lstLog.IntegralHeight = false;
            lstLog.HorizontalScrollbar = false;
            this.Controls.Add(lstLog);

            Label lblTest = new Label();
            lblTest.Text = "文字测试";
            lblTest.Font = UiFont(9.5F, FontStyle.Regular);
            lblTest.ForeColor = Color.FromArgb(160, 166, 188);
            lblTest.BackColor = Color.Transparent;
            lblTest.AutoSize = true;
            lblTest.Location = new Point(24, 496);
            this.Controls.Add(lblTest);

            txtTest = new TextBox();
            txtTest.Location = new Point(96, 490);
            txtTest.Size = new Size(340, 28);
            txtTest.BackColor = Color.FromArgb(26, 29, 41);
            txtTest.ForeColor = TextPrimary;
            txtTest.BorderStyle = BorderStyle.FixedSingle;
            txtTest.Font = UiFont(10F, FontStyle.Regular);
            txtTest.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    TestTypedText();
                }
            };
            this.Controls.Add(txtTest);

            Button btnTestText = MakeButton("检测文字", 444, 488, 132, 34);
            btnTestText.Font = UiFont(9.5F, FontStyle.Regular);
            btnTestText.Click += delegate { TestTypedText(); };

            Label lblTip = new Label();
            lblTip.Text = "输入一句话测试词库；或直接对着麦克风说话。";
            lblTip.Font = UiFont(8.5F, FontStyle.Regular);
            lblTip.ForeColor = TextDim;
            lblTip.BackColor = Color.Transparent;
            lblTip.AutoSize = true;
            lblTip.Location = new Point(24, 532);
            this.Controls.Add(lblTip);

            Label lblFooter = new Label();
            lblFooter.Text = "关闭窗口默认最小化到托盘继续监听（可在设置中修改）\n双击托盘图标或再次打开快捷方式即可返回主界面";
            lblFooter.Font = UiFont(8.5F, FontStyle.Regular);
            lblFooter.ForeColor = Color.FromArgb(95, 102, 122);
            lblFooter.BackColor = Color.Transparent;
            lblFooter.AutoSize = false;
            lblFooter.Size = new Size(552, 40);
            lblFooter.Location = new Point(24, 558);
            this.Controls.Add(lblFooter);
        }

        private Button MakeButton(string text, int x, int y, int w, int h)
        {
            Button b = new Button();
            b.Text = text;
            b.Location = new Point(x, y);
            b.Size = new Size(w, h);
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = Color.FromArgb(42, 46, 64);
            b.ForeColor = Color.FromArgb(230, 232, 240);
            b.Font = UiFont(10F, FontStyle.Regular);
            b.Cursor = Cursors.Hand;
            b.TabStop = false;
            this.Controls.Add(b);
            return b;
        }

        private void StatusPanel_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(PanelBorder))
            {
                g.DrawRectangle(pen, 0, 0, statusPanel.Width - 1, statusPanel.Height - 1);
            }
            using (SolidBrush ring = new SolidBrush(Color.FromArgb(42, statusDotColor)))
            {
                g.FillEllipse(ring, 19, 21, 20, 20);
            }
            using (SolidBrush dot = new SolidBrush(statusDotColor))
            {
                g.FillEllipse(dot, 22, 24, 14, 14);
            }
        }

        private void InitSpeech()
        {
            EnsureSynth();
        }

        private void EnsureSynth()
        {
            if (synth != null) return;
            try
            {
                SpeechSynthesizer s = new SpeechSynthesizer();
                bool selected = false;
                foreach (InstalledVoice v in s.GetInstalledVoices())
                {
                    if (v.Enabled && v.VoiceInfo.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                    {
                        s.SelectVoice(v.VoiceInfo.Name);
                        selected = true;
                        break;
                    }
                }
                if (!selected)
                {
                    try { s.SelectVoiceByHints(VoiceGender.Female, VoiceAge.Adult, 0, new CultureInfo("zh-CN")); } catch { }
                }
                s.SetOutputToDefaultAudioDevice();
                s.Rate = settings.VoiceRate;
                s.Volume = 100;
                synth = s;
            }
            catch
            {
                synth = null;
            }
        }

        private void UpdateSynthSettings()
        {
            if (synth == null)
            {
                EnsureSynth();
                return;
            }
            try
            {
                synth.Rate = settings.VoiceRate;
                synth.Volume = 100;
            }
            catch { }
        }

        private void InitTimers()
        {
            restartTimer = new System.Windows.Forms.Timer();
            restartTimer.Interval = 1000;
            restartTimer.Tick += RestartTimer_Tick;

            flashTimer = new System.Windows.Forms.Timer();
            flashTimer.Interval = 1100;
            flashTimer.Tick += delegate(object s, EventArgs e)
            {
                flashTimer.Stop();
                statusPanel.BackColor = PanelNormal;
                statusPanel.Invalidate(true);
            };
        }

        private void InitTray()
        {
            Icon appIcon = null;
            try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            if (appIcon == null) appIcon = SystemIcons.Application;

            trayMenu = new ContextMenuStrip();
            ToolStripMenuItem miShow = new ToolStripMenuItem("显示主界面");
            miShow.Click += delegate { ShowFromTray(); };
            trayToggleItem = new ToolStripMenuItem("开始监听");
            trayToggleItem.Click += delegate { ToggleListening(); };
            ToolStripMenuItem miExit = new ToolStripMenuItem("退出");
            miExit.Click += delegate { ExitApplication(); };

            trayMenu.Items.Add(miShow);
            trayMenu.Items.Add(trayToggleItem);
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add(miExit);

            tray = new NotifyIcon();
            tray.Icon = appIcon;
            tray.Text = "别骂了";
            tray.ContextMenuStrip = trayMenu;
            tray.DoubleClick += delegate { ShowFromTray(); };
            tray.Visible = true;
        }

        public void ShowFromTray()
        {
            if (IsDisposed) return;
            if (!Visible) Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            ShowInTaskbar = true;
            Activate();
            BringToFront();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            ApplyAutoStart();
            if (startMinimized)
            {
                BeginInvoke(new MethodInvoker(delegate { Hide(); }));
            }
            if (settings.AutoListenOnStart)
            {
                BeginInvoke(new MethodInvoker(delegate
                {
                    if (!listening && !IsDisposed) StartEngine();
                }));
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            RegisterHotKey(this.Handle, HOTKEY_ID, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.S);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            try { UnregisterHotKey(this.Handle, HOTKEY_ID); } catch { }
            base.OnHandleDestroyed(e);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && m.WParam.ToInt32() == HOTKEY_ID)
            {
                ToggleListening();
                return;
            }
            base.WndProc(ref m);
        }

        private void ApplyAutoStart()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (key == null) return;
                    if (settings.AutoStartWithWindows)
                    {
                        key.SetValue("SwearGuard", "\"" + Application.ExecutablePath + "\" --minimized");
                    }
                    else
                    {
                        key.DeleteValue("SwearGuard", false);
                    }
                }
            }
            catch { }
        }

        private void ToggleListening()
        {
            if (listening) StopEngine();
            else StartEngine();
        }

        private bool CreateEngine()
        {
            RecognizerInfo ri = null;
            try
            {
                foreach (RecognizerInfo r in SpeechRecognitionEngine.InstalledRecognizers())
                {
                    if (r.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                    {
                        ri = r;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                lastError = "读取语音识别引擎失败：" + ex.Message;
                return false;
            }
            if (ri == null)
            {
                lastError = "系统没有安装中文语音识别引擎。请到 Windows 设置 → 时间和语言 → 语言，安装中文语音识别后重试。";
                return false;
            }

            try
            {
                SpeechRecognitionEngine eng = new SpeechRecognitionEngine(ri);

                DictationGrammar dict = new DictationGrammar();
                dict.Name = "Dictation";
                eng.LoadGrammar(dict);

                try
                {
                    List<string> choiceList = new List<string>();
                    HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (string w in matcher.Words)
                    {
                        string nw = ProfanityMatcher.Normalize(w);
                        if (nw.Length < 1 || nw.Length > 5) continue;
                        bool hasAscii = false;
                        for (int i = 0; i < nw.Length; i++)
                        {
                            if (nw[i] >= 'A' && nw[i] <= 'Z') { hasAscii = true; break; }
                        }
                        if (hasAscii) continue;
                        if (seen.Add(nw)) choiceList.Add(w);
                    }
                    if (choiceList.Count > 0)
                    {
                        Choices choices = new Choices(choiceList.ToArray());
                        GrammarBuilder gb = new GrammarBuilder(choices);
                        Grammar g = new Grammar(gb);
                        g.Name = "BadWords";
                        eng.LoadGrammar(g);
                    }
                }
                catch { }

                eng.SpeechRecognized += Engine_SpeechRecognized;
                eng.RecognizeCompleted += Engine_RecognizeCompleted;
                engine = eng;
                return true;
            }
            catch (Exception ex)
            {
                lastError = "创建语音识别引擎失败：" + ex.Message;
                return false;
            }
        }

        private void StartEngine()
        {
            if (listening) return;
            if (AsrAvailable())
            {
                if (TryStartAsr())
                {
                    listening = true;
                    asrHadError = false;
                    lastError = null;
                    UpdateUi();
                    return;
                }
            }
            if (engine == null)
            {
                if (!CreateEngine())
                {
                    UpdateUi();
                    return;
                }
            }
            try
            {
                engine.SetInputToDefaultAudioDevice();
                engine.RecognizeAsync(RecognizeMode.Multiple);
                listening = true;
                lastError = null;
            }
            catch (Exception ex)
            {
                listening = false;
                lastError = "启动监听失败：" + ex.Message;
            }
            UpdateUi();
        }

        private void StopEngine()
        {
            if (!listening) { UpdateUi(); return; }
            listening = false;
            if (restartTimer != null) restartTimer.Stop();
            StopAsrWorker();
            SpeechRecognitionEngine old = engine;
            engine = null;
            try
            {
                if (old != null)
                {
                    old.SpeechRecognized -= Engine_SpeechRecognized;
                    old.RecognizeCompleted -= Engine_RecognizeCompleted;
                    old.RecognizeAsyncCancel();
                    old.Dispose();
                }
            }
            catch { }
            UpdateUi();
        }

        private void DisposeEngine()
        {
            StopEngine();
            SpeechRecognitionEngine old = engine;
            engine = null;
            try { if (old != null) old.Dispose(); } catch { }
        }

        private void RestartTimer_Tick(object sender, EventArgs e)
        {
            restartTimer.Stop();
            if (!listening) return;
            if (AsrAvailable())
            {
                if (asrProcess == null)
                {
                    if (TryStartAsr())
                    {
                        asrHadError = false;
                        lastError = null;
                        UpdateUi();
                    }
                }
                return;
            }
            try
            {
                if (engine == null)
                {
                    if (!CreateEngine()) { UpdateUi(); return; }
                }
                engine.SetInputToDefaultAudioDevice();
                engine.RecognizeAsync(RecognizeMode.Multiple);
                lastError = null;
            }
            catch (Exception ex)
            {
                lastError = "重连麦克风失败：" + ex.Message;
                restartTimer.Start();
            }
            UpdateUi();
        }

        private void Engine_SpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            if (e.Result == null) return;
            string text = e.Result.Text;
            if (string.IsNullOrEmpty(text)) return;
            string gname = e.Result.Grammar != null && e.Result.Grammar.Name != null ? e.Result.Grammar.Name : "";
            float conf = e.Result.Confidence;

            if (gname == "Dictation")
            {
                PostUi(delegate { ShowHeard(text); });
                if (conf < 0.2F) return;
                List<string> matches = matcher.Match(text);
                if (matches.Count == 0) return;
                ProcessInUi(matches, text);
            }
            else if (gname == "BadWords")
            {
                if (conf < 0.45F) return;
                List<string> matches = matcher.Match(text);
                if (matches.Count == 0) matches.Add(text);
                PostUi(delegate { ShowHeard(text); });
                ProcessInUi(matches, text);
            }
        }

        private void ProcessInUi(List<string> matches, string raw)
        {
            List<string> copy = new List<string>(matches);
            string rawCopy = raw;
            PostUi(delegate { ProcessDetection(copy, rawCopy, false); });
        }

        private void Engine_RecognizeCompleted(object sender, RecognizeCompletedEventArgs e)
        {
            SpeechRecognitionEngine captured = sender as SpeechRecognitionEngine;
            Exception err = e.Error;
            PostUi(delegate
            {
                if (!ReferenceEquals(captured, engine)) return;
                if (!listening) return;
                if (err != null) lastError = "麦克风监听中断：" + err.Message;
                else lastError = null;
                UpdateUi();
                restartTimer.Stop();
                restartTimer.Start();
            });
        }

        private void PostUi(MethodInvoker action)
        {
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(action);
            }
            catch { }
        }

        private void ShowHeard(string text)
        {
            if (lblLastHeard == null) return;
            lblLastHeard.Text = "最近识别：" + Truncate(text, 22);
            lblLastHeard.ForeColor = Color.FromArgb(160, 166, 188);
        }

        private void ProcessDetection(List<string> matches, string raw, bool force)
        {
            DateTime now = DateTime.Now;
            bool suppressed = !force && (now - lastAlertTime).TotalSeconds < settings.CooldownSeconds;
            string reminder = "";
            if (!suppressed)
            {
                lastAlertTime = now;
                alertCount++;
                reminder = PickReminder();
            }

            string words = string.Join("、", matches.ToArray());
            string statusText;
            if (!suppressed) statusText = settings.VoiceEnabled ? "已语音播报" : "已记录";
            else statusText = "冷却中，未播报";

            string item = now.ToString("HH:mm:ss") + "  「" + words + "」  " + statusText;
            if (!string.IsNullOrEmpty(raw) && ProfanityMatcher.Normalize(raw) != ProfanityMatcher.Normalize(words))
            {
                item += "  ← " + Truncate(raw, 14);
            }
            lstLog.Items.Insert(0, item);
            if (lstLog.Items.Count > 200) lstLog.Items.RemoveAt(lstLog.Items.Count - 1);

            AppendLog(now, matches, raw, suppressed);
            UpdateCountLabel();
            FlashStatus();

            if (!suppressed && settings.VoiceEnabled) Speak(reminder);
        }

        private void AppendLog(DateTime now, List<string> matches, string raw, bool suppressed)
        {
            try
            {
                string line = now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" +
                              string.Join("、", matches.ToArray()) + "\t" +
                              (suppressed ? "cool" : "alert") + "\t" +
                              (raw == null ? "" : raw.Replace("\r", " ").Replace("\n", " "));
                File.AppendAllText(SettingsData.LogPath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private string PickReminder()
        {
            List<string> list = settings.Reminders;
            if (list == null || list.Count == 0) return "请注意文明用语。";
            if (list.Count == 1)
            {
                lastReminder = list[0];
                return list[0];
            }
            string pick = list[random.Next(list.Count)];
            int guard = 0;
            while (pick == lastReminder && guard++ < 8)
            {
                pick = list[random.Next(list.Count)];
            }
            lastReminder = pick;
            return pick;
        }

        private bool Speak(string text)
        {
            try
            {
                if (VoicePlayer.TryPlayClip(text)) return true;
                if (synth == null) EnsureSynth();
                if (synth == null) return false;
                synth.SpeakAsyncCancelAll();
                synth.SpeakAsync(text);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void TestVoice()
        {
            string reminder = PickReminder();
            if (!Speak(reminder))
            {
                MessageBox.Show(this, "语音播报不可用：系统没有可用的中文语音或音频输出设备异常。",
                    "别骂了", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void TestTypedText()
        {
            string text = txtTest.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            List<string> matches = matcher.Match(text);
            if (matches.Count == 0)
            {
                lblLastHeard.Text = "文字测试：未检测到脏话";
                lblLastHeard.ForeColor = ListenGreen;
                return;
            }
            ShowHeard(text);
            ProcessDetection(matches, text, true);
        }

        private void FlashStatus()
        {
            statusPanel.BackColor = PanelFlash;
            statusPanel.Invalidate(true);
            flashTimer.Stop();
            flashTimer.Start();
        }

        private void UpdateCountLabel()
        {
            lblCount.Text = "已语音提醒 " + alertCount + " 次 · 冷却 " + settings.CooldownSeconds + " 秒 · 热键 Ctrl+Alt+S";
        }

        private void UpdateUi()
        {
            if (lblStatus == null) return;

            if (listening)
            {
                if (asrStarting)
                {
                    lblStatus.Text = "正在加载语音识别模型…";
                    lblHint.Text = usingQwen
                        ? "使用本地 Qwen3-ASR（支持普通话口音与中文方言），首次加载需十几秒。"
                        : "使用本地 Whisper 模型识别中文，首次启动需要几秒到十几秒。";
                    statusDotColor = ErrorOrange;
                }
                else if (!string.IsNullOrEmpty(lastError))
                {
                    lblStatus.Text = "正在重新连接麦克风…";
                    lblHint.Text = lastError;
                    statusDotColor = ErrorOrange;
                }
                else
                {
                    lblStatus.Text = "正在监听麦克风…";
                    lblHint.Text = asrProcess != null
                        ? (usingQwen
                            ? "本地 Qwen3-ASR 语音识别运行中；识别结果和提醒记录会显示在下方。"
                            : "本地 Whisper 语音识别运行中；识别结果和提醒记录会显示在下方。")
                        : "对着麦克风说话即可；识别结果和提醒记录会显示在下方。";
                    statusDotColor = ListenGreen;
                }
            }
            else if (!string.IsNullOrEmpty(lastError))
            {
                lblStatus.Text = "监听出错";
                lblHint.Text = lastError;
                statusDotColor = ErrorOrange;
            }
            else
            {
                lblStatus.Text = "已暂停监听";
                lblHint.Text = "点击“开始监听”后，对着麦克风说话即可。";
                statusDotColor = GrayDot;
            }

            statusPanel.Invalidate(true);
            UpdateCountLabel();

            btnToggle.Text = listening ? "暂停监听" : "开始监听";
            btnToggle.BackColor = listening ? Color.FromArgb(36, 58, 53) : AccentRed;
            btnToggle.ForeColor = listening ? Color.FromArgb(169, 255, 214) : Color.White;

            if (tray != null)
            {
                tray.Text = listening ? "别骂了 - 正在监听" : "别骂了 - 已暂停";
                if (trayToggleItem != null) trayToggleItem.Text = listening ? "暂停监听" : "开始监听";
            }
        }

        private void OpenSettings()
        {
            using (SettingsForm f = new SettingsForm(settings))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                bool wasListening = listening;
                if (wasListening) StopEngine();
                try
                {
                    settings.Save();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "保存配置失败：" + ex.Message, "别骂了",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                ApplyAutoStart();
                matcher.Load(settings.Words);
                DisposeEngine();
                UpdateSynthSettings();
                if (wasListening) StartEngine();
                UpdateUi();
            }
        }

        private void ExitApplication()
        {
            reallyExit = true;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            bool systemClosing = e.CloseReason == CloseReason.WindowsShutDown || e.CloseReason == CloseReason.TaskManagerClosing;
            if (!reallyExit && settings.MinimizeToTrayOnClose && !systemClosing)
            {
                e.Cancel = true;
                Hide();
                if (!balloonShown)
                {
                    balloonShown = true;
                    try
                    {
                        tray.ShowBalloonTip(2500, "别骂了", "已最小化到托盘，继续在后台监听。双击托盘图标可重新打开。", ToolTipIcon.Info);
                    }
                    catch { }
                }
                return;
            }
            Cleanup();
            base.OnFormClosing(e);
        }

        private void Cleanup()
        {
            listening = false;
            if (restartTimer != null) restartTimer.Stop();
            if (flashTimer != null) flashTimer.Stop();
            StopAsrWorker();
            try
            {
                if (engine != null)
                {
                    engine.SpeechRecognized -= Engine_SpeechRecognized;
                    engine.RecognizeCompleted -= Engine_RecognizeCompleted;
                    engine.RecognizeAsyncCancel();
                    engine.Dispose();
                    engine = null;
                }
            }
            catch { }
            VoicePlayer.Stop();
            try
            {
                if (synth != null)
                {
                    synth.SpeakAsyncCancelAll();
                    synth.Dispose();
                    synth = null;
                }
            }
            catch { }
            try
            {
                if (tray != null)
                {
                    tray.Visible = false;
                    tray.Dispose();
                    tray = null;
                }
            }
            catch { }
        }

        private static string AsrRoot
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "asr"); }
        }

        private static string AsrPython
        {
            get { return Path.Combine(AsrRoot, "python", "python.exe"); }
        }

        private static string AsrWorkerScript
        {
            get { return Path.Combine(AsrRoot, "worker.py"); }
        }

        private static string AsrWorkerQwenScript
        {
            get { return Path.Combine(AsrRoot, "worker_qwen.py"); }
        }

        private static string AsrQwenDepsDir
        {
            get { return Path.Combine(AsrRoot, "qwen_deps"); }
        }

        private static string AsrQwenModelDir
        {
            get { return Path.Combine(AsrRoot, "models", "Qwen3-ASR-1.7B"); }
        }

        private static bool AsrQwenAvailable()
        {
            try
            {
                return File.Exists(AsrWorkerQwenScript)
                    && Directory.Exists(AsrQwenDepsDir)
                    && File.Exists(Path.Combine(AsrQwenDepsDir, "torch", "__init__.py"))
                    && File.Exists(Path.Combine(AsrQwenDepsDir, "transformers", "__init__.py"))
                    && File.Exists(Path.Combine(AsrQwenDepsDir, "qwen_asr", "__init__.py"))
                    && File.Exists(Path.Combine(AsrQwenModelDir, "model.safetensors.index.json"))
                    && File.Exists(Path.Combine(AsrQwenModelDir, "model-00001-of-00002.safetensors"))
                    && File.Exists(Path.Combine(AsrQwenModelDir, "model-00002-of-00002.safetensors"))
                    && File.Exists(Path.Combine(AsrRoot, "python", "python.exe"));
            }
            catch { return false; }
        }

        private static bool AsrWhisperAvailable()
        {
            try
            {
                return File.Exists(AsrPython)
                    && File.Exists(AsrWorkerScript)
                    && Directory.Exists(Path.Combine(AsrRoot, "pydeps"));
            }
            catch { return false; }
        }

        private bool AsrAvailable()
        {
            return (!qwenFailed && AsrQwenAvailable()) || AsrWhisperAvailable();
        }

        private bool TryStartAsr()
        {
            if (asrProcess != null) return true;
            bool useQwen = false;
            try
            {
                useQwen = !qwenFailed && AsrQwenAvailable();
                string model = useQwen
                    ? "Qwen3-ASR-1.7B"
                    : (string.IsNullOrEmpty(settings.AsrModel) ? "small" : settings.AsrModel.Trim());
                string worker = useQwen ? AsrWorkerQwenScript : AsrWorkerScript;
                string modelsDir = Path.Combine(AsrRoot, "models");
                if (!Directory.Exists(modelsDir)) Directory.CreateDirectory(modelsDir);
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = AsrPython;
                psi.Arguments = "\"" + worker + "\" --model \"" + model + "\" --models-dir \"" + modelsDir + "\" --watch-stdin";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardInput = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                psi.WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory;
                psi.EnvironmentVariables["PYTHONPATH"] = useQwen ? AsrQwenDepsDir : Path.Combine(AsrRoot, "pydeps");
                psi.EnvironmentVariables["PYTHONUTF8"] = "1";
                psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                psi.EnvironmentVariables["HF_HUB_DISABLE_SYMLINKS_WARNING"] = "1";
                if (useQwen)
                {
                    psi.EnvironmentVariables["HF_HUB_OFFLINE"] = "1";
                    psi.EnvironmentVariables["TRANSFORMERS_OFFLINE"] = "1";
                    psi.EnvironmentVariables["HF_HOME"] = Path.Combine(AsrRoot, "hf_home");
                    psi.EnvironmentVariables["TOKENIZERS_PARALLELISM"] = "false";
                    psi.EnvironmentVariables["SWEAR_QWEN_DEPS"] = AsrQwenDepsDir;
                }
                Process p = new Process();
                p.StartInfo = psi;
                p.EnableRaisingEvents = true;
                p.OutputDataReceived += Asr_OutputDataReceived;
                p.ErrorDataReceived += Asr_ErrorDataReceived;
                p.Exited += Asr_Exited;
                p.Start();
                asrProcess = p;
                asrStarting = true;
                usingQwen = useQwen;
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();
                return true;
            }
            catch (Exception ex)
            {
                asrProcess = null;
                asrStarting = false;
                lastError = "启动 " + (useQwen ? "Qwen3-ASR" : "Whisper") + " 识别引擎失败：" + ex.Message;
                return false;
            }
        }

        private void StopAsrWorker()
        {
            Process p = asrProcess;
            asrProcess = null;
            asrStarting = false;
            if (p == null) return;
            try
            {
                p.OutputDataReceived -= Asr_OutputDataReceived;
                p.ErrorDataReceived -= Asr_ErrorDataReceived;
                p.Exited -= Asr_Exited;
                if (!p.HasExited) p.Kill();
            }
            catch { }
            try { p.Dispose(); } catch { }
        }

        private void Asr_OutputDataReceived(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            Process captured = sender as Process;
            string line = e.Data;
            int tab = line.IndexOf('\t');
            string kind = tab < 0 ? line : line.Substring(0, tab);
            string val = tab < 0 ? "" : line.Substring(tab + 1);
            if (kind == "TEXT")
            {
                PostUi(delegate { if (ReferenceEquals(captured, asrProcess)) HandleAsrText(val); });
            }
            else if (kind == "READY")
            {
                PostUi(delegate
                {
                    if (!ReferenceEquals(captured, asrProcess)) return;
                    asrStarting = false;
                    lastError = null;
                    UpdateUi();
                });
            }
            else if (kind == "ERROR")
            {
                PostUi(delegate
                {
                    if (!ReferenceEquals(captured, asrProcess)) return;
                    asrStarting = false;
                    asrHadError = true;
                    lastError = (usingQwen ? "Qwen3-ASR" : "Whisper") + " 引擎错误：" + val;
                    UpdateUi();
                });
            }
        }

        private void Asr_ErrorDataReceived(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            try
            {
                lock (asrLogLock)
                {
                    File.AppendAllText(Path.Combine(SettingsData.DataDir, "asr.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\t" + e.Data + Environment.NewLine,
                        Encoding.UTF8);
                }
            }
            catch { }
        }

        private void Asr_Exited(object sender, EventArgs e)
        {
            Process captured = sender as Process;
            PostUi(delegate
            {
                if (!ReferenceEquals(captured, asrProcess)) return;
                asrProcess = null;
                asrStarting = false;
                try { captured.Dispose(); } catch { }
                if (!listening) { UpdateUi(); return; }
                if (asrHadError)
                {
                    if (usingQwen && AsrWhisperAvailable())
                    {
                        qwenFailed = true;
                        asrHadError = false;
                        lastError = "Qwen3-ASR 引擎异常，已自动切换回 Whisper 识别…";
                        UpdateUi();
                        restartTimer.Stop();
                        restartTimer.Start();
                        return;
                    }
                    listening = false;
                    UpdateUi();
                    return;
                }
                lastError = "语音识别引擎已退出，正在重新启动…";
                UpdateUi();
                restartTimer.Stop();
                restartTimer.Start();
            });
        }

        private void HandleAsrText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (asrHadError || !string.IsNullOrEmpty(lastError))
            {
                asrHadError = false;
                lastError = null;
                UpdateUi();
            }
            ShowHeard(text);
            List<string> matches = matcher.Match(text);
            if (matches.Count == 0) return;
            ProcessDetection(matches, text, false);
        }

        private static string Truncate(string text, int max)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string t = text.Replace("\r", " ").Replace("\n", " ").Trim();
            if (t.Length <= max) return t;
            return t.Substring(0, max) + "…";
        }
    }
}
