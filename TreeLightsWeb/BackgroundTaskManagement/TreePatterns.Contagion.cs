using Newtonsoft.Json.Linq;
using System.Numerics;
using TreeLightsWeb.Extensions;
using WLEDInterface;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    public partial class TreePatterns
    {
        public ValueTask Contagion(WledTreeClient client, CancellationToken cancellationToken) =>
            Contagion(new WledCanvas(this, client), cancellationToken);

        private async ValueTask Contagion(IClassicCanvas client, CancellationToken cancellationToken)
        {
            Console.WriteLine("Set all to black");
            client.SetAllLeds(Colours.Black);
            await client.ApplyUpdate(cancellationToken);

            // Compute the distance between all LEDs
            var distances = new Dictionary<int, Dictionary<int, float>>();
            for (var i = client.LedIndexStart; i < client.LedIndexEnd; i++)
            {
                distances[i] = new Dictionary<int, float>();
                for (var j = client.LedIndexStart; j < client.LedIndexEnd; j++)
                {
                    // We do it both ways round to sacrifice memory for speed
                    distances[i][j] = Vector3.Distance(client.LedCoordinates[i], client.LedCoordinates[j]);
                }
            }

            // Each spread is the next of the palette's colours (red then green, and so on, at Christmas)
            var round = 0;
            var litIndexes = new HashSet<int>();
            var unlitIndexes = new HashSet<int>(Enumerable.Range(client.LedIndexStart, client.LedIndexEnd - client.LedIndexStart));
            var rand = new Random();
            while (!cancellationToken.IsCancellationRequested)
            {
                // First choose a random LED to start the contagion
                var nextLedIndex = new Random().Next(client.LedIndexStart, client.LedIndexEnd);

                var colour = _settings.Palette[round].ToRGBValue();
                var speed = _settings.SpeedFor(nameof(Contagion));
                await client.FadeLight(nextLedIndex, ScaleDelay(100, speed), colour, cancellationToken);
                await client.ApplyUpdate(cancellationToken, delayAfterMS: ScaleDelay(50, speed));

                litIndexes.Add(nextLedIndex);
                unlitIndexes.Remove(nextLedIndex);

                while (!cancellationToken.IsCancellationRequested && unlitIndexes.Count != 0)
                {
                    if (cancellationToken.IsCancellationRequested) { break; }

                    // Find the closest unlit LED to the current lit LEDs (randomly choose from the top 5)
                    var closestUnlitLedIndex = unlitIndexes.OrderBy(unlitIndex => litIndexes.Min(litIndex => distances[litIndex][unlitIndex])).Take(5).RandomElement(rand);

                    speed = _settings.SpeedFor(nameof(Contagion));
                    await client.FadeLight(closestUnlitLedIndex, ScaleDelay(100, speed), colour, cancellationToken);
                    litIndexes.Add(closestUnlitLedIndex);
                    unlitIndexes.Remove(closestUnlitLedIndex);

                    await client.ApplyUpdate(cancellationToken, delayAfterMS: ScaleDelay(50, speed));
                }
                round++;
                // Swap the hashsets around
                (unlitIndexes, litIndexes) = (litIndexes, unlitIndexes);
            }
        }
    }
}