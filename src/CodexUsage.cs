using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Clockwork
{
    // Use Codex's client protocol over private pipes. Only request the quota snapshot.
    internal static class CodexUsage
    {
        private const string Hello = "{\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"steam_punk_usage_gauges\",\"title\":\"Steam Punk Usage Gauges\",\"version\":\"4.0.0\"}}}";
        private const string Ready = "{\"method\":\"initialized\"}";
        private const string Request = "{\"id\":2,\"method\":\"account/rateLimits/read\"}";

        private static DateTimeOffset? Timestamp(object value)
        {
            long seconds;
            if (long.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out seconds) && seconds > 0 && seconds <= 253402300799L)
                return DateTimeOffset.FromUnixTimeSeconds(seconds);
            return null;
        }

        private static Allowance Window(object window)
        {
            decimal used;
            var value = UsageReport.Field(window, "usedPercent");
            if (value == null || !decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                NumberStyles.Float, CultureInfo.InvariantCulture, out used) || used < 0 || used > 100) return null;
            return new Allowance { Used = used, Name = "Codex", Reset = Timestamp(UsageReport.Field(window, "resetsAt")) };
        }

        private static void ReadResets(object result, Reading reading)
        {
            object summary = UsageReport.Field(result, "rateLimitResetCredits");
            int count;
            if (!int.TryParse(Convert.ToString(UsageReport.Field(summary, "availableCount"), CultureInfo.InvariantCulture),
                NumberStyles.None, CultureInfo.InvariantCulture, out count)) return;
            // The list can be omitted or truncated. Do not count the rows, read IDs, or confuse plan credits with resets.
            reading.ResetCount = count;
            var rows = UsageReport.Field(summary, "credits") as IEnumerable<object>;
            if (count == 0 || rows == null) return;
            foreach (var row in rows)
            {
                if (UsageReport.Field(row, "status") as string != "available") continue;
                var expires = Timestamp(UsageReport.Field(row, "expiresAt"));
                if (expires.HasValue && expires > reading.AsOf &&
                    (!reading.NextResetExpiry.HasValue || expires < reading.NextResetExpiry))
                    reading.NextResetExpiry = expires;
            }
        }

        internal static Reading Parse(object result, DateTimeOffset now)
        {
            object byId = UsageReport.Field(result, "rateLimitsByLimitId");
            object bucket = UsageReport.Field(byId, "codex") ?? UsageReport.Field(result, "rateLimits");
            string name = UsageReport.Field(bucket, "limitId") as string;
            var reading = new Reading { AsOf = now };
            ReadResets(result, reading);
            if (string.IsNullOrEmpty(name) || string.Equals(name, "codex", StringComparison.OrdinalIgnoreCase))
            {
                // The position of the windows is not a duration. A session must never drive a weekly dial.
                foreach (var key in new[] { "primary", "secondary" })
                {
                    var item = UsageReport.Field(bucket, key);
                    var mins = Convert.ToString(UsageReport.Field(item, "windowDurationMins"), CultureInfo.InvariantCulture);
                    if (mins == "10080") reading.All = reading.All ?? Window(item);
                    if (mins == "300") reading.Session = reading.Session ?? Window(item);
                }
            }
            if (reading.All == null && reading.Session == null && !reading.ResetCount.HasValue)
                throw new UsageProblem("Codex limits unavailable",
                    "No weekly or five-hour Codex allowance was reported. Check the account signed in to the Codex CLI.", true);
            return reading;
        }

        private static string FindCli()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var dirs = new[] { Path.Combine(profile, ".local", "bin"), Path.Combine(roaming, "npm"),
                Path.Combine(local, "Microsoft", "WinGet", "Links"), Path.Combine(profile, ".cargo", "bin") }
                .Concat((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(p => p.Trim().Trim('"')))
                .Where(ClaudeUsage.LocalInstallDirectory).Distinct(StringComparer.OrdinalIgnoreCase);
            // Resolve the native Windows executable, including both layouts of the official npm distribution.
            var arches = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE") == "ARM64"
                ? new[] { "arm64", "x64" } : new[] { "x64", "arm64" };
            foreach (var dir in dirs)
            {
                string exe = Path.Combine(dir, "codex.exe");
                if (File.Exists(exe)) return exe;
                string scope = Path.Combine(dir, "node_modules", "@openai");
                string npm = Path.Combine(scope, "codex");
                foreach (var arch in arches)
                {
                    string triple = (arch == "arm64" ? "aarch64" : "x86_64") + "-pc-windows-msvc";
                    string package = "codex-win32-" + arch;
                    foreach (var root in new[] { Path.Combine(npm, "node_modules", "@openai", package), Path.Combine(scope, package), npm })
                    {
                        foreach (var folder in new[] { "bin", "codex" })
                        {
                            exe = Path.Combine(root, "vendor", triple, folder, "codex.exe");
                            if (File.Exists(exe)) return exe;
                        }
                    }
                }
            }
            throw new UsageProblem("Codex CLI needed", "Install the Codex CLI for this Windows user and sign in with ChatGPT, then press F5.", true);
        }

        private static UsageProblem Failure(string reason)
        {
            if (Regex.IsMatch(reason, @"\b401\b|not logged|not signed|unauthori|authenticate|requires .*auth|sign in|log in|token expired|api.key", RegexOptions.IgnoreCase))
                return new UsageProblem("Sign in to Codex", "Sign in with ChatGPT in the Codex CLI, then refresh. An API key alone has no subscription gauge.", true);
            if (Regex.IsMatch(reason, @"method not found|unknown variant|unknown method|32601|unrecognized subcommand", RegexOptions.IgnoreCase))
                return new UsageProblem("Update Codex", "This version of the Codex CLI does not support the usage report. Update Codex and refresh.");
            if (Regex.IsMatch(reason, @"\b429\b|too many requests", RegexOptions.IgnoreCase))
                return new UsageProblem("Codex is busy", "The usage check was rate limited. The meter will retry later.");
            if (Regex.IsMatch(reason, @"sqlite|state db|access is denied", RegexOptions.IgnoreCase))
                return new UsageProblem("Codex could not start", "Open the Codex CLI under your Windows account, then press F5 to retry.");
            return new UsageProblem("Codex unavailable", "Check the connection and sign-in in the Codex CLI, then press F5.");
        }

        private static object Reply(Process process, int request, Stopwatch watch, CancellationToken token)
        {
            var json = new JavaScriptSerializer();
            for (;;)
            {
                token.ThrowIfCancellationRequested();
                int left = 45000 - (int)watch.ElapsedMilliseconds;
                var next = process.StandardOutput.ReadLineAsync();
                if (left <= 0 || !next.Wait(left, token))
                    throw new UsageProblem("Codex timed out", "Codex did not return usage in 45 seconds. The meter will retry.");
                if (next.Result == null) throw new EndOfStreamException();
                object msg;
                try { msg = json.DeserializeObject(next.Result); }
                catch (ArgumentException) { continue; }
                catch (InvalidOperationException) { continue; }
                if (UsageReport.Field(msg, "method") != null || !object.Equals(UsageReport.Field(msg, "id"), request)) continue;
                object error = UsageReport.Field(msg, "error");
                if (error != null) throw Failure(UsageReport.Field(error, "code") + " " + UsageReport.Field(error, "message"));
                return UsageReport.Field(msg, "result");
            }
        }

        internal static ProcessStartInfo Command()
        {
            return new ProcessStartInfo {
                FileName = FindCli(), Arguments = "app-server --listen stdio://",
                WorkingDirectory = Path.GetTempPath(), UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
        }

        internal static Reading Read(CancellationToken token) { return Read(Command(), token); }

        internal static Reading Read(ProcessStartInfo command, CancellationToken token)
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
                        process.StandardInput.WriteLine(Hello);
                        process.StandardInput.Flush();
                        Reply(process, 1, watch, token);
                        process.StandardInput.WriteLine(Ready);
                        process.StandardInput.WriteLine(Request);
                        process.StandardInput.Flush();
                        object response = Reply(process, 2, watch, token);
                        return Parse(response, DateTimeOffset.UtcNow);
                    }
                    catch (Exception ex)
                    {
                        token.ThrowIfCancellationRequested();
                        if (ex is IOException && errors.Wait(300)) throw Failure(errors.Result);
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
