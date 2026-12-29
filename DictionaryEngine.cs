using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RightLangPlus
{
    public class DictionaryEngine
    {
        private readonly string _dictDir;
        private readonly string _ignorePath;
        private readonly string _habitPath;

        private HashSet<string> _engWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _thaiWords = new HashSet<string>(StringComparer.Ordinal);
        private HashSet<string> _ignoredWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, int> _convertedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public int MinLength { get; set; }
        public int MaxLength { get; set; }

        public int EngCount { get { return _engWords.Count; } }
        public int ThaiCount { get { return _thaiWords.Count; } }
        public int IgnoredCount { get { return _ignoredWords.Count; } }

        public DictionaryEngine(string baseDir)
        {
            _dictDir = Path.Combine(baseDir, "dict");
            _ignorePath = Path.Combine(_dictDir, "learned_ignore.txt");
            _habitPath = Path.Combine(_dictDir, "learned_habits.txt");
            MinLength = 3;
            MaxLength = 80;
            Reload();
        }

        public void Reload()
        {
            _engWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _thaiWords = new HashSet<string>(StringComparer.Ordinal);
            _ignoredWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _convertedCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            LoadWordSet(Path.Combine(_dictDir, "eng.txt"), _engWords);
            LoadWordSet(Path.Combine(_dictDir, "user.en.txt"), _engWords);
            LoadWordSet(Path.Combine(_dictDir, "thai.txt"), _thaiWords);
            LoadWordSet(Path.Combine(_dictDir, "user.th.txt"), _thaiWords);
            LoadWordSet(_ignorePath, _ignoredWords);
            LoadHabits();
        }

        private static void LoadWordSet(string path, HashSet<string> target)
        {
            if (!File.Exists(path)) return;
            try
            {
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string w = raw.Trim();
                    if (w.Length > 0) target.Add(w);
                }
            }
            catch { }
        }

        private void LoadHabits()
        {
            if (!File.Exists(_habitPath)) return;
            try
            {
                foreach (string raw in File.ReadAllLines(_habitPath, Encoding.UTF8))
                {
                    string[] parts = raw.Split('\t');
                    if (parts.Length == 2)
                    {
                        int count;
                        if (int.TryParse(parts[1], out count))
                        {
                            _convertedCounts[parts[0]] = count;
                        }
                    }
                }
            }
            catch { }
        }

        public void SaveHabits()
        {
            try
            {
                Directory.CreateDirectory(_dictDir);
                var lines = new List<string>();
                foreach (var kv in _convertedCounts)
                {
                    lines.Add(kv.Key + "\t" + kv.Value);
                }
                File.WriteAllLines(_habitPath, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }

        public void LearnIgnore(string word)
        {
            if (string.IsNullOrEmpty(word)) return;
            string clean = word.Trim();
            if (clean.Length == 0) return;

            if (_ignoredWords.Add(clean))
            {
                try
                {
                    Directory.CreateDirectory(_dictDir);
                    File.AppendAllText(_ignorePath, clean + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }

        public void RecordAutoConvert(string originalWord)
        {
            if (string.IsNullOrEmpty(originalWord)) return;
            int count;
            _convertedCounts.TryGetValue(originalWord, out count);
            _convertedCounts[originalWord] = count + 1;
            if ((count + 1) % 2 == 0)
            {
                SaveHabits();
            }
        }

        public bool TrySuggestConversion(string word, out string converted, out bool toThai)
        {
            converted = null;
            toThai = false;

            if (string.IsNullOrEmpty(word)) return false;
            if (word.Length > MaxLength) return false;
            if (_ignoredWords.Contains(word)) return false;

            int habitCount;
            _convertedCounts.TryGetValue(word, out habitCount);

            // Allow shorter words (min 2 chars) if the user frequently mistypes them
            int effectiveMinLen = habitCount >= 2 ? 2 : MinLength;
            if (word.Length < effectiveMinLen) return false;

            bool isMostlyThai = Kedmanee.IsMostlyThai(word);

            if (isMostlyThai)
            {
                // User typed Thai layout; check if it's actually an English word
                if (_thaiWords.Contains(word)) return false;
                string en = Kedmanee.ConvertToEnglish(word);
                if (en != word && (_engWords.Contains(en) || habitCount >= 2))
                {
                    converted = en;
                    toThai = false;
                    return true;
                }
            }
            else
            {
                // User typed English layout; check if it's actually a Thai word or sentence
                if (_engWords.Contains(word)) return false;
                string th = Kedmanee.ConvertToThai(word);
                if (th != word && (_thaiWords.Contains(th) || habitCount >= 2 || (word.Length >= 4 && CanSegmentThai(th))))
                {
                    converted = th;
                    toThai = true;
                    return true;
                }
            }

            return false;
        }

        private bool CanSegmentThai(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length < 4) return false;
            int n = text.Length;
            // DP: best[i] = max matched characters from known Thai words (len >= 2) in text[0..i)
            int[] best = new int[n + 1];
            int[] words = new int[n + 1];

            for (int i = 1; i <= n; i++)
            {
                // Option 1: skip current char
                best[i] = best[i - 1];
                words[i] = words[i - 1];

                // Option 2: match a known Thai word ending at i (max word len 20)
                int startMin = Math.Max(0, i - 20);
                for (int j = startMin; j <= i - 2; j++)
                {
                    int len = i - j;
                    if (best[j] + len > best[i])
                    {
                        string sub = text.Substring(j, len);
                        if (_thaiWords.Contains(sub))
                        {
                            best[i] = best[j] + len;
                            words[i] = words[j] + 1;
                        }
                    }
                }
            }

            double coverage = (double)best[n] / n;
            double requiredCoverage = n < 6 ? 1.0 : 0.85;
            return words[n] >= 2 && coverage >= requiredCoverage;
        }
    }
}
