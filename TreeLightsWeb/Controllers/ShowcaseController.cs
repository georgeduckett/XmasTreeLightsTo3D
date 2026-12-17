using Microsoft.AspNetCore.Mvc;
using TreeLightsWeb.BackgroundTaskManagement;

namespace TreeLightsWeb.Controllers
{
    [Route("api/[controller]")]
    public class ShowcaseController : Controller
    {
        private readonly NowPlaying _nowPlaying;
        public ShowcaseController(NowPlaying nowPlaying) => _nowPlaying = nowPlaying;

        [HttpGet("pause")]
        public IActionResult Pause()
        {
            _nowPlaying.Pause();
            return Json(_nowPlaying.State);
        }

        [HttpGet("unpause")]
        public IActionResult Unpause()
        {
            _nowPlaying.Unpause();
            return Json(_nowPlaying.State);
        }

        [HttpGet("next")]
        public IActionResult Next()
        {
            _nowPlaying.Next();
            return Json(_nowPlaying.State);
        }

        [HttpGet("previous")]
        public IActionResult Previous()
        {
            _nowPlaying.Previous();
            return Json(_nowPlaying.State);
        }
    }
}