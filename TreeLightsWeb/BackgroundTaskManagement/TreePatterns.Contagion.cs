using System.Diagnostics;
using System.Numerics;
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

            var start = client.LedIndexStart;
            var count = client.LedIndexEnd - start;
            if (count <= 0) return;

            // Precompute squared distances between all LEDs in a flat array for fast O(U) updates
            var coords = client.LedCoordinates;
            var distSq = new float[count * count];
            for (var i = 0; i < count; i++)
            {
                var ci = coords[start + i];
                var row = i * count;
                for (var j = i + 1; j < count; j++)
                {
                    var d2 = Vector3.DistanceSquared(ci, coords[start + j]);
                    distSq[row + j] = d2;
                    distSq[j * count + i] = d2;
                }
            }

            const float stepSeconds = 0.04f; // interval between infecting consecutive LEDs
            const float fadeSeconds = 0.35f; // smooth fade duration per LED

            var current = new RGBValue[count];
            var from = new RGBValue[count];
            var target = new RGBValue[count];
            var progress = new float[count];
            var isFading = new bool[count];
            var activeFades = new List<int>();
            var minDistSq = new float[count];
            var unlit = new List<int>(count);
            var rand = new Random();
            var round = 0;

            void ResetRound()
            {
                unlit.Clear();
                for (var i = 0; i < count; i++)
                {
                    unlit.Add(i);
                    minDistSq[i] = float.MaxValue;
                }
            }

            void Infect(int unlitPos, RGBValue colour)
            {
                var idx = unlit[unlitPos];
                unlit[unlitPos] = unlit[^1];
                unlit.RemoveAt(unlit.Count - 1);

                var row = idx * count;
                for (var u = 0; u < unlit.Count; u++)
                {
                    var other = unlit[u];
                    var d = distSq[row + other];
                    if (d < minDistSq[other]) minDistSq[other] = d;
                }

                from[idx] = current[idx];
                target[idx] = colour;
                progress[idx] = 0f;
                if (!isFading[idx])
                {
                    isFading[idx] = true;
                    activeFades.Add(idx);
                }
            }

            ResetRound();
            var spreadTimer = stepSeconds; // infect the first LED straight away
            var clock = Stopwatch.StartNew();
            var previous = 0.0;

            while (!cancellationToken.IsCancellationRequested)
            {
                var now = clock.Elapsed.TotalSeconds;
                var dt = (float)Math.Clamp(now - previous, 0, 0.1) * _settings.SpeedFor(nameof(Contagion));
                previous = now;

                // Each spread is the next of the palette's colours (red then green, and so on, at Christmas)
                var colour = _settings.Palette[round].ToRGBValue();
                spreadTimer += dt;
                while (unlit.Count > 0 && spreadTimer >= stepSeconds)
                {
                    spreadTimer -= stepSeconds;
                    var pos = unlit.Count == count ? rand.Next(unlit.Count) : PickClosestUnlit(unlit, minDistSq, rand);
                    Infect(pos, colour);
                }

                for (var k = activeFades.Count - 1; k >= 0; k--)
                {
                    var idx = activeFades[k];
                    progress[idx] = MathF.Min(1f, progress[idx] + dt / fadeSeconds);
                    var p = progress[idx];
                    var s = p * p * (3f - 2f * p);
                    var c = (RGBValue)(((target[idx] - from[idx]) * s) + from[idx]);
                    current[idx] = c;
                    client.SetLedColour(start + idx, c);
                    if (p >= 1f)
                    {
                        isFading[idx] = false;
                        activeFades.RemoveAt(k);
                    }
                }

                if (unlit.Count == 0 && activeFades.Count == 0)
                {
                    round++;
                    ResetRound();
                    spreadTimer = stepSeconds;
                }

                await client.ApplyUpdate(cancellationToken, delayAfterMS: 20);
            }
        }

        private static int PickClosestUnlit(List<int> unlit, float[] minDistSq, Random rand)
        {
            // Choose randomly among the 5 closest unlit LEDs for an organic spread
            Span<int> bestPos = stackalloc int[5];
            Span<float> bestDist = stackalloc float[5];
            var bestCount = 0;
            for (var u = 0; u < unlit.Count; u++)
            {
                var d = minDistSq[unlit[u]];
                if (bestCount < 5 || d < bestDist[bestCount - 1])
                {
                    var insertAt = bestCount < 5 ? bestCount++ : 4;
                    while (insertAt > 0 && d < bestDist[insertAt - 1])
                    {
                        bestDist[insertAt] = bestDist[insertAt - 1];
                        bestPos[insertAt] = bestPos[insertAt - 1];
                        insertAt--;
                    }
                    bestDist[insertAt] = d;
                    bestPos[insertAt] = u;
                }
            }
            return bestPos[rand.Next(bestCount)];
        }
    }
}