namespace TreeLightsWeb.BackgroundTaskManagement.Songs
{
    /// <summary>
    /// A song the Song Light Show can play along to: the YouTube video it plays, its beat (<see cref="Bpm"/>, with the first
    /// bar starting <see cref="FirstBeat"/> seconds into the video), its colours, and the looks it shows.
    /// </summary>
    /// <remarks>
    /// With no <see cref="Sections"/>, the looks in <see cref="Looks"/> take turns, changing every
    /// <see cref="BarsPerLook"/> bars (songs are mostly made of 8 bar phrases, so with the beat right the changes land on
    /// the phrases). Sections mark where the looks change by hand, e.g. for a chorus.
    /// </remarks>
    public sealed class Song
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        /// <summary>Who sings it, or the musical it's from.</summary>
        public string Artist { get; set; } = "";
        /// <summary>The heading it's listed under on the page (e.g. Musicals).</summary>
        public string Group { get; set; } = SongLibrary.YourSongsGroup;
        public string VideoId { get; set; } = "";
        public double Bpm { get; set; } = 120;
        /// <summary>
        /// Every beat's time (seconds into the video), found from the song's audio so the beat follows the song even where
        /// it speeds up or slows down. Empty to use <see cref="Bpm"/> and <see cref="FirstBeat"/> (a steady beat) instead.
        /// </summary>
        public List<double> Beats { get; set; } = [];
        /// <summary>Which of <see cref="Beats"/> start a bar (their indexes, in order).</summary>
        public List<int> Downbeats { get; set; } = [];
        /// <summary>Seconds into the video that a bar starts (any bar: the first one heard is best).</summary>
        public double FirstBeat { get; set; }
        public int BeatsPerBar { get; set; } = 4;
        public int BarsPerLook { get; set; } = 8;
        /// <summary>The song's colours (#RRGGBB).</summary>
        public List<string> Colours { get; set; } = [];
        /// <summary>The looks that take turns when there are no <see cref="Sections"/>.</summary>
        public List<string> Looks { get; set; } = [];
        /// <summary>Where the looks change (in order of time), if set by hand.</summary>
        public List<SongSection> Sections { get; set; } = [];
        /// <summary>One-off things that happen at moments in the song (in order of time), drawn over the look.</summary>
        public List<SongMoment> Moments { get; set; } = [];
        /// <summary>Whether its beat and sections have been checked against the video (by tapping along on the page).</summary>
        public bool Tuned { get; set; }
        /// <summary>Whether it's one of the songs that comes with the app (so it can be put back as it was, but not deleted).</summary>
        public bool BuiltIn { get; set; }
    }

    /// <summary>
    /// From <see cref="Start"/> seconds into the video, the song shows <see cref="Look"/>: in <see cref="Colours"/> if
    /// given (e.g. green for Elphaba's lines and pink for Glinda's), otherwise the song's.
    /// </summary>
    public sealed class SongSection
    {
        public double Start { get; set; }
        public string Look { get; set; } = SongLooks.Glow;
        /// <summary>Who's singing or what's happening (shown on the page), e.g. "Glinda".</summary>
        public string? Label { get; set; }
        /// <summary>The section's own colours (#RRGGBB), or null for the song's.</summary>
        public List<string>? Colours { get; set; }
        /// <summary>
        /// The section's own beats per minute, for a song whose tempo changes: its beat then starts at <see cref="Start"/>
        /// (so put the section's start on its first beat). Null to keep the song's beat.
        /// </summary>
        public double? Bpm { get; set; }
        /// <summary>For Line Up: when each colour joins in (seconds into the video, e.g. on each word). Null for evenly.</summary>
        public List<double>? Cues { get; set; }
    }

    /// <summary>
    /// At <see cref="Time"/> seconds into the video, <see cref="Kind"/> happens once (see <see cref="SongMoments"/>), drawn
    /// over the look, in <see cref="Colours"/> if given, otherwise the section's.
    /// </summary>
    public sealed class SongMoment
    {
        public double Time { get; set; }
        public string Kind { get; set; } = SongMoments.Shine;
        public List<string>? Colours { get; set; }
    }

    /// <summary>The one-off moments a song can have (see <see cref="Effects.SongShowEffect"/>), and how long each lasts.</summary>
    public static class SongMoments
    {
        public const string SweepLeft = "SweepLeft", SweepRight = "SweepRight", Sides = "Sides", Squeeze = "Squeeze", Burst = "Burst",
                            LiftOff = "LiftOff", Drop = "Drop", Shine = "Shine", Sparkles = "Sparkles",
                            CloseEyes = "CloseEyes", Bubble = "Bubble", Behead = "Behead";

        public static IReadOnlyList<(string Name, string Label, string Description, float Seconds)> All { get; } =
        [
            (SweepLeft, "Sweep left", "A band of light jumps across the front of the tree to the left (\"it's just a jump to the left\").", 0.9f),
            (SweepRight, "Sweep right", "A band of light steps across the front of the tree to the right.", 0.9f),
            (Sides, "Hands on hips", "Glows on both sides of the tree, halfway up.", 1.6f),
            (Squeeze, "Squeeze in", "The lower sides of the tree close in to the middle (\"bring your knees in tight\").", 1.4f),
            (Burst, "Burst", "A ring bursting out from the middle of the front of the tree.", 1.3f),
            (LiftOff, "Lift off", "Light surges up the tree from the bottom and blazes at the top, then slowly settles: for a big moment like flying.", 5f),
            (Drop, "Drop", "Light falls from the top of the tree to the bottom (\"bring me down\").", 1.2f),
            (Shine, "Shine", "The whole tree swells softly brighter and fades: for a big held note.", 2.5f),
            (Sparkles, "Sparkle shower", "A shower of sparkles over the whole tree.", 2.2f),
            (CloseEyes, "Close eyes", "Darkness closes in from the top and bottom like eyelids, holds, then opens again.", 4f),
            (Behead, "Off with its head", "A blade of light swipes across near the top of the tree and everything above it goes black for a moment.", 3f),
            (Bubble, "Bubble", "A bubble of light floats up the front of the tree and pops at the top (for Glinda).", 4.5f),
        ];

        public static bool IsMoment(string? name) => All.Any(m => m.Name == name);

        public static float SecondsFor(string name) => All.FirstOrDefault(m => m.Name == name).Seconds;
    }

    /// <summary>The looks a song can show (see <see cref="Effects.SongShowEffect"/>).</summary>
    public static class SongLooks
    {
        public const string Glow = "Glow", Pulse = "Pulse", Rise = "Rise", Spin = "Spin", Bounce = "Bounce", Spiral = "Spiral",
                            Sparkle = "Sparkle", Fill = "Fill", Fireworks = "Fireworks", TakeTurns = "TakeTurns", Finale = "Finale",
                            Voice = "Voice", Duet = "Duet", Aurora = "Aurora", Swell = "Swell", Soar = "Soar", Torches = "Torches",
                            LineUp = "LineUp",
                            Off = "Off";

        /// <summary>Every look, with what it's called on the page and what it does.</summary>
        public static IReadOnlyList<(string Name, string Label, string Description)> All { get; } =
        [
            (Glow, "Glow", "A soft glow that breathes once a bar and drifts between the song's colours: for intros and quiet bits."),
            (Pulse, "Pulse", "On each beat a ring of light swells out from the middle of the tree; the colour moves on each bar."),
            (Rise, "Rise", "A ring of light rises up the tree on every beat."),
            (Spin, "Spin", "The tree split into slices of the song's colours, turning a step on every beat."),
            (Bounce, "Bounce", "A band of light that jumps up the tree on each beat and falls back."),
            (Spiral, "Spiral", "Stripes of the song's colours twisting round the tree, changing direction each bar."),
            (Sparkle, "Sparkle", "Twinkles that burst out on each beat over a dim glow."),
            (Fill, "Fill (build-up)", "The tree fills from the bottom over each bar in a new colour: for build-ups."),
            (Fireworks, "Fireworks", "A burst on the tree on each bar, with smaller pops on the off beats."),
            (TakeTurns, "Take Turns", "The tree in glowing tiers, one for each of the song's colours, with a soft swell of light passing from each to the next (six queens for Six)."),
            (Finale, "Finale", "Everything at once: the colours spinning, rising rings and sparkles, for the big finish."),
            (Voice, "Voice", "A light that climbs and falls with the singer's notes and swells as they sing louder, leaving a trail. Doesn't follow the beat."),
            (Duet, "Duet", "Ribbons of light, a colour for each singer, twining round the tree and swelling with the music. Doesn't follow the beat."),
            (Aurora, "Aurora", "Slow curtains of colour drifting round the tree, as bright as the music's loud: for quiet or dreamy bits."),
            (Swell, "Swell", "The tree fills as the music gets louder and empties as it gets quieter: for build-ups."),
            (Soar, "Soar", "Streaks of light streaming up the tree, faster and brighter as the music grows: for flying."),
            (Torches, "Torches", "Flames flickering up from the bottom, with any third colour as a light above them: for an angry crowd."),
            (LineUp, "Line Up", "The song's colours join in one at a time through the section, each lighting its tier of the tree and staying lit."),
            (Off, "Off", "Dark, for a pause or a dramatic silence."),
        ];

        public static bool IsLook(string? name) => All.Any(l => l.Name == name);
    }
}
