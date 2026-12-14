using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace SnowblindTrainer
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // Two trainers patching the same game would fight over the same code, so allow one.
            using (var mutex = new Mutex(true, @"Local\SnowblindTrainer.SingleInstance", out bool created))
            {
                if (!created)
                {
                    MessageBox.Show("The trainer is already running.", "Project Snowblind Trainer",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var g = Graphics.FromHwnd(IntPtr.Zero))
                    Ui.S = g.DpiX / 96f;

                Application.Run(new MainForm());
                GC.KeepAlive(mutex);
            }
        }
    }
}
