using System.Diagnostics;
using System.Numerics;
using WLEDInterface;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    public partial class TreePatterns
    {
        public ValueTask Balls(WledTreeClient client, CancellationToken cancellationToken) =>
            Balls(new WledCanvas(this, client), cancellationToken);

        private async ValueTask Balls(IClassicCanvas client, CancellationToken cancellationToken)
        {
            client.SetAllLeds(Colours.Black);
            await client.ApplyUpdate(cancellationToken);

            var start = client.LedIndexStart;
            var count = client.LedIndexEnd - start;
            if (count <= 0) return;

            const float ballSize = 0.65f;
            const float ballSizeSq = ballSize * ballSize;
            const float minBallX = -1f, maxBallX = 1f;
            const float minBallY = -1f, maxBallY = 1f;
            const float minBallZ = 0f;
            const float fadeInSeconds = 0.25f;
            const float fadeOutSeconds = 0.35f;

            var coords = client.LedCoordinates;
            var maxBallZ = coords.Max(c => c.Z);

            var rand = new Random();
            var ballCoords = Enumerable.Range(0, 3).Select(_ => new Vector3(
                rand.NextSingle() * (maxBallX - minBallX) + minBallX,
                rand.NextSingle() * (maxBallY - minBallY) + minBallY,
                rand.NextSingle() * (maxBallZ - minBallZ) + minBallZ)).ToArray();

            var colours = _settings.ColoursFor(BallsColours);
            const float ballBaseSpeed = 0.15f; // tree units per second
            var ballSpeed = Enumerable.Range(0, 3).Select(i => new Vector3(
                i == 0 ? -ballBaseSpeed : ballBaseSpeed,
                i == 1 ? -ballBaseSpeed : ballBaseSpeed,
                i == 2 ? -ballBaseSpeed : ballBaseSpeed)).ToArray();

            var currentR = new float[count];
            var currentG = new float[count];
            var currentB = new float[count];

            var clock = Stopwatch.StartNew();
            var previous = 0.0;

            while (!cancellationToken.IsCancellationRequested)
            {
                var now = clock.Elapsed.TotalSeconds;
                var dt = (float)Math.Clamp(now - previous, 0, 0.1) * _settings.SpeedFor(nameof(Balls));
                previous = now;

                // The palette's first three colours, or its own colours (they add together where the balls overlap)
                var ballColour = BallsColours.Roles.Select(role => colours[role.Name].ToRGBValue()).ToArray();

                for (var ballIndex = 0; ballIndex < ballCoords.Length; ballIndex++)
                {
                    ballCoords[ballIndex] += ballSpeed[ballIndex] * dt;
                    // We reduce the max X & Y by how far up the tree we are so we bounce off the cone surrounding the tree
                    var coneInset = ballCoords[ballIndex].Z / maxBallZ;
                    var xMax = maxBallX - coneInset;
                    var xMin = minBallX + coneInset;
                    var yMax = maxBallY - coneInset;
                    var yMin = minBallY + coneInset;

                    if (ballCoords[ballIndex].X > xMax)
                    {
                        ballCoords[ballIndex].X = xMax;
                        ballSpeed[ballIndex].X = -Math.Abs(ballSpeed[ballIndex].X);
                    }
                    else if (ballCoords[ballIndex].X < xMin)
                    {
                        ballCoords[ballIndex].X = xMin;
                        ballSpeed[ballIndex].X = Math.Abs(ballSpeed[ballIndex].X);
                    }

                    if (ballCoords[ballIndex].Y > yMax)
                    {
                        ballCoords[ballIndex].Y = yMax;
                        ballSpeed[ballIndex].Y = -Math.Abs(ballSpeed[ballIndex].Y);
                    }
                    else if (ballCoords[ballIndex].Y < yMin)
                    {
                        ballCoords[ballIndex].Y = yMin;
                        ballSpeed[ballIndex].Y = Math.Abs(ballSpeed[ballIndex].Y);
                    }

                    if (ballCoords[ballIndex].Z > maxBallZ)
                    {
                        ballCoords[ballIndex].Z = maxBallZ;
                        ballSpeed[ballIndex].Z = -Math.Abs(ballSpeed[ballIndex].Z);
                    }
                    else if (ballCoords[ballIndex].Z < minBallZ)
                    {
                        ballCoords[ballIndex].Z = minBallZ;
                        ballSpeed[ballIndex].Z = Math.Abs(ballSpeed[ballIndex].Z);
                    }
                }

                var alphaIn = 1f - MathF.Exp(-dt / fadeInSeconds);
                var alphaOut = 1f - MathF.Exp(-dt / fadeOutSeconds);
                for (var i = 0; i < count; i++)
                {
                    var c = coords[start + i];
                    float targetR = 0, targetG = 0, targetB = 0;
                    for (var b = 0; b < ballCoords.Length; b++)
                    {
                        var d2 = Vector3.DistanceSquared(c, ballCoords[b]);
                        if (d2 >= ballSizeSq) continue;
                        var k = 1f - MathF.Sqrt(d2) / ballSize;
                        targetR += ballColour[b].Red * k;
                        targetG += ballColour[b].Green * k;
                        targetB += ballColour[b].Blue * k;
                    }
                    targetR = MathF.Min(255f, targetR);
                    targetG = MathF.Min(255f, targetG);
                    targetB = MathF.Min(255f, targetB);

                    currentR[i] += (targetR - currentR[i]) * (targetR > currentR[i] ? alphaIn : alphaOut);
                    currentG[i] += (targetG - currentG[i]) * (targetG > currentG[i] ? alphaIn : alphaOut);
                    currentB[i] += (targetB - currentB[i]) * (targetB > currentB[i] ? alphaIn : alphaOut);

                    client.SetLedColour(start + i, new RGBValue(
                        (byte)Math.Clamp(MathF.Round(currentR[i]), 0, 255),
                        (byte)Math.Clamp(MathF.Round(currentG[i]), 0, 255),
                        (byte)Math.Clamp(MathF.Round(currentB[i]), 0, 255)));
                }

                await client.ApplyUpdate(cancellationToken, delayAfterMS: 20);
            }
        }
    }
}
