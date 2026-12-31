using Microsoft.AspNetCore.Mvc;
using TreeLightsWeb.BackgroundTaskManagement;
using TreeLightsWeb.Settings;

namespace TreeLightsWeb.Controllers
{
    /// <summary>
    /// The New Year countdown's settings (on the Configuration page): whether it starts by itself, when, how long the
    /// fireworks last, the time zone and an offset; when it'll run; the server's clock (so the page can check it); and
    /// rehearsals with a pretend midnight (/NewYear/Rehearse?seconds=75 works from a browser too).
    /// </summary>
    public class NewYearController(TreeSettingsService settings, NewYearShow show) : Controller
    {
        public sealed record SettingsRequest(bool Enabled, string StartTime, int FireworksMinutes, string TimeZone, double OffsetSeconds);

        [HttpGet]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Status() => Json(Describe());

        [HttpPost]
        public IActionResult Save([FromBody] SettingsRequest request)
        {
            if (!NewYearSchedule.TryParseStartTime(request.StartTime, out var start))
            {
                return BadRequest("The start time needs to be like 23:50.");
            }
            if (!NewYearSchedule.FindTimeZone(request.TimeZone?.Trim() ?? "").Found)
            {
                return BadRequest($"The time zone {request.TimeZone} isn't known on the server (try Europe/London).");
            }
            settings.Update(s =>
            {
                s.NewYearEnabled = request.Enabled;
                s.NewYearStartTime = start.ToString("HH:mm");
                s.NewYearFireworksMinutes = request.FireworksMinutes;
                s.NewYearTimeZone = request.TimeZone!.Trim();
                s.NewYearOffsetSeconds = request.OffsetSeconds;
            });
            return Json(Describe());
        }

        /// <summary>Plays the countdown with a pretend midnight <paramref name="seconds"/> from now, and a minute of fireworks.</summary>
        [AcceptVerbs("GET", "POST")]
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public async Task<IActionResult> Rehearse(double seconds = 75)
        {
            return Json(await show.Rehearse(Math.Clamp(seconds, 1, 3600)));
        }

        private object Describe()
        {
            var current = settings.Current;
            var schedule = show.Schedule;
            var zone = NewYearSchedule.FindTimeZone(schedule.TimeZoneId).Zone;
            string Local(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, zone).ToString("ddd d MMM yyyy HH:mm:ss");
            return new
            {
                enabled = current.NewYearEnabled,
                startTime = current.NewYearStartTime,
                fireworksMinutes = current.NewYearFireworksMinutes,
                timeZone = current.NewYearTimeZone,
                timeZoneFound = schedule.TimeZoneFound,
                offsetSeconds = current.NewYearOffsetSeconds,
                serverUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                serverLocal = Local(DateTimeOffset.UtcNow),
                year = schedule.Year,
                startsLocal = Local(schedule.StartUtc),
                midnightLocal = Local(schedule.MidnightUtc),
                endsLocal = Local(schedule.EndUtc),
                startsUtcMs = schedule.StartUtc.ToUnixTimeMilliseconds(),
                midnightUtcMs = schedule.MidnightUtc.ToUnixTimeMilliseconds(),
                endsUtcMs = schedule.EndUtc.ToUnixTimeMilliseconds(),
                rehearsalFireworksSeconds = NewYearShow.RehearsalFireworksSeconds,
            };
        }
    }
}
