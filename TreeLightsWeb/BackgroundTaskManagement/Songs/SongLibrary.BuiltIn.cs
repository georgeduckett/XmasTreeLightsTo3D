using System.Globalization;
using static TreeLightsWeb.BackgroundTaskManagement.Songs.SongLooks;
using static TreeLightsWeb.BackgroundTaskManagement.Songs.SongMoments;

namespace TreeLightsWeb.BackgroundTaskManagement.Songs
{
    // The songs that come with the app
    public sealed partial class SongLibrary
    {
        /// <summary>
        /// The songs that come with the app. Their beats per minute are the records' tempos, but where the beat starts in each
        /// video isn't checked (Tuned is false), so tap along on the page once to line them up.
        /// </summary>
        private static List<Song> BuiltInSongs() =>
        [
            new()
            {
                Id = "six", Title = "Six", Artist = "SIX the Musical", Group = MusicalsGroup, VideoId = "AgEJK6Vk8Ro", Bpm = 135,
                // The six queens' colours: Catherine of Aragon's gold, Anne Boleyn's green, Jane Seymour's white, Anna of
                // Cleves' red, Katherine Howard's pink and Catherine Parr's blue
                Colours = ["#FFB000", "#10D040", "#E8E8FF", "#FF1010", "#FF40B0", "#1848FF"],
                Looks = [TakeTurns, Pulse, Spin, Rise, Sparkle, Spiral, Fill, Finale],
            },
            new()
            {
                Id = "the-greatest-show", Title = "The Greatest Show", Artist = "The Greatest Showman", Group = MusicalsGroup,
                VideoId = "NyVYXRD1Ans", Bpm = 157,
                Colours = ["#FFB020", "#E01020", "#FFFFFF", "#FF6000"],
                Looks = [Bounce, Pulse, Spin, Fireworks, Rise, Fill, Finale],
            },
            new()
            {
                Id = "this-is-me", Title = "This Is Me", Artist = "The Greatest Showman", Group = MusicalsGroup,
                VideoId = "wEJd2RyGm8Q", Bpm = 95,
                Colours = ["#A020F0", "#FF2080", "#FFC030", "#4040FF"],
                Looks = [Glow, Pulse, Rise, Fill, Sparkle, Spin, Finale],
            },
            new()
            {
                Id = "mamma-mia", Title = "Mamma Mia", Artist = "ABBA (Mamma Mia!)", Group = MusicalsGroup,
                VideoId = "iaWxBOBVFVI", Bpm = 137,
                Colours = ["#1060FF", "#FFFFFF", "#FFD020", "#20C0FF"],
                Looks = [Pulse, Spiral, Bounce, Sparkle, Spin, Rise],
            },
            new()
            {
                Id = "youre-the-one-that-i-want", Title = "You're the One That I Want", Artist = "Grease", Group = MusicalsGroup,
                VideoId = "e__Pp4FxsjU", Bpm = 107,
                Colours = ["#FF40A0", "#FF1020", "#20E0FF", "#FFFFFF"],
                Looks = [Bounce, Spin, Pulse, TakeTurns, Rise, Sparkle],
            },
            new()
            {
                // The film soundtrack's version. Green for Elphaba, pink for Glinda, both when they sing together, and torch
                // orange for the crowd at the end. The times are where the lines start in the soundtrack (from its timed
                // lyrics); the moments land just after, on the words they're for.
                Id = "defying-gravity", Title = "Defying Gravity", Artist = "Wicked (Cynthia Erivo and Ariana Grande)", Group = MusicalsGroup,
                VideoId = "qeqj5GnoFUY", Bpm = 117, FirstBeat = T("1:56.09"),
                Colours = [Elphaba, Glinda],
                Sections =
                [
                    S("0:00", Glow, "Glinda", Pinks),
                    S("0:05.86", Pulse, "Glinda: I hope you're happy", Pinks),
                    S("0:13.38", Pulse, "Elphaba: I hope you're happy too", Greens),
                    S("0:22.59", Spin, "Both", Both),
                    S("0:39.71", Glow, "Glinda: Elphie, listen to me", Pinks),
                    S("1:00.53", Glow, "Elphaba", Greens),
                    S("1:24.60", Sparkle, "Elphaba: Something has changed", Greens),
                    S("1:47.34", Fill, "Elphaba: Too late for second-guessing", Greens),
                    S("1:56.09", Rise, "Elphaba: Defying gravity", Greens),
                    S("2:22.99", Glow, "Glinda: Can't I make you understand?", Pinks),
                    S("2:27.47", Bounce, "Elphaba: I'm through accepting limits", Greens),
                    S("2:53.64", Spiral, "Elphaba: I'd sooner buy defying gravity", Greens),
                    S("3:12.80", TakeTurns, "Elphaba: Come with me", Both),
                    S("3:30.85", Pulse, "Together", Both),
                    S("3:43.60", Rise, "Just you and I", Both),
                    S("3:57.23", Spin, "They'll never bring us down", Both),
                    S("4:13.40", Glow, "Are you coming?", Both),
                    S("4:21.36", Pulse, "Glinda: I hope you're happy", Pinks),
                    S("4:28.72", Pulse, "Elphaba: You too", Greens),
                    S("4:33.33", TakeTurns, "Both: I hope you're happy", Both),
                    S("4:49.00", Glow, "My friend", Both),
                    S("4:55.63", Pulse, "Glinda: Leave her alone!", ["#FF3CA0", "#FF7010"]),
                    S("5:07.14", Fill, "Elphaba: So if you care to find me", Greens),
                    S("5:13.87", Rise, "Elphaba: Everyone deserves the chance to fly", Greens),
                    S("5:21.78", Spiral, "Elphaba: Flying free", Greens),
                    S("5:34.58", Rise, "Elphaba: Defying gravity", Greens),
                    S("5:46.63", Fill, "Elphaba: Match them in renown", Greens),
                    S("6:03.26", Spin, "Elphaba: Unlimited", Greens),
                    S("6:29.08", Rise, "Elphaba: Nobody in all of Oz", Greens),
                    S("6:48.11", Sparkle, "Crowd: Look at her, she's wicked!", Torches),
                    S("7:01.26", Finale, "Elphaba", Greens),
                    S("7:22.84", Glow, "", Greens),
                ],
                Moments =
                [
                    M("0:27.4", Shine, Both),
                    M("1:56.6", Sparkles),
                    M("2:14.2", Shine),
                    M("2:54.2", Sparkles),
                    M("3:18.0", Shine, Both),
                    M("3:57.8", Sparkles, Both),
                    M("5:04.0", Burst, Pinks),
                    M("5:11.2", LiftOff, Greens),
                    M("5:41.2", Sparkles),
                    M("6:03.6", Shine, Greens),
                    M("6:12.6", Shine, Greens),
                    M("6:21.3", LiftOff, Greens),
                    M("6:46.4", Shine, Pinks),
                    M("6:51.8", Drop, Torches),
                    M("6:57.5", Drop, Torches),
                    M("7:01.4", LiftOff, Greens),
                    M("7:05.2", Drop, Torches),
                    M("7:18.4", Drop, Torches),
                    M("7:23.0", Shine, Greens),
                ],
            },
            new()
            {
                // The film soundtrack's version. Purple for Riff Raff, red for Magenta, gold for Columbia, everyone's
                // colours swirling in the chorus, and the dance steps acted out on the front of the tree. The times are
                // where the lines start (from its timed lyrics); the steps land just after, on "left", "right" and so on.
                Id = "time-warp", Title = "Time Warp", Artist = "The Rocky Horror Picture Show", Group = MusicalsGroup,
                VideoId = "sIn3lkxcqWY", Bpm = 87, FirstBeat = T("0:44.66"),
                Colours = [RiffRaff[0], Magenta[0], Columbia[0], "#FFFFFF"],
                Sections =
                [
                    S("0:00", Glow, "", RiffRaff),
                    S("0:05.23", Sparkle, "Riff Raff: It's astounding", RiffRaff),
                    S("0:33.66", Fill, "Riff Raff", RiffRaff),
                    S("0:38.16", Pulse, "Magenta", Magenta),
                    S("0:44.66", Spiral, "Let's do the Time Warp again!"),
                    S("0:54.69", Glow, "The dance", DanceColours),
                    S("1:13.12", Spiral, "Let's do the Time Warp again!"),
                    S("1:23.50", Glow, "Magenta: It's so dreamy", Magenta),
                    S("1:51.03", Sparkle, "Riff Raff", RiffRaff),
                    S("1:55.57", Pulse, "Magenta", Magenta),
                    S("2:02.12", Spiral, "Let's do the Time Warp again!"),
                    S("2:12.88", Bounce, "Columbia: Walking down the street", Columbia),
                    S("2:29.36", Spin, "Let's do the Time Warp again!"),
                    S("2:39.23", Glow, "The dance", DanceColours),
                    S("2:57.53", Finale, "Let's do the Time Warp again!"),
                    S("3:12.00", Glow, ""),
                ],
                Moments =
                [
                    M("0:45.0", Sparkles),
                    ..DanceSteps("0:54.69", "0:58.13", "1:00.95", "1:03.64", "1:06.48", "1:09.13"),
                    M("1:13.4", Sparkles),
                    M("2:02.4", Sparkles),
                    M("2:29.6", Sparkles),
                    ..DanceSteps("2:39.23", "2:42.84", "2:45.67", "2:48.35", "2:51.09", "2:53.78"),
                    M("2:57.8", Burst),
                ],
            },
            new()
            {
                Id = "all-i-want-for-christmas", Title = "All I Want for Christmas Is You", Artist = "Mariah Carey", Group = ChristmasGroup,
                VideoId = "yXQViqx6GMY", Bpm = 150,
                Colours = ["#FF1020", "#FFFFFF", "#10C040", "#FFC020"],
                Looks = [Pulse, Bounce, Spin, Sparkle, Rise, Fireworks, Spiral, Finale],
            },
            new()
            {
                Id = "rockin-around-the-christmas-tree", Title = "Rockin' Around the Christmas Tree", Artist = "Brenda Lee", Group = ChristmasGroup,
                VideoId = "wFHGnd3WZXY", Bpm = 141,
                Colours = ["#FF1020", "#10C040", "#FFFFFF", "#FFC020"],
                Looks = [Bounce, Spin, Sparkle, TakeTurns, Pulse],
            },
            new()
            {
                Id = "dont-stop-me-now", Title = "Don't Stop Me Now", Artist = "Queen", Group = PartyGroup,
                VideoId = "HgzGwKwLmgM", Bpm = 156,
                Colours = ["#FFC020", "#FF2010", "#FFFFFF", "#8020FF"],
                Looks = [Rise, Spiral, Pulse, Fireworks, Spin, Fill, Finale],
            },
        ];
        // Defying Gravity's colours: Elphaba's green, Glinda's pink, and the crowd's torches
        private const string Elphaba = "#10E030", Glinda = "#FF3CA0";
        private static readonly string[] Greens = [Elphaba, "#70FF50"], Pinks = [Glinda, "#FFA0E0"], Both = [Elphaba, Glinda],
                                         Torches = ["#FF6010", "#FFC020", Elphaba];

        // Time Warp's: Riff Raff's purple, Magenta's red, Columbia's gold, and the dance's
        private static readonly string[] RiffRaff = ["#8020FF", "#4030C0"], Magenta = ["#FF1020", "#FF5070"],
                                         Columbia = ["#FFB000", "#FFE070"], DanceColours = ["#FF1020", "#FFB000", "#8020FF"];

        /// <summary>The Time Warp's dance steps, each just after the start of its line (on the word it's about).</summary>
        private static IEnumerable<SongMoment> DanceSteps(string jump, string step, string hips, string knees, string thrust, string insane) =>
        [
            M(jump, SweepLeft, offset: 1.0),
            M(step, SweepRight, offset: 0.9),
            M(hips, Sides, offset: 0.9),
            M(knees, Squeeze, offset: 1.0),
            M(thrust, Burst, offset: 1.2),
            M(insane, Sparkles, offset: 1.0),
        ];

        /// <summary>Seconds from "m:ss.xx".</summary>
        private static double T(string time)
        {
            var parts = time.Split(':');
            return int.Parse(parts[0], CultureInfo.InvariantCulture) * 60 + double.Parse(parts[1], CultureInfo.InvariantCulture);
        }

        private static SongSection S(string start, string look, string? label = null, string[]? colours = null) =>
            new() { Start = T(start), Look = look, Label = string.IsNullOrEmpty(label) ? null : label, Colours = colours?.ToList() };

        private static SongMoment M(string time, string kind, string[]? colours = null, double offset = 0) =>
            new() { Time = Math.Round(T(time) + offset, 2), Kind = kind, Colours = colours?.ToList() };
    }
}
