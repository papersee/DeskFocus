using System;
using System.Threading;
using System.Windows.Forms;
using DeskFocus.Core;
using DeskFocus.UI;

namespace DeskFocus
{
    internal static class Program
    {
        private const string MutexName = "Local\\DeskFocus_SingleInstance_v1";
        private const string ShowMessageName = "DeskFocus_ShowMainWindow_v1";

        [STAThread]
        private static void Main(string[] args)
        {
            NativeMethods.TryEnablePerMonitorDpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            uint showMsg = NativeMethods.RegisterWindowMessage(ShowMessageName);
            bool createdNew;
            using (Mutex mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    NativeMethods.PostMessage(NativeMethods.HWND_BROADCAST, showMsg, IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                bool startMinimized = false;
                if (args != null)
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(args[i], "--silent", StringComparison.OrdinalIgnoreCase))
                        {
                            startMinimized = true;
                        }
                    }
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(
                        "DeskFocus 遇到异常：\r\n" + e.Exception.Message,
                        "DeskFocus",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                };

                Application.Run(new MainForm(showMsg, startMinimized));
            }
        }
    }
}
