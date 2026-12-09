using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SpectreHelper.UI;

namespace SpectreHelper
{
    internal static class Program
    {
        private const string MutexName = "Global\\SpectreHelperSingleInstanceMutex";

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [STAThread]
        private static void Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    IntPtr hWnd = FindWindow(null, "SpectreHelper");
                    if (hWnd != IntPtr.Zero)
                    {
                        ShowWindow(hWnd, 9); // SW_RESTORE
                        SetForegroundWindow(hWnd);
                    }
                    return;
                }

                bool startInTray = false;
                if (args != null)
                {
                    foreach (string a in args)
                    {
                        if (a.Equals("--tray", StringComparison.OrdinalIgnoreCase) || a.Equals("/tray", StringComparison.OrdinalIgnoreCase))
                            startInTray = true;
                    }
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayForm(startInTray));
            }
        }
    }
}
