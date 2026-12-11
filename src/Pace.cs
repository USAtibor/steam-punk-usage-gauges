using System;
using System.Globalization;

namespace Clockwork
{
    internal sealed class WeeklyPace
    {
        // These are the submitted cumulative checkpoints; repeated daily rounded values would drift.
        internal static readonly decimal[] UsedAtCheckpoint =
        {
            0m,
            14.30m,
            28.60m,
            42.90m,
            57.10m,
            71.40m,
            85.70m,
            100m
        };
        internal readonly DateTimeOffset[] Checkpoints = new DateTimeOffset[8];
        internal readonly TimeZoneInfo Zone;
        internal readonly int NextIndex;
        internal readonly decimal Used;

        private readonly bool accountSchedule;

        internal WeeklyPace(DateTimeOffset now, TimeZoneInfo zone, DateTimeOffset? accountReset = null)
        {
            Zone = zone;
            accountSchedule = accountReset.HasValue;
            if (accountSchedule)
            {
                var end = accountReset.Value.ToUniversalTime();
                if (end <= now)
                {
                    long week = TimeSpan.FromDays(7).Ticks;
                    end = now.ToUniversalTime().AddTicks(week - (now - end).Ticks % week);
                }
                for (int i = 0; i < Checkpoints.Length; i++)
                    Checkpoints[i] = TimeZoneInfo.ConvertTime(end.AddDays(i - 7), zone);
            }
            else
            {
                var local = TimeZoneInfo.ConvertTime(now, zone).DateTime;
                var saturday = local.Date.AddDays(-(((int)local.DayOfWeek + 1) % 7)).AddHours(19);
                if (saturday > local)
                    saturday = saturday.AddDays(-7);
                for (int i = 0; i < Checkpoints.Length; i++)
                {
                    var evening = DateTime.SpecifyKind(saturday.AddDays(i), DateTimeKind.Unspecified);
                    Checkpoints[i] = new DateTimeOffset(evening, zone.GetUtcOffset(evening));
                }
            }

            int next = 1;
            while (next < 7 && now >= Checkpoints[next])
                next++;
            NextIndex = next;
            var start = Checkpoints[next - 1];
            decimal elapsed = (decimal)(now - start).Ticks / (Checkpoints[next] - start).Ticks;
            Used = Math.Max(0m, TargetAt(next - 1) + (TargetAt(next) - TargetAt(next - 1)) * elapsed);
        }

        internal decimal TargetAt(int day) { return accountSchedule ? day * 100m / 7m : UsedAtCheckpoint[day]; }

        internal static string Percent(decimal value, string format)
        {
            return value.ToString(format, CultureInfo.CurrentCulture) + "%";
        }

        internal string Difference(decimal actualUsed)
        {
            decimal difference = Math.Round(actualUsed - Used, 1, MidpointRounding.AwayFromZero);
            if (difference == 0)
                return "On pace";
            return Math.Abs(difference).ToString("0.#", CultureInfo.CurrentCulture) + (difference < 0 ? " pts under pace" : " pts over pace");
        }

        internal string NextCaption()
        {
            return Checkpoints[NextIndex].ToString("ddd, MMM d", CultureInfo.CurrentCulture) + " at " + Checkpoints[NextIndex].ToString("t", CultureInfo.CurrentCulture) + " · " + Percent(TargetAt(NextIndex), "0.00") + " used";
        }
    }

    internal sealed class PaceTargets
    {
        internal readonly WeeklyPace All, Fable;
        internal readonly bool SaturdayGoal;

        internal PaceTargets(Reading reading, DateTimeOffset now, TimeZoneInfo zone, bool saturdayGoal)
        {
            SaturdayGoal = saturdayGoal;
            if (saturdayGoal)
                All = Fable = new WeeklyPace(now, zone);
            else if (reading != null)
            {
                All = FromAllowance(reading.All, now, zone);
                Fable = FromAllowance(reading.Fable, now, zone);
            }
        }

        private static WeeklyPace FromAllowance(Allowance quota, DateTimeOffset now, TimeZoneInfo zone)
        {
            return quota != null && quota.Reset.HasValue ? new WeeklyPace(now, zone, quota.Reset) : null;
        }
    }
}
