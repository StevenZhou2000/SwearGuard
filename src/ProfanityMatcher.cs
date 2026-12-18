using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace SwearGuard
{
    public class ProfanityMatcher
    {
        public static readonly string[] DefaultWords = new string[] {
            "卧槽", "我操", "我草", "我曹", "我槽", "沃槽", "握槽", "卧草",
            "我靠", "我拷", "卧靠", "哇靠", "我擦", "我叉", "靠北",
            "他妈的", "他娘的", "妈了个逼", "妈了个巴子", "马勒戈壁", "妈的",
            "你妈的", "你妈逼", "你妈了个逼", "你麻痹", "尼玛",
            "傻逼", "傻比", "傻B", "煞笔", "沙比", "傻缺", "二逼", "二B",
            "装逼", "装B", "逼样", "逼脸",
            "婊子", "贱人", "贱货", "骚货", "浪货", "破鞋",
            "王八蛋", "王八羔子", "龟儿子", "狗日的", "狗东西", "狗娘养的", "狗崽子", "兔崽子",
            "杂种", "杂碎", "畜生", "混蛋", "混账",
            "去死", "去死吧", "找死", "滚蛋", "滚犊子", "滚远点", "有多远滚多远", "滚一边去",
            "放屁", "屁话", "狗屁", "扯淡",
            "废物", "窝囊废", "蠢货", "蠢猪", "蠢驴", "脑残", "智障", "弱智", "白痴", "神经病",
            "脑子有病", "有病吧", "人渣", "败类", "垃圾人", "垃圾东西", "废柴",
            "草泥马", "草你妈", "操你妈", "操你大爷", "干你娘", "干你妈", "日你妈",
            "SB", "CNM", "NMSL", "TMD",
            "操", "草", "艹", "靠", "滚", "屌", "逼", "贱", "蠢", "屁"
        };

        private List<string> words = new List<string>();
        private List<string> normalizedWords = new List<string>();
        private Dictionary<string, Regex> guarded = new Dictionary<string, Regex>();
        private Dictionary<string, string> guardPatterns = new Dictionary<string, string>();

        public ProfanityMatcher()
        {
            // 针对容易出现在正常词里的词做保护，避免误报
            guardPatterns["妈的"] = "(?<!妈)妈的";              // 不匹配“妈妈的”
            guardPatterns["神经病"] = "神经病(?!学|科)";         // 不匹配“神经病学”
            guardPatterns["废物"] = "废物(?!利用|回收|处理|资源)"; // 不匹配“废物利用”
            guardPatterns["杂种"] = "杂种(?!优势|繁育)";          // 不匹配“杂种优势”
            guardPatterns["SB"] = "(?<![A-Z])SB(?![A-Z])";      // 不匹配 USB
            guardPatterns["CNM"] = "(?<![A-Z])CNM(?![A-Z])";
            guardPatterns["NMSL"] = "(?<![A-Z])NMSL(?![A-Z])";
            guardPatterns["TMD"] = "(?<![A-Z])TMD(?![A-Z])";
        }

        public List<string> Words
        {
            get { return words; }
        }

        public void Load(IEnumerable<string> source)
        {
            words = new List<string>();
            normalizedWords = new List<string>();
            guarded = new Dictionary<string, Regex>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            if (source == null) return;

            foreach (string raw in source)
            {
                if (raw == null) continue;
                string w = raw.Trim();
                if (w.Length == 0 || w.StartsWith("#")) continue;
                string nw = Normalize(w);
                if (nw.Length == 0) continue;
                if (!seen.Add(nw)) continue;

                words.Add(w);
                normalizedWords.Add(nw);

                string pat;
                if (guardPatterns.TryGetValue(nw, out pat))
                {
                    guarded[nw] = new Regex(pat, RegexOptions.Compiled | RegexOptions.CultureInvariant);
                }
            }
        }

        /// <summary>
        /// 去掉标点和空白，全角转半角，英文字母转大写。
        /// </summary>
        public static string Normalize(string text)
        {
            if (text == null) return "";
            StringBuilder sb = new StringBuilder(text.Length);
            foreach (char raw in text)
            {
                char c = raw;
                if (c >= '\uFF01' && c <= '\uFF5E') c = (char)(c - 0xFEE0);
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }

        public List<string> Match(string text)
        {
            List<string> result = new List<string>();
            string n = Normalize(text);
            if (n.Length == 0) return result;

            for (int i = 0; i < words.Count; i++)
            {
                string nw = normalizedWords[i];
                bool hit;
                if (nw.Length == 1)
                {
                    // 单字只在整句恰好就是它时触发，避免“草莓”“靠边”之类误报
                    hit = n == nw;
                }
                else
                {
                    Regex re;
                    if (guarded.TryGetValue(nw, out re))
                        hit = re.IsMatch(n);
                    else
                        hit = n.IndexOf(nw, StringComparison.Ordinal) >= 0;
                }
                if (hit) result.Add(words[i]);
            }

            // 去掉被更长命中词包含的短词，例如“他妈的”里的“妈的”
            if (result.Count > 1)
            {
                List<string> filtered = new List<string>();
                for (int i = 0; i < result.Count; i++)
                {
                    string a = Normalize(result[i]);
                    bool subsumed = false;
                    for (int j = 0; j < result.Count; j++)
                    {
                        if (i == j) continue;
                        string b = Normalize(result[j]);
                        if (b.Length > a.Length && b.IndexOf(a, StringComparison.Ordinal) >= 0)
                        {
                            subsumed = true;
                            break;
                        }
                    }
                    if (!subsumed) filtered.Add(result[i]);
                }
                return filtered;
            }
            return result;
        }
    }
}
