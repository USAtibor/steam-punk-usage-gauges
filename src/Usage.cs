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
    internal sealed class Allowance
    {
        public decimal Used;
        public DateTimeOffset? Reset;
        public string Name;

        public bool Expired(DateTimeOffset now) { return Reset.HasValue && Reset.Value <= now; }

        public string UsedText
        {
            get
            {
                if (Used > 0 && Used < 0.1m) return "<" + 0.1m.ToString(CultureInfo.CurrentCulture);
                if (Used < 100 && Used > 99.9m) return ">" + 99.9m.ToString(CultureInfo.CurrentCulture);
                return Used.ToString("0.#", CultureInfo.CurrentCulture);
            }
        }
    }

    internal sealed class Reading
    {
        public Allowance All;
        public Allowance Fable;
        public Allowance Session;
        public int? ResetCount;
        public DateTimeOffset? NextResetExpiry;
        public string FableDetail;
        public DateTimeOffset AsOf;
        public bool Cached;
        public bool Saved;
    }

    internal sealed class UsageProblem : Exception
    {
        public readonly string Detail;
        public readonly bool ClearReading;
        public readonly bool RetrySoon;
        public UsageProblem(string title, string detail, bool clear = false, bool retrySoon = false) : base(title)
        {
            Detail = detail;
            ClearReading = clear;
            RetrySoon = retrySoon;
        }
    }

    internal static class UsageReport
    {
        internal static object Field(object item, string name)
        {
            var map = item as IDictionary<string, object>;
            object value;
            return map != null && map.TryGetValue(name, out value) ? value : null;
        }

        private static IEnumerable<object> Items(object item, string name)
        {
            return Field(item, name) as IEnumerable<object> ?? Enumerable.Empty<object>();
        }

        private static DateTimeOffset? Time(object value)
        {
            DateTimeOffset time;
            if (value != null && DateTimeOffset.TryParse(value.ToString(), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal, out time)) return time.ToUniversalTime();
            return null;
        }

        private static Allowance Bucket(object data, string name, params string[] percentFields)
        {
            foreach (string field in percentFields)
            {
                var value = Field(data, field);
                decimal used;
                if (value == null || !decimal.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture),
                        NumberStyles.Float, CultureInfo.InvariantCulture, out used) || used < 0) continue;
                return new Allowance { Name = name, Used = used, Reset = Time(Field(data, "resets_at")) };
            }
            return null;
        }

        private static Allowance SelectFable(List<Allowance> scopes, out string detail)
        {
            detail = "Claude Code did not report a Fable weekly allowance.";
            var aggregate = scopes.FirstOrDefault(s => s.Name.Equals("Fable", StringComparison.OrdinalIgnoreCase));
            if (aggregate != null) return aggregate;
            if (scopes.Count == 1) return scopes[0];
            if (scopes.Count > 1)
                detail = "Usage by weekly allowance · " + string.Join(", ", scopes.Select(s => s.Name + " " + s.UsedText + "% used"));
            return null;
        }

        private static void AddFable(List<Allowance> scopes, object bucket, object model, bool legacy)
        {
            var name = Field(model, "display_name") as string ?? Field(model, "id") as string;
            if (name == null || !Regex.IsMatch(name, @"\bfable\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return;
            var value = legacy ? Bucket(bucket, name, "utilization_precise", "utilization") : Bucket(bucket, name, "percent_precise", "percent");
            if (value != null && !scopes.Any(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))) scopes.Add(value);
        }

        internal static Reading Parse(object report, DateTimeOffset received)
        {
            if (object.Equals(Field(report, "rate_limits_available"), false))
                throw new UsageProblem("Subscription unavailable", "Open Claude Code and sign in with the Claude subscription you want to monitor.", true);
            var limits = Field(report, "rate_limits");
            if (limits == null)
                throw new UsageProblem("No limits returned", "Claude Code returned no usage data. Check /usage in Claude Code. Press F5 to retry.", retrySoon: true);
            var reading = new Reading();
            var scopes = new List<Allowance>();
            foreach (var item in Items(limits, "limits"))
            {
                var kind = Field(item, "kind") as string;
                if (kind == "weekly_all")
                    reading.All = Bucket(item, "All models", "percent_precise", "percent") ?? reading.All;
                else if (kind == "session" || kind == "five_hour")
                    reading.Session = Bucket(item, "Claude", "percent_precise", "percent") ?? reading.Session;
                else if (kind == "weekly_scoped")
                    AddFable(scopes, item, Field(Field(item, "scope"), "model"), false);
            }
            var legacyAll = Field(limits, "seven_day");
            var legacySession = Field(limits, "five_hour");
            if (reading.Session == null) reading.Session = Bucket(legacySession, "Claude", "utilization_precise", "utilization");
            else if (!reading.Session.Reset.HasValue) reading.Session.Reset = Time(Field(legacySession, "resets_at"));
            if (reading.All == null) reading.All = Bucket(legacyAll, "All models", "utilization_precise", "utilization");
            else if (!reading.All.Reset.HasValue) reading.All.Reset = Time(Field(legacyAll, "resets_at"));
            foreach (var item in Items(limits, "model_scoped")) AddFable(scopes, item, item, true);
            string detail;
            reading.Fable = SelectFable(scopes, out detail) ?? Bucket(Field(limits, "seven_day_fable"), "Fable", "utilization_precise", "utilization");
            if (reading.Fable != null && !reading.Fable.Reset.HasValue && reading.Fable.Name.Equals("Fable", StringComparison.OrdinalIgnoreCase))
                reading.Fable.Reset = Time(Field(Field(limits, "seven_day_fable"), "resets_at"));
            reading.FableDetail = detail;
            if (reading.All == null && reading.Fable == null && reading.Session == null && scopes.Count == 0)
                throw new UsageProblem("No weekly reading", "Claude Code returned no weekly balances. Open /usage in Claude Code to check plan availability.", retrySoon: true);

            var reportedTime = Time(Field(report, "rate_limits_cached_at")) ?? Time(Field(limits, "as_of"))
                ?? Time(Field(Field(limits, "seven_day_breakdown"), "as_of"));
            reading.AsOf = reportedTime.HasValue && reportedTime <= received.AddMinutes(1) ? reportedTime.Value : received;
            reading.Cached = object.Equals(Field(report, "rate_limits_stale"), true) ||
                Field(report, "rate_limits_cached_at") != null || received - reading.AsOf > TimeSpan.FromMinutes(10);
            return reading;
        }
    }

    internal static class ClaudeUsage
    {
        private const string RequestId = "usage-meter";
        private const string Request = "{\"type\":\"control_request\",\"request_id\":\"" + RequestId +
            "\",\"request\":{\"subtype\":\"get_usage\",\"skip_behaviors\":true}}";

        internal static bool LocalInstallDirectory(string path)
        {
            // Probing a network share can trigger Windows authentication. Only search local drives.
            if (path.Length < 3 || char.ToUpperInvariant(path[0]) < 'A' || char.ToUpperInvariant(path[0]) > 'Z' ||
                path[1] != ':' || (path[2] != '\\' && path[2] != '/')) return false;
            try
            {
                var kind = new DriveInfo(path.Substring(0, 1)).DriveType;
                return kind == DriveType.Fixed || kind == DriveType.Removable || kind == DriveType.Ram;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        private static ProcessStartInfo Command()
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var path = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(p => p.Trim().Trim('"'));
            var dirs = new[] { Path.Combine(profile, ".local", "bin"), Path.Combine(appData, "npm") }
                .Concat(path).Where(LocalInstallDirectory).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            string exe = dirs.Select(p => Path.Combine(p, "claude.exe")).FirstOrDefault(File.Exists);
            string prefix = "";
            if (exe == null)
            {
                string js = dirs.Select(p => Path.Combine(p, "node_modules", "@anthropic-ai", "claude-code", "cli.js")).FirstOrDefault(File.Exists);
                string node = dirs.Select(p => Path.Combine(p, "node.exe")).FirstOrDefault(File.Exists);
                if (js == null || node == null)
                    throw new UsageProblem("Claude Code needed", "Install Claude Code for this Windows user and sign in, then refresh the meter.", true);
                exe = node;
                prefix = "\"" + js + "\" ";
            }
            var start = new ProcessStartInfo {
                FileName = exe,
                Arguments = prefix + "-p --input-format stream-json --output-format stream-json --verbose --safe-mode --strict-mcp-config --no-session-persistence --tools \"\"",
                WorkingDirectory = Path.GetTempPath(), UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            ConfigureReport(start);
            return start;
        }

        internal static void ConfigureReport(ProcessStartInfo start)
        {
            // The blanket nonessential-traffic switch can suppress the usage fetch itself.
            // Request only the individual opt-outs. Never remove a restriction the user set.
            start.EnvironmentVariables["DISABLE_TELEMETRY"] = "1";
            start.EnvironmentVariables["DISABLE_ERROR_REPORTING"] = "1";
            start.EnvironmentVariables["DISABLE_AUTOUPDATER"] = "1";
            start.EnvironmentVariables["DISABLE_BUG_COMMAND"] = "1";
        }

        private static UsageProblem Problem(string error)
        {
            if (Regex.IsMatch(error, @"not (logged|signed) in|\bunauthenticated\b|please (log|sign) in|authentication_error", RegexOptions.IgnoreCase))
                return new UsageProblem("Sign in to Claude Code", "Sign in to your subscription in Claude Code, then refresh the meter.", true);
            if (Regex.IsMatch(error, @"unknown (request|command|option)|unsupported (request|control)|unrecognized (request|option)|unknown control request", RegexOptions.IgnoreCase))
                return new UsageProblem("Update Claude Code", "This meter uses Claude Code’s structured usage report. Update Claude Code, then refresh.");
            if (Regex.IsMatch(error, @"rate.?limit|\b429\b", RegexOptions.IgnoreCase))
                return new UsageProblem("Refresh rate limited", "Claude Code is temporarily limiting usage checks. The meter will back off and retry.");
            return new UsageProblem("Couldn’t refresh", "Claude Code could not return a usage report. Check your connection or open /usage in Claude Code.");
        }

        internal static Reading Read(CancellationToken cancellation)
        {
            using (var process = new Process { StartInfo = Command() })
            {
                process.Start();
                using (cancellation.Register(delegate {
                    try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                }))
                {
                    cancellation.ThrowIfCancellationRequested();
                    var output = process.StandardOutput.ReadToEndAsync();
                    var errors = process.StandardError.ReadToEndAsync();
                    try
                    {
                        // No user message is sent. This asks the signed-in CLI for its account report.
                        process.StandardInput.WriteLine(Request);
                        process.StandardInput.Close();
                        if (!process.WaitForExit(35000))
                            throw new UsageProblem("Check timed out", "Claude Code took more than 35 seconds. The meter will retry.");
                        cancellation.ThrowIfCancellationRequested();
                        if (!Task.WaitAll(new Task[] { output, errors }, 3000)) throw Problem("");
                        var json = new JavaScriptSerializer();
                        foreach (var line in output.Result.Split(new char[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            object msg;
                            try { msg = json.DeserializeObject(line); } catch (ArgumentException) { continue; } catch (InvalidOperationException) { continue; }
                            if (UsageReport.Field(msg, "type") as string != "control_response") continue;
                            var reply = UsageReport.Field(msg, "response");
                            if (UsageReport.Field(reply, "request_id") as string != RequestId) continue;
                            if (UsageReport.Field(reply, "subtype") as string == "success")
                                return UsageReport.Parse(UsageReport.Field(reply, "response"), DateTimeOffset.UtcNow);
                            throw Problem(UsageReport.Field(reply, "error") as string ?? "");
                        }
                        throw Problem(errors.Result + "\n" + output.Result);
                    }
                    finally
                    {
                        try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { }
                    }
                }
            }
        }
    }
}
