using System;
using System.Collections.Generic;

namespace SwearGuard
{
    static class MatcherTest
    {
        static int fails = 0;

        static void Check(string text, string[] expected)
        {
            ProfanityMatcher m = new ProfanityMatcher();
            m.Load(ProfanityMatcher.DefaultWords);
            List<string> got = m.Match(text);
            string g = string.Join(",", got.ToArray());
            string e = string.Join(",", expected);
            bool ok = g == e;
            if (!ok) fails++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + text + " -> [" + g + "]" + (ok ? "" : "  expected [" + e + "]"));
        }

        static void Main()
        {
            Check("卧槽", new string[] { "卧槽" });
            Check("卧槽，又来了", new string[] { "卧槽" });
            Check("他妈的", new string[] { "他妈的" });
            Check("我今天真他妈的气死了", new string[] { "他妈的" });
            Check("傻逼", new string[] { "傻逼" });
            Check("你个傻逼", new string[] { "傻逼" });
            Check("我靠", new string[] { "我靠" });
            Check("操", new string[] { "操" });
            Check("曹操", new string[] { });
            Check("草莓", new string[] { });
            Check("靠谱", new string[] { });
            Check("他妈妈来了", new string[] { });
            Check("他妈妈买了个菜", new string[] { });
            Check("废物利用", new string[] { });
            Check("你这个废物", new string[] { "废物" });
            Check("神经病学", new string[] { });
            Check("神经病", new string[] { "神经病" });
            Check("sb", new string[] { "SB" });
            Check("你是SB吗", new string[] { "SB" });
            Check("abase", new string[] { });
            Check("cnm", new string[] { "CNM" });
            Check("NMSL", new string[] { "NMSL" });
            Check("去死吧你", new string[] { "去死吧" });
            Check("滚蛋", new string[] { "滚蛋" });
            Check("草泥马", new string[] { "草泥马" });
            Check("王八蛋", new string[] { "王八蛋" });
            Check("今天天气真不错", new string[] { });

            SettingsData s = SettingsData.Load();
            Console.WriteLine("DataDir=" + SettingsData.DataDir);
            Console.WriteLine("Words=" + s.Words.Count + " Reminders=" + s.Reminders.Count + " Cooldown=" + s.CooldownSeconds);
            Console.WriteLine(fails == 0 ? "ALL PASS" : ("FAILURES=" + fails));
            Environment.ExitCode = fails;
        }
    }
}
