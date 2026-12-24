# The Greatest Show (The Greatest Showman cast). Circus colours: big-top red, gold and warm white. The stomped intro gets
# a drop on each stomp, the ringmaster's voice lights the verses, the stop-start pre-verse its band hits, and each chorus crashes in after the band's breath.
RED, GOLD, WHITE, DEEP = '#FF1020', '#FFB000', '#FFF0D0', '#B00010'
CIRCUS = [RED, GOLD, WHITE]
TENT = [RED, WHITE]          # big-top stripes
REDGOLD = [RED, GOLD]


def choreograph(Song):
    s = Song('the-greatest-show')
    x = dict(exact=True)
    # Intro: stomps and "woahs" over silence; a drop down the tree on each big stomp
    s.section(0, 'Swell', 'Woah!', [DEEP, GOLD])   # leaps up with each stomp and shout
    s.moment(3.28, 'Drop', [GOLD])
    s.moment(8.14, 'Squeeze', REDGOLD)       # the double stomp after the silence
    s.moment(14.38, 'Drop', [GOLD])
    # The ringmaster's verse: the beat starts
    s.section(15.74, 'Voice', 'Ladies and gents', REDGOLD, **x)
    s.moment(15.74, 'Burst', [GOLD])
    s.section(27.6, 'Voice', 'Searching in the dark', [DEEP, RED], **x)
    s.section(37.6, 'Soar', None, REDGOLD)   # the band fills out
    # Stop-start: the band drops out, hits now and then
    s.section(53.15, 'Sparkle', None, [GOLD, WHITE])
    s.moment(59.38, 'Drop', [RED])
    s.moment(65.62, 'Drop', [RED])
    s.moment(71.86, 'SweepLeft', [GOLD])
    s.moment(73.22, 'SweepRight', [GOLD])
    # The build into the first chorus: fire, then climbing
    s.section(74.19, 'Voice', None, REDGOLD)
    s.section(78.0, 'Torches', 'Fire and freedom', ['#FF3000', GOLD], **x)
    s.section(89.77, 'Swell', 'Building up', REDGOLD)
    s.section(101.88, 'Glow', None, CIRCUS, **x)   # the band's breath before the crash
    s.section(102.86, 'Spin', 'Coloured lights', CIRCUS, **x)
    s.moment(102.86, 'LiftOff', CIRCUS)      # the band crashes in (loudness doubles)
    s.section(115.18, 'Soar', 'Lighting it up', CIRCUS, **x)
    s.moment(115.18, 'Sparkles', CIRCUS)     # back in after the one-bar stop
    # Second verse
    s.section(131.9, 'Voice', 'Renegades in the ring', REDGOLD)
    s.section(143.0, 'Swell', 'Building up', REDGOLD)
    # Second chorus: big-top stripes
    s.section(152.98, 'Spiral', 'The greatest show!', TENT, **x)
    s.moment(152.98, 'Burst', [GOLD])
    s.section(171.4, 'Fireworks', None, [GOLD, WHITE])
    s.section(183.5, 'Soar', 'Lighting it up', CIRCUS)
    # The quiet breakdown, a clap every two bars; then the build
    s.section(203.28, 'Voice', "Everything you want's right here", [GOLD, WHITE], **x)
    s.moment(204.78, 'Shine', [GOLD, WHITE])
    s.section(218.47, 'Duet', 'More voices join', [GOLD, RED])
    s.section(226.07, 'Swell', 'Building up', REDGOLD)
    # Final choruses
    s.section(235.18, 'Spin', 'The greatest show!', CIRCUS, **x)
    s.moment(235.18, 'LiftOff', CIRCUS)
    s.section(253.41, 'Spiral', None, TENT, **x)
    s.moment(253.41, 'Burst', [GOLD])
    s.section(263.5, 'Soar', None, CIRCUS)
    s.section(274.68, 'Finale', 'This is the greatest show!', CIRCUS)
    # The last chord rings out, then fades
    s.section(295.57, 'Glow', None, CIRCUS)
    s.moment(295.57, 'Shine', CIRCUS)
    s.section(299.4, 'Glow', None, [DEEP, GOLD], **x)
    s.save()
