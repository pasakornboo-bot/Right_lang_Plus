using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using System.Windows.Forms;

namespace RightLangPlus
{
    public class KeyboardHook : IDisposable
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int LLKHF_INJECTED = 0x10;
        private const uint WM_INPUTLANGCHANGEREQUEST = 0x0050;

        private const int VK_BACK = 0x08;
        private const int VK_TAB = 0x09;
        private const int VK_RETURN = 0x0D;
        private const int VK_SPACE = 0x20;
        private const int VK_CAPITAL = 0x14;
        private const int VK_SHIFT = 0x10;
        private const int VK_CONTROL = 0x11;
        private const int VK_MENU = 0x12;
        private const int VK_LEFT = 0x25;
        private const int VK_RIGHT = 0x27;
        private const int VK_UP = 0x26;
        private const int VK_DOWN = 0x28;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_C = 0x43;
        private const int VK_V = 0x56;

        private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int nVirtKey);

        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("user32.dll")]
        private static extern bool GetKeyboardState(byte[] lpKeyState);

        [DllImport("user32.dll")]
        private static extern int ToUnicodeEx(uint wVirtKey, uint wScanCode, byte[] lpKeyState,
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszBuff, int cchBuff, uint wFlags, IntPtr dwhkl);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private const uint KEYEVENTF_KEYUP = 0x0002;

        private static readonly HashSet<string> ExcludedProcesses = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cmd", "powershell", "pwsh", "wt", "WindowsTerminal", "conhost"
        };

        private static readonly string[] SensitiveFieldKeywords = new string[]
        {
            "password", "passwd", "passcode", "pin", "otp", "secret", "token",
            "username", "user name", "user id", "userid", "login", "email", "e-mail", "account",
            "รหัสผ่าน", "ชื่อผู้ใช้", "บัญชีผู้ใช้", "อีเมล"
        };

        private readonly DictionaryEngine _dict;
        private readonly LowLevelKeyboardProc _proc;
        private IntPtr _hookId = IntPtr.Zero;
        private readonly StringBuilder _buffer = new StringBuilder();
        private volatile bool _isReplacing = false;
        private readonly object _deferredKeysLock = new object();
        private readonly Queue<uint> _deferredKeys = new Queue<uint>();
        private volatile bool _isSensitiveField = false;
        private volatile bool _disposed = false;

        private static readonly HashSet<string> WordsAfterI = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "am", "was", "were", "will", "would", "shall", "should", "can", "could", "may", "might", "must",
            "have", "had", "has", "do", "did", "don't", "didn't", "won't", "can't", "couldn't", "wouldn't",
            "want", "wanted", "need", "needed", "like", "liked", "love", "loved", "hate", "know", "knew",
            "think", "thought", "feel", "felt", "hope", "hoped", "wish", "believe", "agree", "understand",
            "see", "saw", "hear", "heard", "say", "said", "tell", "told", "ask", "asked", "go", "went",
            "going", "come", "came", "get", "got", "make", "made", "take", "took", "give", "gave", "find",
            "found", "try", "tried", "use", "used", "work", "worked", "just", "also", "already", "always",
            "never", "really", "still", "only", "even", "actually", "probably", "definitely", "usually"
        };

        private string _lastOriginal = null;
        private string _lastConverted = null;
        private DateTime _lastConvertTime = DateTime.MinValue;
        private string _pendingSingleThaiI = null;
        private DateTime _pendingSingleThaiITime = DateTime.MinValue;
        private readonly Queue<bool> _recentWasThai = new Queue<bool>();
        private const int MaxContextWords = 5;

        private void RecordContextWord(bool wasThai)
        {
            _recentWasThai.Enqueue(wasThai);
            while (_recentWasThai.Count > MaxContextWords)
            {
                _recentWasThai.Dequeue();
            }
        }

        private void ClearContext()
        {
            _recentWasThai.Clear();
        }

        private bool IsSentenceMostlyThai()
        {
            int th = 0, en = 0;
            foreach (bool isTh in _recentWasThai)
            {
                if (isTh) th++; else en++;
            }
            return th >= 2 && th > en;
        }

        private bool IsSentenceMostlyEnglish()
        {
            int th = 0, en = 0;
            foreach (bool isTh in _recentWasThai)
            {
                if (isTh) th++; else en++;
            }
            return en >= 2 && en > th;
        }

        public bool Enabled { get; set; }
        public event Action<string> StatusNotification;

        public KeyboardHook(DictionaryEngine dict)
        {
            _dict = dict;
            _proc = HookCallback;
            Enabled = true;
        }

        public void Start()
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                _hookId = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(curModule.ModuleName), 0);
            }

            Thread monitor = new Thread(MonitorFocusedFieldLoop);
            monitor.IsBackground = true;
            monitor.Start();
        }

        public void Dispose()
        {
            _disposed = true;
            if (_hookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_hookId);
                _hookId = IntPtr.Zero;
            }
        }

        private void MonitorFocusedFieldLoop()
        {
            while (!_disposed)
            {
                try
                {
                    if (Enabled && !_isReplacing)
                    {
                        _isSensitiveField = CheckFocusedFieldIsSensitive();
                    }
                    else if (!Enabled)
                    {
                        _isSensitiveField = false;
                    }
                }
                catch
                {
                    _isSensitiveField = false;
                }
                Thread.Sleep(300);
            }
        }

        private static bool CheckFocusedFieldIsSensitive()
        {
            AutomationElement el = AutomationElement.FocusedElement;
            if (el == null) return false;

            if (el.Current.IsPassword) return true;

            ControlType ct = el.Current.ControlType;
            if (ct == ControlType.Edit)
            {
                string name = el.Current.Name ?? "";
                string autoId = el.Current.AutomationId ?? "";
                string combined = (name + " " + autoId).ToLowerInvariant();
                for (int i = 0; i < SensitiveFieldKeywords.Length; i++)
                {
                    if (combined.Contains(SensitiveFieldKeywords[i]))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private bool IsShiftDown()
        {
            return (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
        }

        private bool IsCtrlOrAltDown()
        {
            return (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0 ||
                   (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
        }

        private bool IsExcludedForegroundApp()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return false;
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return ExcludedProcesses.Contains(p.ProcessName);
                }
            }
            catch
            {
                return false;
            }
        }

        private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)WM_KEYDOWN || wParam == (IntPtr)WM_SYSKEYDOWN))
            {
                KBDLLHOOKSTRUCT info = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(KBDLLHOOKSTRUCT));
                if ((info.flags & LLKHF_INJECTED) != 0)
                {
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                // Queue real keystrokes while replacing so fast typing never loses or reorders characters
                if (_isReplacing)
                {
                    lock (_deferredKeysLock)
                    {
                        _deferredKeys.Enqueue(info.vkCode);
                    }
                    return (IntPtr)1;
                }

                int vk = (int)info.vkCode;

                // Manual Hotkey: Shift + CapsLock -> Convert selected text via Clipboard
                if (vk == VK_CAPITAL && IsShiftDown() && !IsCtrlOrAltDown())
                {
                    _buffer.Clear();
                    QueueWork(() => ConvertSelectedText());
                    return (IntPtr)1;
                }

                // Manual Hotkey: Shift + Backspace -> Undo last auto-conversion & learn to ignore it
                if (vk == VK_BACK && IsShiftDown() && !IsCtrlOrAltDown())
                {
                    if (!string.IsNullOrEmpty(_lastOriginal) && !string.IsNullOrEmpty(_lastConverted) &&
                        (DateTime.Now - _lastConvertTime).TotalSeconds < 30)
                    {
                        string orig = _lastOriginal;
                        string conv = _lastConverted;
                        _lastOriginal = null;
                        _lastConverted = null;
                        _buffer.Clear();
                        QueueWork(() => UndoLastConversion(orig, conv));
                        return (IntPtr)1;
                    }
                }

                if (!Enabled || _isSensitiveField || IsCtrlOrAltDown() || IsExcludedForegroundApp())
                {
                    if (_isSensitiveField || vk == VK_SPACE || vk == VK_RETURN || vk == VK_TAB || vk == VK_ESCAPE)
                    {
                        _buffer.Clear();
                        _pendingSingleThaiI = null;
                        if (_isSensitiveField || vk == VK_RETURN || vk == VK_ESCAPE) ClearContext();
                    }
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                if (vk == VK_BACK)
                {
                    if (_buffer.Length > 0) _buffer.Length--;
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                if (vk == VK_LEFT || vk == VK_RIGHT || vk == VK_UP || vk == VK_DOWN || vk == VK_ESCAPE)
                {
                    _buffer.Clear();
                    _pendingSingleThaiI = null;
                    ClearContext();
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                // Word boundary: Space, Enter, Tab
                if (vk == VK_SPACE || vk == VK_RETURN || vk == VK_TAB)
                {
                    string word = _buffer.ToString();
                    _buffer.Clear();

                    // Context rule: "ร " followed by a common English word after "I" -> replace "ร <word>" with "I <word>"
                    if (_pendingSingleThaiI == "ร" && vk == VK_SPACE || _pendingSingleThaiI == "ร" && (vk == VK_RETURN || vk == VK_TAB))
                    {
                        bool fresh = (DateTime.Now - _pendingSingleThaiITime).TotalSeconds < 15;
                        _pendingSingleThaiI = null;

                        if (fresh && !string.IsNullOrEmpty(word))
                        {
                            string engCheck = word;
                            if (Kedmanee.IsMostlyThai(word))
                            {
                                engCheck = Kedmanee.ConvertToEnglish(word);
                            }

                            if (WordsAfterI.Contains(engCheck))
                            {
                                string origPhrase = "ร " + word;
                                string convPhrase = "I " + engCheck;
                                int boundaryVk = vk;
                                _isReplacing = true;
                                QueueWork(() => PerformAutoReplace(origPhrase, convPhrase, false, boundaryVk, origPhrase.Length));
                                return (IntPtr)1;
                            }
                        }
                    }

                    if (word == "ร" && vk == VK_SPACE)
                    {
                        _pendingSingleThaiI = "ร";
                        _pendingSingleThaiITime = DateTime.Now;
                    }
                    else
                    {
                        _pendingSingleThaiI = null;
                    }

                    string converted;
                    bool toThai;
                    if (_dict.TrySuggestConversion(word, out converted, out toThai))
                    {
                        RecordContextWord(toThai);
                        if (vk == VK_RETURN) ClearContext();
                        int boundaryVk = vk;
                        _isReplacing = true;
                        QueueWork(() => PerformAutoReplace(word, converted, toThai, boundaryVk, word.Length));
                        return (IntPtr)1;
                    }

                    if (!string.IsNullOrEmpty(word))
                    {
                        RecordContextWord(Kedmanee.IsMostlyThai(word));
                    }
                    if (vk == VK_RETURN) ClearContext();
                    return CallNextHookEx(_hookId, nCode, wParam, lParam);
                }

                // Translate key to Unicode character using foreground window's keyboard layout
                string ch = GetCharFromKey(info.vkCode, info.scanCode);
                if (!string.IsNullOrEmpty(ch) && ch.Length == 1 && !char.IsControl(ch[0]))
                {
                    _buffer.Append(ch);

                    // Instant real-time conversion while typing (no Space/Enter needed) for length >= 4
                    if (_buffer.Length >= 4)
                    {
                        string buf = _buffer.ToString();
                        string matchedOrig = null;
                        string converted = null;
                        bool toThai = false;

                        if (_dict.TrySuggestConversion(buf, out converted, out toThai))
                        {
                            matchedOrig = buf;
                        }
                        else if (buf.Length > 4)
                        {
                            // Also check suffix in case buffer had leftover chars (e.g., after a mouse click)
                            int maxTry = Math.Min(buf.Length - 1, 12);
                            for (int len = maxTry; len >= 4; len--)
                            {
                                string sub = buf.Substring(buf.Length - len);
                                if (_dict.TrySuggestConversion(sub, out converted, out toThai))
                                {
                                    matchedOrig = sub;
                                    break;
                                }
                            }
                        }

                        if (matchedOrig != null)
                        {
                            // Never interrupt valid Thai typing mid-word to switch Thai -> English
                            if (!toThai)
                            {
                                matchedOrig = null;
                            }
                            // If sentence context is mostly English, wait for Space/Enter before switching to Thai
                            else if (IsSentenceMostlyEnglish() && _buffer.Length < 8)
                            {
                                matchedOrig = null;
                            }
                        }

                        if (matchedOrig != null)
                        {
                            _buffer.Clear();
                            RecordContextWord(toThai);
                            string origCopy = matchedOrig;
                            string convCopy = converted;
                            bool toThaiCopy = toThai;

                            // Context rule: if previous token was "ร " and this real-time converted word is an English word after "I"
                            if (_pendingSingleThaiI == "ร")
                            {
                                bool fresh = (DateTime.Now - _pendingSingleThaiITime).TotalSeconds < 15;
                                _pendingSingleThaiI = null;
                                if (fresh && !toThaiCopy && WordsAfterI.Contains(convCopy))
                                {
                                    origCopy = "ร " + origCopy;
                                    convCopy = "I " + convCopy;
                                }
                            }

                            // Swallow the final key so fast typing never races with replacement
                            _isReplacing = true;
                            int deleteCount = Math.Max(0, origCopy.Length - 1);
                            QueueWork(() => PerformAutoReplace(origCopy, convCopy, toThaiCopy, 0, deleteCount));
                            return (IntPtr)1;
                        }
                    }
                }
            }

            return CallNextHookEx(_hookId, nCode, wParam, lParam);
        }

        private static string GetCharFromKey(uint vkCode, uint scanCode)
        {
            byte[] state = new byte[256];
            if ((GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0) state[VK_SHIFT] = 0x80;
            if ((GetKeyState(VK_CAPITAL) & 0x0001) != 0) state[VK_CAPITAL] = 0x01;

            IntPtr hwnd = GetForegroundWindow();
            uint pid;
            uint tid = GetWindowThreadProcessId(hwnd, out pid);
            IntPtr hkl = GetKeyboardLayout(tid);

            var sb = new StringBuilder(4);
            // Pass flag 0x4 (Windows 10 1607+) so ToUnicodeEx doesn't mutate dead-key state
            int res = ToUnicodeEx(vkCode, scanCode, state, sb, sb.Capacity, 4, hkl);
            if (res <= 0)
            {
                res = ToUnicodeEx(vkCode, scanCode, state, sb, sb.Capacity, 0, hkl);
            }
            return res > 0 ? sb.ToString(0, res) : null;
        }

        private static void QueueWork(Action action)
        {
            Thread t = new Thread(() =>
            {
                try { action(); } catch { }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
        }

        private void PerformAutoReplace(string original, string converted, bool toThai, int boundaryVk, int deleteCount)
        {
            _isReplacing = true;
            string savedClip = null;
            bool hadText = false;
            try
            {
                // Release modifier keys if held
                keybd_event((byte)VK_SHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);

                // Delete the typed word reliably
                for (int i = 0; i < deleteCount; i++)
                {
                    TapKey((byte)VK_BACK);
                }
                Thread.Sleep(35);

                // Save clipboard and paste converted text (works in Electron/Chromium!)
                try
                {
                    if (Clipboard.ContainsText())
                    {
                        savedClip = Clipboard.GetText();
                        hadText = true;
                    }
                }
                catch { }

                string suffix = boundaryVk == VK_SPACE ? " " : "";
                bool clipSet = false;
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    try
                    {
                        Clipboard.SetText(converted + suffix);
                        clipSet = true;
                        break;
                    }
                    catch
                    {
                        Thread.Sleep(15);
                    }
                }
                if (!clipSet) return;

                Thread.Sleep(25);
                SendCtrlKey((byte)VK_V);
                Thread.Sleep(50);

                if (boundaryVk == VK_RETURN) TapKey((byte)VK_RETURN);
                else if (boundaryVk == VK_TAB) TapKey((byte)VK_TAB);

                // Switch foreground keyboard layout to match converted language
                SwitchInputLanguage(toThai ? 0x041E : 0x0409);

                _lastOriginal = original;
                _lastConverted = converted;
                _lastConvertTime = DateTime.Now;
                _dict.RecordAutoConvert(original);

                if (StatusNotification != null)
                {
                    StatusNotification(original + " -> " + converted);
                }
            }
            finally
            {
                if (hadText && savedClip != null)
                {
                    Thread.Sleep(80);
                    try { Clipboard.SetText(savedClip); } catch { }
                }
                _isReplacing = false;
                ReplayDeferredKeys();
            }
        }

        private void ReplayDeferredKeys()
        {
            List<uint> keysToReplay = null;
            lock (_deferredKeysLock)
            {
                if (_deferredKeys.Count > 0)
                {
                    keysToReplay = new List<uint>(_deferredKeys);
                    _deferredKeys.Clear();
                }
            }
            if (keysToReplay == null) return;

            foreach (uint vk in keysToReplay)
            {
                TapKey((byte)vk);
            }
        }

        private void UndoLastConversion(string original, string converted)
        {
            _isReplacing = true;
            string savedClip = null;
            bool hadText = false;
            try
            {
                keybd_event((byte)VK_SHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);

                // Delete converted word + trailing space
                for (int i = 0; i < converted.Length + 1; i++)
                {
                    TapKey((byte)VK_BACK);
                }
                Thread.Sleep(25);

                try
                {
                    if (Clipboard.ContainsText())
                    {
                        savedClip = Clipboard.GetText();
                        hadText = true;
                    }
                }
                catch { }

                Clipboard.SetText(original + " ");
                Thread.Sleep(20);
                SendCtrlKey((byte)VK_V);
                Thread.Sleep(35);

                // Switch back to original language
                SwitchInputLanguage(Kedmanee.IsMostlyThai(original) ? 0x041E : 0x0409);

                // Learn user habit: never auto-convert this word again
                _dict.LearnIgnore(original);

                if (StatusNotification != null)
                {
                    StatusNotification("Learned ignore: " + original);
                }
            }
            finally
            {
                if (hadText && savedClip != null)
                {
                    Thread.Sleep(40);
                    try { Clipboard.SetText(savedClip); } catch { }
                }
                _isReplacing = false;
                ReplayDeferredKeys();
            }
        }

        private void ConvertSelectedText()
        {
            _isReplacing = true;
            string savedClip = null;
            bool hadText = false;
            try
            {
                keybd_event((byte)VK_SHIFT, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                Thread.Sleep(25);

                try
                {
                    if (Clipboard.ContainsText())
                    {
                        savedClip = Clipboard.GetText();
                        hadText = true;
                    }
                }
                catch { }

                Clipboard.Clear();
                SendCtrlKey((byte)VK_C);
                Thread.Sleep(80);

                if (Clipboard.ContainsText())
                {
                    string selected = Clipboard.GetText();
                    if (!string.IsNullOrEmpty(selected))
                    {
                        string converted = Kedmanee.ConvertAuto(selected);
                        Clipboard.SetText(converted);
                        Thread.Sleep(20);
                        SendCtrlKey((byte)VK_V);
                        Thread.Sleep(35);

                        SwitchInputLanguage(Kedmanee.IsMostlyThai(converted) ? 0x041E : 0x0409);
                    }
                }
            }
            finally
            {
                if (hadText && savedClip != null)
                {
                    Thread.Sleep(50);
                    try { Clipboard.SetText(savedClip); } catch { }
                }
                _isReplacing = false;
                ReplayDeferredKeys();
            }
        }

        private static void TapKey(byte vk)
        {
            byte scan = (byte)MapVirtualKey(vk, 0);
            keybd_event(vk, scan, 0, UIntPtr.Zero);
            Thread.Sleep(3);
            keybd_event(vk, scan, KEYEVENTF_KEYUP, UIntPtr.Zero);
            Thread.Sleep(3);
        }

        private static void SendCtrlKey(byte vk)
        {
            byte ctrlScan = (byte)MapVirtualKey((uint)VK_CONTROL, 0);
            byte keyScan = (byte)MapVirtualKey(vk, 0);
            keybd_event((byte)VK_CONTROL, ctrlScan, 0, UIntPtr.Zero);
            Thread.Sleep(8);
            keybd_event(vk, keyScan, 0, UIntPtr.Zero);
            Thread.Sleep(8);
            keybd_event(vk, keyScan, KEYEVENTF_KEYUP, UIntPtr.Zero);
            Thread.Sleep(8);
            keybd_event((byte)VK_CONTROL, ctrlScan, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        private static void SwitchInputLanguage(int lcid)
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return;
            IntPtr hkl = new IntPtr(lcid);
            PostMessage(hwnd, WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);
        }
    }
}
