namespace TreeLightsWeb.Models
{
    /// <summary>
    /// What the shared phone-control page (Views/Home/PhoneEffect.cshtml) shows for one of the phone-controlled animations:
    /// how to play it, what the press-anywhere button is called, and whether it needs a Recenter button (for ones you point).
    /// </summary>
    public sealed record PhoneEffectPageModel(
        string Name, string Title, string Instructions, string ButtonLabel, string ButtonHint, bool Pointing, string Preview)
    {
        public string StartUrl => $"/Home/Start{Name}";

        /// <summary>Whether it's a game, with a score (and a clock or lives) for the page to show.</summary>
        public bool IsGame => Preview is "game" or "bricks";

        public static PhoneEffectPageModel For(string name) => name switch
        {
            "SprayPaint" => new(name, "Spray Paint",
                "Stand in front of the tree and point the top of your phone at it like a spray can. Press and hold the screen to spray paint " +
                "onto the lights. Pick a colour at the top of the screen, or twist the phone (roll it round the way it's pointing) to change " +
                "colour as you go. Give it a " +
                "hard shake to wipe the tree clean.",
                "Spray", "Press and hold anywhere to spray", Pointing: true, Preview: "paint"),
            "MagicWand" => new(name, "Magic Wand",
                "Stand in front of the tree and point the top of your phone at it like a wand: a glowing orb follows where you point. " +
                "Press and hold the screen to charge a spell and let go to fire it. The longer you charge, the bigger the burst. A quick tap or " +
                "a sharp flick of the phone fires a small one.",
                "Charge", "Press and hold anywhere to charge, let go to fire", Pointing: true, Preview: "wand"),
            "Firefighter" => new(name, "Firefighter",
                "The tree's on fire! Stand in front of it and point the top of your phone at it like a fire hose. Press and hold the screen " +
                "to spray water: the flames go out where it hits, but they creep back from the fire still burning nearby. Put the " +
                "whole tree out to win, and it'll light up again for another go.",
                "Spray", "Press and hold anywhere to spray water", Pointing: true, Preview: "hose"),
            "RocketLauncher" => new(name, "Rocket Launcher",
                "Stand in front of the tree and point the top of your phone at it: a small marker shows where you're aiming. Tap the " +
                "screen (or flick the phone) to launch a rocket from the bottom of the tree that bursts where you're aiming. Press and " +
                "hold the screen to load a bigger shell and let go to launch it.",
                "Launch", "Tap anywhere to launch, hold for a bigger one", Pointing: true, Preview: "rocket"),
            "LightningStrike" => new(name, "Lightning Strike",
                "Stand in front of the tree and point the top of your phone at it: static crackles where you're aiming. Tap the " +
                "screen (or flick the phone) to call down a bolt of lightning from the top of the tree to that spot. Press and hold " +
                "the screen to build up charge and let go for a bigger strike.",
                "Strike", "Tap anywhere to strike, hold to charge", Pointing: true, Preview: "lightning"),
            "TargetPractice" => new(name, "Target Practice",
                "Targets pop up on the front of the tree. Point the top of your phone at one (a small crosshair shows where you're " +
                "aiming) and tap the screen, or flick the phone, to blast it before it fades. Quick hits score more, and hits in a " +
                "row build a combo. Each round lasts 45 seconds; tap again to play another.",
                "Fire", "Tap anywhere to fire", Pointing: true, Preview: "game"),
            "BrickBreaker" => new(name, "Brick Breaker",
                "Bricks are stacked up the front of the tree, with a paddle along the bottom. Stand in front of the tree and point the " +
                "top of your phone at it: sweep it left and right to slide the paddle. Tap the screen to launch the ball, then keep it " +
                "bouncing up into the bricks. Where it lands on the paddle sets the angle it goes back up at, and you can steer it by " +
                "tilting the phone (twist it round the way it's pointing, right edge down to send the ball right): a faint light " +
                "above the paddle shows which way it'll go. The big gold brick at the very top is worth five times as much, if you can " +
                "get the ball up to it. You have three balls; " +
                "clear every brick for the next level.",
                "Launch", "Tap anywhere to launch the ball", Pointing: true, Preview: "bricks"),
            _ => throw new ArgumentException($"There's no phone page for {name}", nameof(name)),
        };
    }
}
