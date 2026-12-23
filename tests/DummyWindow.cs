using System;
using System.Drawing;
using System.Windows.Forms;

namespace DummyWindowApp
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string title = (args != null && args.Length > 0) ? args[0] : "DummyGameWindow";
            bool startMin = (args != null && args.Length > 1 && args[1] == "--min");

            Form f = new Form
            {
                Text = title,
                Size = new Size(420, 260),
                StartPosition = FormStartPosition.Manual,
                Location = new Point(60, 60),
                WindowState = startMin ? FormWindowState.Minimized : FormWindowState.Normal
            };
            Application.Run(f);
        }
    }
}
