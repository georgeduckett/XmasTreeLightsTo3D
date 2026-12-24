using Microsoft.AspNetCore.Mvc;
using TreeLightsWeb.BackgroundTaskManagement;
using TreeLightsWeb.BackgroundTaskManagement.Songs;

namespace TreeLightsWeb.Controllers
{
    /// <summary>What the Song Light Show page uses: its songs (to list, tune and add to), and where its video is.</summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public class SongsController(SongLibrary library, SongClock clock, NowPlaying nowPlaying, TreePatterns treePatterns) : Controller
    {
        /// <summary>The songs, the looks they can show, and how far ahead of the video the lights run.</summary>
        [HttpGet]
        public IActionResult List() => Json(new
        {
            Songs = library.All,
            Looks = SongLooks.All.Select(l => new { l.Name, l.Label, l.Description }),
            Moments = SongMoments.All.Select(m => new { m.Name, m.Label, m.Description, m.Seconds }),
            library.LightsLeadMs,
        });

        public sealed record PositionRequest(string SongId, double Seconds, bool Playing, bool Ended, bool Start = false);

        /// <summary>
        /// Where the page's video is (sent every half second or so, and whenever it's played, paused, moved or ends). With
        /// Start (sent when the video starts playing), the Song Light Show is started if it isn't already playing on the tree.
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> Position([FromBody] PositionRequest request)
        {
            if (library.Find(request.SongId) == null) return NotFound($"There's no song {request.SongId}.");
            clock.Update(request.SongId, request.Seconds, request.Playing, request.Ended);
            if (request.Playing && request.Start && nowPlaying.State.Name != nameof(TreePatterns.SongShow))
            {
                var animation = TreePatterns.FindAnimation(nameof(TreePatterns.SongShow))!;
                await nowPlaying.Play(animation.Name, animation.Label, treePatterns.SongShow);
            }
            return Json(new { Showing = nowPlaying.State.Name == nameof(TreePatterns.SongShow) });
        }

        /// <summary>Saves a song: one that's been tuned or changed, or a new one (with no Id).</summary>
        [HttpPost]
        public IActionResult Save([FromBody] Song song)
        {
            try
            {
                return Json(library.Save(song));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(ex.Message);
            }
        }

        /// <summary>Deletes a song added on the page, or puts one that came with the app back as it was.</summary>
        [HttpPost]
        public IActionResult Delete(string id)
        {
            library.Delete(id);
            return Json(library.Find(id));
        }

        /// <summary>Sets how many milliseconds ahead of the video the lights run.</summary>
        [HttpPost]
        public IActionResult LightsLead(int milliseconds)
        {
            library.SetLightsLead(milliseconds);
            return Json(new { library.LightsLeadMs });
        }
    }
}
