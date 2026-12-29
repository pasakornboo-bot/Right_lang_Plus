using System;
using System.Collections.Generic;
using System.Text;

namespace RightLangPlus
{
    public static class Kedmanee
    {
        private static readonly string EnChars =
            "`1234567890-=qwertyuiop[]\\asdfghjkl;'zxcvbnm,./~!@#$%^&*()_+QWERTYUIOP{}|ASDFGHJKL:\"ZXCVBNM<>?";

        private static readonly string ThChars =
            "_ๅ/-ภถุึคตจขชๆไำพะัีรนยบลฃฟหกดเ้่าสวงผปแอิืทมใฝ%+๑๒๓๔ู฿๕๖๗๘๙๐\"ฎฑธํ๊ณฯญฐ,ฅฤฆฏโฌ็๋ษศซ.()ฉฮฺ์?ฒฬฦ";

        private static readonly Dictionary<char, char> EnToTh = new Dictionary<char, char>();
        private static readonly Dictionary<char, char> ThToEn = new Dictionary<char, char>();

        static Kedmanee()
        {
            int len = Math.Min(EnChars.Length, ThChars.Length);
            for (int i = 0; i < len; i++)
            {
                char e = EnChars[i];
                char t = ThChars[i];
                if (!EnToTh.ContainsKey(e)) EnToTh[e] = t;
                if (!ThToEn.ContainsKey(t)) ThToEn[t] = e;
            }
        }

        public static string ConvertToThai(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                char mapped;
                sb.Append(EnToTh.TryGetValue(c, out mapped) ? mapped : c);
            }
            return sb.ToString();
        }

        public static string ConvertToEnglish(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var sb = new StringBuilder(input.Length);
            foreach (char c in input)
            {
                char mapped;
                sb.Append(ThToEn.TryGetValue(c, out mapped) ? mapped : c);
            }
            return sb.ToString();
        }

        public static bool IsThaiChar(char c)
        {
            return c >= '\u0E00' && c <= '\u0E7F';
        }

        public static bool IsMostlyThai(string text)
        {
            int th = 0, en = 0;
            foreach (char c in text)
            {
                if (IsThaiChar(c)) th++;
                else if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')) en++;
            }
            return th > en;
        }

        public static string ConvertAuto(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            return IsMostlyThai(input) ? ConvertToEnglish(input) : ConvertToThai(input);
        }
    }
}
