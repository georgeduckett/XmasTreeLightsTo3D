# ---- Mamma Mia (ABBA, the original single). ABBA blue and white, with gold for the big hits. The staccato "tick tock"
# piano/marimba gets a soft band of light stepping side to side; every "my, my" in the choruses is two band stabs, so a
# sweep left then a sweep right; each "Mamma mia!" gets a gold sparkle, and the last chorus lifts off ----
BLUE, WHITE, GOLD, ICE = '#1848FF', '#E8F0FF', '#FFB020', '#5080D0'
BLUE_WHITE, BLUE_GOLD, GOLDS, ABBA = [BLUE, WHITE], [BLUE, GOLD], [GOLD, '#FFE080'], [BLUE, WHITE, GOLD]


def choreograph(Song):
    s = Song('mamma-mia')

    def tick_tock(*times):
        # Soft side-to-side steps on the ticking piano (one a bar, gently, in a dim ice blue)
        for n, t in enumerate(times):
            s.moment(t, 'SweepLeft' if n % 2 == 0 else 'SweepRight', [ICE])

    def my_my(first, second):
        # The two "my"s land on two band stabs a beat apart: a band of light each way
        s.moment(first, 'SweepLeft', [WHITE, GOLD])
        s.moment(second, 'SweepRight', [GOLD, WHITE])

    # Intro: the tick-tock piano alone, then the guitars swell in
    s.section(0, 'Aurora', 'Tick tock', [BLUE, ICE])
    tick_tock(2.55, 4.34, 6.09, 7.87)
    s.section(9.66, 'Swell', None, BLUE_WHITE)
    # Verse 1
    s.section(15.0, 'Voice', "I've been cheated", BLUE_WHITE)
    s.moment(15.0, 'Shine', BLUE_WHITE)  # the band comes in
    s.section(29.56, 'Duet', 'Look at me now', BLUE_WHITE)
    s.section(37.6, 'Torches', 'A fire within', ['#FF5008', GOLD], exact=True)
    # "Just one look" / "One more look": the bell-ring hits, then the "woah" build
    s.section(41.37, 'Pulse', 'Just one look', GOLDS, exact=True)
    s.moment(42.64, 'Burst', GOLDS)
    s.moment(46.16, 'Burst', GOLDS)
    s.section(47.93, 'Swell', 'Woah-oh', BLUE_GOLD)
    # Chorus 1: staccato, with the piano ticking under it
    s.section(49.67, 'Duet', 'Mamma mia!', BLUE_GOLD, exact=True)
    s.moment(49.67, 'Sparkles', ABBA)
    my_my(54.47, 54.92)
    my_my(61.45, 61.89)
    s.section(64.56, 'Voice', 'Brokenhearted, blue', [BLUE, ICE])
    s.moment(71.97, 'Sides', [WHITE])  # "why, why"
    s.section(75.03, 'Duet', 'Mamma mia!', BLUE_GOLD)
    s.moment(81.58, 'Burst', ABBA)     # the band's last hit before the piano's alone again
    # Tick tock again, then verse 2
    s.section(82.01, 'Aurora', 'Tick tock', [BLUE, ICE], exact=True)
    tick_tock(83.55, 85.32, 87.07)
    s.section(88.19, 'Voice', 'Angry and sad', ['#FF2840', BLUE])
    s.section(102.2, 'Duet', None, BLUE_WHITE)
    s.section(110.89, 'Swell', 'Building up', [BLUE, GOLD])
    s.section(114.38, 'Pulse', 'Just one look', GOLDS, exact=True)
    s.moment(115.68, 'Burst', GOLDS)
    s.moment(119.62, 'Burst', GOLDS)
    s.section(121.37, 'Swell', 'Woah-oh', BLUE_GOLD)
    # Chorus 2
    s.section(123.11, 'Duet', 'Mamma mia!', BLUE_GOLD, exact=True)
    s.moment(123.11, 'Sparkles', ABBA)
    my_my(127.90, 128.33)
    my_my(134.85, 135.28)
    s.section(137.02, 'Voice', 'Brokenhearted, blue', [BLUE, ICE])
    s.moment(145.31, 'Sides', [WHITE])  # "why, why"
    # "Bye bye": light falls away on each
    s.section(147.49, 'Voice', 'Bye bye!', BLUE_WHITE)
    s.moment(152.26, 'Drop', [WHITE])
    s.moment(159.16, 'Drop', [WHITE])
    # The last choruses, with the whole band
    s.section(161.33, 'Duet', 'Mamma mia!', BLUE_GOLD)
    s.moment(161.33, 'LiftOff', [GOLD])
    my_my(166.08, 166.52)
    my_my(172.98, 173.41)
    s.section(176.0, 'Fireworks', 'Brokenhearted, blue', BLUE_GOLD)
    s.moment(183.36, 'Sides', [WHITE])  # "why, why"
    s.section(185.98, 'Finale', 'Mamma mia!', ABBA, exact=True)
    s.moment(192.91, 'Sparkles', ABBA)  # the last band hit
    # The piano ticks on alone and fades out
    s.section(193.35, 'Aurora', 'Tick tock', [BLUE, ICE], exact=True)
    tick_tock(194.65, 196.19, 198.38, 200.14)
    s.save()
