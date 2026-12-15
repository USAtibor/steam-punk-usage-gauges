using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Clockwork
{
    // Only the numeric reading and its times can be persisted for a local entry.
    public sealed class GeminiSnapshot
    {
        public decimal? Remaining { get; set; }
        public long ResetUtc { get; set; }
        public long CheckedUtc { get; set; }

        internal Reading ReadingAt(DateTimeOffset now)
        {
            if (!Remaining.HasValue || Remaining < 0 || Remaining > 100 || CheckedUtc <= 0 ||
                CheckedUtc > now.ToUnixTimeSeconds() || ResetUtc <= now.ToUnixTimeSeconds() ||
                ResetUtc - CheckedUtc > 7 * 86400 + 60) return null;
            return new Reading {
                AsOf = DateTimeOffset.FromUnixTimeSeconds(CheckedUtc),
                All = new Allowance { Name = GeminiUsage.Title, Used = 100 - Remaining.Value, Reset = DateTimeOffset.FromUnixTimeSeconds(ResetUtc) }
            };
        }
    }

    internal static class GeminiUsage
    {
        internal const string Title = "Antigravity \u00b7 Gemini models (including Neon)";
        internal const string SupportedCli = "Antigravity CLI 1.5.30 or 1.5.31 for Windows x64";
        // Google-signed Windows x64 builds checked against Google's release manifest.
        // Never execute an arbitrary PATH hit or trust a version string alone.
        private const string Sha256V1530 = "5E7A6620D8B46F020381B7E0B39B40EB962714E6C41F603DBB3311085C8EFD66";
        private const string Sha256V1531 = "398EBCCB80F95B5F181B8217EFAA871D32EF98B4675B1D1188327102325E9C8B";
        internal static bool MatchesRelease(Stream file)
        {
            using (var hash = SHA256.Create())
            {
                string digest = BitConverter.ToString(hash.ComputeHash(file)).Replace("-", "");
                return digest == Sha256V1530 || digest == Sha256V1531;
            }
        }

        internal static Reading Read(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            bool unsupported = false;
            foreach (var dir in new[] { Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bin"), Path.Combine(local, "agy", "bin") })
            {
                if (!ClaudeUsage.LocalInstallDirectory(dir)) continue;
                string file = Path.Combine(dir, "agy.exe");
                if (!File.Exists(file)) continue;
                using (var locked = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (!MatchesRelease(locked))
                    {
                        unsupported = true;
                        continue;
                    }
                    string home = Path.Combine(local, "SteamPunkUsageGauges", "GoogleQuota");
                    return CheckQuota(delegate(string arguments) {
                        return Run(Command(file, arguments, home), cancel);
                    });
                }
            }
            throw new UsageProblem(unsupported ? "Unrecognized Antigravity CLI build" : "Antigravity CLI missing",
                "This widget supports " + SupportedCli + ". " +
                "Right-click and choose Gemini in Antigravity to enter a local reading.", true);
        }

        private static UsageProblem UnsafeProfile()
        {
            return new UsageProblem("Google check stopped",
                "The dedicated quota profile must be local and have no configured MCP servers or plugins.", true);
        }

        // Google loads integrations from both the user home and workspace. Give
        // only this child process a separate home. Do not touch the normal
        // profile or copy account data. Windows sign-in is handled by Google.
        internal static ProcessStartInfo Command(string file, string arguments, string home)
        {
            if (!ClaudeUsage.LocalInstallDirectory(home)) throw UnsafeProfile();
            var start = new ProcessStartInfo {
                FileName = file, Arguments = arguments, WorkingDirectory = Path.Combine(home, "work"),
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            var env = start.EnvironmentVariables;
            foreach (var key in env.Keys.Cast<string>().ToArray())
            {
                string name = key.ToUpperInvariant();
                if (name.StartsWith("AGY_") || name.StartsWith("GEMINI_") || name.StartsWith("ANTIGRAVITY_") ||
                    name.StartsWith("HIGGSFIELD_") || name == "GOOGLE_API_KEY" || name == "GOOGLE_APPLICATION_CREDENTIALS")
                    env.Remove(key);
            }
            // A background update during a quota check could replace the verified
            // binary with an unsupported build. Only opt out for this child process.
            env["AGY_CLI_DISABLE_AUTO_UPDATE"] = "true";
            env["USERPROFILE"] = env["HOME"] = home;
            env["APPDATA"] = Path.Combine(home, "AppData", "Roaming");
            env["LOCALAPPDATA"] = Path.Combine(home, "AppData", "Local");
            env["TMP"] = env["TEMP"] = Path.Combine(home, "temp");
            foreach (string path in new[] { home, Path.Combine(home, "AppData"), env["APPDATA"], env["LOCALAPPDATA"],
                env["TEMP"], start.WorkingDirectory, Path.Combine(home, ".gemini"), Path.Combine(home, ".gemini", "config") })
            {
                if ((Directory.CreateDirectory(path).Attributes & FileAttributes.ReparsePoint) != 0) throw UnsafeProfile();
            }
            if (Directory.Exists(Path.Combine(home, ".agents")) || Directory.Exists(Path.Combine(start.WorkingDirectory, ".agents")))
                throw UnsafeProfile();
            return start;
        }

        internal static Reading CheckQuota(Func<string, string> invoke)
        {
            // Both supported builds print these exact messages for an empty profile.
            // A failed or unfamiliar result must never fall through to usage.
            if (invoke("mcp list").Trim() != "No MCP servers configured." ||
                invoke("plugin list").Trim() != "No plugins installed.") throw UnsafeProfile();
            return Parse(invoke("usage --json"), DateTimeOffset.UtcNow);
        }

        internal static string Run(ProcessStartInfo start, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            using (var process = Process.Start(start))
            {
                try
                {
                    process.StandardInput.Close();
                    var output = process.StandardOutput.ReadToEndAsync();
                    var errors = process.StandardError.ReadToEndAsync();
                    var watch = Stopwatch.StartNew();
                    while (!process.WaitForExit(200))
                    {
                        cancel.ThrowIfCancellationRequested();
                        if (watch.ElapsedMilliseconds >= 30000)
                            throw new UsageProblem("Antigravity timed out", "Check the Google CLI sign-in and connection.");
                    }
                    cancel.ThrowIfCancellationRequested();
                    if (!Task.WaitAll(new Task[] { output, errors }, 3000))
                        throw new UsageProblem("Antigravity timed out", "The Google CLI did not finish its report.");
                    if (process.ExitCode != 0)
                    {
                        var error = errors.Result.ToLowerInvariant();
                        if (error.Contains("login") || error.Contains("not signed in") || error.Contains("sign in"))
                            throw new UsageProblem("Google sign-in needed",
                                "Sign in with Google in Antigravity on this Windows account. Then refresh with F5.", true);
                        throw new UsageProblem("Antigravity unavailable", "Check the Google CLI connection and press F5.");
                    }
                    return output.Result;
                }
                finally
                {
                    try { if (!process.HasExited) process.Kill(); }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
        }

        private static UsageProblem Missing()
        {
            return new UsageProblem("Gemini week unavailable", "Check Antigravity Settings > Models for a weekly Gemini limit.", true);
        }

        // Match IDs, never group order or the model description. Third-party models
        // have separate buckets even if their displayed reset times are identical.
        internal static Reading Parse(string output, DateTimeOffset received)
        {
            object root;
            try { root = new JavaScriptSerializer { MaxJsonLength = 1024 * 256, RecursionLimit = 25 }.DeserializeObject(output); }
            catch (ArgumentException) { throw Missing(); }
            catch (InvalidOperationException) { throw Missing(); }
            if (UsageReport.Field(root, "status") as string != "SUCCESS") throw Missing();
            var data = UsageReport.Field(UsageReport.Field(root, "command"), "data");
            var groups = UsageReport.Field(data, "groups") as object[];
            if (groups == null) throw Missing();
            var value = new Reading { AsOf = received };
            bool week = false, session = false;
            foreach (var group in groups)
            {
                var buckets = UsageReport.Field(group, "buckets") as object[];
                if (buckets == null) continue;
                foreach (object bucket in buckets)
                {
                    string id = UsageReport.Field(bucket, "id") as string;
                    if (id == "gemini-weekly")
                    {
                        if (week) throw Missing();
                        week = true;
                        value.All = Bucket(bucket, received);
                    }
                    else if (id == "gemini-5h")
                    {
                        value.Session = session ? null : Bucket(bucket, received);
                        session = true;
                    }
                }
            }
            if (value.All == null) throw Missing();
            return value;
        }

        private static Allowance Bucket(object bucket, DateTimeOffset received)
        {
            decimal left;
            object fraction = UsageReport.Field(bucket, "remaining_fraction");
            if (!decimal.TryParse(Convert.ToString(fraction, CultureInfo.InvariantCulture), NumberStyles.Float,
                CultureInfo.InvariantCulture, out left) || left < 0m || left > 1m) return null;
            var a = new Allowance { Name = Title, Used = (1m - left) * 100m };
            string stamp = UsageReport.Field(bucket, "reset_time") as string;
            DateTimeOffset reset;
            if (DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out reset) && reset.ToUnixTimeSeconds() > 0)
                a.Reset = reset;
            return a.Expired(received) ? null : a;
        }
    }
}
