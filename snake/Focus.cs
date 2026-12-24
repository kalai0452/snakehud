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

        public static void FocusSession(Session s)
        {
            ProcessStartInfo p = new ProcessStartInfo(System.Reflection.Assembly.GetExecutingAssembly().Location,
                "--focus " + Quote(s.Title) + " " + Quote(s.Proj));
            p.UseShellExecute = false;
            using (Process child = Process.Start(p)) Native.AllowSetForegroundWindow(child.Id);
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
        static readonly List<IntPtr> windows = new List<IntPtr>();

        static bool Collect(IntPtr h, IntPtr data)
        {
            StringBuilder name = new StringBuilder(80);
            Native.GetClassNameW(h, name, name.Capacity);
            if (Native.IsWindowVisible(h) && name.ToString() == Cfg.TerminalClass) windows.Add(h);
            return true;
        }

        static void Front(IntPtr h)
        {
            if (Native.IsIconic(h)) Native.ShowWindow(h, 9);             // restore
            Native.SetForegroundWindow(h);
        }

        // the first tab whose name holds the title, else the project; else just the first terminal window
        public static int Run(string title, string proj, bool dry)
        {
            Native.WindowEnum each = Collect;
            Native.EnumWindows(each, IntPtr.Zero);
            GC.KeepAlive(each);
            if (windows.Count == 0) { Console.WriteLine("no Windows Terminal window"); return 2; }
            List<KeyValuePair<IntPtr, AutomationElement>> tabs = new List<KeyValuePair<IntPtr, AutomationElement>>();
            PropertyCondition isTab = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem);
            foreach (IntPtr h in windows)
                foreach (AutomationElement t in AutomationElement.FromHandle(h).FindAll(TreeScope.Descendants, isTab))
                    tabs.Add(new KeyValuePair<IntPtr, AutomationElement>(h, t));
            foreach (string needle in new string[] { title, proj })
            {
                if (needle == null || needle.Length < 3) continue;
                foreach (KeyValuePair<IntPtr, AutomationElement> tab in tabs)
                {
                    string name = tab.Value.Current.Name;
                    if (name.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (dry) { Console.WriteLine("would pick tab \"" + name + "\" (matched \"" + needle + "\"), window " + (windows.IndexOf(tab.Key) + 1) + " of " + windows.Count); return 0; }
                    Front(tab.Key);
                    ((SelectionItemPattern)tab.Value.GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                    return 0;
                }
            }
            if (dry) { Console.WriteLine("no tab matches (" + tabs.Count + " tabs seen), would bring window 1 of " + windows.Count + " forward"); return 1; }
            Front(windows[0]);
            return 1;
        }
    }
}
