using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using SpectreHelper.UI;

namespace SpectreHelper
{
    internal static class Program
    {
        private const string MutexName = "Local\\SpectreHelperSingleInstanceMutex";
        private static Mutex _mutex;
        private static bool _ownsMutex;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        public static void ReleaseSingleInstanceMutex()
        {
            try
            {
                if (_mutex != null)
                {
                    if (_ownsMutex)
                    {
                        try { _mutex.ReleaseMutex(); } catch { }
                        _ownsMutex = false;
                    }
                    _mutex.Dispose();
                    _mutex = null;
                }
            }
            catch { }
        }

        private static void LogCrash(Exception ex)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SpectreHelper");
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "crash.log"), DateTime.Now.ToString("o") + "\r\n" + ex.ToString());
            }
            catch { }
        }

        [STAThread]
        private static void Main(string[] args)
        {
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                LogCrash(e.Exception);
                MessageBox.Show("SpectreHelper error:\n\n" + e.Exception.Message, "SpectreHelper", MessageBoxButtons.OK, MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
            {
                var ex = e.ExceptionObject as Exception;
                if (ex != null) LogCrash(ex);
            };

            bool startInTray = false;
            bool waitForPrevious = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (a.Equals("--tray", StringComparison.OrdinalIgnoreCase) || a.Equals("/tray", StringComparison.OrdinalIgnoreCase))
                        startInTray = true;
                    if (a.Equals("--elevated", StringComparison.OrdinalIgnoreCase))
                        waitForPrevious = true;
                }
            }

            bool createdNew = false;
            int attempts = waitForPrevious ? 25 : 1;
            for (int i = 0; i < attempts; i++)
            {
                try
                {
                    _mutex = new Mutex(true, MutexName, out createdNew);
                    _ownsMutex = createdNew;
                    if (!createdNew && waitForPrevious)
                    {
                        try
                        {
                            _ownsMutex = _mutex.WaitOne(200, false);
                        }
                        catch (AbandonedMutexException)
                        {
                            _ownsMutex = true;
                        }
                        createdNew = _ownsMutex;
                    }
                    if (createdNew) break;
                    if (waitForPrevious)
                    {
                        ReleaseSingleInstanceMutex();
                        Thread.Sleep(150);
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    if (!waitForPrevious || i == attempts - 1) break;
                    Thread.Sleep(200);
                }
            }

            if (!createdNew)
            {
                IntPtr hWnd = FindWindow(null, "SpectreHelper");
                if (hWnd != IntPtr.Zero)
                {
                    ShowWindow(hWnd, 9); // SW_RESTORE
                    SetForegroundWindow(hWnd);
                }
                ReleaseSingleInstanceMutex();
                return;
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayForm(startInTray));
            }
            catch (Exception ex)
            {
                LogCrash(ex);
                MessageBox.Show("SpectreHelper failed to start:\n\n" + ex.Message, "SpectreHelper", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                ReleaseSingleInstanceMutex();
            }
        }
    }
}
