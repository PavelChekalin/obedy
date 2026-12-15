using System;
using System.Threading;
using System.Windows.Forms;

namespace Obedy
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool headless = false;
            string dataDir = null;
            int portOverride = 0;
            foreach (string a in args)
            {
                if (a == "--headless") headless = true;
                else if (a.StartsWith("--data=")) dataDir = a.Substring(7);
                else if (a.StartsWith("--port="))
                {
                    int p;
                    if (int.TryParse(a.Substring(7), out p)) portOverride = p;
                }
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            AppContext ctx = new AppContext(baseDir, dataDir, portOverride);

            if (headless)
            {
                HttpServer server = new HttpServer(ctx);
                string err;
                if (!server.Start(out err))
                {
                    ctx.Log("Headless не запущен: " + err);
                    return;
                }
                Thread.Sleep(Timeout.Infinite);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(ctx));
        }
    }
}

