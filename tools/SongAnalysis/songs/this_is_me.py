# ---- This Is Me (The Greatest Showman). Starts in the dark (deep red and plum), turns gold and magenta as she stands up
# for herself; the choruses march on the drum, the "oh-oh" chants light the tree tier by tier like a crowd joining in,
# the stripped-back bit is just voices and a stomp on every bar, and the final chorus comes back with a huge hit ----
DARK = ['#A00818', '#5A0838']                 # deep red and plum: the opening, in the shadows
RISING = ['#E01040', '#FF7A10']               # red warming to amber: standing up
DEFIANT = ['#FFB000', '#FF1090']              # gold and magenta: the choruses
CROWD = ['#C00818', '#FF1090', '#FFB000']     # the chants: red, magenta, gold, a tier each
GOLD = ['#FFB000', '#FFE0A0']                 # gold and warm white: the big moments


def choreograph(Song):
    s = Song('this-is-me')
    x = dict(exact=True)
    s.section(0, 'Glow', None, DARK)
    s.section(11.06, 'Glow', 'In the dark', DARK, **x)              # quiet piano, first verse
    s.section(32.6, 'Pulse', 'We are glorious', RISING)             # pre-chorus
    s.section(44.94, 'Rise', 'Sharp words, a flood', RISING)         # chorus, first half, swelling
    s.section(57.42, 'Fill', 'This is me', DEFIANT)
    s.moment(61.55, 'Burst', GOLD)                                   # the drums kick in: "look out, here I come"
    s.section(61.57, 'Bounce', 'Marching to my drum', DEFIANT, **x)
    # Each "this is me" at a chorus's end (lyric cue): a soft Shine that starts with the line and peaks (1.25 s in) on the
    # bar where the title words land
    def title(bar_time):
        s.moment(s.bar(bar_time) - 1.25, 'Shine', GOLD)

    title(74.05)
    s.section(76.56, 'TakeTurns', 'Oh-oh-oh!', CROWD)
    s.moment(76.56, 'Sparkles', CROWD)
    s.section(89.05, 'Fill', 'Building up', RISING)
    s.moment(91.4, 'LiftOff', DEFIANT)                               # the full band's big hit
    s.section(91.4, 'Spin', 'Fire away', DEFIANT, **x)
    s.moment(101.07, 'Burst', GOLD)                                  # bursting through the barricades (drum hit)
    s.section(103.9, 'Rise', 'Reaching for the sun', GOLD)
    s.section(111.5, 'Pulse', 'We are glorious', RISING)
    s.section(121.5, 'Spiral', 'Sharp words, a flood', DEFIANT)
    s.section(136.28, 'Bounce', 'Marching to my drum', DEFIANT, **x)
    s.moment(136.28, 'Burst', GOLD)
    title(149.0)
    s.section(151.5, 'TakeTurns', 'Oh-oh-oh!', CROWD)
    s.moment(151.54, 'Sparkles', CROWD)
    s.section(166.5, 'Pulse', 'Drums', CROWD)                        # the drum break
    s.moment(173.43, 'Burst', CROWD)
    s.moment(180.93, 'Drop', DEFIANT)                                # last drum hit, down to just voices
    s.section(181.53, 'Glow', 'Just voices and stomps', DARK, **x)
    for t in (182.76, 184.99, 187.50, 190.02, 192.48, 194.78):      # a stomp on every bar's third beat
        s.moment(t, 'Sides', RISING)
    s.section(193.6, 'Fill', 'Building up', RISING)
    s.moment(197.75, 'LiftOff', GOLD)                                # the band crashes back in
    s.section(197.75, 'Spin', 'Here I come!', DEFIANT, **x)
    title(210.3)
    s.section(212.81, 'Finale', 'Oh-oh-oh!', CROWD, **x)
    s.moment(212.81, 'Sparkles', CROWD)
    title(227.8)                                                     # the last one, held
    s.section(228.4, 'Glow', None, GOLD, **x)                        # the last note fades away
    s.save()
