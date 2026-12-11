using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("Steam Punk Usage Gauges")]
[assembly: AssemblyProduct("Steam Punk Usage Gauges")]
[assembly: AssemblyDescription("A desktop instrument for Claude Code weekly allowances")]
[assembly: AssemblyVersion("2.4.0.0")]
[assembly: AssemblyFileVersion("2.4.0.0")]
[assembly: AssemblyInformationalVersion("2.4.0-beta.1")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]
[assembly: ComVisible(false)]

namespace Clockwork
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            const string name = @"Local\Clockwork.ClaudeUsageMeter.v1";
            bool first;
            using (var instance = new Mutex(true, name, out first))
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Show"))
            {
                if (!first) { show.Set(); return; }
                try
                {
                    var app = new Application { ShutdownMode=ShutdownMode.OnMainWindowClose };
                    var widget = new Widget(Preferences.Load(), true);
                    app.MainWindow = widget;
                    var listener = ThreadPool.RegisterWaitForSingleObject(show, delegate {
                        if (!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke(new Action(widget.Reveal));
                    }, null, Timeout.Infinite, false);
                    try { app.Run(widget); }
                    finally { listener.Unregister(null); }
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }
}
