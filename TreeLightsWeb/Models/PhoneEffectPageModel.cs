namespace TreeLightsWeb.Models
{
    /// <summary>
    /// What the shared phone-control page (Views/Home/PhoneEffect.cshtml) shows for one of the phone-controlled animations:
    /// how to play it, what its big on-screen button is called, and whether it needs a Recenter button (for ones you point).
    /// </summary>
    public sealed record PhoneEffectPageModel(
        string Name, string Title, string Instructions, string ButtonLabel, string ButtonHint, bool Pointing, string Preview)
    {
        public string StartUrl => $"/Home/Start{Name}";

        public static PhoneEffectPageModel For(string name) => name switch
        {
            "SprayPaint" => new(name, "Spray Paint",
                "Stand in front of the tree and point the top of your phone at it like a spray can. Hold the button to spray paint " +
                "onto the lights. Twist the phone (roll it round the way it's pointing) to change the paint colour, and give it a " +
                "hard shake to wipe the tree clean.",
                "Spray", "Hold to spray", Pointing: true, Preview: "paint"),
            "MagicWand" => new(name, "Magic Wand",
                "Stand in front of the tree and point the top of your phone at it like a wand: a glowing orb follows where you point. " +
                "Hold the button to charge a spell and let go to fire it. The longer you charge, the bigger the burst. A quick tap or " +
                "a sharp flick of the phone fires a small one.",
                "Charge", "Hold to charge, let go to fire", Pointing: true, Preview: "wand"),
            "SnowGlobe" => new(name, "Snow Globe",
                "The tree is a snow globe inside your phone. Hold the phone upright facing the tree and the snow settles at the bottom; " +
                "tip it sideways, forwards or back and the snow slides that way. Shake the phone (or tap the button) to stir it all up.",
                "Shake", "Tap to shake the globe", Pointing: false, Preview: "globe"),
            "SpinTheTree" => new(name, "Spin the Tree",
                "Hold your phone flat, screen up. Hold the button to grab the tree, then turn the phone round like a dial and the " +
                "stripes turn with it. Let go while you're turning to fling them spinning. Tip the phone forwards or back to wind " +
                "the stripes tighter. Grab again to stop it.",
                "Grab", "Hold to grab, turn to spin", Pointing: false, Preview: "spin"),
            _ => throw new ArgumentException($"There's no phone page for {name}", nameof(name)),
        };
    }
}
