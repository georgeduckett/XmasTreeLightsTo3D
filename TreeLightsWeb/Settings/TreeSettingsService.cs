using System.Text.Json;
using TreeLightsWeb.BackgroundTaskManagement;
using TreeLightsWeb.BackgroundTaskManagement.Effects;
using WLEDInterface;

namespace TreeLightsWeb.Settings
{
    /// <summary>
    /// Holds the settings from the Configuration page, saves them to wwwroot/Config/TreeSettings.json, and gives the
    /// animations the palette in use, their speeds, and the colours of any animation given its own (which they read every
    /// frame, so a change shows on a running animation). It also tells the tree's client how dim a lit LED can be.
    /// </summary>
    public sealed class TreeSettingsService : IAnimationColourSource
    {
        public const double MinSpeed = 0.25, MaxSpeed = 4.0;
        public const int MinSpeedStepPercent = 5, MaxSpeedStepPercent = 100;

        /// <summary>The version of the settings this version of the app saves (see <see cref="TreeSettings.Version"/>).</summary>
        public const int SettingsVersion = 3;

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

        private readonly string _path;
        private readonly ILogger<TreeSettingsService> _logger;
        private readonly WledTreeClient _client;
        private readonly object _lock = new();
        private volatile TreeSettings _settings;
        private volatile PaletteSampler _palette;
        // The animations using their own colours: animation name -> colour name -> colour
        private volatile IReadOnlyDictionary<string, Dictionary<string, Rgb>> _ownColours;
        // Animations given a speed other than 1: animation name -> speed multiplier
        private volatile IReadOnlyDictionary<string, float> _animationSpeeds;
        private volatile TreeOrientation _guideOrientation;

        public TreeSettingsService(IWebHostEnvironment environment, ILogger<TreeSettingsService> logger, WledTreeClient client)
        {
            _logger = logger;
            _client = client;
            _path = Path.Combine(environment.WebRootPath, "Config", "TreeSettings.json");
            _settings = Load();
            _palette = CreatePalette(_settings);
            _ownColours = CreateOwnColours(_settings);
            _animationSpeeds = CreateAnimationSpeeds(_settings);
            _guideOrientation = Orientation;
            _client.SetDimmestLevel(_settings.DimmestLevel, _settings.SwitchOffBelowPercent / 100.0);
        }

        /// <summary>A copy of the settings (change them with <see cref="Update"/>).</summary>
        public TreeSettings Current => Copy(_settings);

        /// <summary>The palette in use.</summary>
        public PaletteSampler Palette => _palette;

        /// <summary>An animation's named colours (its own, if it's been given them, otherwise its usual ones).</summary>
        public AnimationColours ColoursFor(ColourScheme scheme) => new(this, scheme);

        public Rgb? OwnColour(string animation, string role) =>
            _ownColours.TryGetValue(animation, out var colours) && colours.TryGetValue(role, out var colour) ? colour : null;

        /// <summary>How fast an animation runs (1 for normal speed).</summary>
        public float SpeedFor(string animation) =>
            _animationSpeeds.TryGetValue(animation, out var speed) ? speed : 1f;

        /// <summary>How much SpeedUpEffect and SpeedDownEffect change an animation's speed by, as a percentage.</summary>
        public int SpeedStepPercent => _settings.SpeedStepPercent;

        /// <summary>
        /// Speeds an animation up (or slows it down) by <see cref="SpeedStepPercent"/>, within [MinSpeed, MaxSpeed], and
        /// saves it. Returns its new speed. A speed that ends up very close to 1 becomes exactly 1 (normal speed).
        /// </summary>
        public double StepAnimationSpeed(string animation, bool faster)
        {
            double speed = 1;
            Update(s =>
            {
                var existing = s.AnimationSpeeds.Keys.Where(k => string.Equals(k, animation, StringComparison.OrdinalIgnoreCase)).ToList();
                var current = existing.Count > 0 ? s.AnimationSpeeds[existing[0]] : 1.0;
                foreach (var key in existing) s.AnimationSpeeds.Remove(key);

                var factor = 1 + Math.Clamp(s.SpeedStepPercent, MinSpeedStepPercent, MaxSpeedStepPercent) / 100.0;
                speed = Math.Round(Math.Clamp(faster ? current * factor : current / factor, MinSpeed, MaxSpeed), 2);
                if (Math.Abs(speed - 1) < 0.03) speed = 1;
                s.AnimationSpeeds[animation] = speed;
            });
            return speed;
        }

        public TreeOrientation Orientation => new(_settings.FrontDirection, _settings.Mirrored);

        public string ActivePaletteName => _settings.ActivePalette;

        /// <summary>The message for Scrolling Text from the palette in use.</summary>
        public string Message => ActivePaletteSettings(_settings)?.Message ?? "";

        /// <summary>The effects (by name) left out of the Showcase.</summary>
        public IReadOnlyList<string> ShowcaseExcluded => _settings.ShowcaseExcluded;

        public int ShowcaseSecondsEach => _settings.ShowcaseSecondsEach;

        /// <summary>The orientation the guide animation shows while it's being adjusted (it isn't saved until it's right).</summary>
        public TreeOrientation GuideOrientation
        {
            get => _guideOrientation;
            set => _guideOrientation = value;
        }

        /// <summary>Whether the orientation guide animation is on the tree.</summary>
        public bool GuideRunning
        {
            get => _guideRunning;
            set => _guideRunning = value;
        }
        private volatile bool _guideRunning;

        /// <summary>Raised after settings are updated and saved.</summary>
        public event Action? SettingsChanged;

        /// <summary>Changes the settings (made sensible, e.g. there's always a palette in use) and saves them.</summary>
        public TreeSettings Update(Action<TreeSettings> change)
        {
            TreeSettings result;
            lock (_lock)
            {
                var updated = Copy(_settings);
                change(updated);
                Tidy(updated);
                Save(updated);
                _settings = updated;
                _palette = CreatePalette(updated);
                _ownColours = CreateOwnColours(updated);
                _animationSpeeds = CreateAnimationSpeeds(updated);
                if (updated.DimmestLevel != _client.DimmestLevel || updated.SwitchOffBelowPercent / 100.0 != _client.SwitchOffBelow)
                {
                    _client.SetDimmestLevel(updated.DimmestLevel, updated.SwitchOffBelowPercent / 100.0);
                }
                result = Copy(updated);
            }
            SettingsChanged?.Invoke();
            return result;
        }

        private TreeSettings Load()
        {
            var settings = new TreeSettings();
            try
            {
                if (File.Exists(_path))
                {
                    settings = JsonSerializer.Deserialize<TreeSettings>(File.ReadAllText(_path), JsonOptions) ?? new TreeSettings();
                }
            }
            catch (Exception ex)
            {
                // Keep the file (it's only replaced when the settings are next saved) and use the defaults for now
                _logger.LogWarning(ex, "Couldn't read the settings in {Path}, so the defaults are being used.", _path);
                settings = new TreeSettings();
            }
            Upgrade(settings);
            Tidy(settings);
            return settings;
        }

        /// <summary>Brings settings saved by an older version of the app up to date.</summary>
        private static void Upgrade(TreeSettings settings)
        {
            if (settings.Version < 1)
            {
                // Particle Fireworks replaced the classic Fireworks and took its name, so whether Particle Fireworks was left
                // out of the Showcase, and its speed, are now Fireworks' (the classic Fireworks' go). Colours chosen for the
                // classic Fireworks stay: the new one has a rocket and bursts too.
                Rename(settings, "ParticleFireworks", "Fireworks");
            }
            if (settings.Version < 2)
            {
                // Snake became three snakes: the colour chosen for its body is now the first snake's (their heads are paler
                // versions of their colours, so there's no colour for the head any more)
                foreach (var (animation, snake) in settings.AnimationColours ?? [])
                {
                    if (!string.Equals(animation?.Trim(), "Snake", StringComparison.OrdinalIgnoreCase) || snake?.Colours == null) continue;
                    var body = snake.Colours.FirstOrDefault(c => string.Equals(c.Key?.Trim(), "Body", StringComparison.OrdinalIgnoreCase)).Value;
                    foreach (var role in snake.Colours.Keys.Where(r => r?.Trim() is { } name &&
                                 (name.Equals("Body", StringComparison.OrdinalIgnoreCase) || name.Equals("Head", StringComparison.OrdinalIgnoreCase))).ToList())
                    {
                        snake.Colours.Remove(role);
                    }
                    if (body != null) snake.Colours["First snake"] = body;
                }
            }
            if (settings.Version < 3)
            {
                // Snake is back to one snake: its colour is what "First snake" was
                foreach (var (animation, snake) in settings.AnimationColours ?? [])
                {
                    if (!string.Equals(animation?.Trim(), "Snake", StringComparison.OrdinalIgnoreCase) || snake?.Colours == null) continue;
                    var first = snake.Colours.FirstOrDefault(c => string.Equals(c.Key?.Trim(), "First snake", StringComparison.OrdinalIgnoreCase)).Value;
                    foreach (var role in snake.Colours.Keys.Where(r => r?.Trim() is { } name &&
                                 (name.Equals("First snake", StringComparison.OrdinalIgnoreCase) ||
                                  name.Equals("Second snake", StringComparison.OrdinalIgnoreCase) ||
                                  name.Equals("Third snake", StringComparison.OrdinalIgnoreCase))).ToList())
                    {
                        snake.Colours.Remove(role);
                    }
                    if (first != null) snake.Colours["Snake"] = first;
                }
            }
            settings.Version = SettingsVersion;
        }

        /// <summary>
        /// Moves whether an animation's left out of the Showcase, and its speed, to its new name, replacing those of an
        /// animation that had that name before.
        /// </summary>
        private static void Rename(TreeSettings settings, string from, string to)
        {
            static bool Is(string? name, string animation) => string.Equals(name?.Trim(), animation, StringComparison.OrdinalIgnoreCase);

            if (settings.ShowcaseExcluded is { } excluded)
            {
                var leftOut = excluded.Any(name => Is(name, from));
                excluded.RemoveAll(name => Is(name, from) || Is(name, to));
                if (leftOut) excluded.Add(to);
            }
            if (settings.AnimationSpeeds is { } speeds)
            {
                var moving = speeds.Where(s => Is(s.Key, from)).Select(s => s.Value).Take(1).ToList();
                foreach (var key in speeds.Keys.Where(k => Is(k, from) || Is(k, to)).ToList()) speeds.Remove(key);
                if (moving.Count > 0) speeds[to] = moving[0];
            }
        }

        private void Save(TreeSettings settings)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, JsonOptions));
            File.Move(temporary, _path, overwrite: true);
        }

        private static TreeSettings Copy(TreeSettings settings) =>
            JsonSerializer.Deserialize<TreeSettings>(JsonSerializer.Serialize(settings, JsonOptions), JsonOptions)!;

        private static PaletteSettings? ActivePaletteSettings(TreeSettings settings) =>
            settings.Palettes.FirstOrDefault(p => string.Equals(p.Name, settings.ActivePalette, StringComparison.OrdinalIgnoreCase));

        private static PaletteSampler CreatePalette(TreeSettings settings)
        {
            var palette = ActivePaletteSettings(settings);
            return palette == null ? PaletteSampler.Rainbow : PaletteSampler.FromHex(palette.Colours, palette.Blend);
        }

        private static Dictionary<string, Dictionary<string, Rgb>> CreateOwnColours(TreeSettings settings)
        {
            var own = new Dictionary<string, Dictionary<string, Rgb>>(StringComparer.OrdinalIgnoreCase);
            foreach (var (animation, colours) in settings.AnimationColours.Where(a => a.Value.OwnColours))
            {
                var parsed = new Dictionary<string, Rgb>();
                foreach (var (role, hex) in colours.Colours)
                {
                    if (PaletteSampler.TryParseHex(hex, out var colour)) parsed[role] = colour;
                }
                own[animation] = parsed;
            }
            return own;
        }

        private static Dictionary<string, float> CreateAnimationSpeeds(TreeSettings settings)
        {
            var speeds = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
            foreach (var (animation, speed) in settings.AnimationSpeeds)
            {
                speeds[animation] = (float)speed;
            }
            return speeds;
        }

        private static string NormaliseHex(string hex) => "#" + hex.Trim().TrimStart('#').ToUpperInvariant();

        /// <summary>Makes the settings sensible: valid colours, unique palette names, a palette in use, and so on.</summary>
        private static void Tidy(TreeSettings settings)
        {
            settings.FrontDirection = ((settings.FrontDirection % 360) + 360) % 360;
            settings.DimmestLevel = Math.Clamp(settings.DimmestLevel, 0, 255);
            settings.SwitchOffBelowPercent = Math.Clamp(settings.SwitchOffBelowPercent, 10, 100);
            settings.ShowcaseSecondsEach = Math.Clamp(settings.ShowcaseSecondsEach, 5, 600);
            settings.SpeedStepPercent = Math.Clamp(settings.SpeedStepPercent, MinSpeedStepPercent, MaxSpeedStepPercent);
            settings.NewYearStartTime = NewYearSchedule.TryParseStartTime(settings.NewYearStartTime, out var start)
                ? start.ToString("HH:mm") : "23:50";
            settings.NewYearFireworksMinutes = Math.Clamp(settings.NewYearFireworksMinutes, 1, 120);
            settings.NewYearTimeZone = string.IsNullOrWhiteSpace(settings.NewYearTimeZone) ? "Europe/London" : settings.NewYearTimeZone.Trim();
            settings.NewYearOffsetSeconds = double.IsFinite(settings.NewYearOffsetSeconds) ? Math.Clamp(settings.NewYearOffsetSeconds, -120, 120) : 0;
            settings.ShowcaseExcluded = (settings.ShowcaseExcluded ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct().ToList();

            settings.Palettes = (settings.Palettes ?? []).Where(p => p != null).ToList();
            if (settings.Palettes.Count == 0)
            {
                settings.Palettes = TreeSettings.DefaultPalettes();
            }
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var palette in settings.Palettes)
            {
                palette.Colours = (palette.Colours ?? []).Where(c => PaletteSampler.TryParseHex(c, out _)).Select(NormaliseHex).ToList();
                if (palette.Colours.Count == 0) palette.Colours = ["#FFFFFF"];
                palette.Blend = Math.Clamp(palette.Blend, 0, 1);
                palette.Message = (palette.Message ?? "").Trim();
                var name = string.IsNullOrWhiteSpace(palette.Name) ? "Palette" : palette.Name.Trim();
                var unique = name;
                for (var n = 2; !names.Add(unique); n++) unique = $"{name} {n}";
                palette.Name = unique;
            }
            settings.ActivePalette = (ActivePaletteSettings(settings) ?? settings.Palettes[0]).Name;

            // Animations' own colours: valid colours only (and one entry per animation, whatever the case of its name)
            var animationColours = new Dictionary<string, AnimationColourSettings>(StringComparer.OrdinalIgnoreCase);
            foreach (var (animation, entry) in settings.AnimationColours ?? [])
            {
                if (string.IsNullOrWhiteSpace(animation) || entry == null || animationColours.ContainsKey(animation.Trim())) continue;
                var colours = new Dictionary<string, string>();
                foreach (var (role, hex) in entry.Colours ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(role) && PaletteSampler.TryParseHex(hex, out _)) colours[role.Trim()] = NormaliseHex(hex);
                }
                animationColours[animation.Trim()] = new AnimationColourSettings { OwnColours = entry.OwnColours, Colours = colours };
            }
            settings.AnimationColours = animationColours;

            // Animations' speeds: valid finite multipliers clamped to [MinSpeed, MaxSpeed] (1 is the default, so omit it)
            var animationSpeeds = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (var (animation, speed) in settings.AnimationSpeeds ?? [])
            {
                if (string.IsNullOrWhiteSpace(animation) || double.IsNaN(speed) || double.IsInfinity(speed)) continue;
                var key = animation.Trim();
                if (animationSpeeds.ContainsKey(key)) continue;
                var clamped = Math.Round(Math.Clamp(speed, MinSpeed, MaxSpeed), 2);
                if (Math.Abs(clamped - 1.0) >= 0.005) animationSpeeds[key] = clamped;
            }
            settings.AnimationSpeeds = animationSpeeds;
        }
    }
}
