using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;

namespace Clockwork
{
    // One short-lived CLI per check. Only initialization and a read-only quota request go over stdin.
    internal static class UsageRpc
    {
        private static object Reply(Process process, int request, Stopwatch watch, CancellationToken token,
            string provider, Func<string, UsageProblem> failure)
        {
            var json = new JavaScriptSerializer();
            for (;;)
            {
                token.ThrowIfCancellationRequested();
                int left = 45000 - (int)watch.ElapsedMilliseconds;
                var next = process.StandardOutput.ReadLineAsync();
                if (left <= 0 || !next.Wait(left, token))
                    throw new UsageProblem(provider + " timed out", provider + " did not return usage in 45 seconds. The meter will retry.");
                if (next.Result == null) throw new EndOfStreamException();
                object msg;
                try { msg = json.DeserializeObject(next.Result); }
                catch (ArgumentException) { continue; }
                catch (InvalidOperationException) { continue; }
                if (UsageReport.Field(msg, "method") != null || !object.Equals(UsageReport.Field(msg, "id"), request)) continue;
                object error = UsageReport.Field(msg, "error");
                if (error != null) throw failure(UsageReport.Field(error, "code") + " " + UsageReport.Field(error, "message"));
                return UsageReport.Field(msg, "result");
            }
        }

        internal static object Query(ProcessStartInfo command, CancellationToken token, string provider,
            string hello, Action<TextWriter, object> initialized, string request, Func<string, UsageProblem> failure)
        {
            token.ThrowIfCancellationRequested();
            using (var process = new Process { StartInfo = command })
            {
                process.Start();
                Action stop = delegate {
                    try { if (!process.HasExited) process.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                };
                using (token.Register(stop))
                {
                    // Drain diagnostics so they cannot block the protocol. Never display or store their contents.
                    var errors = process.StandardError.ReadToEndAsync();
                    var watch = Stopwatch.StartNew();
                    try
                    {
                        process.StandardInput.WriteLine(hello);
                        process.StandardInput.Flush();
                        initialized(process.StandardInput, Reply(process, 1, watch, token, provider, failure));
                        process.StandardInput.WriteLine(request);
                        process.StandardInput.Flush();
                        return Reply(process, 2, watch, token, provider, failure);
                    }
                    catch (Exception ex)
                    {
                        token.ThrowIfCancellationRequested();
                        if (ex is IOException && errors.Wait(300)) throw failure(errors.Result);
                        throw;
                    }
                    finally
                    {
                        try { process.StandardInput.Close(); } catch (IOException) { }
                        if (!process.WaitForExit(1500)) stop();
                    }
                }
            }
        }
    }
}
