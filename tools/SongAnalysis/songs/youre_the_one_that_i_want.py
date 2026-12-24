# ---- You're the One That I Want (Grease film soundtrack): Danny electric blue, Sandy pink, the duet choruses in both.
# Line times are the soundtrack's timed lyrics (lrclib, 169 s), which line up with this audio to within about half a
# second (the choruses' loudness jumps and the 1:05 instrumental gap match); who sings what is the song's known order.
# The beat map counts the bouncy eighths (~108 BPM), so a bar here is 2.25 s ----
DANNY, SANDY = ['#1060FF', '#40D0FF'], ['#FF3CA0', '#FFA0E0']
BOTH = [DANNY[0], SANDY[0]]
SPARK = ['#40D0FF', '#FF3CA0', '#FFFFFF']


def choreograph(Song):
    s = Song('youre-the-one-that-i-want')
    x = dict(exact=True)
    # The guitar riff: both colours taking turns, waiting for the singers
    s.section(0, 'TakeTurns', None, BOTH)
    s.section(8.41, 'Voice', 'Danny: I got chills', DANNY, **x)
    s.moment(8.7, 'Sparkles', ['#A0E0FF', '#FFFFFF'])   # a shiver
    s.section(20.78, 'Voice', 'Danny: Electrifying', DANNY)
    s.moment(21.32, 'Sparkles', DANNY)        # "electrifying": the line's sharp attack (onset peak)
    s.section(26.09, 'Voice', 'Sandy: Shape up', SANDY, **x)
    s.section(42.91, 'Swell', 'Danny: All in', DANNY, **x)
    # Chorus 1: the band thumps in
    s.section(46.28, 'Duet', "Both: You're the one that I want", BOTH)
    s.moment(46.28, 'Burst', BOTH)
    s.moment(50.77, 'Sides', SANDY)           # the first "ooh ooh ooh" (loudest beat of the chorus)
    s.moment(60.30, 'Shine', BOTH)            # "oh yes indeed"
    s.section(65.35, 'TakeTurns', 'The riff', BOTH)
    s.section(69.31, 'Voice', "Sandy's verse", SANDY, **x)
    s.section(83.34, 'Swell', 'Sandy', SANDY)
    # Call and answer, line by line
    s.section(86.67, 'Voice', 'Danny: I better shape up', DANNY, **x)
    s.section(89.48, 'Voice', 'Sandy: I need a man', SANDY, **x)
    s.moment(90.62, 'Shine', SANDY)           # her belted "man" (loudness spike)
    s.section(95.66, 'Voice', 'Danny: Proving himself', DANNY, **x)
    s.section(99.59, 'Voice', 'Sandy: Prove it', SANDY, **x)
    s.section(103.52, 'Voice', 'Danny: Are you sure?', DANNY, **x)
    s.section(104.64, 'Swell', 'Both: Sure', BOTH, **x)
    # Chorus 2 into the repeats
    s.section(108.0, 'Duet', "Both: You're the one that I want", BOTH)
    s.moment(108.0, 'Sparkles', SPARK)
    s.moment(110.81, 'Sides', SANDY)          # "ooh ooh ooh"
    s.section(122.02, 'Spin', 'Ooh ooh ooh', BOTH)
    s.moment(122.58, 'Burst', BOTH)           # into the third time round
    s.section(131.02, 'Duet', None, BOTH)
    s.moment(140.54, 'LiftOff', BOTH)         # the last time round: the biggest lift
    s.section(140.54, 'Finale', "Both: You're the one that I want", BOTH, **x)
    s.moment(142.77, 'Sides', SANDY)
    s.section(155.68, 'Duet', 'Fading out', BOTH)
    s.moment(156.24, 'Shine', BOTH)       # the last swell before the fade
    s.section(160.15, 'Glow', None, BOTH)
    s.save()
