using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;

[assembly: AssemblyTitle("Steam Punk Usage Gauges - Pocket Watch")]
[assembly: AssemblyProduct("Steam Punk Usage Gauges")]
[assembly: AssemblyDescription("Desktop usage gauges for Claude, Fable, Codex, Gemini in Antigravity and Grok Build")]
[assembly: AssemblyVersion("4.2.0.0")]
[assembly: AssemblyFileVersion("4.2.0.0")]
[assembly: AssemblyInformationalVersion("4.2.0-beta.1")]
[assembly: TargetFramework(".NETFramework,Version=v4.8")]
[assembly: ComVisible(false)]

namespace Clockwork
{
    internal static class Program
    {
        [STAThread]
        public static void Main()
        {
            const string name = @"Local\SteamPunkUsageGauges.ConceptV4.PocketWatch";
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
