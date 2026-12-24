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
        /// <summary>Whether its beat and sections have been checked against the video (by tapping along on the page).</summary>
        public bool Tuned { get; set; }
        /// <summary>Whether it's one of the songs that comes with the app (so it can be put back as it was, but not deleted).</summary>
        public bool BuiltIn { get; set; }
    }

    /// <summary>From <see cref="Start"/> seconds into the video, the song shows <see cref="Look"/>.</summary>
    public sealed class SongSection
    {
        public double Start { get; set; }
        public string Look { get; set; } = SongLooks.Glow;
    }

    /// <summary>The looks a song can show (see <see cref="Effects.SongShowEffect"/>).</summary>
    public static class SongLooks
    {
        public const string Glow = "Glow", Pulse = "Pulse", Rise = "Rise", Spin = "Spin", Bounce = "Bounce", Spiral = "Spiral",
                            Sparkle = "Sparkle", Fill = "Fill", Fireworks = "Fireworks", TakeTurns = "TakeTurns", Finale = "Finale",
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
            (TakeTurns, "Take Turns", "The tree in tiers, one for each of the song's colours, lighting up in turn on the beat (six queens for Six)."),
            (Finale, "Finale", "Everything at once: the colours spinning, rising rings and sparkles, for the big finish."),
            (Off, "Off", "Dark, for a pause or a dramatic silence."),
        ];

        public static bool IsLook(string? name) => All.Any(l => l.Name == name);
    }
}
