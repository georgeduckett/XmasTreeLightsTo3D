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
        private Rgb[] _songColours = WaitingColours;
        // The colours being drawn with (the section's, or the song's), as the looks use them
        private Rgb[] _colours = WaitingColours;
        private double _time;
        private bool _timeSet;
        private float _level;
        // What's showing (its look, which section it's in, and in what colours), and what was before it (fading out)
        private Showing _showing = new(SongLooks.Glow, -1, WaitingColours);
        private Showing? _previous;
        private float _lookChanged = -10;
        private long _lastBeat = long.MinValue, _lastBar = long.MinValue;
        private float? _endedAt;

        private readonly record struct Burst(float U, float Z, float Start, int Colour, float Size);

        private sealed record Showing(string Look, int Section, Rgb[] Colours);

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
            var sectionIndex = -1;
            var colours = _songColours;
            float target;
            if (song == null || !position.IsLive)
            {
                // Waiting for a song: a soft glow in Christmas colours
                _endedAt = null;
                _timeSet = false;
                moment = MomentAt(t, 0, 90, 4);
                look = SongLooks.Glow;
                colours = WaitingColours;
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
                var time = _time;
                target = position.Playing ? 1 : 0.35f;
                if (position.Ended)
                {
                    _endedAt ??= t;
                    // (The beat carries on past the end of the video, for the finale)
                    time += t - _endedAt.Value;
                    target = t - _endedAt < 4 ? 1 : 0.7f;
                }
                else
                {
                    _endedAt = null;
                }
                sectionIndex = SectionAt(song, time);
                var section = sectionIndex < 0 ? null : song.Sections[sectionIndex];
                moment = section?.Bpm is { } bpm ? MomentAt(time, section.Start, bpm, song.BeatsPerBar)
                    : song.Beats.Count >= 2 ? MomentFromBeats(time, song.Beats, song.Downbeats, song.BeatsPerBar)
                    : MomentAt(time, song.FirstBeat, song.Bpm, song.BeatsPerBar);
                look = LookAt(song, section, moment);
                if (section?.Colours is { Count: > 0 } own) colours = ToRgb(own);
                if (position.Ended)
                {
                    // The finale, for a few seconds, and then back to glowing
                    look = t - _endedAt < 4 ? SongLooks.Finale : SongLooks.Glow;
                    sectionIndex = -2;
                }
            }
            _level += (target - _level) * (1 - MathF.Exp(-dt * 3));

            if (look != _showing.Look || sectionIndex != _showing.Section)
            {
                _previous = _showing;
                _showing = new Showing(look, sectionIndex, colours);
                _lookChanged = t;
            }

            _colours = _showing.Colours;
            var newBeat = moment.BeatIndex != _lastBeat;
            var newBar = moment.Bar != _lastBar;
            _lastBeat = moment.BeatIndex;
            _lastBar = moment.Bar;
            Happen(moment, newBeat, newBar, t, dt);

            var fade = Clamp01((t - _lookChanged) / CrossFadeSeconds);
            Draw(_showing.Look, moment, t, _to);
            if (fade < 1 && _previous != null)
            {
                _colours = _previous.Colours;
                Draw(_previous.Look, moment, t, _from);
                _colours = _showing.Colours;
                var k = SmoothStep(0, 1, fade);
                for (var i = 0; i < tree.Count; i++)
                {
                    frame.Set(i, Rgb.Lerp(_from[i], _to[i], k));
                }
            }
            else
            {
                for (var i = 0; i < tree.Count; i++) frame.Set(i, _to[i]);
            }

            if (song != null && position.IsLive && !position.Ended)
            {
                DrawMoments(song, _time, frame);
            }
            for (var i = 0; i < tree.Count; i++) frame.Set(i, frame[i] * _level);
        }

        private static Rgb[] ToRgb(IEnumerable<string> colours)
        {
            var rgb = colours.Select(c => PaletteSampler.TryParseHex(c, out var colour) ? colour : Rgb.White).ToArray();
            return rgb.Length > 0 ? rgb : WaitingColours;
        }

        private Song? SongFor(SongPosition position)
        {
            if (position.SongId == null) return null;
            if (_song?.Id != position.SongId || _songVersion != library.Version)
            {
                _songVersion = library.Version;
                _song = library.Find(position.SongId);
                _songColours = _song == null ? WaitingColours : ToRgb(_song.Colours);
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

        /// <summary>
        /// Where the song is from its beat map: between which beats (and how far between them), and in which bar (bars start
        /// at the downbeats, and can be any number of beats long). Before the first beat and after the last, the beat carries
        /// on at the speed of the first or last beats.
        /// </summary>
        private static Moment MomentFromBeats(double time, List<double> beats, List<int> downbeats, int beatsPerBar)
        {
            var n = beats.Count;
            double beat;
            var at = beats.BinarySearch(time);
            var i = at >= 0 ? at : ~at - 1; // the last beat at or before the time
            if (i < 0) beat = (time - beats[0]) / (beats[1] - beats[0]);
            else if (i >= n - 1) beat = n - 1 + (time - beats[n - 1]) / (beats[n - 1] - beats[n - 2]);
            else beat = i + (time - beats[i]) / (beats[i + 1] - beats[i]);
            var beatIndex = (long)Math.Floor(beat);

            long bar;
            float barPhase;
            var d = downbeats.BinarySearch((int)Math.Min(int.MaxValue, Math.Max(int.MinValue, beatIndex)));
            var j = d >= 0 ? d : ~d - 1; // the bar that the beat's in
            if (downbeats.Count == 0 || j < 0)
            {
                // (Before the first bar, the bars count back from it)
                var first = downbeats.Count == 0 ? 0 : downbeats[0];
                var bars = (beat - first) / beatsPerBar;
                bar = (long)Math.Floor(bars);
                barPhase = (float)(bars - bar);
            }
            else
            {
                var start = downbeats[j];
                var length = j + 1 < downbeats.Count ? downbeats[j + 1] - start : beatsPerBar;
                var into = (beat - start) / length;
                if (into >= 1 && j + 1 >= downbeats.Count)
                {
                    // (After the last bar, more bars of the usual length)
                    bar = j + (long)Math.Floor(into);
                    barPhase = (float)(into - Math.Floor(into));
                }
                else
                {
                    bar = j;
                    barPhase = (float)into;
                }
            }
            return new Moment(time, beat, beatIndex, (float)(beat - beatIndex), bar, barPhase, beatsPerBar);
        }

        /// <summary>The section the song's in at <paramref name="time"/> (-1 before the first, or if it has none).</summary>
        private static int SectionAt(Song song, double time)
        {
            var index = -1;
            for (var i = 0; i < song.Sections.Count && song.Sections[i].Start <= time; i++) index = i;
            return index;
        }

        /// <summary>The look for this point in the song.</summary>
        private static string LookAt(Song song, SongSection? section, Moment moment)
        {
            var look = song.Sections.Count == 0 ? SongLibrary.AutoLook : section?.Look ?? SongLooks.Glow;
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
            var sparkly = _showing.Look is SongLooks.Sparkle or SongLooks.Finale;
            if (newBeat && sparkly && m.Beat >= 0)
            {
                var chance = _showing.Look == SongLooks.Finale ? 0.05f : 0.09f;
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

            if (newBeat && _showing.Look == SongLooks.Fireworks && m.Beat >= 0)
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

        /// <summary>Draws the song's one-off moments that are happening now, over the look.</summary>
        private void DrawMoments(Song song, double time, ColourBuffer frame)
        {
            foreach (var moment in song.Moments)
            {
                var seconds = SongMoments.SecondsFor(moment.Kind);
                var age = (float)(time - moment.Time);
                if (age < 0) break;
                if (age > seconds) continue;
                Rgb[] colours;
                if (moment.Colours is { Count: > 0 } own) colours = ToRgb(own);
                else if (SectionAt(song, moment.Time) is var s and >= 0 && song.Sections[s].Colours is { Count: > 0 } sectionColours) colours = ToRgb(sectionColours);
                else colours = _songColours;
                DrawMoment(moment.Kind, age / seconds, moment.Time, colours, frame);
            }
        }

        private void DrawMoment(string kind, float p, double start, Rgb[] colours, ColourBuffer frame)
        {
            var main = colours[0];
            var second = colours.Length > 1 ? colours[1] : Rgb.Lerp(main, Rgb.White, 0.5f);
            var seed = (int)(start * 100);
            for (var i = 0; i < tree.Count; i++)
            {
                var h = tree.Height[i];
                // Across the front of the tree, -1 at its left edge (as you look at it) to 1 at its right
                var x = _front.U[i] / tree.ConeRadius(tree.Z[i]);
                var front = _front.Weight[i];
                var colour = main;
                float a;
                switch (kind)
                {
                    case SongMoments.SweepLeft:
                    case SongMoments.SweepRight:
                    {
                        var along = 1.3f - 2.6f * SmoothStep(0, 0.7f, p);
                        var centre = kind == SongMoments.SweepLeft ? along : -along;
                        var d = x - centre;
                        // (A bright band with a fading trail behind it)
                        var behind = kind == SongMoments.SweepLeft ? d : -d;
                        a = (MathF.Exp(-d * d / 0.03f) + (behind > 0 ? 0.35f * MathF.Exp(-behind * 2.5f) : 0)) * 1.2f * front * (1 - SmoothStep(0.6f, 1, p));
                        break;
                    }
                    case SongMoments.Sides:
                    {
                        float dx = MathF.Abs(x) - 0.8f, dh = h - 0.45f;
                        a = 1.4f * MathF.Exp(-dx * dx / 0.06f - dh * dh / 0.02f) * front * MathF.Sqrt(MathF.Sin(MathF.PI * p));
                        break;
                    }
                    case SongMoments.Squeeze:
                    {
                        var edge = 1.05f - SmoothStep(0, 0.6f, p);
                        var d = MathF.Abs(x) - edge;
                        a = 1.3f * MathF.Exp(-d * d / 0.04f) * front * (1 - SmoothStep(0.35f, 0.5f, h)) * (1 - SmoothStep(0.65f, 1, p));
                        colour = Rgb.Lerp(main, second, Clamp01(MathF.Abs(x)));
                        break;
                    }
                    case SongMoments.Burst:
                    {
                        float du = _front.U[i], dz = tree.Z[i] - 0.4f * tree.ZMax;
                        var radius = (0.05f + 0.6f * SmoothStep(0, 0.8f, p)) * tree.ZMax;
                        var d = MathF.Sqrt(du * du + dz * dz) - radius;
                        a = MathF.Exp(-d * d / (0.012f * tree.ZMax * tree.ZMax)) * front * (1 - p) * 1.2f;
                        colour = Rgb.Lerp(Rgb.White, main, SmoothStep(0, 0.4f, p));
                        break;
                    }
                    case SongMoments.LiftOff:
                    {
                        // Surges up in the first 1.6 seconds (of 5), leaving the tree lit below, blazes at the top, then settles
                        var level = SmoothStep(0, 0.32f, p) * 1.15f;
                        var rim = level - h;
                        var below = SmoothStep(-0.03f, 0.03f, rim) * 0.35f;
                        var surge = MathF.Exp(-rim * rim / 0.006f) * (p < 0.4f ? 1 : 0);
                        var top = SmoothStep(0.7f, 1, h) * SmoothStep(0.25f, 0.35f, p) * 0.8f;
                        a = (below + surge + top) * (1 - SmoothStep(0.45f, 1, p));
                        colour = Rgb.Lerp(main, Rgb.White, Clamp01(surge * 0.5f + top * 0.4f));
                        break;
                    }
                    case SongMoments.Drop:
                    {
                        var level = 1.05f - 1.15f * SmoothStep(0, 0.75f, p);
                        var above = h - level;
                        a = (MathF.Exp(-above * above / 0.004f) + (above > 0 ? 0.3f * MathF.Exp(-above * 4) : 0)) * (1 - SmoothStep(0.75f, 1, p));
                        break;
                    }
                    case SongMoments.Shine:
                        a = 0.45f * MathF.Sin(MathF.PI * p) * (0.8f + 0.2f * Noise(tree.X[i] * 3, tree.Y[i] * 3, tree.Z[i] * 3));
                        colour = Rgb.Lerp(main, second, h);
                        break;
                    default: // Sparkles
                    {
                        var when = Hash01(i, seed) * 0.75f;
                        var d = p - when;
                        a = d < 0 ? 0 : MathF.Exp(-d * 9) * (Hash01(i, seed + 1) < 0.35f ? 1 : 0);
                        colour = Rgb.Lerp(colours[(int)(Hash01(i, seed + 2) * colours.Length) % colours.Length], Rgb.White, 0.35f);
                        break;
                    }
                }
                if (a > 0.005f) frame.Add(i, colour, a);
            }
        }

        private static float Hash01(int i, int seed)
        {
            unchecked
            {
                var h = i * 374761393 + seed * 668265263;
                h = (h ^ (int)((uint)h >> 13)) * 1274126177;
                return (uint)(h ^ (int)((uint)h >> 16)) / 4294967296f;
            }
        }
    }
}
