using static TreeLightsWeb.BackgroundTaskManagement.Songs.SongLooks;

namespace TreeLightsWeb.BackgroundTaskManagement.Songs
{
    // The songs that come with the app
    public sealed partial class SongLibrary
    {
        /// <summary>
        /// The songs that come with the app. Their beats, sections and moments are in SongData/(id).json, worked out from
        /// the audio of each video (see tools/SongAnalysis); the beats per minute here are only used without one.
        /// </summary>
        private static List<Song> BuiltInSongs() =>
        [
            new()
            {
                Id = "six", Title = "Ex-Wives", Artist = "SIX the Musical", Group = MusicalsGroup, VideoId = "AgEJK6Vk8Ro", Bpm = 135,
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
                VideoId = "wEJd2RyGm8Q", Bpm = 96,
                Colours = ["#A020F0", "#FF2080", "#FFC030", "#4040FF"],
                Looks = [Glow, Pulse, Rise, Fill, Sparkle, Spin, Finale],
            },
            new()
            {
                Id = "mamma-mia", Title = "Mamma Mia", Artist = "ABBA (Mamma Mia!)", Group = MusicalsGroup,
                VideoId = "iaWxBOBVFVI", Bpm = 136,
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
                // The film soundtrack's version: green for Elphaba, pink for Glinda (see tools/SongAnalysis/choreography.py)
                Id = "defying-gravity", Title = "Defying Gravity", Artist = "Wicked (Cynthia Erivo and Ariana Grande)", Group = MusicalsGroup,
                VideoId = "qeqj5GnoFUY", Bpm = 101,
                Colours = ["#10E030", "#FF3CA0"],
            },
            new()
            {
                // The film's longer version: purple for Riff Raff, red for Magenta, gold for Columbia, and the dance
                // steps acted out on the front of the tree
                Id = "time-warp", Title = "Time Warp", Artist = "The Rocky Horror Picture Show", Group = MusicalsGroup,
                VideoId = "sIn3lkxcqWY", Bpm = 89,
                Colours = ["#8020FF", "#FF1020", "#FFB000", "#FFFFFF"],
            },
            new()
            {
                Id = "all-i-want-for-christmas", Title = "All I Want for Christmas Is You", Artist = "Mariah Carey", Group = ChristmasGroup,
                VideoId = "yXQViqx6GMY", Bpm = 152,
                Colours = ["#FF1020", "#FFFFFF", "#10C040", "#FFC020"],
                Looks = [Pulse, Bounce, Spin, Sparkle, Rise, Fireworks, Spiral, Finale],
            },
            new()
            {
                Id = "rockin-around-the-christmas-tree", Title = "Rockin' Around the Christmas Tree", Artist = "Brenda Lee", Group = ChristmasGroup,
                VideoId = "wFHGnd3WZXY", Bpm = 140,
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
    }
}
