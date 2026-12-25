// The icon by the clock: the way to the panel, the two switches and Quit for someone who forgets the keys.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using Forms = System.Windows.Forms;

namespace SnakeHud
{
    class Tray : IDisposable
    {
        readonly Forms.NotifyIcon icon = new Forms.NotifyIcon();

        public Tray(string baseDir, bool pet, Func<bool> calm, Func<bool> sound, Func<string> way, Action panel, Action toggleCalm, Action toggleSound)
        {
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open panel  (Ctrl+Alt+Shift+H)", null, delegate { panel(); });
            Forms.ToolStripMenuItem calmItem = new Forms.ToolStripMenuItem("Rest until a session needs me", null, delegate { toggleCalm(); });
            Forms.ToolStripMenuItem soundItem = new Forms.ToolStripMenuItem("Sound and reminders when a session needs me", null, delegate { toggleSound(); });
            if (!pet) { menu.Items.Add(calmItem); menu.Items.Add(soundItem); }
            menu.Items.Add("Start with Windows: on", null, delegate { Script(baseDir, "autostart.ps1", "on"); });
            menu.Items.Add("Start with Windows: off", null, delegate { Script(baseDir, "autostart.ps1", "off"); });
            menu.Items.Add("Quit SnakeHUD", null, delegate { Script(baseDir, "stop.ps1", ""); });
            menu.Opening += delegate { calmItem.Checked = calm(); calmItem.Text = "Rest until a session needs me  (then: " + way() + ")"; soundItem.Checked = sound(); };

            using (Bitmap b = new Bitmap(32, 32))
            {
                using (Graphics g = Graphics.FromImage(b))
                using (Pen body = new Pen(Color.FromArgb(20, 166, 198), 6))
                {
                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.DrawArc(body, 4, 4, 24, 24, 20, 300);
                    g.FillEllipse(Brushes.White, 22, 17, 7, 7);
                }
                icon.Icon = Icon.FromHandle(b.GetHicon());
            }
            icon.Text = "SnakeHUD";
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += delegate { panel(); };
            icon.Visible = true;
        }

        static void Script(string dir, string file, string argument)
        {
            try
            {
                ProcessStartInfo p = new ProcessStartInfo("powershell", "-NoProfile -ExecutionPolicy Bypass -File \"" + Path.Combine(dir, file) + "\" " + argument);
                p.UseShellExecute = false; p.CreateNoWindow = true;
                using (Process.Start(p)) { }
            }
            catch (System.ComponentModel.Win32Exception e) { Program.Log("tray " + file, e); }
        }

        public void Dispose() { icon.Visible = false; icon.Dispose(); }
    }
}
