using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;

class RecogTest
{
    static readonly string[] Phrases = new string[] {
        "卧槽", "他妈的", "我靠", "傻逼", "我今天真他妈的气死了", "操",
        "你好，今天天气不错", "草莓很好吃", "他妈妈来了", "牛逼", "去死吧", "草泥马"
    };

    static readonly string[] BadWords = new string[] {
        "卧槽","我操","我草","草","操","艹","靠","我靠","他妈的","妈的","他妈",
        "傻逼","傻比","傻B","煞笔","沙比","牛逼","牛B","草泥马","去死","王八蛋",
        "混蛋","废物","垃圾","脑残","智障","弱智","神经病","狗东西","贱人","婊子"
    };

    static void Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string dir = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "sgt_audio");
        Directory.CreateDirectory(dir);
        var fmt = new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono);

        using (var synth = new SpeechSynthesizer())
        {
            synth.SelectVoiceByHints(VoiceGender.Female, VoiceAge.Adult, 0, new CultureInfo("zh-CN"));
            for (int i = 0; i < Phrases.Length; i++)
            {
                string p = Path.Combine(dir, "p" + i + ".wav");
                synth.SetOutputToWaveFile(p, fmt);
                synth.Speak(Phrases[i]);
                synth.SetOutputToNull();
            }
        }

        string recName = null;
        foreach (var ri in SpeechRecognitionEngine.InstalledRecognizers())
            if (ri.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) { recName = ri.Name; break; }
        Console.WriteLine("Recognizer: " + recName);

        for (int i = 0; i < Phrases.Length; i++)
        {
            string p = Path.Combine(dir, "p" + i + ".wav");
            Console.WriteLine("\n=== phrase: " + Phrases[i] + " ===");
            Console.WriteLine("  [dictation only]    " + Run(recName, p, false));
            Console.WriteLine("  [dictation+choices] " + Run(recName, p, true));
        }
    }

    static string Run(string recName, string wav, bool withChoices)
    {
        try
        {
            RecognizerInfo ri = null;
            foreach (var r in SpeechRecognitionEngine.InstalledRecognizers())
                if (r.Name == recName) { ri = r; break; }
            using (var engine = new SpeechRecognitionEngine(ri))
            {
                engine.LoadGrammar(new DictationGrammar());
                if (withChoices)
                {
                    var choices = new Choices(BadWords);
                    var gb = new GrammarBuilder(choices);
                    var g = new Grammar(gb);
                    g.Name = "BadWords";
                    engine.LoadGrammar(g);
                }
                engine.SetInputToWaveFile(wav);
                var sb = new StringBuilder();
                for (int k = 0; k < 3; k++)
                {
                    RecognitionResult res;
                    try { res = engine.Recognize(TimeSpan.FromSeconds(5)); }
                    catch (Exception) { break; }
                    if (res == null) break;
                    sb.AppendFormat("[{0}] {1} (conf={2:F2})", res.Grammar == null ? "?" : res.Grammar.Name, res.Text, res.Confidence);
                    if (res.Alternates.Count > 0) sb.Append(" alt1=" + res.Alternates[0].Text);
                    sb.Append(" | ");
                }
                if (sb.Length == 0) sb.Append("(no result)");
                return sb.ToString();
            }
        }
        catch (Exception ex)
        {
            return "ERR: " + ex.Message;
        }
    }
}
