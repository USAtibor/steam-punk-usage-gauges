using System;
using System.Threading;
using System.Threading.Tasks;

namespace Clockwork
{
    // Independent timers keep one provider responsive when another goes offline.
    internal sealed class UsageSource
    {
        internal readonly string Name;
        private readonly bool fromFile;
        private readonly int interval;
        private readonly Func<CancellationToken, Reading> read;
        private DateTimeOffset lastAttempt, nextCheck;
        private int failures;
        internal Reading Latest { get; private set; }
        internal bool Checking { get; private set; }
        internal UsageProblem Problem { get; private set; }

        internal UsageSource(string name, Func<CancellationToken, Reading> read, bool file = false)
        {
            Name = name;
            fromFile = file;
            interval = file ? 1 : 5;
            this.read = read;
        }

        internal void Sample(Reading value) { Latest = value; }

        internal bool Manual { get { return read == null; } }
        internal bool Saved { get { return Latest != null && Latest.Saved; } }

        internal bool Ready(DateTimeOffset now, bool manual)
        {
            return !Manual && !Checking && now >= (manual ? lastAttempt.AddSeconds(30) : nextCheck);
        }

        internal bool Stale(DateTimeOffset now)
        {
            if (Manual || Saved) return Latest == null || Latest.All == null || Latest.All.Expired(now);
            return Problem != null || Latest == null || Latest.Cached || (!fromFile && (now - Latest.AsOf).TotalMinutes > 12)
                || (Latest.All != null && Latest.All.Expired(now)) || (Latest.Fable != null && Latest.Fable.Expired(now))
                || (Latest.Session != null && Latest.Session.Expired(now)) || Latest.NextResetExpiry <= now;
        }

        internal string Status(DateTimeOffset now)
        {
            if (Saved && !Latest.All.Expired(now)) return Name + " \u00b7 Saved " + Latest.AsOf.ToLocalTime().ToString("g") +
                (Checking ? " \u00b7 Checking" : Problem == null ? "" : " \u00b7 " + Problem.Message);
            if (Manual) return Name + (Latest == null || Latest.All == null || Latest.All.Expired(now) ?
                " \u00b7 No current reading" : " \u00b7 Manual " + Latest.AsOf.ToLocalTime().ToString("g"));
            if (Checking) return Name + " · Checking…";
            if (Problem != null) return Name + " · " + Problem.Message + (Latest == null ? "" : " · Last reading " + Latest.AsOf.ToLocalTime().ToString("t"));
            if (fromFile && Latest != null) return Name + " \u00b7 File updated " + Latest.AsOf.ToLocalTime().ToString("g");
            if (Latest == null) return Name + " · Connecting…";
            return Name + (Stale(now) ? " · Last reading " : " · Checked ") + Latest.AsOf.ToLocalTime().ToString("t");
        }

        internal string Detail(DateTimeOffset now)
        {
            if (Manual) return Status(now) + (Name == "Gemini" ? "\nRight-click and choose Gemini in Antigravity to update." : "\nEdit the entry in Manage services (Ctrl+M).");
            return Status(now) + (Problem == null || Checking ? "" :
                "\n" + Problem.Detail + "\nNext check " + nextCheck.ToLocalTime().ToString("T"));
        }

        internal async Task Refresh(CancellationToken token)
        {
            if (Manual) return;
            Checking = true;
            lastAttempt = DateTimeOffset.UtcNow;
            try
            {
                var value = await Task.Run(() => read(token), token);
                token.ThrowIfCancellationRequested();
                Latest = value;
                Problem = null;
                failures = 0;
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Problem = e as UsageProblem ?? new UsageProblem("Usage unavailable", "Check the local " + Name + " installation and sign-in.");
                // An explicit saved reading remains usable during a missing or conflicting report.
                if (Problem.ClearReading && (!Saved || Latest.All.Expired(DateTimeOffset.UtcNow))) Latest = null;
                failures = Saved && Problem.ClearReading ? 0 : Math.Min(failures + 1, 4);
            }
            finally
            {
                Checking = false;
                var now = DateTimeOffset.UtcNow;
                nextCheck = now.AddMinutes(failures <= 1 ? interval : Math.Min(30, interval * (1 << (failures - 1))));
                if (failures == 1 && Problem != null && Problem.RetrySoon)
                    nextCheck = now.AddSeconds(30);
                if (Latest != null && (Problem == null || Saved))
                {
                    var events = new DateTimeOffset?[] { Latest.All == null ? null : Latest.All.Reset,
                        Latest.Fable == null ? null : Latest.Fable.Reset, Latest.Session == null ? null : Latest.Session.Reset,
                        Latest.NextResetExpiry };
                    foreach (var at in events)
                        if (at.HasValue && at > now && at.Value.AddSeconds(3) < nextCheck)
                            nextCheck = at.Value.AddSeconds(3);
                }
            }
        }
    }
}
