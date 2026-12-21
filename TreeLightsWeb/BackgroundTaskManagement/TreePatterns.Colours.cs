using TreeLightsWeb.BackgroundTaskManagement.Effects;
using WLEDInterface;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.ColourRole;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    // The animations that can be given their own colours on the Configuration page, and what their colours are called.
    // Without their own colours they use their usual ones: from the palette in use for most (Snake's apple is its first
    // colour, say), or, for Fire, Lightning, Snowfall and Orbiting Sun, colours of their own whatever the palette.
    public partial class TreePatterns
    {
        /// <summary>
        /// The snake's usual colour: the palette's second colour (or a darker version of its colour for a one-colour palette).
        /// </summary>
        private static Rgb SnakeBody(PaletteSampler palette) => palette.Count > 1 ? palette[1] : palette[0] * 0.5f;

        private static ColourRole[] Halves() => [FromPalette("One half", p => p[0]), FromPalette("Other half", p => p[1])];

        private static readonly ColourScheme RotateAroundAxisColours = new(nameof(RotateAroundAxis), "Rotate Around Axis", Halves());
        private static readonly ColourScheme RotateDynamicColours = new(nameof(RotateDynamic), "Rotate Dynamic", Halves());
        private static readonly ColourScheme BallsColours = new(nameof(Balls), "Balls",
            [FromPalette("First ball", p => p[0]), FromPalette("Second ball", p => p[1]), FromPalette("Third ball", p => p[2])]);
        private static readonly ColourScheme SnakeColours = new(nameof(Snake), "Snake",
            [FromPalette("Snake", SnakeBody), FromPalette("Apple", p => p[0])]);
        private static readonly ColourScheme LighthouseColours = new(nameof(Lighthouse), "Lighthouse", [ThroughPalette("Beam")]);
        private static readonly ColourScheme FireColours = new(nameof(Fire), "Fire",
            [Fixed("Heart of the fire", "#FFFF66"), Fixed("Flames", "#FFE500"), Fixed("Flame tips", "#F51200")]);
        private static readonly ColourScheme SpinningCubeColours = new(nameof(SpinningCube), "Spinning Cube", [ThroughPalette("Cube")]);
        private static readonly ColourScheme LightningColours = new(nameof(Lightning), "Lightning",
            [Fixed("Bolt", "#B3BFFF")]);
        private static readonly ColourScheme SnowfallColours = new(nameof(Snowfall), "Snowfall",
            [Fixed("Snowflakes", "#D9E6FF"), Fixed("Settled snow", "#D9E6FF")]);
        private static readonly ColourScheme OrbitingSunColours = new(nameof(OrbitingSun), "Orbiting Sun",
            [Fixed("Sunlight", "#FFB84D"), Fixed("Night side", "#05081F")]);
        private static readonly ColourScheme SloshingLiquidColours = new(nameof(SloshingLiquid), "Sloshing Liquid",
            [ThroughPalette("Liquid"), Fixed("Foam", "#FFFFFF")]);
        private static readonly ColourScheme FairiesColours = new(nameof(Fairies), "Fairies",
            [FromPalette("First fairy", p => p[0]), FromPalette("Second fairy", p => p[1]), FromPalette("Third fairy", p => p[2])]);
        private static readonly ColourScheme FireworksColours = new(nameof(Fireworks), "Fireworks",
            [Fixed("Rocket", "#FFD999"), ThroughPalette("Bursts"), Fixed("Gold", "#FFC759"), Fixed("Embers", "#FF590D")]);
        private static readonly ColourScheme LavaLampColours = new(nameof(LavaLamp), "Lava Lamp",
            [FromPalette("Wax", p => p[0]), FromPalette("Liquid", p => p.Count > 1 ? p[1] : new Rgb(0.55f, 0, 1))]);
        private static readonly ColourScheme ScrollingTextColours = new(nameof(ScrollingText), "Scrolling Text", [ThroughPalette("Letters")]);
        private static readonly ColourScheme MusicColours = new(nameof(MusicReactive), "Music",
            [ThroughPalette("Liquid"), ThroughPalette("Ripples", p => Rgb.Lerp(p[1], Rgb.White, 0.3f)), Fixed("Foam", "#E6F2FF"), Fixed("Sparkles", "#FFFFFF")]);
        private static readonly ColourScheme TiltPlaneColours = new(nameof(TiltPlane), "Tilt Plane", Halves());
        private static readonly ColourScheme LightsaberColours = new(nameof(Lightsaber), "Lightsaber",
            [Fixed("Blade", "#00C8FF"), Fixed("Hot edge", "#FF4500")]);
        private static readonly ColourScheme SprayPaintColours = new(nameof(SprayPaint), "Spray Paint", [Fixed("Cursor", "#FFFFFF")]);
        private static readonly ColourScheme MagicWandColours = new(nameof(MagicWand), "Magic Wand",
            [Fixed("Wand", "#B98CFF"), ThroughPalette("Bursts"), Fixed("Glitter", "#FFD27F")]);
        private static readonly ColourScheme FirefighterColours = new(nameof(Firefighter), "Firefighter",
            [Fixed("Heart of the fire", "#FFFF66"), Fixed("Flames", "#FFE500"), Fixed("Flame tips", "#F51200"),
             Fixed("Water", "#1E90FF"), Fixed("Steam", "#E8EEF5")]);
        private static readonly ColourScheme RocketLauncherColours = new(nameof(RocketLauncher), "Rocket Launcher",
            [Fixed("Rocket", "#FFD999"), ThroughPalette("Bursts"), Fixed("Gold", "#FFC759"), Fixed("Embers", "#FF590D")]);
        private static readonly ColourScheme LightningStrikeColours = new(nameof(LightningStrike), "Lightning Strike",
            [Fixed("Bolt", "#B3BFFF"), Fixed("Impact", "#FFB347")]);
        private static readonly ColourScheme TargetPracticeColours = new(nameof(TargetPractice), "Target Practice",
            [ThroughPalette("Targets"), Fixed("Crosshair", "#FFFFFF"), Fixed("Miss", "#FF2000")]);
        private static readonly ColourScheme BrickBreakerColours = new(nameof(BrickBreaker), "Brick Breaker",
            [ThroughPalette("Bricks"), Fixed("Paddle", "#40C8FF"), Fixed("Ball", "#FFFFFF"), Fixed("Miss", "#FF2000"),
             Fixed("Top brick", "#FFC759")]);

        /// <summary>The animations that can be given their own colours, in the order the Configuration page lists them.</summary>
        public static IReadOnlyList<ColourScheme> ColourSchemes { get; } =
        [
            RotateAroundAxisColours, RotateDynamicColours, BallsColours, SnakeColours, LighthouseColours, FireColours,
            SpinningCubeColours, LightningColours, SnowfallColours, OrbitingSunColours, SloshingLiquidColours, FairiesColours,
            FireworksColours, LavaLampColours, ScrollingTextColours, MusicColours, TiltPlaneColours, LightsaberColours,
            SprayPaintColours, MagicWandColours, FirefighterColours, RocketLauncherColours,
            LightningStrikeColours, TargetPracticeColours, BrickBreakerColours,
        ];

        public static ColourScheme? FindColourScheme(string? name) =>
            ColourSchemes.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>The animation with the given name (one with a <see cref="ColourScheme"/>), to show it on the tree.</summary>
        public Func<WledTreeClient, CancellationToken, ValueTask>? AnimationWithColours(string name) => FindColourScheme(name)?.Name switch
        {
            nameof(RotateAroundAxis) => RotateAroundAxis,
            nameof(RotateDynamic) => RotateDynamic,
            nameof(Balls) => Balls,
            nameof(Snake) => Snake,
            nameof(Lighthouse) => Lighthouse,
            nameof(Fire) => Fire,
            nameof(SpinningCube) => SpinningCube,
            nameof(Lightning) => Lightning,
            nameof(Snowfall) => Snowfall,
            nameof(OrbitingSun) => OrbitingSun,
            nameof(SloshingLiquid) => SloshingLiquid,
            nameof(Fairies) => Fairies,
            nameof(Fireworks) => Fireworks,
            nameof(LavaLamp) => LavaLamp,
            nameof(ScrollingText) => (client, cancellationToken) => ScrollingText(client, cancellationToken, null),
            nameof(MusicReactive) => MusicReactive,
            nameof(TiltPlane) => TiltPlane,
            nameof(Lightsaber) => Lightsaber,
            nameof(SprayPaint) => SprayPaint,
            nameof(MagicWand) => MagicWand,
            nameof(Firefighter) => Firefighter,
            nameof(RocketLauncher) => RocketLauncher,
            nameof(LightningStrike) => LightningStrike,
            nameof(TargetPractice) => TargetPractice,
            nameof(BrickBreaker) => BrickBreaker,
            _ => null,
        };
    }
}
