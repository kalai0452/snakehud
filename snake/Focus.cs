// Double-click actions. A session: SnakeHud.exe --focus "<title>" "<proj>" runs as a short-lived child, so that
// UI Automation is never loaded into the snake itself. A task: its log in a PowerShell window.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows.Automation;

namespace SnakeHud
{
    static class Actions
    {
        // one argument on a Windows command line
        public static string Quote(string s)
        {
            StringBuilder b = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in s)
            {
                if (c == '\\') { slashes++; continue; }
                if (c == '"') b.Append('\\', slashes * 2 + 1); else b.Append('\\', slashes);
                b.Append(c);
                slashes = 0;
            }
            return b.Append('\\', slashes * 2).Append('"').ToString();
        }

        // why it cannot jump, for the panel; null = done, or handed to "child", whose exit code says how it went
        public static string FocusSession(Session s, out Process child)
        {
            child = null;
            if (s.Entry == "claude-desktop") return "can't jump to the desktop app";
            if (s.Entry == "claude-vscode" || s.Host == "vscode") return Focus.VsCode(s.Proj);
            if (Focus.Windows(Cfg.TerminalClass).Count == 0) return "no Windows Terminal window";
            ProcessStartInfo p = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,
                "--focus " + Quote(s.Title) + " " + Quote(s.Proj) + (s.Host == "wt" ? " --in-terminal" : ""));
            p.UseShellExecute = false;
            child = Process.Start(p);
            Native.AllowSetForegroundWindow(child.Id);
            return null;
        }

        public static string LogPath(AntiTask a, string baseDir)
        {
            if (a.Log.Length > 0 && Path.IsPathRooted(a.Log)) return a.Log;
            return Path.GetFullPath(Path.Combine(baseDir, Cfg.OutboxFromBase, a.Id, "agy.log"));
        }

        // false = there is no log
        public static bool OpenLog(AntiTask a, string baseDir)
        {
            string path = LogPath(a, baseDir);
            if (!File.Exists(path)) return false;
            ProcessStartInfo p = new ProcessStartInfo("powershell", "-NoProfile -NoExit -Command \"Get-Content -Wait -Tail 40 -LiteralPath $env:SNAKE_LOG\"");
            p.UseShellExecute = false;                                   // the path goes in the environment, not on the command line
            p.EnvironmentVariables["SNAKE_LOG"] = path;
            using (Process child = Process.Start(p)) Native.AllowSetForegroundWindow(child.Id);
            return true;
        }
    }

    static class Focus
    {
        public static List<IntPtr> Windows(string windowClass)
        {
            List<IntPtr> found = new List<IntPtr>();
            Native.WindowEnum each = delegate(IntPtr h, IntPtr data)
            {
                StringBuilder name = new StringBuilder(80);
                Native.GetClassNameW(h, name, name.Capacity);
                if (Native.IsWindowVisible(h) && name.ToString() == windowClass) found.Add(h);
                return true;
            };
            Native.EnumWindows(each, IntPtr.Zero);
            GC.KeepAlive(each);
            return found;
        }

        // The one window titled "... - <folder> - Visual Studio Code"; -1 when none or more than one fits.
        public static int VsCodeMatch(IList<string> titles, string proj)
        {
            int found = -1;
            if (string.IsNullOrEmpty(proj)) return found;
            for (int i = 0; i < titles.Count; i++)
            {
                string[] parts = titles[i].Split(new string[] { " - " }, StringSplitOptions.None);
                int app = Array.FindIndex(parts, delegate(string p) { return p.StartsWith("Visual Studio Code", StringComparison.Ordinal); });
                bool fits = false;
                for (int k = app >= 2 ? 1 : 0; k < app; k++)            // the first of several parts is the open file's name
                    fits |= string.Equals(parts[k], proj, StringComparison.OrdinalIgnoreCase) || string.Equals(parts[k], proj + " (Workspace)", StringComparison.OrdinalIgnoreCase);
                if (!fits) continue;
                if (found >= 0) return -1;
                found = i;
            }
            return found;
        }

        public static string VsCode(string proj)
        {
            List<IntPtr> windows = Windows("Chrome_WidgetWin_1");
            List<string> titles = new List<string>();
            foreach (IntPtr h in windows)
            {
                StringBuilder title = new StringBuilder(512);
                Native.GetWindowTextW(h, title, title.Capacity);
                titles.Add(title.ToString());
            }
            int i = VsCodeMatch(titles, proj);
            if (i < 0) return "can't tell which VS Code window";
            return Front(windows[i]) ? null : "Windows blocked the jump";
        }

        static bool Front(IntPtr h)
        {
            if (Native.IsIconic(h)) Native.ShowWindow(h, 9);             // restore
            return Native.SetForegroundWindow(h);
        }

        // The one tab whose name holds the title; for a session known to be in Windows Terminal, else the one that
        // holds the folder name. -1 when none or several fit: then no window is touched.
        public static int TabMatch(IList<string> names, string title, string proj, bool inTerminal)
        {
            foreach (string needle in new string[] { title, inTerminal ? proj : null })
            {
                if (needle == null || needle.Length < 3) continue;
                int found = -1, count = 0;
                for (int i = 0; i < names.Count; i++)
                    if (names[i].IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0) { found = i; count++; }
                if (count > 0) return count == 1 ? found : -1;
            }
            return -1;
        }

        public static string Why(int exitCode)
        {
            if (exitCode == 0) return null;
            if (exitCode == 1) return "can't tell which terminal tab";
            if (exitCode == 2) return "no Windows Terminal window";
            return exitCode == 3 ? "Windows blocked the jump" : "jump failed, see crash.log";
        }

        // exit codes: see Why
        public static int Run(string title, string proj, bool inTerminal, bool dry)
        {
            List<IntPtr> windows = Windows(Cfg.TerminalClass);
            if (windows.Count == 0) { Console.WriteLine("no Windows Terminal window"); return 2; }
            List<KeyValuePair<IntPtr, AutomationElement>> tabs = new List<KeyValuePair<IntPtr, AutomationElement>>();
            PropertyCondition isTab = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
            foreach (IntPtr h in windows)
                foreach (AutomationElement t in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, isTab))
                    tabs.Add(new KeyValuePair<IntPtr, AutomationElement>(h, t));
            List<string> names = new List<string>();
            foreach (KeyValuePair<IntPtr, AutomationElement> tab in tabs) names.Add(tab.Value.Current.Name);
            int at = TabMatch(names, title, proj, inTerminal);
            if (at < 0) { if (dry) Console.WriteLine("no single tab fits (" + tabs.Count + " tabs seen), nothing would move"); return 1; }
            if (dry) { Console.WriteLine("would pick tab \"" + names[at] + "\", window " + (windows.IndexOf(tabs[at].Key) + 1) + " of " + windows.Count); return 0; }
            if (!Front(tabs[at].Key)) return 3;
            ((SelectionItemPattern)tabs[at].Value.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
            return 0;
        }
    }
}
