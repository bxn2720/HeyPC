using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("HeyPC")]
[assembly: AssemblyProduct("HeyPC")]
[assembly: AssemblyVersion(HeyPC.Program.Version + ".0")]

namespace HeyPC
{
    static class Program
    {
        public const string Version = "0.1.6";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string type, string title);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest")
                return SelfTest.Run(args.Length > 1 ? args[1] : "selftest.log", args.Length > 2 ? args[2] : "all");

            Config.Load(); // sets the language
            if (args.Length > 0 && args[0] == "--mcp")
            {
                Application.EnableVisualStyles();
                new McpServer(AppIndex.FromStartMenu(), c => !ReadAloud.NeedsClick(c, ReadAloud.AskBefore(ReadAloud.PipeName)) || ConfirmForm.Ask(null, c), text => ReadAloud.Send(ReadAloud.PipeName, text))
                    .Run(Console.OpenStandardInput(), Console.OpenStandardOutput());
                return 0;
            }

            bool first;
            using (new Mutex(true, "HeyPC.SingleInstance", out first))
            {
                if (!first)
                {
                    IntPtr window = FindWindow(null, "HeyPC");
                    if (IsIconic(window)) ShowWindow(window, 9); // restore
                    SetForegroundWindow(window);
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
