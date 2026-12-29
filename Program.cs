using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RightLangPlus
{
    static class Program
    {
        private static Mutex _mutex;
        private const string RunRegistryKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string AppName = "RightLangPlus";

        [STAThread]
        static void Main()
        {
            bool createdNew;
            _mutex = new Mutex(true, "RightLangPlus_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("RightLangPlus is already running.", "RightLangPlus",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            var dict = new DictionaryEngine(baseDir);
            var hook = new KeyboardHook(dict);
            hook.Start();

            var trayIcon = new NotifyIcon();
            trayIcon.Icon = CreateTrayIcon(hook.Enabled);
            trayIcon.Visible = true;
            UpdateTooltip(trayIcon, hook.Enabled, dict);

            var menu = new ContextMenuStrip();

            var toggleItem = new ToolStripMenuItem("Auto-Convert: ON");
            toggleItem.Click += (s, e) =>
            {
                hook.Enabled = !hook.Enabled;
                toggleItem.Text = hook.Enabled ? "Auto-Convert: ON" : "Auto-Convert: OFF";
                trayIcon.Icon = CreateTrayIcon(hook.Enabled);
                UpdateTooltip(trayIcon, hook.Enabled, dict);
            };
            menu.Items.Add(toggleItem);

            menu.Items.Add(new ToolStripSeparator());

            var startupItem = new ToolStripMenuItem("Start with Windows");
            startupItem.CheckOnClick = false;
            startupItem.Checked = IsStartupEnabled();
            startupItem.Click += (s, e) =>
            {
                bool targetState = !startupItem.Checked;
                if (SetStartupEnabled(targetState))
                {
                    startupItem.Checked = targetState;
                }
            };
            menu.Items.Add(startupItem);

            menu.Items.Add(new ToolStripSeparator());

            var openDictItem = new ToolStripMenuItem("Open dict folder");
            openDictItem.Click += (s, e) =>
            {
                string dictDir = Path.Combine(baseDir, "dict");
                if (Directory.Exists(dictDir)) Process.Start("explorer.exe", dictDir);
            };
            menu.Items.Add(openDictItem);

            var reloadItem = new ToolStripMenuItem("Reload dictionaries");
            reloadItem.Click += (s, e) =>
            {
                dict.Reload();
                UpdateTooltip(trayIcon, hook.Enabled, dict);
                trayIcon.ShowBalloonTip(1500, "RightLangPlus",
                    string.Format("Reloaded: EN={0}, TH={1}, Ignore={2}", dict.EngCount, dict.ThaiCount, dict.IgnoredCount),
                    ToolTipIcon.Info);
            };
            menu.Items.Add(reloadItem);

            Action shutdownApp = () =>
            {
                dict.SaveHabits();
                trayIcon.Visible = false;
                hook.Dispose();
                Application.Exit();
            };

            var updateItem = new ToolStripMenuItem("Check for Updates (v" + AutoUpdater.CurrentVersion + ")...");
            updateItem.Click += (s, e) =>
            {
                AutoUpdater.CheckForUpdatesAsync(baseDir, false, shutdownApp);
            };
            menu.Items.Add(updateItem);

            menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) => shutdownApp();
            menu.Items.Add(exitItem);

            trayIcon.ContextMenuStrip = menu;

            trayIcon.ShowBalloonTip(2500, "RightLangPlus v" + AutoUpdater.CurrentVersion,
                "Auto-convert ON | Shift+CapsLock: Convert selection | Shift+Backspace: Undo & Learn Ignore",
                ToolTipIcon.Info);

            // Silent background update check on startup (only notifies if a newer version exists)
            AutoUpdater.CheckForUpdatesAsync(baseDir, true, shutdownApp);

            Application.Run();
        }

        private static bool IsStartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    if (key == null) return false;
                    object val = key.GetValue(AppName);
                    return val != null && !string.IsNullOrEmpty(val.ToString());
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool SetStartupEnabled(bool enable)
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key == null) return false;
                    if (enable)
                    {
                        key.SetValue(AppName, "\"" + Application.ExecutablePath + "\"");
                    }
                    else
                    {
                        key.DeleteValue(AppName, false);
                    }
                    return true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to update startup setting:\n" + ex.Message,
                    "RightLangPlus", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private static void UpdateTooltip(NotifyIcon icon, bool enabled, DictionaryEngine dict)
        {
            string state = enabled ? "ON" : "OFF";
            string text = string.Format("RightLangPlus ({0}) EN:{1} TH:{2}", state, dict.EngCount, dict.ThaiCount);
            if (text.Length > 63) text = text.Substring(0, 63);
            icon.Text = text;
        }

        private static Icon CreateTrayIcon(bool enabled)
        {
            var bmp = new Bitmap(32, 32);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                g.Clear(Color.Transparent);

                Color bg = enabled ? Color.FromArgb(14, 165, 233) : Color.FromArgb(100, 116, 139);
                using (var brush = new SolidBrush(bg))
                {
                    g.FillEllipse(brush, 1, 1, 30, 30);
                }

                using (var pen = new Pen(Color.White, 1.5f))
                {
                    g.DrawEllipse(pen, 2, 2, 28, 28);
                }

                using (var font = new Font("Segoe UI", 11, FontStyle.Bold, GraphicsUnit.Point))
                using (var textBrush = new SolidBrush(Color.White))
                {
                    var sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("RL", font, textBrush, new RectangleF(0, 1, 32, 31), sf);
                }
            }
            return Icon.FromHandle(bmp.GetHicon());
        }
    }
}
