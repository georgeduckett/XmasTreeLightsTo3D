using TreeLightsWeb.BackgroundTaskManagement.Effects;
using WLEDInterface;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    public partial class TreePatterns
    {
        /// <summary>
        /// The Song Light Show: plays along to the video on the Song Light Show page (see <see cref="SongShowEffect"/>).
        /// It always runs at 1×, so it keeps in time with the video.
        /// </summary>
        public ValueTask SongShow(WledTreeClient client, CancellationToken cancellationToken) =>
            RunEffect(client, cancellationToken, tree => new SongShowEffect(tree, _songs, _songClock, _settings.Orientation));
    }
}
