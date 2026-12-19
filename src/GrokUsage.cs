using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Clockwork
{
    // Only the three numbers visible in the saved reading belong in preferences.
    public sealed class GrokSnapshot
    {
        public decimal? Used { get; set; }
        public long ResetUtc { get; set; }
        public long CheckedUtc { get; set; }

        internal Reading ReadingAt(DateTimeOffset now)
        {
            if (!Used.HasValue || Used < 0 || Used > 100 || CheckedUtc <= 0 || CheckedUtc > now.ToUnixTimeSeconds() ||
                ResetUtc <= now.ToUnixTimeSeconds() || ResetUtc - CheckedUtc > 7 * 86400 + 60) return null;
            return new Reading {
                Saved = true, AsOf = DateTimeOffset.FromUnixTimeSeconds(CheckedUtc),
                All = new Allowance { Name = GrokUsage.Title, Used = Used.Value, Reset = DateTimeOffset.FromUnixTimeSeconds(ResetUtc) }
            };
        }
    }

    // Grok Build exposes its usage panel's billing snapshot through an ACP extension.
    // Initialization is sufficient. Never start a session, send a prompt or authorize a tool.
    internal static class GrokUsage
    {
        internal const string Title = "Grok Weekly Premium Limit";
        internal const string Help = "Right-click and choose Grok weekly limit to enter the reading from Grok Settings > Usage.";
        private const string Hello = "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":1,\"clientCapabilities\":{},\"clientInfo\":{\"name\":\"steam-punk-usage-gauges\",\"version\":\"4.2.0\"}}}";
        private const string Request = "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"_x.ai/billing\",\"params\":{}}";

        private static UsageProblem Unavailable()
        {
            return new UsageProblem("Grok week unavailable",
                "The CLI did not return an active weekly limit. " + Help, true);
        }

        private static DateTimeOffset Timestamp(object value)
        {
            string stamp = value as string;
            DateTimeOffset time;
            if (string.IsNullOrEmpty(stamp) || !Regex.IsMatch(stamp, @"(?:Z|[+-]\d\d:\d\d)$") ||
                !DateTimeOffset.TryParseExact(stamp, new[] { "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK" },
                    CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out time)) throw Unavailable();
            return time;
        }

        internal static Reading Parse(object result, DateTimeOffset now)
        {
            object config = UsageReport.Field(result, "config");
            object period = UsageReport.Field(config, "currentPeriod");
            if (UsageReport.Field(period, "type") as string != "USAGE_PERIOD_TYPE_WEEKLY") throw Unavailable();
            var start = Timestamp(UsageReport.Field(period, "start"));
            var end = Timestamp(UsageReport.Field(period, "end"));
            if (start > now || end <= now || end - start != TimeSpan.FromDays(7)) throw Unavailable();

            // A missing field can accompany a different week from the one in Settings > Usage.
            // Only a numeric zero is evidence of zero consumption.
            object percent = UsageReport.Field(config, "creditUsagePercent");
            if (percent == null) throw new UsageProblem("No Grok percentage", "The Grok CLI omitted weekly usage. " + Help, true);
            decimal used;
            if (!(percent is int || percent is long || percent is decimal || percent is double) ||
                !decimal.TryParse(Convert.ToString(percent, CultureInfo.InvariantCulture), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out used) || used < 0 || used > 100) throw Unavailable();
            return new Reading { AsOf = now, All = new Allowance { Name = Title, Used = used, Reset = end } };
        }

        internal static Reading Confirm(Reading live, Reading saved)
        {
            // Settings displays local time to the minute. Compare the same minute in UTC,
            // including the date, before replacing an explicitly saved Premium Limit.
            if (saved != null && !saved.All.Expired(live.AsOf) &&
                (live.All.Reset.Value.ToUnixTimeSeconds() / 60 != saved.All.Reset.Value.ToUnixTimeSeconds() / 60 ||
                 live.All.Used < saved.All.Used))
                throw new UsageProblem("Grok readings differ", "The CLI week or percentage conflicts with Grok Settings. " + Help, true);
            return live;
        }

        internal static UsageSource CreateSource(GrokSnapshot snapshot, DateTimeOffset now)
        {
            var saved = snapshot == null ? null : snapshot.ReadingAt(now);
            var source = new UsageSource("Grok", token => Confirm(Read(token), saved));
            source.Sample(saved);
            return source;
        }

        private static UsageProblem Failure(string reason)
        {
            if (Regex.IsMatch(reason, @"\b401\b|unauthori|authenticat|sign.?in|log.?in|not logged|not signed|token expired", RegexOptions.IgnoreCase))
                return new UsageProblem("Sign in to Grok", "Sign in with grok login, then press F5.", true);
            if (Regex.IsMatch(reason, @"32601|unknown method|method not found|unrecognized subcommand|unexpected argument", RegexOptions.IgnoreCase))
                return new UsageProblem("Update Grok", "Update the Grok Build CLI and press F5 to retry.", true);
            if (Regex.IsMatch(reason, @"\b429\b|too many requests", RegexOptions.IgnoreCase))
                return new UsageProblem("Grok is busy", "The usage check was rate limited. The meter will retry later.");
            return new UsageProblem("Grok unavailable", "Check the connection and /usage in Grok Build, then press F5.");
        }

        internal static ProcessStartInfo Command(string file, string work)
        {
            if (!ClaudeUsage.LocalInstallDirectory(file) || !File.Exists(file) ||
                (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                throw new UsageProblem("Grok CLI needed", @"Install Grok Build in %USERPROFILE%\.grok\bin, sign in and press F5.", true);
            if (!ClaudeUsage.LocalInstallDirectory(work) ||
                (Directory.CreateDirectory(Path.GetDirectoryName(work)).Attributes & FileAttributes.ReparsePoint) != 0 ||
                (Directory.CreateDirectory(work).Attributes & FileAttributes.ReparsePoint) != 0 ||
                Directory.EnumerateFileSystemEntries(work).Any())
                throw new UsageProblem("Check Grok folder", "The Grok quota check needs an empty local working folder.", true);
            var command = new ProcessStartInfo {
                FileName = file, Arguments = "agent --no-leader stdio", WorkingDirectory = work,
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            // Use the CLI's own sign-in and keep inherited API keys, project options and hooks out of the check.
            var env = command.EnvironmentVariables;
            foreach (string key in env.Keys.Cast<string>().ToArray())
                if (key.StartsWith("GROK_", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("XAI_", StringComparison.OrdinalIgnoreCase)) env.Remove(key);
            env["GROK_DISABLE_AUTOUPDATER"] = "1";
            env["GROK_MANAGED_MCPS_ENABLED"] = env["GROK_CLAUDE_MCPS_ENABLED"] = env["GROK_CURSOR_MCPS_ENABLED"] = "false";
            env["GROK_CLAUDE_HOOKS_ENABLED"] = env["GROK_CURSOR_HOOKS_ENABLED"] = env["GROK_EXTERNAL_OTEL"] = "false";
            return command;
        }

        internal static Reading Read(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".grok", "bin", "grok.exe");
            string work = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamPunkUsageGauges", "GrokQuota");
            return Read(Command(file, work), token);
        }

        internal static Reading Read(ProcessStartInfo command, CancellationToken token)
        {
            object response = UsageRpc.Query(command, token, "Grok", Hello, (input, hello) => {
                if (!object.Equals(UsageReport.Field(hello, "protocolVersion"), 1))
                    throw new UsageProblem("Grok protocol changed", "Check the Grok Build and widget versions.", true);
            }, Request, Failure);
            return Parse(response, DateTimeOffset.UtcNow);
        }
    }
}
