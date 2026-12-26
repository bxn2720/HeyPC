using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("HeyPC")]
[assembly: AssemblyProduct("HeyPC")]
[assembly: AssemblyVersion(HeyPC.Program.Version + ".0")]

namespace HeyPC
{
    static class Program
    {
        public const string Version = "0.3.0";

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest")
                return SelfTest.Run(args.Length > 1 ? args[1] : "selftest.log", args.Length > 2 ? args[2] : "all");

            Config.Load(); // sets the language
            if (args.Length > 0 && args[0] == "--mcp")
            {
                Application.EnableVisualStyles();
                new McpServer(AppIndex.FromStartMenu(), c => ConfirmForm.Ask(null, c), text => ReadAloud.Send(ReadAloud.PipeName, text))
                    .Run(Console.OpenStandardInput(), Console.OpenStandardOutput());
                return 0;
            }

            bool first;
            using (new Mutex(true, "HeyPC.SingleInstance", out first))
            {
                if (!first)
                {
                    MessageBox.Show(L.T("HeyPC is already running. You find it next to the clock.", "HeyPC läuft schon. Du findest es unten rechts neben der Uhr."), "HeyPC");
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
