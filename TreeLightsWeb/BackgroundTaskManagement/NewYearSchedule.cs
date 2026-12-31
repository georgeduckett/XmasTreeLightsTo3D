using System.Globalization;
using TreeLightsWeb.Settings;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    /// <summary>
    /// When the New Year countdown runs, worked out from the settings: the coming midnight that starts a new year (or the
    /// one just gone, while its fireworks are still going) in the settings' time zone, moved by the offset; when it starts
    /// (the start time on New Year's Eve); and when the fireworks end.
    /// </summary>
    /// <param name="Year">The year that midnight starts.</param>
    /// <param name="TimeZoneFound">False if the settings' time zone isn't known here (UTC is used instead).</param>
    public sealed record NewYearSchedule(bool Enabled, int Year, string TimeZoneId, bool TimeZoneFound, DateTimeOffset StartUtc,
                                         DateTimeOffset MidnightUtc, DateTimeOffset EndUtc)
    {
        public static bool TryParseStartTime(string? text, out TimeOnly time) =>
            TimeOnly.TryParseExact(text?.Trim() ?? "", ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out time);

        public static (TimeZoneInfo Zone, bool Found) FindTimeZone(string id)
        {
            try
            {
                return (TimeZoneInfo.FindSystemTimeZoneById(id), true);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                return (TimeZoneInfo.Utc, false);
            }
        }

        public static NewYearSchedule For(TreeSettings settings, DateTimeOffset nowUtc)
        {
            var (zone, found) = FindTimeZone(settings.NewYearTimeZone);
            var offset = TimeSpan.FromSeconds(settings.NewYearOffsetSeconds);
            var fireworks = TimeSpan.FromMinutes(settings.NewYearFireworksMinutes);
            if (!TryParseStartTime(settings.NewYearStartTime, out var start)) start = new TimeOnly(23, 50);

            NewYearSchedule ForYear(int year)
            {
                var midnight = TimeZoneInfo.ConvertTimeToUtc(new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified), zone);
                var startLocal = new DateTime(year - 1, 12, 31, start.Hour, start.Minute, start.Second, DateTimeKind.Unspecified);
                var startUtc = TimeZoneInfo.ConvertTimeToUtc(startLocal, zone);
                var midnightUtc = new DateTimeOffset(midnight, TimeSpan.Zero) + offset;
                return new NewYearSchedule(settings.NewYearEnabled, year, zone.Id, found, new DateTimeOffset(startUtc, TimeSpan.Zero) + offset,
                                           midnightUtc, midnightUtc + fireworks);
            }

            // This year's midnight if its fireworks haven't finished yet (it's New Year's Day), otherwise next year's
            var local = TimeZoneInfo.ConvertTime(nowUtc, zone);
            var schedule = ForYear(local.Year);
            return nowUtc < schedule.EndUtc ? schedule : ForYear(local.Year + 1);
        }

        /// <summary>Whether the countdown should be running now (from its start until the fireworks end).</summary>
        public bool IsDue(DateTimeOffset nowUtc) => nowUtc >= StartUtc && nowUtc < EndUtc;
    }
}
