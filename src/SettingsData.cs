using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace SwearGuard
{
    public class SettingsData
    {
        public int CooldownSeconds = 5;
        public bool VoiceEnabled = true;
        public int VoiceRate = 0;
        public bool AutoListenOnStart = true;
        public bool MinimizeToTrayOnClose = true;
        public bool AutoStartWithWindows = false;
        public string AsrModel = "small";
        public List<string> Words = new List<string>();
        public List<string> Reminders = new List<string>();

        public static readonly string[] DefaultReminders = new string[] {
            "哦鲸鲸，别骂了啦，好好说话嘛。",
            "哦鲸鲸～文明一点嘛，消消气。",
            "哎，注意文明用语哦。",
            "说话文明一点，消消气。",
            "又爆粗口啦，深呼吸，冷静一下。",
            "别骂了，有话好好说。",
            "检测到脏话，嘴巴放干净点哦。",
            "文明用语，从你我做起。",
            "哎哟，别急，慢慢说。"
        };

        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string VoiceDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "voices");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string SettingsPath { get { return Path.Combine(DataDir, "settings.ini"); } }
        public static string WordsPath { get { return Path.Combine(DataDir, "words.txt"); } }
        public static string RemindersPath { get { return Path.Combine(DataDir, "reminders.txt"); } }
        public static string LogPath { get { return Path.Combine(DataDir, "log.txt"); } }

        public static SettingsData Load()
        {
            SettingsData s = new SettingsData();
            try
            {
                if (File.Exists(SettingsPath))
                {
                    foreach (string line in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                    {
                        string t = line.Trim();
                        if (t.Length == 0 || t.StartsWith("#")) continue;
                        int eq = t.IndexOf('=');
                        if (eq <= 0) continue;
                        string k = t.Substring(0, eq).Trim();
                        string v = t.Substring(eq + 1).Trim();
                        int intVal;
                        bool boolVal;
                        switch (k)
                        {
                            case "CooldownSeconds":
                                if (int.TryParse(v, out intVal)) s.CooldownSeconds = intVal;
                                break;
                            case "VoiceEnabled":
                                if (bool.TryParse(v, out boolVal)) s.VoiceEnabled = boolVal;
                                break;
                            case "VoiceRate":
                                if (int.TryParse(v, out intVal)) s.VoiceRate = intVal;
                                break;
                            case "AutoListenOnStart":
                                if (bool.TryParse(v, out boolVal)) s.AutoListenOnStart = boolVal;
                                break;
                            case "MinimizeToTrayOnClose":
                                if (bool.TryParse(v, out boolVal)) s.MinimizeToTrayOnClose = boolVal;
                                break;
                            case "AutoStartWithWindows":
                                if (bool.TryParse(v, out boolVal)) s.AutoStartWithWindows = boolVal;
                                break;
                            case "AsrModel":
                                if (v.Length > 0) s.AsrModel = v;
                                break;
                        }
                    }
                }
            }
            catch { }

            if (s.CooldownSeconds < 1) s.CooldownSeconds = 1;
            if (s.CooldownSeconds > 120) s.CooldownSeconds = 120;
            if (s.VoiceRate < -3) s.VoiceRate = -3;
            if (s.VoiceRate > 3) s.VoiceRate = 3;

            s.Words = LoadList(WordsPath, ProfanityMatcher.DefaultWords, true);
            s.Reminders = LoadList(RemindersPath, DefaultReminders, false);
            return s;
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# 别骂了 配置文件（修改后可重启程序生效）");
            sb.AppendLine("CooldownSeconds=" + CooldownSeconds);
            sb.AppendLine("VoiceEnabled=" + (VoiceEnabled ? "true" : "false"));
            sb.AppendLine("VoiceRate=" + VoiceRate);
            sb.AppendLine("AutoListenOnStart=" + (AutoListenOnStart ? "true" : "false"));
            sb.AppendLine("MinimizeToTrayOnClose=" + (MinimizeToTrayOnClose ? "true" : "false"));
            sb.AppendLine("AutoStartWithWindows=" + (AutoStartWithWindows ? "true" : "false"));
            sb.AppendLine("AsrModel=" + AsrModel);
            File.WriteAllText(SettingsPath, sb.ToString(), Encoding.UTF8);
            SaveList(WordsPath, Words, true);
            SaveList(RemindersPath, Reminders, false);
        }

        private static List<string> LoadList(string path, string[] defaults, bool isWords)
        {
            List<string> result = new List<string>();
            try
            {
                if (File.Exists(path))
                {
                    foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                    {
                        string t = line.Trim();
                        if (t.Length == 0 || t.StartsWith("#")) continue;
                        result.Add(t);
                    }
                    if (result.Count > 0) return result;
                }
            }
            catch { }

            result.AddRange(defaults);
            try { SaveList(path, result, isWords); } catch { }
            return result;
        }

        public static void SaveList(string path, List<string> items, bool isWords)
        {
            StringBuilder sb = new StringBuilder();
            if (isWords)
            {
                sb.AppendLine("# 每行一个词，# 开头为注释。修改后点击“保存”，程序会重新加载词库。");
                sb.AppendLine("# 单字词（如 操、草、靠）只在整句恰好就是该字时才触发，避免“草莓”等误报。");
                sb.AppendLine("# 单独说“他妈”“你妈”不会触发（避免“他妈妈”误报），支持“他妈的 / 真他妈 / 我他妈”等说法。");
                sb.AppendLine("# 想加入“牛逼 / 牛B”等词，直接取消对应行注释即可。");
                sb.AppendLine("# 牛逼");
                sb.AppendLine("# 牛B");
            }
            else
            {
                sb.AppendLine("# 每行一条语音提醒语，# 开头为注释。检测到脏话时随机播报一条。");
                sb.AppendLine("# 例如：说话文明点，消消气。");
            }
            foreach (string it in items)
            {
                string t = it == null ? "" : it.Trim();
                if (t.Length > 0) sb.AppendLine(t);
            }
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }
    }
}
