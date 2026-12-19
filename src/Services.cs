using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;

namespace Clockwork
{
    // A gauge is an entry in an ordered layout. More than one gauge can share
    // one provider, e.g. Claude and Fable use a single account request.
    public sealed class GaugeSpec
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool Main { get; set; }
        public bool Compact { get; set; }
        public string FileName { get; set; }
        public decimal? Amount { get; set; }
        public decimal Limit { get; set; }
        public bool Remaining { get; set; }
        public long? ResetUtc { get; set; }
        public long UpdatedUtc { get; set; }

        internal bool Custom { get { return Id != null && Id.StartsWith("local-", StringComparison.Ordinal); } }
        internal bool FileBased { get { return Custom && !string.IsNullOrEmpty(FileName); } }
        internal string SourceId { get { return Id == "fable" ? "claude" : Id; } }
        internal GaugeSpec Copy() { return (GaugeSpec)MemberwiseClone(); }
        internal bool Enabled(bool compact) { return compact ? Compact : Main; }
        internal void Enable(bool compact, bool value) { if (compact) Compact = value; else Main = value; }
        internal string Description(bool automatic)
        {
            switch (Id)
            {
                case "claude": return "Claude Code  /  All models";
                case "fable": return "Claude Code  /  Fable";
                case "codex": return "ChatGPT  /  Codex and resets";
                case "grok": return "Grok  /  Weekly Premium Limit";
                case "gemini": return automatic ? "Antigravity  /  Gemini and Neon" : "Antigravity  /  Manual";
                default: return FileBased ? "Local JSON file" : "Manual reading";
            }
        }

        internal UsageSource CreateSource(Preferences prefs, DateTimeOffset now)
        {
            switch (SourceId)
            {
                case "claude": return new UsageSource("Claude", ClaudeUsage.Read);
                case "codex": return new UsageSource("Codex", CodexUsage.Read);
                case "grok": return GrokUsage.CreateSource(prefs.Grok, now);
                case "gemini":
                    if (prefs.GeminiAuto) return new UsageSource(Name, GeminiUsage.Read);
                    var google = new UsageSource(Name, null);
                    if (prefs.Gemini != null) google.Sample(prefs.Gemini.ReadingAt(now));
                    return google;
                default:
                    if (!Custom) throw new InvalidOperationException("Unknown gauge.");
                    if (FileBased) return new UsageSource(Name, token => LocalUsage.Read(this, token), true);
                    var entry = new UsageSource(Name, null);
                    entry.Sample(LocalUsage.Manual(this));
                    return entry;
            }
        }
    }

    public sealed class GaugePlan
    {
        public List<GaugeSpec> Items { get; set; }
        public int MainColumns { get; set; }
        public int CompactColumns { get; set; }
        public GaugePlan() { Items = new List<GaugeSpec>(); MainColumns = CompactColumns = 4; }
        internal int Columns(bool compact) { return compact ? CompactColumns : MainColumns; }
        internal GaugeSpec[] Visible(bool compact) { return Items.Where(g => g.Enabled(compact)).ToArray(); }
        internal GaugePlan Copy()
        {
            return new GaugePlan { MainColumns = MainColumns, CompactColumns = CompactColumns,
                Items = Items.Select(i => i.Copy()).ToList() };
        }
        internal static GaugePlan Default()
        {
            var plan = new GaugePlan();
            foreach (var name in new[] { "Claude", "Fable", "Codex", "Gemini" })
                plan.Items.Add(new GaugeSpec { Id = name.ToLowerInvariant(), Name = name, Main = true, Compact = name != "Fable" });
            // Existing layouts opt into Grok in Manage services.
            plan.Items.Add(new GaugeSpec { Id = "grok", Name = "Grok" });
            return plan;
        }

        internal static bool ValidName(string name)
        {
            return !string.IsNullOrWhiteSpace(name) && name.Length <= 14 && name.All(ch =>
                char.IsLetterOrDigit(ch) || " .+&-_".Contains(ch)) && name.Any(char.IsLetterOrDigit);
        }

        internal static GaugePlan Normalize(GaugePlan value)
        {
            var result = new GaugePlan();
            var builtins = Default().Items;
            if (value == null || value.Items == null) return Default();
            var names = new HashSet<string>(builtins.Select(g => g.Name), StringComparer.OrdinalIgnoreCase);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in value.Items)
            {
                if (item == null || string.IsNullOrEmpty(item.Id) || !ids.Add(item.Id)) continue;
                var known = builtins.FirstOrDefault(g => item.Id == g.Id);
                if (known != null)
                {
                    known.Main = item.Main;
                    known.Compact = item.Compact;
                    result.Items.Add(known);
                }
                else if (item.Custom && item.Id.Length <= 48 && ValidName(item.Name))
                {
                    var local = item.Copy();
                    // Preserve a pre-existing manual or file-backed Grok gauge during migration.
                    if (string.Equals(local.Name, "Grok", StringComparison.OrdinalIgnoreCase))
                    {
                        local.Name = "Grok local";
                        int suffix = 2;
                        while (names.Contains(local.Name) || value.Items.Any(other => other != null &&
                            string.Equals(other.Name, local.Name, StringComparison.OrdinalIgnoreCase)))
                            local.Name = "Grok local " + suffix++;
                    }
                    if (names.Add(local.Name)) result.Items.Add(local);
                }
            }
            foreach (var g in builtins.Where(b => !ids.Contains(b.Id))) result.Items.Add(g);
            if (!result.Items.Any(i => i.Main)) result.Items[0].Main = true;
            if (!result.Items.Any(i => i.Compact)) result.Items.First(i => i.Main).Compact = true;
            if (value.MainColumns >= 1 && value.MainColumns <= 6) result.MainColumns = value.MainColumns;
            if (value.CompactColumns >= 1 && value.CompactColumns <= 6) result.CompactColumns = value.CompactColumns;
            return result;
        }
    }

    internal static class LocalUsage
    {
        private static UsageProblem Invalid()
        {
            return new UsageProblem("Check usage file", "Choose a local JSON file with a positive limit and one numeric used or remaining value.", true);
        }

        private static Reading Make(string name, decimal? amount, decimal limit, bool remaining,
            DateTimeOffset? reset, DateTimeOffset updated)
        {
            if (!amount.HasValue || limit <= 0 || amount < 0 || amount > limit) throw Invalid();
            return new Reading { AsOf = updated, All = new Allowance { Name = name, Reset = reset,
                Used = ((remaining ? limit - amount.Value : amount.Value) / limit) * 100m } };
        }

        internal static Reading Manual(GaugeSpec spec)
        {
            try
            {
                return Make(spec.Name, spec.Amount, spec.Limit, spec.Remaining,
                    spec.ResetUtc.HasValue ? (DateTimeOffset?)DateTimeOffset.FromUnixTimeSeconds(spec.ResetUtc.Value) : null,
                    DateTimeOffset.FromUnixTimeSeconds(spec.UpdatedUtc));
            }
            catch (UsageProblem) { return null; }
            catch (ArgumentOutOfRangeException) { return null; }
        }

        private static decimal Number(object n)
        {
            if (n is int || n is long || n is decimal || n is double) return Convert.ToDecimal(n, CultureInfo.InvariantCulture);
            throw Invalid();
        }

        internal static Reading Parse(string name, string text, DateTimeOffset updated, DateTimeOffset now)
        {
            var json = new JavaScriptSerializer { MaxJsonLength = 16384, RecursionLimit = 4 };
            var row = json.DeserializeObject(text) as IDictionary<string, object>;
            if (row == null || row.ContainsKey("used") == row.ContainsKey("remaining") || !row.ContainsKey("limit")) throw Invalid();
            bool remaining = row.ContainsKey("remaining");
            DateTimeOffset? reset = null;
            if (row.ContainsKey("resetsAt") && row["resetsAt"] != null)
            {
                var stamp = row["resetsAt"] as string;
                DateTimeOffset time;
                if (string.IsNullOrWhiteSpace(stamp) || !DateTimeOffset.TryParseExact(stamp,
                    new[] { "yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK" },
                    CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out time) ||
                    !(stamp.EndsWith("Z") || stamp.Length >= 25 && (stamp[stamp.Length - 6] == '+' || stamp[stamp.Length - 6] == '-')) ||
                    time <= now || time > now.AddDays(7).AddMinutes(1))
                    throw new UsageProblem("Check weekly reset", "Use an ISO date with a time zone within the next seven days or omit resetsAt.", true);
                reset = time;
            }
            return Make(name, Number(row[remaining ? "remaining" : "used"]), Number(row["limit"]), remaining, reset, updated);
        }

        internal static bool LocalFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !ClaudeUsage.LocalInstallDirectory(path) || path.IndexOf(':', 2) >= 0 ||
                !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return false;
            // Check each ancestor before following it. A junction could otherwise
            // redirect a seemingly local report to a network share.
            string full = Path.GetFullPath(path);
            for (string parent = Path.GetPathRoot(full); ; )
            {
                int end = full.IndexOf('\\', parent.Length);
                string next = end < 0 ? full : full.Substring(0, end);
                if ((File.GetAttributes(next) & FileAttributes.ReparsePoint) != 0) return false;
                if (end < 0) return true;
                parent = next + "\\";
            }
        }

        internal static Reading Read(GaugeSpec item, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            try
            {
                if (!LocalFile(item.FileName)) throw Invalid();
                using (var file = File.Open(item.FileName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (file.Length == 0 || file.Length > 16384) throw Invalid();
                    var data = new byte[file.Length];
                    using (var reader = new BinaryReader(file))
                    {
                        if (reader.Read(data, 0, data.Length) != data.Length) throw Invalid();
                    }
                    token.ThrowIfCancellationRequested();
                    return Parse(item.Name, System.Text.Encoding.UTF8.GetString(data).TrimStart('\uFEFF'),
                        File.GetLastWriteTimeUtc(item.FileName), DateTimeOffset.UtcNow);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (UsageProblem) { throw; }
            catch (Exception) { throw Invalid(); }
        }
    }

    // All surfaces render the same snapshot, including the details window,
    // tray, skin previews and editor preview. Position never determines identity.
    internal sealed class GaugeView
    {
        internal readonly GaugeSpec Spec;
        internal readonly UsageSource Source;
        internal readonly Reading Data;
        internal readonly Allowance Quota;
        internal readonly WeeklyPace Pace;
        internal readonly bool Saturday;
        internal readonly string Missing;

        internal GaugeView(GaugeSpec spec, UsageSource source, DateTimeOffset now, bool saturday)
        {
            Spec = spec;
            Source = source;
            Data = source == null ? null : source.Latest;
            Quota = Data == null ? null : spec.Id == "fable" ? Data.Fable : Data.All;
            Saturday = saturday && spec.SourceId == "claude";
            if (Saturday) Pace = new WeeklyPace(now, TimeZoneInfo.Local);
            else if (Quota != null && Quota.Reset.HasValue && (!Quota.Expired(now) || spec.SourceId == "claude" || spec.Id == "codex"))
                Pace = new WeeklyPace(now, TimeZoneInfo.Local, Quota.Reset);
            Missing = spec.Id == "fable" && Data != null && !string.IsNullOrEmpty(Data.FableDetail)
                ? Data.FableDetail : "Waiting for " + spec.Name + " usage.";
        }
    }
}
