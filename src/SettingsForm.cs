using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Speech.Synthesis;
using System.Text;
using System.Windows.Forms;

namespace SwearGuard
{
    public class SettingsForm : Form
    {
        private SettingsData settings;
        private NumericUpDown nudCooldown;
        private CheckBox chkVoice;
        private CheckBox chkAutoListen;
        private CheckBox chkMinTray;
        private CheckBox chkAutoStart;
        private TrackBar tbRate;
        private Label lblRate;
        private TextBox txtWords;
        private TextBox txtReminders;

        public SettingsForm(SettingsData s)
        {
            settings = s;
            BuildUi();
            LoadValues();
        }

        private Font UiFont(float size, FontStyle style)
        {
            return new Font("Microsoft YaHei UI", size, style);
        }

        private void BuildUi()
        {
            this.Text = "设置 - 别骂了";
            this.AutoScaleDimensions = new SizeF(96F, 96F);
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.ClientSize = new Size(660, 565);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.Font = UiFont(9F, FontStyle.Regular);
            this.BackColor = SystemColors.Control;
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            TabControl tabs = new TabControl();
            tabs.Location = new Point(10, 10);
            tabs.Size = new Size(640, 492);
            tabs.Font = UiFont(9F, FontStyle.Regular);
            this.Controls.Add(tabs);

            TabPage pageGeneral = new TabPage("通用");
            pageGeneral.BackColor = SystemColors.Control;
            tabs.TabPages.Add(pageGeneral);

            Label lCooldown = new Label();
            lCooldown.Text = "冷却时间（秒，1-120）";
            lCooldown.AutoSize = true;
            lCooldown.Location = new Point(24, 28);
            pageGeneral.Controls.Add(lCooldown);

            nudCooldown = new NumericUpDown();
            nudCooldown.Minimum = 1;
            nudCooldown.Maximum = 120;
            nudCooldown.Location = new Point(270, 24);
            nudCooldown.Size = new Size(120, 28);
            pageGeneral.Controls.Add(nudCooldown);

            chkVoice = new CheckBox();
            chkVoice.Text = "检测到脏话时语音播报";
            chkVoice.AutoSize = true;
            chkVoice.Location = new Point(24, 70);
            pageGeneral.Controls.Add(chkVoice);

            chkAutoListen = new CheckBox();
            chkAutoListen.Text = "启动时自动开始监听";
            chkAutoListen.AutoSize = true;
            chkAutoListen.Location = new Point(24, 108);
            pageGeneral.Controls.Add(chkAutoListen);

            chkMinTray = new CheckBox();
            chkMinTray.Text = "关闭窗口时最小化到托盘继续监听";
            chkMinTray.AutoSize = true;
            chkMinTray.Location = new Point(24, 146);
            pageGeneral.Controls.Add(chkMinTray);

            chkAutoStart = new CheckBox();
            chkAutoStart.Text = "开机自动启动（登录后后台运行）";
            chkAutoStart.AutoSize = true;
            chkAutoStart.Location = new Point(24, 184);
            pageGeneral.Controls.Add(chkAutoStart);

            Label lRate = new Label();
            lRate.Text = "备用系统语音语速（慢 → 快）";
            lRate.AutoSize = true;
            lRate.Location = new Point(24, 232);
            pageGeneral.Controls.Add(lRate);

            tbRate = new TrackBar();
            tbRate.Minimum = -3;
            tbRate.Maximum = 3;
            tbRate.SmallChange = 1;
            tbRate.LargeChange = 1;
            tbRate.TickFrequency = 1;
            tbRate.TickStyle = TickStyle.BottomRight;
            tbRate.AutoSize = false;
            tbRate.Location = new Point(270, 222);
            tbRate.Size = new Size(220, 46);
            tbRate.Scroll += delegate { UpdateRateLabel(); };
            pageGeneral.Controls.Add(tbRate);

            lblRate = new Label();
            lblRate.AutoSize = true;
            lblRate.Location = new Point(504, 232);
            pageGeneral.Controls.Add(lblRate);

            Label lData = new Label();
            lData.Text = "词库、提醒语和设置都保存在程序目录的 data 文件夹：";
            lData.AutoSize = true;
            lData.Location = new Point(24, 288);
            pageGeneral.Controls.Add(lData);

            Label lDataPath = new Label();
            lDataPath.Text = SettingsData.DataDir;
            lDataPath.AutoSize = false;
            lDataPath.Size = new Size(580, 22);
            lDataPath.Location = new Point(24, 314);
            lDataPath.AutoEllipsis = true;
            pageGeneral.Controls.Add(lDataPath);

            Button btnOpenDir = new Button();
            btnOpenDir.Text = "打开数据文件夹";
            btnOpenDir.Location = new Point(24, 346);
            btnOpenDir.Size = new Size(160, 32);
            btnOpenDir.BackColor = SystemColors.Control;
            btnOpenDir.Click += delegate
            {
                try { Process.Start("explorer.exe", SettingsData.DataDir); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "打开文件夹失败：" + ex.Message, "别骂了",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            pageGeneral.Controls.Add(btnOpenDir);

            Label lHotkey = new Label();
            lHotkey.Text = "全局热键：Ctrl + Alt + S 开始 / 暂停监听";
            lHotkey.AutoSize = true;
            lHotkey.ForeColor = Color.FromArgb(90, 90, 90);
            lHotkey.Location = new Point(24, 396);
            pageGeneral.Controls.Add(lHotkey);

            Label lEngine = new Label();
            string asrRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "asr");
            bool qwenReady = File.Exists(Path.Combine(asrRoot, "worker_qwen.py"))
                && Directory.Exists(Path.Combine(asrRoot, "qwen_deps"))
                && File.Exists(Path.Combine(asrRoot, "qwen_deps", "torch", "__init__.py"))
                && File.Exists(Path.Combine(asrRoot, "qwen_deps", "transformers", "__init__.py"))
                && File.Exists(Path.Combine(asrRoot, "qwen_deps", "qwen_asr", "__init__.py"))
                && File.Exists(Path.Combine(asrRoot, "models", "Qwen3-ASR-1.7B", "model.safetensors.index.json"))
                && File.Exists(Path.Combine(asrRoot, "models", "Qwen3-ASR-1.7B", "model-00001-of-00002.safetensors"))
                && File.Exists(Path.Combine(asrRoot, "models", "Qwen3-ASR-1.7B", "model-00002-of-00002.safetensors"));
            lEngine.Text = qwenReady
                ? "语音识别：本地 Qwen3-ASR-1.7B（支持中文口音 / 方言，模型保存在程序目录）"
                : "语音识别：本地 Whisper " + settings.AsrModel + "（模型保存在程序目录）";
            lEngine.AutoSize = true;
            lEngine.ForeColor = Color.FromArgb(90, 90, 90);
            lEngine.Location = new Point(24, 424);
            pageGeneral.Controls.Add(lEngine);

            TabPage pageWords = new TabPage("词库");
            pageWords.BackColor = SystemColors.Control;
            tabs.TabPages.Add(pageWords);

            Label lWords = new Label();
            lWords.Text = "每行一个词，# 开头为注释。单字词只在整句只有该字时触发；带有前后缀的词默认避开常见误报。";
            lWords.AutoSize = false;
            lWords.Size = new Size(600, 40);
            lWords.Location = new Point(12, 10);
            pageWords.Controls.Add(lWords);

            txtWords = new TextBox();
            txtWords.Multiline = true;
            txtWords.AcceptsReturn = true;
            txtWords.ScrollBars = ScrollBars.Vertical;
            txtWords.WordWrap = false;
            txtWords.Font = UiFont(9.5F, FontStyle.Regular);
            txtWords.Location = new Point(12, 54);
            txtWords.Size = new Size(600, 366);
            pageWords.Controls.Add(txtWords);

            Button btnResetWords = new Button();
            btnResetWords.Text = "恢复默认词库";
            btnResetWords.Location = new Point(12, 430);
            btnResetWords.Size = new Size(150, 30);
            btnResetWords.BackColor = SystemColors.Control;
            btnResetWords.Click += delegate { FillDefaults(true); };
            pageWords.Controls.Add(btnResetWords);

            TabPage pageReminders = new TabPage("提醒语");
            pageReminders.BackColor = SystemColors.Control;
            tabs.TabPages.Add(pageReminders);

            Label lRem = new Label();
            lRem.Text = "每行一句，检测到脏话时会随机播放一句（避免连续重复）。# 开头为注释。";
            lRem.AutoSize = false;
            lRem.Size = new Size(600, 40);
            lRem.Location = new Point(12, 10);
            pageReminders.Controls.Add(lRem);

            txtReminders = new TextBox();
            txtReminders.Multiline = true;
            txtReminders.AcceptsReturn = true;
            txtReminders.ScrollBars = ScrollBars.Vertical;
            txtReminders.WordWrap = false;
            txtReminders.Font = UiFont(9.5F, FontStyle.Regular);
            txtReminders.Location = new Point(12, 54);
            txtReminders.Size = new Size(600, 366);
            pageReminders.Controls.Add(txtReminders);

            Button btnResetRem = new Button();
            btnResetRem.Text = "恢复默认提醒语";
            btnResetRem.Location = new Point(12, 430);
            btnResetRem.Size = new Size(150, 30);
            btnResetRem.BackColor = SystemColors.Control;
            btnResetRem.Click += delegate { FillDefaults(false); };
            pageReminders.Controls.Add(btnResetRem);

            Button btnTest = new Button();
            btnTest.Text = "试听语音";
            btnTest.Location = new Point(320, 518);
            btnTest.Size = new Size(100, 34);
            btnTest.BackColor = SystemColors.Control;
            btnTest.Click += OnTestVoice;
            this.Controls.Add(btnTest);

            Button btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Location = new Point(432, 518);
            btnCancel.Size = new Size(100, 34);
            btnCancel.BackColor = SystemColors.Control;
            btnCancel.DialogResult = DialogResult.Cancel;
            this.Controls.Add(btnCancel);

            Button btnOk = new Button();
            btnOk.Text = "保存";
            btnOk.Location = new Point(544, 518);
            btnOk.Size = new Size(100, 34);
            btnOk.BackColor = SystemColors.Control;
            btnOk.Click += OnOk;
            this.Controls.Add(btnOk);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        private void LoadValues()
        {
            nudCooldown.Value = Math.Max(1, Math.Min(120, settings.CooldownSeconds));
            chkVoice.Checked = settings.VoiceEnabled;
            chkAutoListen.Checked = settings.AutoListenOnStart;
            chkMinTray.Checked = settings.MinimizeToTrayOnClose;
            chkAutoStart.Checked = settings.AutoStartWithWindows;
            tbRate.Value = Math.Max(-3, Math.Min(3, settings.VoiceRate));
            UpdateRateLabel();

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 每行一个词，# 开头为注释。");
            foreach (string w in settings.Words) sb.AppendLine(w);
            txtWords.Text = sb.ToString();

            StringBuilder sb2 = new StringBuilder();
            sb2.AppendLine("# 每行一句提醒语，# 开头为注释。");
            foreach (string r in settings.Reminders) sb2.AppendLine(r);
            txtReminders.Text = sb2.ToString();
        }

        private void FillDefaults(bool words)
        {
            StringBuilder sb = new StringBuilder();
            if (words)
            {
                sb.AppendLine("# 每行一个词，# 开头为注释。");
                foreach (string w in ProfanityMatcher.DefaultWords) sb.AppendLine(w);
                txtWords.Text = sb.ToString();
            }
            else
            {
                sb.AppendLine("# 每行一句提醒语，# 开头为注释。");
                foreach (string r in SettingsData.DefaultReminders) sb.AppendLine(r);
                txtReminders.Text = sb.ToString();
            }
        }

        private void UpdateRateLabel()
        {
            if (lblRate == null) return;
            int v = tbRate.Value;
            if (v == 0) lblRate.Text = "正常";
            else if (v < 0) lblRate.Text = "慢 " + Math.Abs(v);
            else lblRate.Text = "快 " + v;
        }

        private static List<string> ParseLines(string text)
        {
            List<string> list = new List<string>();
            if (text == null) return list;
            string[] lines = text.Split(new string[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t.Length == 0) continue;
                if (t.StartsWith("#")) continue;
                list.Add(t);
            }
            return list;
        }

        private void OnOk(object sender, EventArgs e)
        {
            List<string> words = ParseLines(txtWords.Text);
            if (words.Count == 0)
            {
                MessageBox.Show(this, "词库不能为空，至少保留一个词。", "别骂了",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            List<string> reminders = ParseLines(txtReminders.Text);
            if (reminders.Count == 0)
            {
                MessageBox.Show(this, "提醒语不能为空，至少保留一条。", "别骂了",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            settings.CooldownSeconds = (int)nudCooldown.Value;
            settings.VoiceEnabled = chkVoice.Checked;
            settings.VoiceRate = tbRate.Value;
            settings.AutoListenOnStart = chkAutoListen.Checked;
            settings.MinimizeToTrayOnClose = chkMinTray.Checked;
            settings.AutoStartWithWindows = chkAutoStart.Checked;
            settings.Words = words;
            settings.Reminders = reminders;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        private void OnTestVoice(object sender, EventArgs e)
        {
            List<string> list = ParseLines(txtReminders.Text);
            if (list.Count == 0)
            {
                MessageBox.Show(this, "没有可试听的提醒语。", "别骂了",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (VoicePlayer.TryPlayClip(list[0])) return;
            try
            {
                using (SpeechSynthesizer s = new SpeechSynthesizer())
                {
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
                    s.Rate = tbRate.Value;
                    s.Volume = 100;
                    s.SetOutputToDefaultAudioDevice();
                    s.Speak(list[0]);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "试听失败：" + ex.Message, "别骂了",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
