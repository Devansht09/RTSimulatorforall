using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Forms;

namespace Snaptap
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool created;
            using (var mutex = new Mutex(true, "Local\\Snaptap.SingleInstance", out created))
            {
                if (!created)
                {
                    MessageBox.Show("Snaptap is already running (check the system tray).", "Snaptap",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                try { Native.SetProcessDPIAware(); } catch (Exception) { }
                // The hook runs on the UI thread: keep it responsive so Windows never drops it.
                try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.AboveNormal; } catch (Exception) { }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm(Config.Load()));
            }
        }
    }
}
