using System;
using System.Threading;
using System.Windows.Forms;

namespace SwearGuard
{
    static class Program
    {
        private static Mutex mutex;
        private static EventWaitHandle showEvent;

        [STAThread]
        static void Main(string[] args)
        {
            bool createdNew;
            mutex = new Mutex(true, "SwearGuard_SingleInstance", out createdNew);
            if (!createdNew)
            {
                try
                {
                    using (EventWaitHandle ev = EventWaitHandle.OpenExisting("SwearGuardShowEvent"))
                    {
                        ev.Set();
                    }
                }
                catch { }
                return;
            }

            bool minimized = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--minimized", StringComparison.OrdinalIgnoreCase)) minimized = true;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                try
                {
                    MessageBox.Show("程序遇到一个小问题：" + e.Exception.Message, "别骂了",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                catch { }
            };

            MainForm form = new MainForm(minimized);

            showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "SwearGuardShowEvent");
            Thread listener = new Thread(delegate()
            {
                while (true)
                {
                    try { showEvent.WaitOne(); }
                    catch { break; }
                    if (form.IsDisposed) break;
                    while (!form.IsHandleCreated && !form.IsDisposed) Thread.Sleep(50);
                    if (form.IsDisposed) break;
                    try
                    {
                        form.BeginInvoke(new MethodInvoker(form.ShowFromTray));
                    }
                    catch { }
                }
            });
            listener.IsBackground = true;
            listener.Start();

            Application.Run(form);
        }
    }
}
