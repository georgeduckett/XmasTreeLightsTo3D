using TreeLightsWeb.BackgroundTaskManagement.Songs;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// The Song Light Show: plays along to the video on the Song Light Show page, in time with it. Where the video is comes
    /// from <see cref="SongClock"/>; from that and the song's beat it works out the beat and bar, and the look to show (see
    /// <see cref="SongLooks"/>), and draws that in the song's colours. Looks cross-fade into each other.
    /// Where the song's audio has been analysed (see <see cref="SongSound"/>) the lights follow how it sounds more than its
    /// beat: they're as bright as it's loud, pulse when it suddenly gets louder, flare on its notes wherever they fall, and flow faster as it grows; some looks
    /// follow the singer's voice alone. Otherwise they move on the beat.
    /// When the video's paused the lights hold and dim; when it ends there's a finale; with no video playing it glows softly.
    /// </summary>
    public sealed class SongShowEffect(TreeGeometry tree, SongLibrary library, SongClock clock, TreeOrientation orientation) : ITreeEffect
    {
        private const float CrossFadeSeconds = 0.35f, SlowCrossFadeSeconds = 0.9f;
        private static readonly Rgb[] WaitingColours = [new(1, 0.1f, 0.1f), new(1, 0.7f, 0.15f), new(0.1f, 0.8f, 0.25f)];

        private readonly FrontView _front = new(tree, orientation);
        private readonly ColourBuffer _from = new(tree.Count), _to = new(tree.Count);
        private readonly Random _random = new();
        // Sparkles: each LED's brightness and colour (as an index into the song's colours)
        private readonly float[] _sparkle = new float[tree.Count];
        private readonly int[] _sparkleColour = new int[tree.Count];
        private readonly List<Burst> _bursts = [];

        // The voice's trail of light, how high its light is (0-1 up the tree), and the music's volume smoothed over a second or so
        private readonly float[] _trail = new float[tree.Count];
        private float _note = 0.3f, _swell;
        // How far the flowing looks have moved: quicker when the music's loud or fast
        private float _flow;
        private float _lastHit, _lastAccent = -10;

        private Song? _song;
        private (SongSound Sound, double Shift)? _sound;
        private int _songVersion = -1;
        private Rgb[] _songColours = WaitingColours;
        // The colours being drawn with (the section's, or the song's), as the looks use them
        private Rgb[] _colours = WaitingColours;
        // How many of its colours have joined in the Line Up being drawn (and how far the latest is in)
        private float _joined;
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

        private sealed record Showing(string Look, int Section, Rgb[] Colours, double Start = 0, double End = 1, List<double>? Cues = null);

        /// <summary>Where the song is, as the looks see it.</summary>
        private readonly record struct Moment(double Time, double Beat, long BeatIndex, float BeatPhase, long Bar, float BarPhase, int BeatsPerBar, float BeatsPerSecond)
        {
            /// <summary>How the song sounds here (made up from the beat if its audio hasn't been analysed).</summary>
            public SoundLevels Sound { get; init; }
            /// <summary>Whether <see cref="Sound"/> is from the song's audio.</summary>
            public bool Heard { get; init; }

            /// <summary>1 right on the beat, dying away before the next.</summary>
            public float OnBeat => BeatPhase < 0.04f ? 1 : MathF.Exp(-(BeatPhase - 0.04f) * 4.5f);

            /// <summary>1 on a note (or on the beat, if that's all that's known), dying away after it.</summary>
            public float Hit => Heard ? MathF.Max(Sound.Hit, 0.3f * OnBeat * Sound.Volume) : OnBeat;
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
                if (!position.Ended && _sound is { } heard)
                {
                    moment = moment with { Sound = heard.Sound.At(time - heard.Shift), Heard = true };
                }
                if (section?.Colours is { Count: > 0 } own) colours = ToRgb(own);
                if (position.Ended)
                {
                    // The finale, for a few seconds, and then back to glowing
                    look = t - _endedAt < 4 ? SongLooks.Finale : SongLooks.Glow;
                    sectionIndex = -2;
                }
            }
            if (!moment.Heard)
            {
                var swing = 0.5f - 0.5f * MathF.Cos(moment.BarPhase * Tau);
                moment = moment with { Sound = new SoundLevels(0.6f + 0.15f * swing, 0.4f + 0.4f * swing, 0.2f + 0.6f * swing, moment.OnBeat, 0.3f) };
            }
            _level += (target - _level) * (1 - MathF.Exp(-dt * 3));

            if (look != _showing.Look || sectionIndex != _showing.Section)
            {
                _previous = _showing;
                // (A song's last section has no end: a few bars will do)
                var (start, end) = (0.0, 1.0);
                if (song != null && sectionIndex >= 0)
                {
                    start = song.Sections[sectionIndex].Start;
                    end = sectionIndex + 1 < song.Sections.Count ? song.Sections[sectionIndex + 1].Start : start + 8;
                }
                _showing = new Showing(look, sectionIndex, colours, start, end, song != null && sectionIndex >= 0 ? song.Sections[sectionIndex].Cues : null);
                _lookChanged = t;
            }

            _colours = _showing.Colours;
            var newBeat = moment.BeatIndex != _lastBeat;
            var newBar = moment.Bar != _lastBar;
            _lastBeat = moment.BeatIndex;
            _lastBar = moment.Bar;
            Listen(moment, dt);
            Happen(moment, newBeat, newBar, t, dt);

            // (The looks that follow the voice melt into each other; the rest change with a snap)
            var fade = Clamp01((t - _lookChanged) / (IsFlowing(_showing.Look) ? SlowCrossFadeSeconds : CrossFadeSeconds));
            _joined = Joined(_showing, moment.Time);
            Draw(_showing.Look, moment, t, _to);
            if (fade < 1 && _previous != null)
            {
                _colours = _previous.Colours;
                _joined = Joined(_previous, moment.Time);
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
                if (_sound is { } sound) Pulse(sound.Sound.PulseAt(_time - sound.Shift), frame);
                DrawMoments(song, _time, frame);
            }
            for (var i = 0; i < tree.Count; i++) frame.Set(i, frame[i] * _level);
        }

        private static float Joined(Showing showing, double time)
        {
            var n = showing.Colours.Length;
            if (showing.Cues is not { } cues) return n * Clamp01((float)((time - showing.Start) / Math.Max(0.1, showing.End - showing.Start)));
            var i = cues.FindLastIndex(c => c <= time);
            if (i < 0) return 0;
            // (The last has a second to come in)
            var next = i + 1 < cues.Count ? cues[i + 1] : cues[i] + 1;
            return i + Clamp01((float)((time - cues[i]) / Math.Max(0.05, next - cues[i]))) + Math.Max(0, (float)(time - next));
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
                _sound = _song == null ? null : library.SoundOf(_song);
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
            return new Moment(time, beat, beatIndex, (float)(beat - beatIndex), bar, (float)(bars - bar), beatsPerBar, (float)(bpm / 60));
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
            // (The speed's over a few beats, so it's steady)
            int from = Math.Clamp(i - 3, 0, n - 2), to = Math.Clamp(i + 4, from + 1, n - 1);
            var speed = (float)((to - from) / (beats[to] - beats[from]));
            return new Moment(time, beat, beatIndex, (float)(beat - beatIndex), bar, barPhase, beatsPerBar, speed);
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

        private static bool IsFlowing(string look) =>
            look is SongLooks.Voice or SongLooks.Duet or SongLooks.Aurora or SongLooks.Swell or SongLooks.Soar or SongLooks.Torches or SongLooks.LineUp or SongLooks.Glow;

        /// <summary>Moves on what follows the sound: the flow, the swell of the music, and the voice's light and its trail.</summary>
        private void Listen(Moment m, float dt)
        {
            var sound = m.Sound;
            _swell += (sound.Volume - _swell) * (1 - MathF.Exp(-dt * 1.4f));
            _flow += dt * (0.25f + 1.1f * sound.Volume * sound.Volume) * Math.Clamp(m.BeatsPerSecond / 1.8f, 0.6f, 1.5f);

            // The light glides to the note being sung, and sinks slowly between lines
            var singing = SmoothStep(0.08f, 0.3f, sound.Voice);
            _note += (0.1f + 0.8f * sound.Pitch - _note) * (1 - MathF.Exp(-dt * 9)) * singing;
            _note += (0.2f - _note) * (1 - MathF.Exp(-dt * 0.5f)) * (1 - singing);
            var width = 0.055f + 0.07f * sound.Voice;
            var fade = MathF.Exp(-dt * 1.3f);
            for (var i = 0; i < tree.Count; i++)
            {
                // (Tilted, and the tilt turns, so it's alive while a note's held)
                var d = tree.Height[i] + 0.05f * MathF.Sin(tree.Theta[i] + _flow * 1.5f) - _note;
                _trail[i] = MathF.Max(_trail[i] * fade, sound.Voice * MathF.Exp(-d * d / (2 * width * width)));
            }
        }

        /// <summary>
        /// Starts sparkles and fireworks (for the looks that have them) on the song's notes, or on the beat if its audio
        /// hasn't been analysed, and moves them on.
        /// </summary>
        private void Happen(Moment m, bool newBeat, bool newBar, float t, float dt)
        {
            var accent = newBeat && m.Beat >= 0;
            if (m.Heard)
            {
                accent = m.Sound.Hit > 0.3f && m.Sound.Hit > _lastHit + 0.04f && t - _lastAccent > 0.2f;
                // (Where the notes run together with none standing out, it falls back on the beat)
                accent |= newBeat && m.Sound.Volume > 0.35f && t - _lastAccent > 0.8f;
                if (accent) _lastAccent = t;
            }
            _lastHit = m.Sound.Hit;
            var strength = m.Heard ? 0.3f + 0.9f * m.Sound.Hit : 1;
            var sparkly = _showing.Look is SongLooks.Sparkle or SongLooks.Finale;
            if (accent && sparkly)
            {
                var chance = (_showing.Look == SongLooks.Finale ? 0.05f : 0.09f) * strength;
                for (var i = 0; i < tree.Count; i++)
                {
                    if (_random.NextSingle() < chance)
                    {
                        _sparkle[i] = 1;
                        _sparkleColour[i] = _random.Next(_colours.Length);
                    }
                }
            }
            if (sparkly && m.Heard)
            {
                // Twinkles between the notes too, as the cymbals and strings shimmer
                var chance = dt * 0.7f * m.Sound.Bright;
                for (var i = 0; i < tree.Count; i++)
                {
                    if (_sparkle[i] > 0.3f || _random.NextSingle() >= chance) continue;
                    _sparkle[i] = 0.7f;
                    _sparkleColour[i] = _random.Next(_colours.Length);
                }
            }
            var fade = MathF.Exp(-dt * 4);
            for (var i = 0; i < tree.Count; i++) _sparkle[i] *= fade;

            if (accent && _showing.Look == SongLooks.Fireworks)
            {
                // A big burst on the strongest notes (or the first beat of the bar), little pops on the rest, on the front of the tree
                var big = m.Heard ? m.Sound.Hit > 0.65f : newBar;
                var z = (0.3f + 0.6f * _random.NextSingle()) * tree.ZMax;
                var width = tree.ConeRadius(z) * 0.7f;
                _bursts.Add(new Burst((_random.NextSingle() * 2 - 1) * width, z, t, _random.Next(_colours.Length), big ? 1 : 0.45f));
            }
            _bursts.RemoveAll(b => t - b.Start > 1.4f);
        }

        private void Draw(string look, Moment m, float t, ColourBuffer frame)
        {
            DrawLook(look, m, t, frame);
            if (m.Heard && (!IsFlowing(look) || look == SongLooks.Glow))
            {
                // As bright as it's loud (the flowing looks see to that themselves)
                var brightness = 0.4f + 0.7f * m.Sound.Volume;
                for (var i = 0; i < tree.Count; i++) frame.Set(i, frame[i] * brightness);
            }
        }

        private void DrawLook(string look, Moment m, float t, ColourBuffer frame)
        {
            switch (look)
            {
                case SongLooks.Voice: Voice(m, frame); break;
                case SongLooks.Duet: Duet(m, frame); break;
                case SongLooks.Aurora: Aurora(m, frame); break;
                case SongLooks.Swell: Swell(m, frame); break;
                case SongLooks.Soar: Soar(m, frame); break;
                case SongLooks.LineUp: LineUp(m, frame); break;
                case SongLooks.Torches: Torches(m, t, frame); break;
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
            var step = m.BeatIndex + (m.Heard ? 0.6f * m.BeatPhase + 0.4f * SmoothStep(0, 0.4f, m.BeatPhase) : SmoothStep(0, 0.3f, m.BeatPhase));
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
            // Stripes twisting round the tree; they change direction every bar, or flow with the music
            var direction = m.Heard || (m.Bar & 1) == 0 ? 1 : -1;
            var twist = m.Heard ? 0 : (float)(m.Beat * 0.25 * speed);
            var brightness = 0.5f + 0.25f * m.Hit;
            var stripes = Math.Max(2, _colours.Length);
            // (Flowing, the stripes pass at the same gentle speed however many colours there are)
            var passed = m.Heard ? _flow * 0.6f * speed : twist * stripes;
            for (var i = 0; i < tree.Count; i++)
            {
                var along = tree.Theta[i] / Tau * stripes + direction * (tree.Height[i] * 3 - passed);
                var stripe = MathF.Floor(along);
                var edge = along - stripe;
                var colour = Colour((long)stripe) * SmoothStep(0, 0.12f, edge) * (1 - SmoothStep(0.88f, 1, edge));
                frame.Set(i, colour * brightness);
            }
        }

        private void Sparkle(Moment m, ColourBuffer frame)
        {
            var glow = Colour(m.Bar) * ((m.Heard ? 0.1f + 0.14f * m.Sound.Volume : 0.1f) + 0.06f * m.Hit);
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
            var glow = Colour(m.Bar) * (m.Heard ? 0.05f + 0.13f * m.Sound.Volume + 0.08f * m.Sound.Hit : 0.04f);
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
            // A tier of the tree for each colour (so it reads from any side): they all glow, and a swell of light passes
            // gently from each to the next, a tier a beat (or every other beat, if they're quick)
            var tiers = _colours.Length;
            var beat = m.Beat / (m.BeatsPerSecond > 1.9f ? 2 : 1);
            var at = (float)(beat - tiers * Math.Floor(beat / tiers));
            Tiers(frame, place =>
            {
                var d = at - place - 0.5f;
                d -= tiers * MathF.Round(d / tiers);
                return 0.42f + 0.32f * MathF.Exp(-d * d / 0.5f);
            });
        }

        private void LineUp(Moment m, ColourBuffer frame)
        {
            // Each colour joins in turn, over a dim glow of those to come, brightest as it arrives, and stays
            var tiers = _colours.Length;
            Tiers(frame, place =>
            {
                var since = _joined - place;
                return 0.18f + SmoothStep(0, 0.45f, since) * (0.15f + 0.25f * m.Sound.Volume + 0.3f * MathF.Exp(-MathF.Max(0, since - 0.45f) * 1.6f));
            });
        }

        /// <summary>The tree in tiers, one for each colour from the bottom, as bright as given, melting into each other.</summary>
        private void Tiers(ColourBuffer frame, Func<int, float> brightness)
        {
            var tiers = _colours.Length;
            Span<Rgb> lit = stackalloc Rgb[tiers];
            for (var k = 0; k < tiers; k++) lit[k] = Colour(k) * brightness(k);
            for (var i = 0; i < tree.Count; i++)
            {
                var along = Math.Clamp(tree.Height[i] * tiers - 0.5f, 0, tiers - 1);
                var place = Math.Min(tiers - 1, (int)along);
                frame.Set(i, Rgb.Lerp(lit[place], lit[Math.Min(tiers - 1, place + 1)], SmoothStep(0.35f, 0.65f, along - place)));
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

        private void Voice(Moment m, ColourBuffer frame)
        {
            // A light at the height of the note being sung, with its trail, over a bed of colour as bright as the music's loud
            var sound = m.Sound;
            Rgb singer = Colour(0), soft = Colour(1);
            var bed = 0.05f + 0.3f * sound.Volume * sound.Volume + 0.08f * sound.Hit;
            for (var i = 0; i < tree.Count; i++)
            {
                var drift = Noise(tree.X[i] * 2.2f, tree.Y[i] * 2.2f, tree.Z[i] * 2.2f - _flow * 0.7f);
                var under = 0.22f * sound.Voice * (1 - SmoothStep(-0.02f, 0.05f, tree.Height[i] - _note));
                var trail = _trail[i];
                frame.Set(i, Rgb.Lerp(singer, soft, drift) * (bed * (0.45f + 1.1f * drift) + under)
                             + Rgb.Lerp(soft, singer, SmoothStep(0.1f, 0.6f, trail)) * (trail * 0.95f));
            }
        }

        private void Duet(Moment m, ColourBuffer frame)
        {
            // Ribbons twining up the tree, evenly round it (one for each colour), wider and brighter as the voices swell
            var sound = m.Sound;
            var ribbons = Math.Max(2, _colours.Length);
            var width = (0.075f + 0.1f * sound.Volume) * 2 / ribbons;
            // (Many ribbons turn slower, so as many pass by)
            var turned = _flow * 0.16f * MathF.Sqrt(2f / ribbons);
            var brightness = 0.25f + 0.35f * sound.Volume + 0.4f * sound.Voice + 0.15f * sound.Hit;
            for (var i = 0; i < tree.Count; i++)
            {
                var along = tree.Theta[i] / Tau - tree.Height[i] * 1.1f + turned;
                var near = tree.Height[i] - _note;
                var lit = brightness * (0.75f + 0.5f * MathF.Exp(-near * near / 0.03f));
                var colour = Rgb.Lerp(Colour(0), Colour(1), 0.5f) * (0.03f + 0.06f * sound.Volume);
                for (var k = 0; k < ribbons; k++)
                {
                    var d = along + (float)k / ribbons;
                    d -= MathF.Round(d);
                    colour += Colour(k) * (lit * MathF.Exp(-d * d / (width * width)));
                }
                frame.Set(i, colour);
            }
        }

        private void Aurora(Moment m, ColourBuffer frame)
        {
            // Curtains of light drifting round, bright where they fold
            var sound = m.Sound;
            var brightness = 0.12f + 0.75f * sound.Volume + 0.1f * sound.Hit;
            for (var i = 0; i < tree.Count; i++)
            {
                float x = MathF.Cos(tree.Theta[i]) * 1.4f, y = MathF.Sin(tree.Theta[i]) * 1.4f;
                var fold = Noise(x + _flow * 0.3f, y, tree.Height[i] * 1.2f + _flow * 0.2f);
                var hue = Noise(x + 7, y - _flow * 0.2f, tree.Height[i] * 1.5f);
                var curtain = SmoothStep(0.25f, 0.8f, fold);
                frame.Set(i, ColourAlong(hue * _colours.Length) * (brightness * (0.15f + 0.85f * curtain)));
            }
        }

        private void Swell(Moment m, ColourBuffer frame)
        {
            // Full to as high as the music's loud: the surface ripples, and its notes glint along it
            var sound = m.Sound;
            var level = 0.06f + 0.98f * (0.55f * _swell + 0.45f * sound.Volume);
            for (var i = 0; i < tree.Count; i++)
            {
                var h = tree.Height[i];
                var d = level + 0.03f * MathF.Sin(tree.Theta[i] * 2 + _flow * 3) - h;
                var lit = SmoothStep(-0.03f, 0.03f, d);
                var rim = MathF.Exp(-d * d / 0.003f) * (0.35f + 0.5f * sound.Hit);
                var colour = Rgb.Lerp(Colour(0), Colour(1), Clamp01(h / level));
                frame.Set(i, colour * (0.04f + lit * (0.2f + 0.5f * sound.Volume)) + Rgb.Lerp(colour, Rgb.White, 0.3f) * rim);
            }
        }

        private void Soar(Moment m, ColourBuffer frame)
        {
            // Streaks rushing up the tree with fading tails (more, brighter and faster as the music grows), and the voice above them
            const int Columns = 16;
            var sound = m.Sound;
            var brightness = 0.2f + 0.8f * sound.Volume + 0.2f * sound.Hit;
            for (var i = 0; i < tree.Count; i++)
            {
                var column = Math.Min(Columns - 1, (int)(tree.Theta[i] / Tau * Columns));
                float offset = Hash01(column, 11), speed = 0.65f + 0.5f * Hash01(column, 12);
                var p = Fract(tree.Height[i] * 1.1f - _flow * speed + offset);
                var streak = p * p * p * (1 - SmoothStep(0.93f, 1, p)) * SmoothStep(0, 0.35f, 0.35f + _swell - Hash01(column, 13));
                // (Each column's one colour or the other, not a mix, so two singers' colours stay clear)
                var colour = Colour(column);
                frame.Set(i, colour * (0.04f + 0.16f * sound.Volume)
                             + Rgb.Lerp(colour, Rgb.White, 0.25f * p) * (streak * brightness)
                             + colour * (_trail[i] * 0.45f));
            }
        }

        private void Torches(Moment m, float t, ColourBuffer frame)
        {
            // Flames from the bottom, as high as the crowd's loud, and a light of the third colour (if there is one) above them
            var sound = m.Sound;
            var height = 0.22f + 0.38f * sound.Volume;
            for (var i = 0; i < tree.Count; i++)
            {
                var h = tree.Height[i];
                var lick = Noise(tree.X[i] * 5, tree.Y[i] * 5, tree.Z[i] * 3 - t * 2.4f);
                var flame = Clamp01((height * (0.55f + 0.9f * lick) - h) / 0.18f);
                var hot = Clamp01(flame * (0.2f + 1.1f * lick));
                var colour = Rgb.Lerp(Colour(0), Colour(1), hot) * (flame * (0.3f + 0.7f * lick) * (0.4f + 0.7f * sound.Volume + 0.2f * sound.Hit));
                if (_colours.Length > 2)
                {
                    colour += Colour(2) * (SmoothStep(0.62f, 0.85f, h) * (0.25f + 0.75f * sound.Voice));
                }
                frame.Set(i, colour);
            }
        }

        /// <summary>
        /// Brightens whatever's showing, in its own colours, for a sudden loud bit (such as a drum hit). Bright lights go up
        /// towards full and dim ones part of the way, so the picture's still there; lights that are off stay off.
        /// </summary>
        private void Pulse(float strength, ColourBuffer frame)
        {
            if (strength < 0.01f) return;
            for (var i = 0; i < tree.Count; i++)
            {
                var colour = frame[i];
                var brightest = MathF.Max(colour.R, MathF.Max(colour.G, colour.B));
                if (brightest is < 0.004f or >= 1) continue;
                var to = brightest + (1 - brightest) * strength * (0.4f + 0.5f * SmoothStep(0, 0.4f, brightest));
                frame.Set(i, Rgb.Lerp(colour * (to / brightest), new Rgb(to, to, to), 0.18f * strength));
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
                if (moment.Kind != SongMoments.Behead) DrawMoment(moment.Kind, age / seconds, moment.Time, colours, frame);
            }
            // (Last, so nothing else lights what's been cut off)
            foreach (var moment in song.Moments)
            {
                var age = (float)(time - moment.Time);
                if (moment.Kind == SongMoments.Behead && age >= 0 && age <= SongMoments.SecondsFor(moment.Kind)) Behead(age, frame);
            }
        }

        private void Behead(float age, ColourBuffer frame)
        {
            // A blade of white light swipes across the front, slightly downwards, and the top goes black behind it. It stays
            // off for a couple of seconds, then glows back
            const float SwipeSeconds = 0.35f;
            var blade = -1.3f + 2.6f * Clamp01(age / SwipeSeconds);
            var back = SmoothStep(2.2f, 3, age);
            for (var i = 0; i < tree.Count; i++)
            {
                var x = _front.U[i] / tree.ConeRadius(tree.Z[i]);
                var above = tree.Height[i] - (0.66f - 0.03f * x);
                if (above > 0 && x < blade) frame.Set(i, frame[i] * back);
                var behind = blade - x;
                if (behind < 0 || age > SwipeSeconds + 0.25f) continue;
                // (The cut edge gleams for a moment after the blade's passed)
                var gleam = MathF.Exp(-above * above / 0.0006f) * MathF.Exp(-behind * 1.2f) * (1 - SmoothStep(SwipeSeconds, SwipeSeconds + 0.25f, age));
                if (gleam > 0.01f) frame.Add(i, Rgb.White, gleam);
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
                    case SongMoments.CloseEyes:
                    {
                        // (This one darkens what's there rather than adding to it)
                        var open = 1 - SmoothStep(0, 0.35f, p) + SmoothStep(0.8f, 1, p);
                        var seen = SmoothStep(-0.06f, 0.06f, open * 0.62f - 0.06f - MathF.Abs(h - 0.45f));
                        frame.Set(i, frame[i] * (0.04f + 0.96f * MathF.Max(seen, open >= 0.99f ? 1 : 0)));
                        a = 0;
                        break;
                    }
                    case SongMoments.Bubble:
                    {
                        var pop = SmoothStep(0.86f, 1, p);
                        var z = (0.12f + 0.68f * SmoothStep(0, 0.9f, p)) * tree.ZMax;
                        float du = _front.U[i] - 0.03f * tree.ZMax * MathF.Sin(p * 14), dz = tree.Z[i] - z;
                        var radius = (0.11f + 0.14f * pop) * tree.ZMax;
                        var from = MathF.Sqrt(du * du + dz * dz);
                        var d = (from - radius) / (0.035f * tree.ZMax);
                        a = (MathF.Exp(-d * d) + (from < radius ? 0.3f : 0)) * front * SmoothStep(0, 0.08f, p) * (1 - pop);
                        colour = Rgb.Lerp(main, Rgb.White, 0.3f);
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
