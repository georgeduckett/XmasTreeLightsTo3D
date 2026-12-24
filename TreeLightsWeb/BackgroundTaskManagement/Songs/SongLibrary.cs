using System.Text.Json;
using System.Text.RegularExpressions;

namespace TreeLightsWeb.BackgroundTaskManagement.Songs
{
    /// <summary>
    /// The songs the Song Light Show page lists: the ones that come with the app (<see cref="BuiltInSongs"/>), as changed
    /// on the page, plus any added there. Changes are saved to wwwroot/Config/Songs.json, along with how far ahead of the
    /// video the lights run (<see cref="LightsLeadMs"/>).
    /// </summary>
    public sealed partial class SongLibrary
    {
        public const string MusicalsGroup = "Musicals", ChristmasGroup = "Christmas", PartyGroup = "Party songs", YourSongsGroup = "Your songs";

        private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

        private readonly object _lock = new();
        private readonly string _path;
        private readonly ILogger<SongLibrary> _logger;
        private SavedSongs _saved;

        public SongLibrary(IWebHostEnvironment environment, ILogger<SongLibrary> logger)
        {
            _logger = logger;
            _path = Path.Combine(environment.WebRootPath, "Config", "Songs.json");
            _saved = Load();
        }

        /// <summary>Goes up each time a song is changed (so the light show knows to look again).</summary>
        public int Version { get; private set; }

        /// <summary>
        /// How many milliseconds ahead of the video the lights are drawn, to make up for the time it takes to get the frame to
        /// the tree and lit (and for YouTube's own delay). More if the lights look late; less if they look early.
        /// </summary>
        public int LightsLeadMs
        {
            get { lock (_lock) return _saved.LightsLeadMs; }
        }

        public IReadOnlyList<Song> All
        {
            get
            {
                lock (_lock)
                {
                    var songs = BuiltInSongs().Select(b => Copy(WithBuiltIn(_saved.Songs.FirstOrDefault(s => s.Id == b.Id) ?? b, true))).ToList();
                    songs.AddRange(_saved.Songs.Where(s => !songs.Any(b => b.Id == s.Id)).Select(s => Copy(WithBuiltIn(s, false))));
                    return songs;
                }
            }
        }

        public Song? Find(string? id) => id == null ? null : All.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));

        /// <summary>Saves a song (a new one if its Id is empty or unknown), and returns it as saved.</summary>
        public Song Save(Song song)
        {
            var saving = Copy(song);
            saving.Title = saving.Title.Trim();
            saving.Artist = saving.Artist.Trim();
            saving.VideoId = VideoIdFrom(saving.VideoId) ?? throw new ArgumentException("That isn't a YouTube link or video id.");
            if (saving.Title.Length == 0) throw new ArgumentException("The song needs a title.");
            if (!(saving.Bpm is >= 30 and <= 300)) throw new ArgumentException("The beats per minute should be between 30 and 300.");
            saving.BeatsPerBar = Math.Clamp(saving.BeatsPerBar, 2, 12);
            saving.BarsPerLook = Math.Clamp(saving.BarsPerLook, 1, 64);
            saving.FirstBeat = Math.Max(0, saving.FirstBeat);
            saving.Colours = saving.Colours.Where(c => Effects.PaletteSampler.TryParseHex(c, out _)).Take(12).ToList();
            if (saving.Colours.Count == 0) saving.Colours = ["#FF2030", "#FFC020", "#20C040", "#2060FF"];
            saving.Looks = saving.Looks.Where(SongLooks.IsLook).ToList();
            if (saving.Looks.Count == 0) saving.Looks = DefaultLooks();
            saving.Sections = saving.Sections.Where(s => SongLooks.IsLook(s.Look) || s.Look == AutoLook)
                                            .Select(s => new SongSection
                                            {
                                                Start = Math.Max(0, Math.Round(s.Start, 2)), Look = s.Look,
                                                Label = string.IsNullOrWhiteSpace(s.Label) ? null : s.Label.Trim(),
                                                Colours = TidyColours(s.Colours),
                                                Bpm = s.Bpm is >= 30 and <= 300 ? s.Bpm : null,
                                            })
                                            .OrderBy(s => s.Start).ToList();
            saving.Moments = saving.Moments.Where(m => SongMoments.IsMoment(m.Kind))
                                          .Select(m => new SongMoment { Time = Math.Max(0, Math.Round(m.Time, 2)), Kind = m.Kind, Colours = TidyColours(m.Colours) })
                                          .OrderBy(m => m.Time).ToList();
            lock (_lock)
            {
                var builtIn = BuiltInSongs().FirstOrDefault(b => b.Id == saving.Id);
                if (builtIn == null && (saving.Id.Length == 0 || !_saved.Songs.Any(s => s.Id == saving.Id)))
                {
                    saving.Id = UniqueId(saving.Title);
                    saving.Group = YourSongsGroup;
                }
                else if (builtIn != null)
                {
                    saving.Group = builtIn.Group;
                }
                saving.BuiltIn = builtIn != null;
                _saved.Songs.RemoveAll(s => s.Id == saving.Id);
                _saved.Songs.Add(saving);
                Persist();
            }
            return Copy(saving);
        }

        /// <summary>Deletes a song added on the page, or puts one that comes with the app back as it came.</summary>
        public void Delete(string id)
        {
            lock (_lock)
            {
                _saved.Songs.RemoveAll(s => s.Id == id);
                Persist();
            }
        }

        public void SetLightsLead(int milliseconds)
        {
            lock (_lock)
            {
                _saved.LightsLeadMs = Math.Clamp(milliseconds, -2000, 2000);
                Persist();
            }
        }

        /// <summary>
        /// A section with this look goes back to the song's <see cref="Song.Looks"/> taking turns (so the sections can mark
        /// just the intro, a quiet bit and the finale, say).
        /// </summary>
        public const string AutoLook = "Auto";

        public static List<string> DefaultLooks() =>
            [SongLooks.Pulse, SongLooks.Spin, SongLooks.Rise, SongLooks.Sparkle, SongLooks.Bounce, SongLooks.Spiral, SongLooks.Fill, SongLooks.Fireworks];

        /// <summary>The video id from a YouTube link (watch, youtu.be, shorts, embed or music links) or a bare id; null if neither.</summary>
        public static string? VideoIdFrom(string? text)
        {
            text = text?.Trim() ?? "";
            if (BareId().IsMatch(text)) return text;
            var match = LinkId().Match(text);
            return match.Success ? match.Groups[1].Value : null;
        }

        [GeneratedRegex(@"^[A-Za-z0-9_-]{11}$")]
        private static partial Regex BareId();

        [GeneratedRegex(@"(?:[?&]v=|youtu\.be/|/shorts/|/embed/|/live/)([A-Za-z0-9_-]{11})")]
        private static partial Regex LinkId();

        /// <summary>The colours that are colours, or null if there are none (to use the song's or section's).</summary>
        private static List<string>? TidyColours(List<string>? colours)
        {
            var tidy = colours?.Where(c => Effects.PaletteSampler.TryParseHex(c, out _)).Take(12).ToList();
            return tidy is { Count: > 0 } ? tidy : null;
        }

        private string UniqueId(string title)
        {
            var stem = Regex.Replace(title.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
            if (stem.Length == 0) stem = "song";
            var id = stem;
            for (var n = 2; BuiltInSongs().Any(s => s.Id == id) || _saved.Songs.Any(s => s.Id == id); n++) id = $"{stem}-{n}";
            return id;
        }

        private static Song WithBuiltIn(Song song, bool builtIn)
        {
            song.BuiltIn = builtIn;
            return song;
        }

        private static Song Copy(Song song) => JsonSerializer.Deserialize<Song>(JsonSerializer.Serialize(song, JsonOptions), JsonOptions)!;

        private SavedSongs Load()
        {
            try
            {
                if (File.Exists(_path))
                {
                    return JsonSerializer.Deserialize<SavedSongs>(File.ReadAllText(_path), JsonOptions) ?? new SavedSongs();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Couldn't read the songs in {Path}, so only the songs that come with the app are listed.", _path);
            }
            return new SavedSongs();
        }

        private void Persist()
        {
            Version++;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_saved, JsonOptions));
            File.Move(temporary, _path, overwrite: true);
        }

        private sealed class SavedSongs
        {
            public int LightsLeadMs { get; set; } = 150;
            public List<Song> Songs { get; set; } = [];
        }
    }
}
