using System;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Clockwork
{
    internal static class Checks
    {
        private static int count;
        private static void Check(bool condition, string description)
        {
            if (!condition)
                throw new Exception(description);
            count++;
        }

        private static Reading Parse(string body)
        {
            return UsageReport.Parse(new JavaScriptSerializer().DeserializeObject("{\"rate_limits\":" + body + "}"), DateTimeOffset.UtcNow);
        }

        private static void ParserChecks()
        {
            var r = Parse(@"{'limits':[
                {'kind':'session','percent':99},
                {'kind':'weekly_all','percent':22,'percent_precise':22.3},
                {'kind':'weekly_scoped','percent':99,'scope':{'model':{'display_name':'Opus'}}},
                {'kind':'weekly_scoped','percent':67,'percent_precise':67.4,'is_active':false,'scope':{'model':{'display_name':'Fable'}}}]}".Replace('\'', '"'));
            Check(r.All.Used == 22.3m && r.Fable.Used == 67.4m, "Account and Fable keep Claude's reported usage and precision");
            r = Parse(@"{'seven_day':{'utilization':100},'model_scoped':[{'display_name':'Fable 5.2','utilization':0}]}".Replace('\'', '"'));
            Check(r.All.Used == 100 && r.Fable.Used == 0, "Legacy exhausted and fresh allowances");
            r = Parse(@"{'seven_day':{'utilization':31},'seven_day_opus':{'utilization':21}}".Replace('\'', '"'));
            Check(r.All.Used == 31 && r.Fable == null, "A missing Fable allowance stays unavailable");
            r = Parse(@"{'limits':[{'kind':'weekly_all','percent':null}],'seven_day':{'utilization':0.05},'seven_day_fable':{'utilization':99.98}}".Replace('\'', '"'));
            Check(r.All.UsedText == "<" + 0.1m.ToString(CultureInfo.CurrentCulture) &&
                r.Fable.UsedText == ">" + 99.9m.ToString(CultureInfo.CurrentCulture), "Partial usage stays distinguishable from zero and 100 percent");
            r = Parse(@"{'seven_day':{'utilization':17},'model_scoped':[{'display_name':'Fable 5.1','utilization':10},{'display_name':'Fable 5.2','utilization':45}]}".Replace('\'', '"'));
            Check(r.Fable == null && r.FableDetail.Contains("Fable 5.1") && r.FableDetail.Contains("Fable 5.2"), "Independent model allowances are never averaged");
            Check(r.FableDetail.Contains("10% used") && r.FableDetail.Contains("45% used"), "Separate model details also report consumption");
            r = Parse(@"{'seven_day':{'utilization':10,'resets_at':'2002-02-02T04:00:00Z'},'seven_day_breakdown':{'as_of':'2002-02-01T04:00:00Z'}}".Replace('\'', '"'));
            Check(r.Cached && r.All.Expired(DateTimeOffset.UtcNow), "Old and expired readings are detected");
            r = Parse(@"{'limits':[{'kind':'weekly_all','percent':30},{'kind':'weekly_scoped','percent':45,'scope':{'model':{'display_name':'Fable'}}}],
                'seven_day':{'resets_at':'2027-01-06T15:23:00Z'},'seven_day_fable':{'resets_at':'2027-01-08T15:23:00Z'}}".Replace('\'', '"'));
            Check(r.All.Reset.Value.Day == 6 && r.Fable.Reset.Value.Day == 8, "Legacy reset timestamps supplement modern percentage-only rows independently");
            bool clear = false;
            try
            {
                UsageReport.Parse(new JavaScriptSerializer().DeserializeObject("{\"rate_limits_available\":false}"), DateTimeOffset.UtcNow);
            }
            catch (UsageProblem problem)
            {
                clear = problem.ClearReading;
            }

            Check(clear, "Signing out clears account readings");
            var command = new ProcessStartInfo { UseShellExecute = false };
            const string blanket = "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC";
            command.EnvironmentVariables.Remove(blanket);
            ClaudeUsage.ConfigureReport(command);
            Check(!command.EnvironmentVariables.ContainsKey(blanket), "Allow Claude Code to fetch fresh limits");
            Check(new[] { "DISABLE_TELEMETRY", "DISABLE_ERROR_REPORTING", "DISABLE_AUTOUPDATER", "DISABLE_BUG_COMMAND" }
                .All(key => command.EnvironmentVariables[key] == "1"), "Opt out of background services individually");
            command.EnvironmentVariables[blanket] = "1";
            ClaudeUsage.ConfigureReport(command);
            Check(command.EnvironmentVariables[blanket] == "1", "Keep inherited traffic restrictions");
            var complete = Parse(@"{'seven_day':{'utilization':39},'seven_day_fable':{'utilization':65}}".Replace('\'', '"'));
            int attempts = 0;
            var recovery = new UsageSource("Claude", delegate(CancellationToken token) {
                if (++attempts == 1) return Parse("null");
                if (attempts == 2) return Parse("{}");
                return complete;
            });
            recovery.Sample(complete);
            recovery.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            var after = DateTimeOffset.UtcNow;
            Check(recovery.Problem.RetrySoon && !recovery.Ready(after.AddSeconds(15), false)
                && recovery.Ready(after.AddSeconds(31), false), "Retry a null report once after 30 seconds");
            Check(recovery.Stale(after) && recovery.Latest == complete, "A null report preserves the last pair as stale");
            recovery.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            Check(recovery.Latest == complete && !recovery.Ready(after.AddMinutes(1), false),
                "An empty report keeps the old pair and repeated failures back off");
            recovery.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            Check(!recovery.Stale(DateTimeOffset.UtcNow) && recovery.Problem == null &&
                recovery.Latest.All.Used == 39 && recovery.Latest.Fable.Used == 65, "Fresh limits restore both readings");
            var area = new System.Drawing.Rectangle(-1920, 0, 1920, 1040);
            Check(Desktop.Fit(area, -1850, 700, 420, 236).X == -1850 && Desktop.Fit(area, 600, 1030, 420, 236).Y == 804, "Window is recoverable across multi-monitor coordinate spaces");
            var saved = new Preferences
            {
                Theme = "aether",
                Size = 125,
                Pinned = false,
                X = -590,
                Y = 233
            };
            Check(saved.Save(), "Portable preference save");
            var loaded = Preferences.Load();
            Check(loaded.Theme == "aether" && loaded.Size == 125 && !loaded.Pinned && loaded.X == -590 && loaded.Y == 233, "Theme, size, pin and placement round-trip");
            Check(!loaded.SaturdayGoal, "A new installation follows the account's reset");
            File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "GaugesConceptV4.settings.json"), "{\"Theme\":\"brass\",\"Size\":100}");
            Check(!Preferences.Load().SaturdayGoal, "Unspecified goals follow provider resets");
        }

        private static void PaceChecks()
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById("Mountain Standard Time");
            var saturday = new DateTimeOffset(2026, 12, 5, 19, 0, 0, TimeSpan.FromHours(-7));
            decimal[] used =
            {
                0m,
                14.30m,
                28.60m,
                42.90m,
                57.10m,
                71.40m,
                85.70m
            };
            for (int i = 0; i < 7; i++)
            {
                var p = new WeeklyPace(saturday.AddDays(i), zone);
                Check(p.Used == used[i] && p.NextIndex == i + 1, "Exact 7 PM checkpoint " + i);
            }

            var midpoint = new WeeklyPace(saturday.AddDays(3.5), zone);
            Check(midpoint.Used == 50m, "Rounded Tuesday and Wednesday checkpoints interpolate exactly");
            Check(midpoint.Difference(40m).Contains("under") && midpoint.Difference(60m).Contains("over") && midpoint.Difference(50m) == "On pace", "A lower actual usage means under pace");
            var reset = new WeeklyPace(saturday.AddDays(7), zone);
            Check(reset.Used == 0m && WeeklyPace.UsedAtCheckpoint[7] == 100m, "The pace target rolls back to zero on Saturday at 7 PM");
            Check(new WeeklyPace(saturday.AddDays(7).AddSeconds(-1), zone).Used > 99.999m, "Just before reset is the end of the previous allowance");
            Check(new WeeklyPace(saturday.AddDays(5), zone).NextCaption().Contains(WeeklyPace.Percent(85.7m, "0.00") + " used"), "Next checkpoint is expressed in usage");
            var beforeDst = new DateTimeOffset(2026, 3, 7, 19, 0, 0, TimeSpan.FromHours(-7));
            var afterDst = new DateTimeOffset(2026, 10, 31, 19, 0, 0, TimeSpan.FromHours(-6));
            var spring = new WeeklyPace(beforeDst.AddHours(11.5), zone);
            var fall = new WeeklyPace(afterDst.AddHours(12.5), zone);
            Check(spring.Used == 7.15m && fall.Used == 7.15m && spring.Checkpoints[1].Hour == 19 && fall.Checkpoints[1].Hour == 19, "Local 7 PM stays fixed across both DST transitions");
            var accountEnd = new DateTimeOffset(2026, 3, 11, 15, 23, 0, TimeSpan.Zero);
            var half = new WeeklyPace(accountEnd.AddDays(-3.5), zone, accountEnd);
            Check(half.Used == 50m && half.Checkpoints[7] == accountEnd && half.Checkpoints[0] == accountEnd.AddDays(-7), "An account week uses its exact reset instant");
            Check(half.Checkpoints[0].Hour + 1 == half.Checkpoints[7].Hour && half.Checkpoints[7].Minute == 23, "Account windows keep seven elapsed days across DST");
            Check(new WeeklyPace(accountEnd, zone, accountEnd).Used == 0m &&
                new WeeklyPace(accountEnd.AddDays(14), zone, accountEnd).Used == 0m, "A known weekly window rolls over at its reset");
        }

        private static BitmapSource Render(FrameworkElement element, double scale)
        {
            element.UpdateLayout();
            var image = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * scale), (int)Math.Ceiling(element.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render(element);
            image.Freeze();
            return image;
        }

        private static void Save(BitmapSource image, string filename)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = File.Create(filename))
                encoder.Save(stream);
        }

        private static FormattedText Label(string text, string font, double size, Color color)
        {
            return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(font), size, Skin.Brush(color), 2d);
        }

        private static void Preview(string directory, BitmapSource[] skins)
        {
            const int columns = 2, cellWidth = 680, rowHeight = 254, margin = 16, header = 44;
            int w = columns * cellWidth + margin * 2;
            int h = header + ((skins.Length + columns - 1) / columns) * rowHeight + margin * 2 + 17;
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.DrawRectangle(Skin.Brush(Color.FromRgb(25, 30, 31)), null, new Rect(0, 0, w, h));
                dc.DrawText(Label("Steam Punk Usage Gauges  ·  Concept V4", "Georgia", 25, Color.FromRgb(242, 223, 178)), new Point(margin + 10, margin));
                for (int i = 0; i < skins.Length; i++)
                {
                    var skin = Skin.AllSkins[i];
                    int x = margin + (i % columns) * cellWidth + 10;
                    int y = header + margin + (i / columns) * rowHeight;
                    dc.DrawImage(skins[i], new Rect(x, y, 660, 660.0 * skins[i].PixelHeight / skins[i].PixelWidth));
                    dc.DrawText(Label(skin.Name, "Georgia", 16, skin.Ink), new Point(x, y + 209));
                    var model = Label(skin.Model, "Segoe UI", 11, skin.Muted);
                    dc.DrawText(model, new Point(x + 660 - model.Width, y + 213));
                }

                dc.DrawText(Label("Sample weekly usage", "Segoe UI", 10, Color.FromRgb(167, 176, 171)), new Point(16, h - 18));
            }

            var sheet = new RenderTargetBitmap(w * 2, h * 2, 192, 192, PixelFormats.Pbgra32);
            sheet.Render(drawing);
            Save(sheet, Path.Combine(directory, "Concept-V4-Skins.png"));
            Save(skins[0], Path.Combine(directory, "Concept-V4-Brass.png"));
        }

        private static void GeminiChecks()
        {
            var now = new DateTimeOffset(2026, 6, 12, 18, 0, 0, TimeSpan.Zero);
            const string report = @"{'status':'SUCCESS','command':{'data':{'groups':[
                {'buckets':[{'id':'3p-weekly','remaining_fraction':0.53},{'id':'3p-5h','remaining_fraction':1}]},
                {'buckets':[{'id':'gemini-5h','remaining_fraction':0.75,'reset_time':'2026-06-12T21:00:00Z'},
                {'id':'gemini-weekly','remaining_fraction':0.6137,'reset_time':'2026-06-15T18:00:00Z'}]}]}}}";
            string json = report.Replace('\'', '"');
            var read = GeminiUsage.Parse(json, now);
            Check(read.All.Used == 38.63m && read.Session.Used == 25 && read.All.Reset == now.AddDays(3) &&
                read.ResetCount == null && read.Fable == null, "Use only the shared Gemini group, keeping full precision");
            var gemini = GaugePlan.Default().Items.First(x => x.Id == "gemini");
            var testSource = new UsageSource("Gemini", null);
            testSource.Sample(read);
            var pace = new GaugeView(gemini, testSource, now, true).Pace;
            Check(pace.Checkpoints[7] == read.All.Reset, "Gemini ignores Claude's Saturday goal");
            var empty = GeminiUsage.Parse(json.Replace("0.6137","0"), now);
            Check(empty.All.Used == 100, "Zero remaining is 100 percent used");
            var fresh = GeminiUsage.Parse(json.Replace("0.6137","1").Replace("2026-06-15T18:00:00Z","1970-01-01T00:00:00Z"), now);
            testSource.Sample(fresh);
            Check(fresh.All.Used == 0 && !fresh.All.Reset.HasValue && new GaugeView(gemini, testSource, now, false).Pace == null,
                "The epoch is not a real reset or pacing schedule");
            foreach (var bad in new[] { json.Replace("gemini-weekly","other-weekly"), json.Replace("SUCCESS","FAILURE"),
                json.Replace("0.6137","null"), json.Replace("0.6137","1.2"), json.Replace("0.6137","-0.1"),
                json.Replace("3p-weekly","gemini-weekly"), json.Replace("2026-06-15","2026-06-11"), "broken" })
            {
                bool rejected = false;
                try { GeminiUsage.Parse(bad, now); } catch (UsageProblem ex) { rejected = ex.ClearReading && !ex.Detail.Contains(bad); }
                Check(rejected, "No fallback to other models, stale weeks, invalid data or diagnostic output");
            }
            var local = new GeminiSnapshot { Remaining = 0, CheckedUtc = now.ToUnixTimeSeconds(), ResetUtc = now.AddMinutes(5).ToUnixTimeSeconds() };
            Check(local.ReadingAt(now).All.Used == 100 && local.ReadingAt(now.AddMinutes(5)) == null, "Manual readings expire exactly at reset");
            local.Remaining = null;
            Check(local.ReadingAt(now) == null, "A missing local percentage is not zero");
            local.Remaining = 0;
            var source = new UsageSource("Gemini", null);
            source.Sample(local.ReadingAt(now));
            Check(!source.Ready(now, false) && !source.Ready(now, true) && source.Status(now).Contains("Manual"), "Local mode cannot start a command");
            Check(new Preferences().Gemini == null && !new Preferences().GeminiAuto, "A fresh copy is offline for Google and has no personal reading");
            using (var fakeCli = new MemoryStream(new byte[] { 17, 28 }))
                Check(!GeminiUsage.MatchesRelease(fakeCli), "An unrecognized executable never passes the Google CLI pin");
            string folder = Path.Combine(Path.GetTempPath(), "Gauges-Test-" + Guid.NewGuid().ToString("N"));
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var before = Environment.GetEnvironmentVariable("USERPROFILE");
            var updateSetting = Environment.GetEnvironmentVariable("AGY_CLI_DISABLE_AUTO_UPDATE");
            try
            {
                var child = GeminiUsage.Command(exe, "--gemini-fixture", folder);
                Check(child.EnvironmentVariables["AGY_CLI_DISABLE_AUTO_UPDATE"] == "true" &&
                    Environment.GetEnvironmentVariable("AGY_CLI_DISABLE_AUTO_UPDATE") == updateSetting,
                    "Only the meter's quota process opts out of CLI self-updates");
                Check(child.EnvironmentVariables["USERPROFILE"] == folder && child.EnvironmentVariables["HOME"] == folder &&
                    child.WorkingDirectory == Path.Combine(folder, "work") && !child.UseShellExecute &&
                    child.EnvironmentVariables["TMP"] == Path.Combine(folder, "temp") &&
                    Environment.GetEnvironmentVariable("USERPROFILE") == before,
                    "A separate home and workspace are limited to the Google child");
                Check(child.EnvironmentVariables["APPDATA"].StartsWith(folder) && child.EnvironmentVariables["LOCALAPPDATA"].StartsWith(folder) &&
                    !child.EnvironmentVariables.ContainsKey("GOOGLE_API_KEY") && !child.EnvironmentVariables.ContainsKey("GOOGLE_APPLICATION_CREDENTIALS"),
                    "The Google child has dedicated application data and no inherited Google API credentials");
                int calls = 0;
                var overPipe = GeminiUsage.CheckQuota(delegate(string arg) {
                    calls++;
                    if (arg == "mcp list") return "No MCP servers configured.\r\n";
                    if (arg == "plugin list") return "No plugins installed.\r\n";
                    if (arg != "usage --json") throw new Exception("Unexpected Google CLI command");
                    return GeminiUsage.Run(child, CancellationToken.None);
                });
                Check(calls == 3 && overPipe.All.Used == 100 && overPipe.Session == null && overPipe.All.Reset.HasValue,
                    "Only a clean preflight can read the simulated account report");
                foreach (var bad in new[] { "mcp list", "plugin list" })
                {
                    bool stopped = false, queried = false;
                    try
                    {
                        GeminiUsage.CheckQuota(delegate(string arg) {
                            if (arg == bad) return "unexpected entry";
                            if (arg == "usage --json") queried = true;
                            return arg == "mcp list" ? "No MCP servers configured." : "No plugins installed.";
                        });
                    }
                    catch (UsageProblem problem) { stopped = problem.ClearReading; }
                    Check(stopped && !queried, "Unexpected integration prevents a quota request");
                }
                Directory.CreateDirectory(Path.Combine(folder, "work", ".agents"));
                bool rejected = false;
                try { GeminiUsage.Command(exe, "--gemini-fixture", folder); }
                catch (UsageProblem) { rejected = true; }
                Check(rejected, "Workspace customizations stop the Google CLI before it starts");
            }
            finally
            {
                foreach (var name in new[] { @"work\.agents", "work", "temp", @"AppData\Local", @"AppData\Roaming", "AppData", @".gemini\config", ".gemini", "" })
                {
                    var directory = Path.Combine(folder, name);
                    if (Directory.Exists(directory)) Directory.Delete(directory, false);
                }
            }
            bool cancelled = false;
            try { GeminiUsage.Run(null, new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "A cancelled refresh cannot start a Google client");
        }

        private static Reading CodexData(string json, DateTimeOffset now)
        {
            return CodexUsage.Parse(new JavaScriptSerializer().DeserializeObject(json.Replace('\'', '"')), now);
        }

        private static void CodexChecks()
        {
            var now = DateTimeOffset.FromUnixTimeSeconds(1781000000);
            var r = CodexData(@"{'rateLimits':{'primary':{'usedPercent':99,'windowDurationMins':10080}},
                'rateLimitsByLimitId':{'codex':{'primary':{'windowDurationMins':300,'usedPercent':0,'resetsAt':1781010000},
                'secondary':{'windowDurationMins':10080,'usedPercent':46,'resetsAt':1781200000}}},
                'rateLimitResetCredits':{'availableCount':3,'credits':[{'status':'available','expiresAt':1781011111},
                {'status':'redeemed','expiresAt':1781000002}]}}", now);
            Check(r.All.Used == 46 && r.Session.Used == 0 && r.All.Reset == DateTimeOffset.FromUnixTimeSeconds(1781200000), "Codex bucket, Unix seconds and zero consumption");
            Check(Display.ResetCount(r, now) == 3 && r.NextResetExpiry == DateTimeOffset.FromUnixTimeSeconds(1781011111), "The available count wins over partially returned rows");
            Check(!Display.ResetCount(r, now.AddMinutes(13)).HasValue, "A stale reset count is hidden");
            r.NextResetExpiry = now.AddMinutes(1);
            Check(Display.ResetCount(r, now.AddMinutes(1)) == null, "Expired resets await a fresh count");
            var reverse = CodexData(@"{'rateLimits':{'primary':{'usedPercent':64,'windowDurationMins':10080},
                'secondary':{'windowDurationMins':300,'usedPercent':1}},'rateLimitResetCredits':{'availableCount':0,'credits':[]}}", now);
            Check(reverse.All.Used == 64 && reverse.Session.Used == 1 && !reverse.All.Reset.HasValue, "Durations determine roles even when reversed");
            Check(Display.ResetCount(reverse, now) == 0 && Display.ResetDetail(reverse, now).StartsWith("No Codex"), "Zero is explicit");
            var shortOnly = CodexData(@"{'rateLimits':{'primary':{'windowDurationMins':300,'usedPercent':17},
                'secondary':{'windowDurationMins':10080,'usedPercent':null},'credits':{'balance':'900'}}}", now);
            Check(shortOnly.All == null && shortOnly.Session.Used == 17 && !Display.ResetCount(shortOnly, now).HasValue, "No invented weekly limit or reset count from other credits");
            var without = CodexData(@"{'rateLimitResetCredits':{'availableCount':1,'credits':null}}", now);
            Check(without.ResetCount == 1 && without.All == null, "Counts work without details or usage");
            Check(Display.ResetDetail(without, now) == "1 Codex reset available.", "A lone reset with no expiry makes no date claim");
            var single = CodexData(@"{'rateLimitResetCredits':{'availableCount':1,'credits':[
                {'status':'available','expiresAt':1781003000},{'status':'redeeming','expiresAt':1781001000}]}}", now);
            Check(single.NextResetExpiry == now.AddSeconds(3000) && Display.ResetDetail(single, now).Contains("Expires "), "One usable reset shows its own expiry");
            var group = CodexData(@"{'rateLimitResetCredits':{'availableCount':4,'credits':[
                {'status':'available','expiresAt':1781003000},{'status':'available','expiresAt':1781002000},
                {'status':'available','expiresAt':null}]}}", now);
            Check(group.NextResetExpiry == now.AddSeconds(2000) && Display.ResetCount(group,now)==4, "Use the earliest known expiry, independent of order");
            Check(Display.Countdown(now.AddDays(2).AddHours(3), now) == "2d 3h" &&
                Display.Countdown(now.AddSeconds(1), now) == "1m", "Week and near-reset countdowns");
            bool rejected = false;
            try { CodexData(@"{'rateLimits':{'limitId':'codex_other','secondary':{'windowDurationMins':10080,'usedPercent':25}}}", now); }
            catch (UsageProblem p) { rejected = p.ClearReading; }
            Check(rejected, "An unrelated allowance does not stand in for Codex");
            var cxTest = new UsageSource("Codex", null);
            cxTest.Sample(r);
            var goals = new GaugeView(GaugePlan.Default().Items.First(x => x.Id == "codex"), cxTest, now, true).Pace;
            Check(goals.Checkpoints[7] == r.All.Reset, "Claude's schedule cannot override Codex");
            Check(!r.Session.Expired(now) && r.Session.Expired(now.AddSeconds(10000)), "Session expires independently");
            var claude = Parse(@"{'five_hour':{'utilization':5.7},'seven_day':{'utilization':50}}".Replace('\'','"'));
            Check(claude.Session.Used == 5.7m && claude.All.Used == 50, "Claude reports the short allowance separately");
            Check(Display.ResetDetail(r,now).Contains(r.NextResetExpiry.Value.ToLocalTime().ToString("t")), "Reset expiry includes the time of day");
            var start = new ProcessStartInfo {
                FileName = System.Reflection.Assembly.GetExecutingAssembly().Location, Arguments = "--fixture",
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardError = true, RedirectStandardOutput = true
            };
            var overPipe = CodexUsage.Read(start, CancellationToken.None);
            Check(overPipe.All.Used == 41 && overPipe.ResetCount == 1 && overPipe.Session == null, "Codex protocol handshake and count-only reply");
            var source = new UsageSource("Test", delegate(CancellationToken token) { return overPipe; });
            source.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            Check(source.Latest == overPipe && !source.Checking && !source.Ready(DateTimeOffset.UtcNow, true), "Refresh is rate limited independently");
            var failing = new UsageSource("Test", delegate(CancellationToken token) { throw new UsageProblem("Signed out", "Sign in again.", true); });
            failing.Sample(overPipe);
            failing.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            Check(failing.Latest == null && source.Latest == overPipe, "Sign-out clears only the affected provider");
        }

        private static void GrokChecks()
        {
            var now = new DateTimeOffset(2030, 2, 18, 10, 0, 0, TimeSpan.Zero);
            var parser = new JavaScriptSerializer();
            Func<string, Reading> parse = s => GrokUsage.Parse(parser.DeserializeObject(s.Replace('\'', '"')), now);
            const string json = @"{'config':{'creditUsagePercent':32.45,'isUnifiedBillingUser':true,
                'currentPeriod':{'type':'USAGE_PERIOD_TYPE_WEEKLY','start':'2030-02-13T04:15:00.500-05:00','end':'2030-02-20T09:15:00.500Z'},
                'prepaidBalance':{'val':300},'billingPeriodEnd':'2030-02-22T15:00:00Z'}}";
            var data = parse(json);
            Check(data.All.Used == 32.45m && data.Session == null && !data.ResetCount.HasValue &&
                data.All.Reset == new DateTimeOffset(2030, 2, 20, 9, 15, 0, 500, TimeSpan.Zero),
                "Grok uses the weekly percentage and reset, independent of plan billing and prepaid balance");
            Check(parse(json.Replace("32.45", "0")).All.Used == 0 && parse(json.Replace("32.45", "100")).All.Used == 100,
                "Grok supports an empty or exhausted allowance");
            string omitted = json.Replace("'creditUsagePercent':32.45,", "");
            decimal value;
            DateTime reset;
            // Synthetic copy-and-paste samples. Exercise both a product breakdown and a year boundary.
            var june = new DateTime(2025, 6, 3, 9, 0, 0);
            const string copied = "Usage\nWeekly Premium Limit\n37% used\nResets Mon, Jun 9 at 3:30 PM\nGrok Build 37%\nExtra Usage Credits";
            Check(GrokWindow.TryParseUsage(copied, june, out value, out reset) && value == 37 &&
                reset == new DateTime(2025, 6, 9, 15, 30, 0), "Import Grok's Premium Limit and local reset, keeping PM");
            Check(GrokWindow.TryParseUsage(copied.Replace("Grok Build 37%", "Grok Build 12%"), june, out value, out reset) &&
                value == 37, "Use the premium total, independent of the per-product breakdown");
            var december = new DateTime(2025, 12, 28, 9, 0, 0);
            Check(GrokWindow.TryParseUsage("2.5% used Resets Thu, Jan 1 at 9:10 AM", december, out value, out reset) &&
                reset.Year == 2026 && value == 2.5m, "Resolve the next calendar year at a December rollover");
            foreach (string wrong in new[] { copied.Replace("37% used", "101% used"), copied.Replace("Mon,", "Tue,"),
                copied.Replace("Jun 9", "Jun 2"), copied.Replace("used", "remaining"), "Grok Build 37%",
                "Monthly spend limit 37% used Resets Mon, Jun 9 at 3:30 PM" })
                Check(!GrokWindow.TryParseUsage(wrong, june, out value, out reset), "Reject expired, ambiguous or unrelated copied amounts");

            var baseline = new GrokSnapshot { Used = 3, CheckedUtc = now.ToUnixTimeSeconds(),
                ResetUtc = new DateTimeOffset(2030, 2, 20, 9, 15, 0, TimeSpan.Zero).ToUnixTimeSeconds() };
            var saved = baseline.ReadingAt(now);
            Check(saved.Saved && saved.All.Used == 3 && baseline.ReadingAt(saved.All.Reset.Value) == null &&
                baseline.ReadingAt(now.AddSeconds(-1)) == null, "Expire saved readings at reset and reject future captures");
            Check(GrokUsage.Confirm(data, saved) == data, "An explicit matching report within the displayed reset minute takes over");
            foreach (var conflict in new[] { parse(json.Replace("32.45", "0")), parse(json.Replace("09:15", "09:16").Replace("04:15", "04:16")),
                parse(json.Replace("02-20", "02-21").Replace("02-13", "02-14")) })
            {
                bool blocked = false;
                try { GrokUsage.Confirm(conflict, saved); } catch (UsageProblem e) { blocked = e.ClearReading; }
                Check(blocked, "A different week or lower percentage cannot replace a saved Premium Limit");
            }
            var current = DateTimeOffset.UtcNow;
            var entry = new GrokSnapshot { Used = 3, CheckedUtc = current.ToUnixTimeSeconds(), ResetUtc = current.AddDays(4).ToUnixTimeSeconds() };
            var actual = GrokUsage.CreateSource(entry, current);
            Check(actual.Saved && !actual.Manual && actual.Ready(current, false), "Saved Grok usage does not stop background checks");
            bool ready = false;
            var trial = new UsageSource("Grok", delegate {
                if (!ready) return parse(omitted);
                return new Reading { AsOf = current, All = new Allowance { Name = GrokUsage.Title, Used = 5, Reset = current.AddDays(4) } };
            });
            trial.Sample(actual.Latest);
            trial.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            Check(trial.Saved && trial.Latest.All.Used == 3 && trial.Latest.All.Reset == actual.Latest.All.Reset &&
                trial.Detail(current).Contains("Saved") && trial.Detail(current).Contains("omitted") &&
                !trial.Stale(current) && trial.Ready(current.AddMinutes(6), false), "CLI omissions retain the dated value and a pending retry");
            ready = true;
            trial.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            Check(!trial.Saved && trial.Latest.All.Used == 5 && trial.Problem == null, "Fresh data replaces the saved dial and removes the label");
            foreach (var bad in new[] { "{}", omitted, json.Replace("WEEKLY", "MONTHLY"), json.Replace("32.45", "-1"),
                json.Replace("32.45", "101"), json.Replace("32.45", "'42'"), json.Replace("32.45", "null"),
                json.Replace("32.45", "true"), json.Replace("00.500Z", "00.500"), json.Replace("currentPeriod", "other"),
                json.Replace("02-20", "02-17").Replace("02-13", "02-10"), json.Replace("02-20", "02-21"),
                json.Replace("02-20", "02-26").Replace("02-13", "02-19"), omitted.Replace("true", "false"),
                omitted.Replace("prepaidBalance", "used"), omitted.Replace("prepaidBalance", "monthlyLimit") })
            {
                bool rejected = false;
                try { parse(bad); } catch (UsageProblem e) { rejected = e.ClearReading; }
                Check(rejected, "A missing, malformed, expired or nonweekly Grok report cannot supply a reading");
            }
            var spec = GaugePlan.Default().Items.Single(x => x.Id == "grok");
            var source = spec.CreateSource(new Preferences(), now);
            source.Sample(data);
            Check(!source.Manual && !spec.Main && !spec.Compact && new GaugeView(spec, source, now, true).Pace.Checkpoints[7] == data.All.Reset &&
                new GaugeView(spec, source, data.All.Reset.Value, false).Pace == null, "Grok follows its own week only when enabled");
            bool cancelled = false;
            try { GrokUsage.Read(null, new CancellationToken(true)); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "Cancelled checks never start Grok");
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            string folder = Path.Combine(Path.GetTempPath(), "grok-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                var command = GrokUsage.Command(exe, folder);
                Check(command.UseShellExecute == false && command.CreateNoWindow && command.Arguments == "agent --no-leader stdio" &&
                    command.EnvironmentVariables["XAI_API_KEY"] == null && command.EnvironmentVariables["GROK_DISABLE_AUTOUPDATER"] == "1",
                    "Grok uses the local CLI with no inherited API key or updater");
                command.Arguments = "--grok-fixture";
                var overPipe = GrokUsage.Read(command, CancellationToken.None);
                Check(overPipe.All.Used == 27.4m && overPipe.All.Reset > DateTimeOffset.UtcNow, "Grok ACP handshake and usage-only request");
                command.Arguments += " --signed-out";
                bool signedOut = false;
                try { GrokUsage.Read(command, CancellationToken.None); }
                catch (UsageProblem e) { signedOut = e.ClearReading && e.Message.Contains("Sign in") && !e.Detail.Contains("private"); }
                Check(signedOut, "Grok sign-out clears readings without exposing the server's message");
                Directory.CreateDirectory(Path.Combine(folder, ".grok"));
                bool blocked = false;
                try { GrokUsage.Command(exe, folder); } catch (UsageProblem e) { blocked = e.ClearReading; }
                Check(blocked, "Do not load a project configuration for a Grok quota check");
            }
            finally
            {
                if (Directory.Exists(Path.Combine(folder, ".grok"))) Directory.Delete(Path.Combine(folder, ".grok"));
                if (Directory.Exists(folder)) Directory.Delete(folder);
            }
        }

        private static int GrokFixture(bool signedOut)
        {
            var parser = new JavaScriptSerializer();
            var hello = parser.DeserializeObject(Console.ReadLine());
            if (!object.Equals(UsageReport.Field(hello, "method"), "initialize") ||
                !object.Equals(UsageReport.Field(UsageReport.Field(hello, "params"), "protocolVersion"), 1)) return 2;
            Console.WriteLine("{\"id\":1,\"result\":{\"protocolVersion\":1}}");
            var request = parser.DeserializeObject(Console.ReadLine());
            if (!object.Equals(UsageReport.Field(request, "method"), "_x.ai/billing") ||
                !object.Equals(UsageReport.Field(request, "id"), 2) || parser.Serialize(UsageReport.Field(request, "params")) != "{}") return 3;
            Console.WriteLine("{\"method\":\"_x.ai/update\",\"params\":{}}");
            if (signedOut) Console.WriteLine("{\"id\":2,\"error\":{\"code\":401,\"message\":\"private diagnostic\"}}");
            else
            {
                var end = DateTimeOffset.UtcNow.AddDays(2);
                Console.WriteLine(parser.Serialize(new { id = 2, result = new { config = new { creditUsagePercent = 27.4m,
                    currentPeriod = new { type = "USAGE_PERIOD_TYPE_WEEKLY", start = end.AddDays(-7).ToString("o"), end = end.ToString("o") } } } }));
            }
            return 0;
        }

        private static int FixtureServer()
        {
            // A real redirected-pipe round trip. No credentials or network requests.
            var parser = new JavaScriptSerializer();
            Func<string> request = delegate {
                var payload = parser.DeserializeObject(Console.ReadLine());
                return UsageReport.Field(payload, "method") as string;
            };
            if (request() != "initialize") return 2;
            Console.WriteLine("{\"id\":1,\"result\":{}}");
            if (request() != "initialized" || request() != "account/rateLimits/read") return 3;
            Console.WriteLine("{\"method\":\"account/rateLimits/updated\",\"params\":{}}");
            Console.WriteLine("{\"id\":2,\"result\":{\"rateLimitsByLimitId\":{\"codex\":{\"primary\":{\"usedPercent\":41,\"windowDurationMins\":10080}}},\"rateLimitResetCredits\":{\"availableCount\":1}}}");
            return 0;
        }

        private static bool PegAt(InstrumentFace face, Button peg, DialSeat seat, double percent)
        {
            face.Root.UpdateLayout();
            double radians = Dial.Angle(percent) * Math.PI / 180;
            var expected = new Point(seat.X + .9 * seat.Radius * Math.Cos(radians), seat.Y + .9 * seat.Radius * Math.Sin(radians));
            var center = peg.TranslatePoint(new Point(peg.ActualWidth / 2, peg.ActualHeight / 2), face.Root);
            var hit = face.Root.InputHitTest(expected) as DependencyObject;
            while (hit != null && hit != peg)
                hit = VisualTreeHelper.GetParent(hit);
            return (center - expected).Length < .1 && hit == peg;
        }

        private static void ServiceChecks()
        {
            var now = DateTimeOffset.UtcNow;
            var extra = new GaugeSpec { Id = "local-test", Name = "Studio", Main = true, Compact = false,
                Limit = 250, Amount = 50, Remaining = true, UpdatedUtc = now.ToUnixTimeSeconds() };
            var old = GaugePlan.Default();
            old.Items.RemoveAll(g => g.Id == "grok");
            old.Items.Add(new GaugeSpec { Id = "local-grok", Name = "Grok", Main = true, Amount = 30, Limit = 100 });
            var upgraded = GaugePlan.Normalize(old);
            Check(!upgraded.Items.Single(g => g.Id == "grok").Main &&
                upgraded.Visible(false).Single(g => g.Id == "local-grok").Amount == 30 &&
                upgraded.Items.Single(g => g.Id == "local-grok").Name == "Grok local", "Keep older custom Grok readings separate");
            var saved = new Preferences();
            saved.Layout.Items.Insert(1, extra);
            saved.Layout.MainColumns = 2;
            saved.Layout.Items[0].Compact = false;
            saved.GeminiAuto = true;
            saved.WatchSound = true;
            saved.Grok = new GrokSnapshot { Used = 22, CheckedUtc = now.ToUnixTimeSeconds(), ResetUtc = now.AddDays(1).ToUnixTimeSeconds() };
            Check(saved.Save(), "Save custom layouts");
            var loaded = Preferences.Load();
            Check(loaded.Layout.Items.Count == 6 && loaded.Layout.Items[1].Id == extra.Id && loaded.GeminiAuto && loaded.WatchSound &&
                loaded.Layout.MainColumns == 2 && loaded.Layout.Visible(true).Length == 2, "Both layout selections, order, columns and Google mode survive a restart");
            Check(loaded.Grok != null && loaded.Grok.ReadingAt(now).All.Used == 22 && loaded.Grok.ResetUtc == saved.Grok.ResetUtc,
                "Saved premium usage survives a restart without saving clipboard text");
            var reading = LocalUsage.Manual(loaded.Layout.Items[1]);
            Check(reading.All.Used == 80 && !reading.All.Reset.HasValue, "Convert remaining credits to used without inventing a reset");
            var corrupted = loaded.Layout;
            corrupted.Items.Add(extra);
            corrupted.Items.Add(null);
            corrupted.MainColumns = 0;
            foreach (var g in corrupted.Items.Where(i => i != null)) g.Main = g.Compact = false;
            var safe = GaugePlan.Normalize(corrupted);
            Check(safe.MainColumns > 0 && safe.Items.Count == 6 && safe.Visible(true).Length == 1 && safe.Visible(false).Length == 1,
                "Bad settings cannot hide the entire instrument or create duplicate dials");
            Check(!GaugePlan.ValidName("") && !GaugePlan.ValidName("bad\nlabel") && GaugePlan.ValidName("Studio 2"), "Short labels remain legible");
            var future = now.AddDays(4).ToString("o", CultureInfo.InvariantCulture);
            var data = LocalUsage.Parse("Studio", "{\"remaining\":3,\"limit\":4,\"resetsAt\":\"" + future + "\"}", now, now);
            Check(data.All.Used == 25 && data.All.Reset == now.AddDays(4), "JSON remaining and a zoned weekly reset");
            foreach (string body in new[] { "{}", "{\"used\":-1,\"limit\":20}", "{\"used\":21,\"limit\":20}",
                "{\"used\":null,\"limit\":100}", "{\"used\":1,\"limit\":0}", "{\"used\":1,\"remaining\":2,\"limit\":3}",
                "{\"used\":false,\"limit\":10}", "{\"used\":23,\"limit\":99,\"resetsAt\":\"2020-12-10T12:00:00Z\"}" })
            {
                bool rejected = false;
                try { LocalUsage.Parse("Studio", body, now, now); } catch (UsageProblem) { rejected = true; }
                Check(rejected, "Reject invalid amounts and expired windows");
            }
            Check(!LocalUsage.LocalFile(@"\\not-local\usage.json") && !LocalUsage.LocalFile("https://example.invalid/usage.json") &&
                !LocalUsage.LocalFile(@"C:\test.cmd") && !LocalUsage.LocalFile(@"C:\test:secret.json"), "Accept only local JSON reports");
            var file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "service-test.json");
            extra.FileName = file;
            var provider = extra.CreateSource(saved, now);
            try
            {
                File.WriteAllText(file, "{\"used\":0,\"limit\":40}");
                provider.Refresh(CancellationToken.None).GetAwaiter().GetResult();
                Check(provider.Problem == null && provider.Latest.All.Used == 0 && provider.Ready(now.AddSeconds(80), false), "Local file imports zero and refreshes every minute");
                File.WriteAllText(file, "{\"used\":29,\"limit\":40}");
                provider.Refresh(CancellationToken.None).GetAwaiter().GetResult();
                Check(provider.Latest.All.Used == 72.5m, "Changes in a linked file update the live source");
                File.WriteAllText(file, "invalid");
                provider.Refresh(CancellationToken.None).GetAwaiter().GetResult();
                Check(provider.Latest == null && provider.Problem != null, "Broken file clears stale usage");
            }
            finally { if (File.Exists(file)) File.Delete(file); }
            provider.Refresh(CancellationToken.None).GetAwaiter().GetResult();
            Check(provider.Latest == null && provider.Problem != null, "Missing reports fail without fabricated values");
        }

        private static FrameworkElement ArrangePanel(Window window)
        {
            var content = (FrameworkElement)window.Content;
            content.Measure(new Size(window.Width, 1200));
            content.Arrange(new Rect(0, 0, window.Width, content.DesiredSize.Height));
            content.UpdateLayout();
            return content;
        }

        private static T FindControl<T>(DependencyObject root, string label) where T : DependencyObject
        {
            if (root is T && AutomationProperties.GetName(root) == label) return (T)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var match = FindControl<T>(VisualTreeHelper.GetChild(root, i), label);
                if (match != null) return match;
            }
            return null;
        }

        private static void LayoutChecks(Widget widget, Reading claude, Reading codex, Reading gemini, DateTimeOffset now, string directory)
        {
            var face = widget.Instrument;
            var plan = GaugePlan.Default();
            Check(widget.ActiveSources == 3 && face.Count == 4, "Fable shares Claude's connection");
            var editor = new ServicesWindow(widget, face.Skin, plan, false, true);
            var panel = ArrangePanel(editor);
            Check(panel.ActualHeight > 320 && editor.Plan != plan, "Edit a draft in the services window");
            if (directory != null) Save(Render(panel, 2), Path.Combine(directory, "Concept-V4-Services.png"));
            var form = new ServiceEditor(widget, face.Skin, editor.Plan, null);
            var formRoot = ArrangePanel(form);
            if (directory != null) Save(Render(formRoot, 2), Path.Combine(directory, "Concept-V4-Add.png"));
            FindControl<ComboBox>(formRoot, "Usage source").SelectedIndex = 1;
            ArrangePanel(form);
            Check(FindControl<TextBox>(formRoot, "Usage JSON path").IsReadOnly &&
                FindControl<Button>(formRoot, "Browse...") != null, "Choose a local usage file");
            form.Close();
            Action<string> click = label => {
                var button = FindControl<ButtonBase>(ArrangePanel(editor), label);
                Check(button != null && button.IsEnabled, "Service control " + label);
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            };
            click("Show Grok");
            Check(editor.Plan.Visible(false).Last().Id == "grok" && !editor.Plan.Visible(true).Any(g => g.Id == "grok"),
                "Turning on Grok leaves the other layout unchanged");
            click("Show Grok");
            click("Edit compact layout");
            click("Show only Codex");
            click("Show Codex");
            Check(editor.Compact && editor.Plan.Visible(true).Single().Id == "codex" &&
                editor.Plan.Visible(false).Length == 4, "Protect final dial and keep Main unchanged");
            click("Show Fable");
            click("Move Codex up");
            Check(editor.Plan.Visible(true).First().Id == "codex" && editor.Plan.Visible(false)[1].Id == "codex",
                "A new order applies to both layouts");
            click("Show all");
            FindControl<ComboBox>(ArrangePanel(editor), "Maximum dials per row").SelectedIndex = 1;
            click("Edit main layout");
            Check(editor.Plan.Visible(true).Length == 5 && editor.Plan.CompactColumns == 2 &&
                editor.Plan.MainColumns == 4, "Each layout keeps a separate row width");
            click("Cancel");
            Check(plan.Visible(true).Length == 3 && plan.Items[1].Id == "fable" && plan.CompactColumns == 4,
                "Cancelling leaves live services unchanged");
            foreach (var g in plan.Items) g.Compact = g.Id == "gemini";
            widget.ApplyLayout(plan, true);
            widget.ShowSample(claude, now, codex, gemini);
            foreach (var skin in Skin.AllSkins)
            {
                widget.ChooseSkin(skin);
                widget.UpdateLayout();
                Check(face.Count == 1 && widget.ActiveSources == 1 && !face.Resets.IsVisible &&
                    face["gemini"].Dial.Used == 24.6m && face["gemini"].Plate.IsVisible && face.Options.IsVisible && face.Refresh.IsVisible,
                    "One active source and a complete single dial");
                Check(PegAt(face, face["gemini"].Peg, face["gemini"].Seat, 25), "Single peg tracks the chosen service");
                Check(face.Fold.IsVisible && Canvas.GetTop(face.Fold) > face["gemini"].Seat.Y + face["gemini"].Seat.Radius &&
                    Canvas.GetTop(face.Fold) + face.Fold.Height <= Canvas.GetTop(face.Options), "Single clasp clears the dial and controls");
                if (directory != null) Save(Render(widget.Face, 2), Path.Combine(directory, "Solo-" + skin.Id + ".png"));
            }
            widget.ChooseSkin(Skin.Find("deco"));
            widget.ToggleCompact();
            widget.ShowSample(claude, now, codex, gemini);
            Check(face.Count == 4 && widget.ActiveSources == 3 && face["codex"].Dial.Used == 56m, "Switching back restores original service positions");
            var grok = new Reading { AsOf = now, All = new Allowance { Name = "Grok", Used = 42.5m, Reset = now.AddDays(4.5) } };
            for (int mask = 1; mask < (1 << plan.Items.Count); mask++)
            {
                int index = 0;
                foreach (var g in plan.Items) g.Main = (mask & (1 << index++)) != 0;
                widget.ApplyLayout(plan, false);
                widget.ShowSample(claude, now, codex, gemini, grok);
                widget.UpdateLayout();
                Check(widget.ActiveSources == plan.Visible(false).Select(s => s.SourceId).Distinct().Count() &&
                    face.Count == plan.Visible(false).Length && face.Resets.IsVisible == face.Contains("codex"),
                    "Each nonempty subset connects just its sources and the relevant hardware");
                foreach (var spec in widget.Active)
                {
                    var slot = face[spec.Id];
                    var datum = widget.Views(now).First(v => v.Spec.Id == spec.Id);
                    Check(slot.Dial.Used == datum.Quota.Used && PegAt(face, slot.Peg, slot.Seat, (double)datum.Pace.Used),
                        "A mounted gauge keeps its value and hit target in every position");
                }
                if (mask == 9 && directory != null) Save(Render(widget.Face, 2), Path.Combine(directory, "Concept-V4-Pair.png"));
            }
            plan.MainColumns = 5;
            widget.ApplyLayout(plan, false);
            widget.ShowSample(claude, now, codex, gemini, grok);
            foreach (var skin in Skin.AllSkins)
            {
                widget.ChooseSkin(skin);
                widget.UpdateLayout();
                Check(face.Count == 5 && widget.ActiveSources == 4 && face["grok"].Dial.Used == 42.5m &&
                    face["grok"].Plate.IsVisible && face["grok"].Seat.Y == face["claude"].Seat.Y &&
                    face["grok"].Seat.X > face["gemini"].Seat.X && face["grok"].Seat.X + face["grok"].Seat.Radius < face.Root.ActualWidth,
                    "All five services fit beside one another with a Grok countdown in every skin");
            }
            widget.ChooseSkin(Skin.Find("deco"));
            widget.UpdateLayout();
            if (directory != null) Save(Render(widget.Face, 1), Path.Combine(directory, "Concept-V4-Grok.png"));
            widget.Fold();
            Check(widget.Watch.Lid.ToolTip.ToString().Contains("Grok"), "The closed watch includes Grok");
            widget.Reveal();
            face["grok"].Plate.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var details = widget.OwnedWindows.OfType<PaceWindow>().Single();
            Check(details.IsVisible, "The Grok register opens usage and resets");
            if (directory != null) Save(Render(ArrangePanel(details), 1), Path.Combine(directory, "Concept-V4-Grok-Details.png"));
            details.Close();
            plan.Items.Single(g => g.Id == "grok").Main = false;
            plan.Items.Reverse();
            plan.MainColumns = 2;
            widget.ApplyLayout(plan, false);
            widget.UpdateLayout();
            Check(face["gemini"].Seat.X < face["codex"].Seat.X && face["claude"].Seat.Y > face["codex"].Seat.Y &&
                face["claude"].Dial.Used == 32 && face["fable"].Dial.Used == 81.4m, "Two-row layout preserves identities in reverse order");
            if (directory != null) Save(Render(widget.Face, 2), Path.Combine(directory, "Concept-V4-Square.png"));
            var extra = new GaugeSpec { Id = "local-sample", Name = "Studio", Amount = 288, Limit = 600, Main = true,
                UpdatedUtc = now.ToUnixTimeSeconds(), ResetUtc = now.AddDays(3).ToUnixTimeSeconds() };
            plan.Items.Reverse();
            plan.Items.Add(extra);
            plan.MainColumns = 4;
            widget.ApplyLayout(plan, false);
            widget.UpdateLayout();
            Check(face.Count == 5 && widget.ActiveSources == 4 && face[extra.Id].Dial.Used == 48 && face.Root.Height == 540 &&
                PegAt(face, face[extra.Id].Peg, face[extra.Id].Seat, 400.0/7), "Add a fifth custom service with its own weekly schedule");
            if (directory != null) Save(Render(widget.Face, 2), Path.Combine(directory, "Concept-V4-Five.png"));
            face[extra.Id].Peg.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(widget.OwnedWindows.OfType<PaceWindow>().Single().IsVisible, "Custom services open the shared details view");
            foreach (var g in plan.Items) g.Main = g.Custom;
            widget.ApplyLayout(plan, false);
            widget.UpdateLayout();
            Check(widget.ActiveSources == 1 && face.Count == 1 && !face.Resets.IsVisible && !widget.OwnedWindows.OfType<PaceWindow>().Any(),
                "Custom-only mode stops all built-in clients and closes stale detail panels");
            var custom = widget.Views(now).Single();
            var updated = extra.Copy();
            updated.ResetUtc = null;
            custom.Source.Sample(LocalUsage.Manual(updated));
            face.SetReading(widget.Views(now), now, false);
            Check(face[extra.Id].Dial.NoWeeklyReset && face[extra.Id].Dial.Used == 48 && !face[extra.Id].Peg.IsVisible,
                "Removing a reset with usage unchanged updates the caption and removes the pace peg");
            widget.OpenPace();
            Check(widget.OwnedWindows.OfType<PaceWindow>().Single().IsVisible, "Custom-only usage needs no Codex or Claude source");
            widget.ApplyLayout(GaugePlan.Default(), false);
        }

        private static void WatchChecks(Widget widget, Reading claude, Reading codex, Reading gemini, DateTimeOffset now, string directory)
        {
            var area = new System.Drawing.Rectangle(60, 0, 1860, 1040);
            Check(Desktop.WatchPosition(area, 92, 112, 1) == new System.Drawing.Point(1816, 916),
                "Closed watch clears the taskbar");
            area = new System.Drawing.Rectangle(-2560, -120, 2560, 1400);
            Check(Desktop.WatchPosition(area, 138, 168, 1.5) == new System.Drawing.Point(-156, 1094),
                "Inset scales with DPI on an offset monitor");
            Check(Desktop.WatchPosition(new System.Drawing.Rectangle(5, 9, 80, 60), 92, 112, 1) == new System.Drawing.Point(5, 9),
                "Keep the watch reachable on a tiny work area");

            var before = Desktop.Bounds(widget);
            var skin = widget.Instrument.Skin;
            var pin = widget.Topmost;
            var sources = widget.Views(now).Select(v => v.Source).ToArray();
            widget.Instrument.Fold.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var watch = widget.Watch;
            Check(watch != null && watch.IsVisible && !widget.IsVisible && !watch.ShowInTaskbar,
                "The clasp opens only a floating watch");
            widget.Fold();
            Check(widget.Watch == watch && watch.Light == PocketWatch.PaceLight.Red &&
                watch.Lid.ToolTip.ToString().Contains("Codex"), "One closed watch, with the highest pace warning");
            widget.ShowSample(null, now, null, gemini);
            Check(watch.Light == PocketWatch.PaceLight.Emerald && watch.Lid.ToolTip.ToString().Contains("Gemini"),
                "A live on-pace dial remains usable without other sources");
            var cover = Render(watch.Lid, 3);
            byte[] corner = new byte[4];
            cover.CopyPixels(new Int32Rect(0, 0, 1, 1), corner, 4, 0);
            Check(corner[3] == 0 && watch.Width == 92 && watch.Height == 112, "The cover has no window frame or opaque corners");
            if (directory != null) Save(cover, Path.Combine(directory, "Pocket-Watch.png"));
            var local = new Reading { All = new Allowance { Used = 51, Reset = now.AddDays(3.5) }, AsOf = now };
            widget.ShowSample(local, now);
            Check(watch.Light == PocketWatch.PaceLight.Amber, "A small weekly overrun lights amber");
            local.All.Used = 60;
            widget.ShowSample(local, now);
            Check(watch.Light == PocketWatch.PaceLight.Red, "Ten points over pace lights red");
            local.All.Used = 50;
            widget.ShowSample(local, now);
            Check(watch.Light == PocketWatch.PaceLight.Emerald, "Exactly on target lights green");
            local.Cached = true;
            widget.ShowSample(local, now);
            Check(watch.Light == PocketWatch.PaceLight.Unknown, "Cached data cannot claim a fresh green light");
            local.Cached = false;
            local.All.Reset = null;
            widget.ShowSample(local, now);
            Check(watch.Light == PocketWatch.PaceLight.Unknown, "No invented weekly goal without a reset");
            local.All.Used = 100;
            widget.ShowSample(local, now);
            Check(watch.Light == PocketWatch.PaceLight.Red, "Even an undated allowance can be exhausted");
            widget.ShowSample(null, now);
            Check(watch.Light == PocketWatch.PaceLight.Unknown && watch.Lid.ToolTip.ToString().Contains("No current reading"),
                "Missing readings clear the previous warning");
            widget.ShowSample(claude, now, codex, gemini);
            watch.Lid.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(widget.Watch == null && widget.IsVisible && Desktop.Bounds(widget) == before &&
                widget.Topmost == pin && widget.Instrument.Skin == skin, "Restore preserves native coordinates, size, skin and pin");
            Check(sources.SequenceEqual(widget.Views(now).Select(v => v.Source)) && widget.Instrument["codex"].Dial.Used == 56,
                "Folding never reconnects services or discards refreshed readings");
            var menu = widget.CreateMenu(null);
            var item = menu.Items.OfType<MenuItem>().Single(m => m.Header.ToString().StartsWith("Fold to pocket"));
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(widget.Watch != null && !widget.IsVisible, "The menu can fold the instrument again");
            widget.Reveal();
            Check(widget.Watch == null && widget.IsVisible && Desktop.Bounds(widget) == before,
                "Tray or second launch restores without leaving a stray watch");
        }

        private static void MonitorChecks()
        {
            // Run the real placement code against the attached monitors without showing test UI.
            var primary = System.Windows.Forms.Screen.PrimaryScreen;
            if (primary == null) return;
            var original = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => !s.Primary) ?? primary;
            var area = original.WorkingArea;
            var prefs = new Preferences { Compact = true, Pinned = false, Size = 80, X = area.Left + 33, Y = area.Top + 41 };
            var widget = new Widget(prefs, false)
            {
                Left = -15000, Top = -15000, Opacity = 0, ShowInTaskbar = false, ShowActivated = false
            };
            widget.Show();
            Desktop.Place(widget, prefs);
            widget.Dispatcher.Invoke(new Action(delegate {}), DispatcherPriority.ApplicationIdle);
            var initial = Desktop.Bounds(widget);
            Check(area.Contains(initial.Location), "Place the sample gauges on the original display");
            for (int i = 0; i < 3; i++)
            {
                widget.Fold();
                var watch = widget.Watch;
                watch.Opacity = 0;
                Desktop.DockWatch(watch);
                watch.Dispatcher.Invoke(new Action(delegate {}), DispatcherPriority.ApplicationIdle);
                Desktop.DockWatch(watch);
                var dock = Desktop.Bounds(watch);
                int dx = primary.WorkingArea.Right - dock.Right, dy = primary.WorkingArea.Bottom - dock.Bottom;
                Check(primary.WorkingArea.Contains(dock) && dx == dy && dx > 0 && dx < dock.Width / 3,
                    "Floating watch clears the real primary taskbar with equal margins");
                foreach (var point in new[] { new Point(46, 61), new Point(46, 78), new Point(70, 60) })
                {
                    var hit = watch.InputHitTest(point) as DependencyObject;
                    Check(hit != null && (hit == watch.Lid || watch.Lid.IsAncestorOf(hit)), "Center, jewel and rim are all part of the lid button");
                }
                watch.Lid.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                widget.Dispatcher.Invoke(new Action(delegate {}), DispatcherPriority.ApplicationIdle);
                Check(Desktop.Bounds(widget) == initial && !widget.Topmost && widget.Active.Length == 3 && prefs.Size == 80,
                    "Repeated watch clicks restore exact monitor position and compact layout");
                if (i == 0) Console.WriteLine("Monitor test: {0} -> {1} -> {2}", initial, dock, Desktop.Bounds(widget));
            }
            widget.Close();
        }

        private static void WindowChecks(string directory)
        {
            if (directory != null) Directory.CreateDirectory(directory);
            var app = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown
            };
            var widget = new Widget(new Preferences(), false)
            {
                Left = -15000,
                Top = -15000,
                ShowInTaskbar = false,
                ShowActivated = false
            };
            widget.Show();
            var date = new DateTime(2026, 12, 10, 19, 0, 0, DateTimeKind.Unspecified);
            var now = new DateTimeOffset(date, TimeZoneInfo.Local.GetUtcOffset(date));
            var sample = new Reading
            {
                All = new Allowance
                {
                    Used = 32m,
                    Name = "All models",
                    Reset = now.AddDays(2)
                },
                Fable = new Allowance
                {
                    Used = 81.4m,
                    Name = "Fable",
                    Reset = now.AddDays(2)
                },
                AsOf = now
            };
            sample.Session = new Allowance { Used = 12, Name = "Claude", Reset = now.AddMinutes(87) };
            var cx = new Reading {
                All = new Allowance { Used = 56, Name = "Codex", Reset = now.AddDays(4) },
                Session = new Allowance { Used = 38, Name = "Codex", Reset = now.AddMinutes(136) },
                ResetCount = 2, AsOf = now, NextResetExpiry = now.AddDays(9)
            };
            var gm = new Reading {
                All = new Allowance { Used = 24.6m, Name = "Gemini", Reset = now.AddDays(5).AddHours(6) },
                Session = new Allowance { Used = 17, Name = "Gemini", Reset = now.AddMinutes(98) },
                AsOf = now
            };
            widget.ShowSample(sample, now, cx, gm);
            var face = widget.Instrument;
            WatchChecks(widget, sample, cx, gm, now, directory);
            var frames = new BitmapSource[Skin.AllSkins.Length];
            for (int i = 0; i < frames.Length; i++)
            {
                widget.ChooseSkin(Skin.AllSkins[i]);
                widget.UpdateLayout();
                widget.Dispatcher.Invoke(new Action(delegate
                {
                }), DispatcherPriority.ApplicationIdle);
                Check(face.Skin == Skin.AllSkins[i], "Registered full housing is mounted");
                Check(face.Fold.IsVisible && face.Fold.IsEnabled && Canvas.GetLeft(face.Fold) > face["fable"].Seat.X + face["fable"].Seat.Radius &&
                    Canvas.GetLeft(face.Fold) + face.Fold.Width < face["codex"].Seat.X - face["codex"].Seat.Radius, "Clasp fits the bridge on " + face.Skin.Id);
                Check(Math.Abs(face["claude"].Dial.Needle - 32) < .001 && Math.Abs(face["fable"].Dial.Needle - 81.4) < .001, "Each analog hand shows the percentage used");
                Check(AutomationProperties.GetName(face["claude"].Dial).Contains("32% used") && face["claude"].Dial.ToolTip.ToString().Contains("under pace") &&
                    face["fable"].Dial.ToolTip.ToString().Contains("over pace"), "Accessible values and tooltips match the usage comparison");
                Check(PegAt(face, face["claude"].Peg, face.Skin.Left, 500.0 / 7) && PegAt(face, face["fable"].Peg, face.Skin.Right, 500.0 / 7),
                    "Both clickable pegs follow the reported Saturday reset");
                var targetText = WeeklyPace.Percent(500m / 7, "0.00") + " used by now";
                Check(face["claude"].Peg.ToolTip.ToString().Contains(targetText) && AutomationProperties.GetHelpText(face["fable"].Peg).Contains(targetText),
                    "The exact target is available on the pegs");
                Check(face["claude"].Plate.ToolTip.ToString().Contains("12%") && face["codex"].Plate.ToolTip.ToString().Contains("38%"), "Session plates keep their readings separate");
                Check(face["claude"].Plate.IsVisible && face["codex"].Plate.IsVisible && face.Resets.IsVisible, "The session plates and reset counter are visible");
                Check(face["codex"].Dial.Used == 56 && PegAt(face, face["codex"].Peg, face["codex"].Seat, 300.0/7), "Codex has its own calibrated dial and pace peg");
                Check(face["gemini"].Dial.Used == 24.6m && face["gemini"].Plate.IsVisible &&
                    PegAt(face, face["gemini"].Peg, face["gemini"].Seat, 25), "Gemini has a separate weekly dial and clickable pace peg");
                Check(face["gemini"].Plate.ToolTip.ToString().Contains("Neon") && face["gemini"].Plate.ToolTip.ToString().Contains("Resets "),
                    "Antigravity shows the shared weekly reset, even when it also reports five hours");
                Check(face.Resets.ToolTip.ToString().Contains("2 Codex resets"), "Counter reports available reset credits");
                frames[i] = Render(widget.Face, 2);
                byte[] pixel = new byte[4];
                frames[i].CopyPixels(new Int32Rect(0, 0, 1, 1), pixel, 4, 0);
                Check(pixel[3] == 0, "The desktop is transparent outside the instrument");
            }

            if (directory != null)
                Preview(directory, frames);
            widget.ShowSample(null, now, null, gm);
            Check(face["gemini"].Dial.Used == 24.6m && !face["claude"].Dial.Used.HasValue && !face["codex"].Dial.Used.HasValue, "Gemini can run alone");
            widget.ShowSample(sample, gm.All.Reset.Value, cx, gm);
            Check(!face["gemini"].Dial.Used.HasValue && !face["gemini"].Peg.IsVisible, "Expired Google week clears its hand and peg");
            widget.ShowSample(sample, now.AddHours(12));
            Check(PegAt(face, face["claude"].Peg, face.Skin.Left, 550.0 / 7) && PegAt(face, face["fable"].Peg, face.Skin.Right, 550.0 / 7) &&
                face["claude"].Dial.Needle == 32 && face["fable"].Dial.Needle == 81.4, "The pegs advance between checkpoints without fresh usage");
            widget.ShowSample(sample, now.AddDays(2));
            Check(PegAt(face, face["claude"].Peg, face.Skin.Left, 0) && PegAt(face, face["fable"].Peg, face.Skin.Right, 0) &&
                !face["claude"].Dial.Used.HasValue && !face["fable"].Dial.Used.HasValue, "Both known pegs return to zero while the readings expire");
            widget.ShowSample(null, now);
            Check(face["claude"].Peg.Visibility == Visibility.Hidden && face["fable"].Peg.Visibility == Visibility.Hidden, "An unknown account schedule does not display a fictitious peg");
            widget.ChooseSchedule(true);
            Check(PegAt(face, face["claude"].Peg, face.Skin.Left, 71.4) && face["fable"].Peg.IsVisible, "The optional Saturday schedule works before a reading arrives");
            widget.ChooseSchedule(false);
            sample.Fable.Reset = now.AddDays(5);
            widget.ShowSample(sample, now);
            Check(PegAt(face, face["claude"].Peg, face.Skin.Left, 500.0 / 7) && PegAt(face, face["fable"].Peg, face.Skin.Right, 200.0 / 7), "Each peg follows its own account window");
            sample.Fable.Reset = now.AddDays(2);
            widget.ShowSample(sample, now);
            face["claude"].Peg.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var fromLeft = widget.OwnedWindows.OfType<PaceWindow>().Single();
            face["fable"].Peg.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(fromLeft.IsVisible && widget.OwnedWindows.OfType<PaceWindow>().Single() == fromLeft, "Either peg opens the weekly schedule");
            fromLeft.Close();
            Check(Dial.Angle(0) == 142 && Dial.Angle(50) == 270 && Dial.Angle(100) == 398, "The needle sweeps a calibrated 256 degree scale");
            var moving = new Dial("Needle check", true);
            moving.Apply(face.Skin);
            moving.SetReading(new Allowance { Used = 0m }, "Fresh allowance");
            Check(moving.Used.HasValue && moving.Needle == 0, "A fresh allowance points to zero used");
            moving.SetReading(new Allowance { Used = 100m }, "Exhausted allowance");
            var settle = new DispatcherFrame();
            var timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(820)
            };
            timer.Tick += delegate
            {
                timer.Stop();
                settle.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(settle);
            Check(Math.Abs(moving.Needle - 100) < .01 && face["fable"].Dial.Used == 81.4m, "The updated hand settles independently at 100 percent used");
            var overage = new Dial("Overage", false);
            overage.SetReading(new Allowance { Used = 103m }, "Reported usage");
            Check(overage.Needle == 100 && AutomationProperties.GetName(overage).Contains("103% used"), "The scale stops at 100 while preserving the source value");
            var missing = new Reading
            {
                All = sample.All,
                AsOf = now,
                FableDetail = "No weekly Fable allowance."
            };
            widget.ShowSample(missing, now);
            Check(!face["fable"].Dial.Used.HasValue && face["claude"].Dial.Used == 32m && face["fable"].Peg.Visibility == Visibility.Hidden && face["claude"].Peg.IsVisible,
                "A missing quota parks only its own needle and peg");
            sample.Fable.Reset = now.AddSeconds(-1);
            widget.ShowSample(sample, now);
            Check(!face["fable"].Dial.Used.HasValue, "An expired window never presents an old needle as current");
            sample.Fable.Reset = now.AddDays(2);
            widget.ShowSample(sample, now);
            widget.OptionsForSize(80);
            widget.UpdateLayout();
            Check(Math.Abs(widget.Width - face.Root.Width*.8) <= 1 && Math.Abs(widget.Height - 216) <= 1, "Compact instrument size");
            var menu = widget.CreateMenu(face.Options);
            menu.ApplyTemplate();
            bool before = widget.Topmost;
            ((MenuItem)menu.Items[4]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(before != widget.Topmost, "Pin menu toggles");
            var gallery = new Gallery(widget, face.Skin, widget.ChooseSkin);
            Check(gallery.Cards.Children.Count == Skin.AllSkins.Length && gallery.Cards.Columns == 3 &&
                Skin.AllSkins.Select(s => s.Id).Distinct().Count() == 8, "All eight skins have distinct IDs and fit a three-column gallery");
            ((Button)gallery.Cards.Children[0]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(face.Skin.Id == "brass", "Gallery changes the complete instrument");
            var secondGallery = new Gallery(widget, face.Skin, widget.ChooseSkin);
            int deco = Array.FindIndex(Skin.AllSkins, s => s.Id == "deco");
            ((Button)secondGallery.Cards.Children[deco]).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(face.Skin.Id == "deco" && Skin.Find("deco") == face.Skin, "A new appearance can be selected and restored by its saved ID");
            widget.ChooseSkin(Skin.Find("deco"));
            widget.OptionsForSize(100);
            widget.ShowSample(sample, now, cx, gm);
            widget.UpdateLayout();
            face["gemini"].Peg.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var googleDetails = widget.OwnedWindows.OfType<PaceWindow>().Single();
            face["gemini"].Plate.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Check(googleDetails.IsVisible && widget.OwnedWindows.OfType<PaceWindow>().Single() == googleDetails, "Both Gemini controls open the same schedule");
            googleDetails.Close();
            face.Resets.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var detail = widget.OwnedWindows.OfType<PaceWindow>().Single();
            Check(detail.IsVisible && detail.Title == "Usage and resets", "Counter opens the read-only details window");
            Check(PaceWindow.Reset(cx.All, now).Contains(cx.All.Reset.Value.ToLocalTime().ToString("t")), "Weekly table contains local reset hour and minute");
            detail.Close();
            var weeklyOnly = new Reading { All = cx.All, ResetCount = 0, AsOf = now };
            widget.ShowSample(sample, now, weeklyOnly);
            Check(face["codex"].Plate.ToolTip.ToString().Contains("weekly allowance") && face.Resets.ToolTip.ToString().StartsWith("No Codex"), "Weekly countdown fallback and explicit zero");
            widget.ShowSample(null, now, cx);
            Check(face["codex"].Dial.Used == 56 && !face["claude"].Dial.Used.HasValue && !face["fable"].Dial.Used.HasValue && face["codex"].Peg.IsVisible, "Codex works without Claude");
            widget.ShowSample(sample, now, null);
            Check(!face["codex"].Dial.Used.HasValue && face.Resets.ToolTip.ToString().Contains("not reported"), "No Codex account is not zero");
            widget.ShowSample(sample, now, cx, gm);
            widget.ToggleCompact();
            widget.UpdateLayout();
            Check(Math.Abs(widget.Width - 2 * face.Skin.Right.X) < 1, "Compact width fits three seats");
            Check(!face.Contains("fable") && face["codex"].Dial.IsVisible &&
                PegAt(face, face["codex"].Peg, face["codex"].Seat, 300.0/7) && PegAt(face, face["gemini"].Peg, face["gemini"].Seat, 25) &&
                face["gemini"].Dial.IsVisible && face["gemini"].Plate.IsVisible, "Compact mode shows Claude, Codex and Gemini");
            if (directory != null) Save(Render(widget.Face, 2), Path.Combine(directory, "Concept-V4-Compact.png"));
            widget.ToggleCompact();
            widget.UpdateLayout();
            Check(face["fable"].Dial.IsVisible && face["codex"].Dial.Used == 56, "Restoring all four dials preserves independent data");
            var panel = new PaceWindow(widget, face.Skin);
            panel.Update(widget.Views(now), now, "Sample readings", "Sample readings", "gemini");
            var layout = (FrameworkElement)panel.Content;
            layout.Measure(new Size(510, 850));
            layout.Arrange(new Rect(0, 0, 510, layout.DesiredSize.Height));
            layout.UpdateLayout();
            Check(layout.ActualHeight > 300 && layout.ActualHeight < 680, "The complete pace schedule fits its panel");
            if (directory != null)
            {
                Save(Render(layout, 2), Path.Combine(directory, "Concept-V4-Details.png"));
                Save(Render(widget.Face, 2), Path.Combine(directory, "Concept-V4.png"));
            }
            panel.Close();
            var settings = new GeminiWindow(widget, face.Skin, null, false);
            var setup = (FrameworkElement)settings.Content;
            setup.Measure(new Size(455, 820));
            setup.Arrange(new Rect(0, 0, 455, setup.DesiredSize.Height));
            setup.UpdateLayout();
            Check(setup.ActualHeight > 200 && setup.ActualHeight < 660 && !settings.Automatic, "Gemini controls default to local readings and fit on screen");
            if (directory != null) Save(Render(setup, 2), Path.Combine(directory, "Concept-V4-Gemini.png"));
            settings.Close();
            var stamp = DateTimeOffset.Now;
            var premium = new GrokSnapshot { Used = 12.5m, CheckedUtc = stamp.ToUnixTimeSeconds(), ResetUtc = stamp.AddDays(2).ToUnixTimeSeconds() };
            var grokSettings = new GrokWindow(widget, face.Skin, premium);
            var grokPanel = ArrangePanel(grokSettings);
            Check(FindControl<Button>(grokPanel, "Clear").IsEnabled && FindControl<Button>(grokPanel, "Paste usage") != null &&
                FindControl<TextBox>(grokPanel, "Weekly used (%)").Text == 12.5m.ToString(CultureInfo.CurrentCulture),
                "The Grok panel uses percentage consumed and supports editing, pasting and clearing");
            if (directory != null) Save(Render(grokPanel, 1), Path.Combine(directory, "Concept-V4-Grok-Settings.png"));
            grokSettings.Close();
            LayoutChecks(widget, sample, cx, gm, now, directory);
            widget.Fold();
            var lastWatch = widget.Watch;
            widget.Close();
            Check(!lastWatch.IsVisible && !widget.IsVisible && widget.Watch == null, "Exit while folded closes both windows");
            MonitorChecks();
            app.Shutdown();
        }

        [STAThread]
        public static int Main(string[] args)
        {
            try
            {
                if (args.Contains("--fixture")) return FixtureServer();
                if (args.Contains("--grok-fixture")) return GrokFixture(args.Contains("--signed-out"));
                if (args.Contains("--gemini-fixture"))
                {
                    Console.Error.WriteLine("This diagnostic must stay off the dial.");
                    Console.WriteLine("{\"status\":\"SUCCESS\",\"command\":{\"data\":{\"groups\":[{\"buckets\":[{\"id\":\"gemini-weekly\",\"remaining_fraction\":0,\"reset_time\":\"" +
                        DateTimeOffset.UtcNow.AddHours(2).ToString("o") + "\"}]}]}}}");
                    return 0;
                }
                ParserChecks();
                CodexChecks();
                GrokChecks();
                GeminiChecks();
                ServiceChecks();
                PaceChecks();
                if (args.Contains("--live"))
                {
                    var live = ClaudeUsage.Read(CancellationToken.None);
                    Check((live.All != null && live.All.Reset.HasValue) || (live.Fable != null && live.Fable.Reset.HasValue),
                        "The signed-in account reports a weekly allowance and its reset");
                    Console.WriteLine("Claude live check passed. Overall {0}, Fable {1}, source {2}.",
                        live.All == null ? "unavailable" : "present", live.Fable == null ? "unavailable" : "present",
                        live.Cached ? "cached" : "fresh");
                }
                if (args.Contains("--live-codex"))
                {
                    try
                    {
                        var live = CodexUsage.Read(CancellationToken.None);
                        Check(live.All != null || live.Session != null || live.ResetCount.HasValue, "Codex reported usage or a reset count");
                        Console.WriteLine("Codex live check passed. Weekly limit {0}, five-hour limit {1}, reset count {2}.",
                            live.All != null ? "present" : "unavailable", live.Session != null ? "present" : "unavailable",
                            live.ResetCount.HasValue ? "present" : "unavailable");
                    }
                    catch (UsageProblem problem)
                    {
                        Console.Error.WriteLine(problem.Message + ". " + problem.Detail);
                        return 1;
                    }
                    catch (Exception)
                    {
                        Console.Error.WriteLine("Could not read the Codex report. Check the local CLI installation and permissions.");
                        return 1;
                    }
                }

                if (args.Contains("--live-grok"))
                {
                    try
                    {
                        var live = GrokUsage.Read(CancellationToken.None);
                        Check(live.All != null && live.All.Reset > DateTimeOffset.UtcNow, "Grok reports an active week");
                        Console.WriteLine("Grok live check passed. Explicit weekly usage and reset present.");
                    }
                    catch (UsageProblem problem)
                    {
                        Console.Error.WriteLine(problem.Message + ". " + problem.Detail);
                        return 1;
                    }
                }
                int p = Array.IndexOf(args, "--preview");
                WindowChecks(p >= 0 ? args[p + 1] : null);
                Console.WriteLine("{0} checks passed.", count);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
        }
    }
}
