using TreeLightsWeb.BackgroundTaskManagement.Effects;
using WLEDInterface;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    // The New Year countdown (started by NewYearShow, on New Year's Eve or as a rehearsal)
    public partial class TreePatterns
    {
        /// <summary>
        /// The New Year countdown and fireworks (see <see cref="NewYearEffect"/>), until the fireworks finish. Returns true
        /// if it finished, false if it was stopped first.
        /// </summary>
        /// <param name="secondsToMidnight">How long until midnight, in seconds (negative once it's past), asked every frame.</param>
        public async ValueTask<bool> NewYear(WledTreeClient client, CancellationToken cancellationToken, Func<double> secondsToMidnight,
                                             double fireworksSeconds)
        {
            NewYearEffect? effect = null;
            await RunEffect(client, cancellationToken,
                tree => effect = new NewYearEffect(tree, _settings.Orientation, _settings.ColoursFor(FireworksColours), secondsToMidnight, fireworksSeconds),
                stopWhenFinished: true);
            return effect?.IsFinished == true && !cancellationToken.IsCancellationRequested;
        }
    }
}
