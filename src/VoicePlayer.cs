using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SwearGuard
{
    /// <summary>
    /// Plays pre-generated neural voice clips ("大肥鱼"可爱音色) with winmm.
    /// Clip files live in data\voices and are named by the MD5 of the reminder text.
    /// </summary>
    public static class VoicePlayer
    {
        private const uint SND_ASYNC = 0x0001;
        private const uint SND_NODEFAULT = 0x0002;
        private const uint SND_FILENAME = 0x00020000;

        [DllImport("winmm.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool PlaySound(string pszSound, IntPtr hmod, uint fdwSound);

        public static string ClipPath(string text)
        {
            string t = text == null ? "" : text.Trim();
            string hash;
            using (MD5 md5 = MD5.Create())
            {
                byte[] bytes = md5.ComputeHash(Encoding.UTF8.GetBytes(t));
                StringBuilder sb = new StringBuilder(bytes.Length * 2);
                for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2"));
                hash = sb.ToString();
            }
            return Path.Combine(SettingsData.VoiceDir, hash + ".wav");
        }

        public static bool HasClip(string text)
        {
            try { return File.Exists(ClipPath(text)); }
            catch { return false; }
        }

        public static bool TryPlayClip(string text)
        {
            try
            {
                string path = ClipPath(text);
                if (!File.Exists(path)) return false;
                Stop();
                return PlaySound(path, IntPtr.Zero, SND_FILENAME | SND_ASYNC | SND_NODEFAULT);
            }
            catch
            {
                return false;
            }
        }

        public static void Stop()
        {
            try { PlaySound(null, IntPtr.Zero, 0); }
            catch { }
        }
    }
}
