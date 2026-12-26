using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("HeyPC")]
[assembly: AssemblyProduct("HeyPC")]
[assembly: AssemblyVersion("0.1.0.0")]

namespace HeyPC
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest")
                return SelfTest.Run(args.Length > 1 ? args[1] : "selftest.log", args.Length > 2 ? args[2] : "all");

            bool first;
            using (new Mutex(true, "HeyPC.SingleInstance", out first))
            {
                if (!first)
                {
                    MessageBox.Show("HeyPC läuft schon. Du findest es unten rechts neben der Uhr.", "HeyPC");
                    return 0;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
            return 0;
        }
    }
}
