using TreeLightsWeb.BackgroundTaskManagement.Songs;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The Song Light Show: plays along to the video on the Song Light Show page, in time with it. Where the video is comes
    /// from <see cref="SongClock"/>; from that and the song's beat it works out the beat and bar, and the look to show (see
    /// <see cref="SongLooks"/>), and draws that in the song's colours, moving on the beat. Looks cross-fade into each other.
    /// When the video's paused the lights hold and dim; when it ends there's a finale; with no video playing it glows softly.
    /// </summary>
    public sealed class SongShowEffect(TreeGeometry tree, SongLibrary library, SongClock clock, TreeOrientation orientation) : ITreeEffect
    {
        private const float CrossFadeSeconds = 0.35f;
        private static readonly Rgb[] WaitingColours = [new(1, 0.1f, 0.1f), new(1, 0.7f, 0.15f), new(0.1f, 0.8f, 0.25f)];

        private readonly FrontView _front = new(tree, orientation);
        private readonly ColourBuffer _from = new(tree.Count), _to = new(tree.Count);
        private readonly Random _random = new();
        // Sparkles: each LED's brightness and colour (as an index into the song's colours)
        private readonly float[] _sparkle = new float[tree.Count];
        private readonly int[] _sparkleColour = new int[tree.Count];
        private readonly List<Burst> _bursts = [];

        private Song? _song;
        private int _songVersion = -1;
        private Rgb[] _colours = WaitingColours;
        private double _time;
        private bool _timeSet;
        private float _level;
        private string _look = SongLooks.Glow;
        private string? _previousLook;
        private float _lookChanged = -10;
        private long _lastBeat = long.MinValue, _lastBar = long.MinValue;
        private float? _endedAt;

        private readonly record struct Burst(float U, float Z, float Start, int Colour, float Size);

        /// <summary>Where the song is, as the looks see it.</summary>
        private readonly record struct Moment(double Time, double Beat, long BeatIndex, float BeatPhase, long Bar, float BarPhase, int BeatsPerBar)
        {
            /// <summary>1 right on the beat, dying away before the next.</summary>
            public float Hit => BeatPhase < 0.04f ? 1 : MathF.Exp(-(BeatPhase - 0.04f) * 4.5f);
        }

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var position = clock.Read();
            var song = SongFor(position);
            Moment moment;
            string look;
            float target;
            if (song == null || !position.IsLive)
            {
                // Waiting for a song: a soft glow in Christmas colours
                _endedAt = null;
                _timeSet = false;
                moment = MomentAt(t, 0, 90, 4);
                look = SongLooks.Glow;
                target = 0.7f;
            }
            else
            {
                var at = position.Seconds + library.LightsLeadMs / 1000.0;
                // Follow the video's clock, smoothly unless it's jumped (it's been moved, or it stalled to buffer)
                if (!_timeSet || !position.Playing || Math.Abs(at - _time) > 0.3)
                {
                    _time = at;
                    _timeSet = true;
                }
                else
                {
                    _time += dt + (at - _time) * Math.Min(1, dt * 4);
                }
                moment = MomentAt(_time, song.FirstBeat, song.Bpm, song.BeatsPerBar);
                look = LookAt(song, moment);
                target = position.Playing ? 1 : 0.35f;
                if (position.Ended)
                {
                    _endedAt ??= t;
                    // The finale, for a few seconds, and then back to glowing
                    look = t - _endedAt < 4 ? SongLooks.Finale : SongLooks.Glow;
                    if (look == SongLooks.Finale)
                    {
                        // (The beat carries on past the end of the video)
                        moment = MomentAt(_time + (t - _endedAt.Value), song.FirstBeat, song.Bpm, song.BeatsPerBar);
                    }
                    target = t - _endedAt < 4 ? 1 : 0.7f;
                }
                else
                {
                    _endedAt = null;
                }
            }
            _level += (target - _level) * (1 - MathF.Exp(-dt * 3));

            if (look != _look)
            {
                (_previousLook, _look, _lookChanged) = (_look, look, t);
            }

            var newBeat = moment.BeatIndex != _lastBeat;
            var newBar = moment.Bar != _lastBar;
            _lastBeat = moment.BeatIndex;
            _lastBar = moment.Bar;
            Happen(moment, newBeat, newBar, t, dt);

            var fade = Clamp01((t - _lookChanged) / CrossFadeSeconds);
            Draw(_look, moment, t, _to);
            if (fade < 1 && _previousLook != null)
            {
                Draw(_previousLook, moment, t, _from);
                var k = SmoothStep(0, 1, fade);
                for (var i = 0; i < tree.Count; i++)
                {
                    frame.Set(i, Rgb.Lerp(_from[i], _to[i], k) * _level);
                }
            }
            else
            {
                for (var i = 0; i < tree.Count; i++) frame.Set(i, _to[i] * _level);
            }
        }

        private Song? SongFor(SongPosition position)
        {
            if (position.SongId == null) return null;
            if (_song?.Id != position.SongId || _songVersion != library.Version)
            {
                _songVersion = library.Version;
                _song = library.Find(position.SongId);
                _colours = _song?.Colours.Select(c => PaletteSampler.TryParseHex(c, out var rgb) ? rgb : Rgb.White).ToArray() is { Length: > 0 } colours
                    ? colours : WaitingColours;
                _timeSet = false;
            }
            return _song;
        }

        private static Moment MomentAt(double time, double firstBeat, double bpm, int beatsPerBar)
        {
            var beat = (time - firstBeat) * bpm / 60;
            var beatIndex = (long)Math.Floor(beat);
            var bars = beat / beatsPerBar;
            var bar = (long)Math.Floor(bars);
            return new Moment(time, beat, beatIndex, (float)(beat - beatIndex), bar, (float)(bars - bar), beatsPerBar);
        }

        /// <summary>The look for this point in the song.</summary>
        private static string LookAt(Song song, Moment moment)
        {
            var look = SongLibrary.AutoLook;
            if (song.Sections.Count > 0)
            {
                look = SongLooks.Glow;
                foreach (var section in song.Sections)
                {
                    if (section.Start <= moment.Time) look = section.Look; else break;
                }
            }
            if (look != SongLibrary.AutoLook) return look;
            // Before the beat starts (the intro), glow; then take turns, a look a phrase
            if (moment.Beat < 0 || song.Looks.Count == 0) return SongLooks.Glow;
            var phrase = moment.Bar / Math.Max(1, song.BarsPerLook);
            return song.Looks[(int)(phrase % song.Looks.Count)];
        }

        private Rgb Colour(long index) => _colours[(int)(((index % _colours.Length) + _colours.Length) % _colours.Length)];

        /// <summary>Along the song's colours, blending from each to the next (1 is the next colour).</summary>
        private Rgb ColourAlong(float position)
        {
            var floor = MathF.Floor(position);
            return Rgb.Lerp(Colour((long)floor), Colour((long)floor + 1), SmoothStep(0, 1, position - floor));
        }

        /// <summary>Starts sparkles and fireworks on the beat (for the looks that have them) and moves them on.</summary>
        private void Happen(Moment m, bool newBeat, bool newBar, float t, float dt)
        {
            var sparkly = _look is SongLooks.Sparkle or SongLooks.Finale;
            if (newBeat && sparkly && m.Beat >= 0)
            {
                var chance = _look == SongLooks.Finale ? 0.05f : 0.09f;
                for (var i = 0; i < tree.Count; i++)
                {
                    if (_random.NextSingle() < chance)
                    {
                        _sparkle[i] = 1;
                        _sparkleColour[i] = _random.Next(_colours.Length);
                    }
                }
            }
            var fade = MathF.Exp(-dt * 4);
            for (var i = 0; i < tree.Count; i++) _sparkle[i] *= fade;

            if (newBeat && _look == SongLooks.Fireworks && m.Beat >= 0)
            {
                // A big burst on the first beat of the bar, little pops on the rest, on the front of the tree
                var big = newBar;
                var z = (0.3f + 0.6f * _random.NextSingle()) * tree.ZMax;
                var width = tree.ConeRadius(z) * 0.7f;
                _bursts.Add(new Burst((_random.NextSingle() * 2 - 1) * width, z, t, _random.Next(_colours.Length), big ? 1 : 0.45f));
            }
            _bursts.RemoveAll(b => t - b.Start > 1.4f);
        }

        private void Draw(string look, Moment m, float t, ColourBuffer frame)
        {
            switch (look)
            {
                case SongLooks.Pulse: Pulse(m, frame); break;
                case SongLooks.Rise: Rise(m, frame, 1); break;
                case SongLooks.Spin: Spin(m, frame); break;
                case SongLooks.Bounce: Bounce(m, frame); break;
                case SongLooks.Spiral: Spiral(m, frame, 1); break;
                case SongLooks.Sparkle: Sparkle(m, frame); break;
                case SongLooks.Fill: Fill(m, frame); break;
                case SongLooks.Fireworks: Fireworks(m, t, frame); break;
                case SongLooks.TakeTurns: TakeTurns(m, frame); break;
                case SongLooks.Finale: Finale(m, frame); break;
                case SongLooks.Off: frame.Clear(); break;
                default: Glow(m, t, frame); break;
            }
        }

        private void Glow(Moment m, float t, ColourBuffer frame)
        {
            // Breathes once a bar once the beat's going (before it, slowly)
            var breath = m.Beat >= 0 ? 0.5f - 0.5f * MathF.Cos(m.BarPhase * Tau) : 0.5f - 0.5f * MathF.Cos(t * 0.8f);
            var drift = m.Beat >= 0 ? (float)(m.Beat / (m.BeatsPerBar * 4.0)) : t * 0.08f;
            for (var i = 0; i < tree.Count; i++)
            {
                var colour = ColourAlong(drift + tree.Height[i] * 0.8f + tree.Theta[i] / Tau);
                var shimmer = 0.85f + 0.15f * Noise(tree.X[i] * 3, tree.Y[i] * 3, tree.Z[i] * 3 + t * 0.4f);
                frame.Set(i, colour * ((0.22f + 0.2f * breath) * shimmer));
            }
        }

        private void Pulse(Moment m, ColourBuffer frame)
        {
            // A ring swelling out over the tree from its middle on each beat (the LEDs are on its surface, so it shows as a
            // band moving up and down from halfway), in the bar's colour
            var colour = Colour(m.Bar);
            var front = m.BeatPhase * 0.9f;
            for (var i = 0; i < tree.Count; i++)
            {
                var d = MathF.Abs(tree.Height[i] - 0.45f) - front;
                var shell = MathF.Exp(-d * d / 0.008f) * (1 - m.BeatPhase);
                frame.Set(i, colour * (0.18f + 0.22f * m.Hit) + Rgb.Lerp(colour, Rgb.White, 0.25f) * (0.6f * shell));
            }
        }

        private void Rise(Moment m, ColourBuffer frame, float strength)
        {
            // A ring rising up the tree from each of the last few beats
            var baseColour = Colour(m.BeatIndex) * 0.07f;
            for (var i = 0; i < tree.Count; i++) frame.Set(i, baseColour * strength);
            for (var k = 0; k < 3; k++)
            {
                var age = m.BeatPhase + k;
                var height = age * 0.75f - 0.05f;
                var fadeOut = 1 - age / 2.2f;
                if (fadeOut <= 0) continue;
                var colour = Colour(m.BeatIndex - k);
                for (var i = 0; i < tree.Count; i++)
                {
                    var d = tree.Height[i] - height;
                    var a = MathF.Exp(-d * d / 0.005f) * fadeOut * strength;
                    if (a > 0.01f) frame.Add(i, colour, a);
                }
            }
        }

        private void Spin(Moment m, ColourBuffer frame)
        {
            // Slices of colour round the trunk, turning half a slice on each beat (quickly, then holding)
            var slices = Math.Max(3, _colours.Length);
            var sliceAngle = Tau / slices;
            var step = m.BeatIndex + SmoothStep(0, 0.3f, m.BeatPhase);
            var turn = step * sliceAngle * 0.5f;
            var brightness = 0.5f + 0.3f * m.Hit;
            for (var i = 0; i < tree.Count; i++)
            {
                var a = WrapAngle(tree.Theta[i] + turn + tree.Height[i] * 0.6f) / sliceAngle;
                var slice = (int)MathF.Floor(a);
                var edge = a - slice;
                // Soft edges between slices
                var colour = Rgb.Lerp(Colour(slice), Colour(slice + 1), SmoothStep(0.85f, 1, edge));
                frame.Set(i, colour * brightness);
            }
        }

        private void Bounce(Moment m, ColourBuffer frame)
        {
            // A band that jumps up on the beat and falls back like a ball, over a dim glow of the colour before
            var height = 0.04f + 0.82f * MathF.Sin(MathF.PI * MathF.Sqrt(m.BeatPhase));
            var colour = Colour(m.BeatIndex);
            var under = Colour(m.BeatIndex - 1) * 0.12f;
            for (var i = 0; i < tree.Count; i++)
            {
                var d = tree.Height[i] - height;
                var band = MathF.Exp(-d * d / 0.006f);
                var below = tree.Height[i] < height ? 0.18f : 0;
                frame.Set(i, under + colour * (0.85f * band + below));
            }
        }

        private void Spiral(Moment m, ColourBuffer frame, float speed)
        {
            // Stripes twisting round the tree; they change direction every bar
            var direction = (m.Bar & 1) == 0 ? 1 : -1;
            var twist = (float)(m.Beat * 0.25 * speed);
            var brightness = 0.5f + 0.25f * m.Hit;
            var stripes = Math.Max(2, _colours.Length);
            for (var i = 0; i < tree.Count; i++)
            {
                var along = tree.Theta[i] / Tau * stripes + direction * (tree.Height[i] * 3 - twist * stripes);
                var stripe = MathF.Floor(along);
                var edge = along - stripe;
                var colour = Colour((long)stripe) * SmoothStep(0, 0.12f, edge) * (1 - SmoothStep(0.88f, 1, edge));
                frame.Set(i, colour * brightness);
            }
        }

        private void Sparkle(Moment m, ColourBuffer frame)
        {
            var glow = Colour(m.Bar) * (0.1f + 0.06f * m.Hit);
            for (var i = 0; i < tree.Count; i++)
            {
                frame.Set(i, glow);
                if (_sparkle[i] > 0.01f) frame.Add(i, Rgb.Lerp(Colour(_sparkleColour[i]), Rgb.White, 0.3f), _sparkle[i]);
            }
        }

        private void Fill(Moment m, ColourBuffer frame)
        {
            // Filling from the bottom over the bar in a new colour, over the last bar's colour
            var level = SmoothStep(0, 1, m.BarPhase) * 1.04f;
            Rgb colour = Colour(m.Bar), under = Colour(m.Bar - 1) * 0.12f;
            var brightness = 0.55f + 0.2f * m.Hit;
            for (var i = 0; i < tree.Count; i++)
            {
                var d = level - tree.Height[i];
                var lit = SmoothStep(-0.02f, 0.02f, d);
                var rim = MathF.Exp(-d * d / 0.002f) * 0.4f;
                frame.Set(i, Rgb.Lerp(under, colour * brightness, lit) + Rgb.Lerp(colour, Rgb.White, 0.5f) * rim);
            }
        }

        private void Fireworks(Moment m, float t, ColourBuffer frame)
        {
            var glow = Colour(m.Bar) * 0.04f;
            for (var i = 0; i < tree.Count; i++) frame.Set(i, glow);
            foreach (var burst in _bursts)
            {
                var age = t - burst.Start;
                if (age < 0) continue;
                var radius = (0.05f + 0.95f * MathF.Sqrt(age)) * tree.ZMax * 0.3f * burst.Size;
                var thickness = 0.08f * tree.ZMax * MathF.Sqrt(burst.Size);
                var fade = (1 - age / 1.4f) * (1 - age / 1.4f) * 1.3f;
                var colour = Rgb.Lerp(Colour(burst.Colour), Rgb.White, MathF.Max(0, 0.5f - age));
                for (var i = 0; i < tree.Count; i++)
                {
                    if (_front.Weight[i] < 0.05f) continue;
                    float du = _front.U[i] - burst.U, dz = tree.Z[i] - burst.Z;
                    var d = MathF.Sqrt(du * du + dz * dz) - radius;
                    var a = MathF.Exp(-d * d / (thickness * thickness)) * fade * _front.Weight[i];
                    // (Sparks falling a little below the ring)
                    if (dz < 0) a *= 1 + 0.3f * age;
                    if (a > 0.01f) frame.Add(i, colour, a);
                }
            }
        }

        private void TakeTurns(Moment m, ColourBuffer frame)
        {
            // A tier of the tree for each colour (so it reads from any side), lighting up in turn from the bottom, a tier a beat
            var tiers = _colours.Length;
            var lit = (int)(((m.BeatIndex % tiers) + tiers) % tiers);
            for (var i = 0; i < tree.Count; i++)
            {
                var place = Math.Min(tiers - 1, (int)(tree.Height[i] * tiers));
                var colour = Colour(place);
                var brightness = place == lit ? 0.45f + 0.5f * m.Hit : 0.08f;
                frame.Set(i, colour * brightness);
            }
        }

        private void Finale(Moment m, ColourBuffer frame)
        {
            Spiral(m, frame, 2);
            for (var i = 0; i < tree.Count; i++)
            {
                frame.Set(i, frame[i] * 0.7f);
            }
            // Rings rising over the spiral
            for (var k = 0; k < 2; k++)
            {
                var age = m.BeatPhase + k;
                var height = age * 0.75f - 0.05f;
                var fadeOut = 1 - age / 2.2f;
                var colour = Rgb.Lerp(Colour(m.BeatIndex - k), Rgb.White, 0.4f);
                for (var i = 0; i < tree.Count; i++)
                {
                    var d = tree.Height[i] - height;
                    var a = MathF.Exp(-d * d / 0.004f) * fadeOut * 0.7f;
                    if (a > 0.01f) frame.Add(i, colour, a);
                }
            }
            for (var i = 0; i < tree.Count; i++)
            {
                if (_sparkle[i] > 0.01f) frame.Add(i, Rgb.White, _sparkle[i] * 0.8f);
            }
        }
    }
}
