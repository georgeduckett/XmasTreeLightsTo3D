# Rockin' Around the Christmas Tree (Brenda Lee). Times are seconds into the video's audio. lrclib's line times match
# the first half (offset ~+0.1 s) but run ~0.8 s early after the instrumental, so those were moved onto the audio's bars.
RED, GREEN, GOLD, WHITE = '#FF1020', '#10C040', '#FFB000', '#FFF0D8'
XMAS = [RED, GREEN]           # the verses
HOLLY = [GREEN, RED]          # holly: green with red berries
BRASS = [GOLD, '#FF7010']     # the sax
CANDLE = [RED, WHITE]         # the bridge's warm feeling
PARTY = [RED, GREEN, GOLD]


def choreograph(Song):
    s = Song('rockin-around-the-christmas-tree')
    s.section(0, 'Pulse', None, XMAS)
    # Verse: she comes in at 0:07.6
    s.section(7.61, 'Voice', "Rockin' around the tree", [RED, '#FF6020'])
    s.moment(7.62, 'Sparkles', XMAS)
    s.section(14.44, 'Voice', 'Mistletoe', [GREEN, '#80E040'])
    s.section(21.21, 'Bounce', "Rockin' around", XMAS)
    s.section(27.99, 'Voice', 'Pumpkin pie and carols', [GOLD, RED])
    s.section(34.83, 'Spin', None, PARTY)
    # Bridge: the band's hit as it starts
    s.section(41.63, 'Voice', 'A sentimental feeling', CANDLE)
    s.moment(41.64, 'Burst', CANDLE)
    s.section(48.53, 'Sparkle', 'Deck the halls', HOLLY)
    s.section(55.33, 'TakeTurns', 'Have a happy holiday', PARTY)
    s.moment(55.34, 'Shine', PARTY)
    # The instrumental: the sax blasts in at 1:00.9 and takes off; sweeps on its phrases, sparkle as it hands back
    s.section(60.43, 'Voice', 'Saxophone solo', BRASS)      # the light follows the sax's tune
    s.moment(60.86, 'LiftOff', BRASS)
    s.moment(66.4, 'SweepLeft', BRASS)
    s.moment(69.1, 'SweepRight', BRASS)
    s.section(72.09, 'Soar', 'Saxophone solo', BRASS)
    s.section(80.66, 'Spiral', 'The band rocks on', PARTY)
    s.moment(84.94, 'Sparkles', PARTY)
    # Second half: verse, bridge, chorus, the big tag ending
    s.section(87.91, 'Bounce', "Rockin' around", XMAS)
    s.moment(89.6, 'Shine', XMAS)
    s.section(96.42, 'Voice', 'A sentimental feeling', CANDLE)
    s.moment(96.42, 'Burst', CANDLE)
    s.section(101.61, 'Sparkle', 'Deck the halls', HOLLY)
    s.section(110.16, 'TakeTurns', 'Have a happy holiday', PARTY)
    s.section(115.30, 'Swell', None, CANDLE)
    s.section(116.94, 'Finale', 'The new old-fashioned way', PARTY)
    s.moment(116.9, 'Sparkles', PARTY)
    s.moment(122.81, 'Burst', [GOLD, WHITE])   # the last chord (the record stops dead ~0.5 s later)
    s.moment(122.81, 'Shine', PARTY)
    s.section(123.4, 'Glow', None, XMAS, exact=True)
    s.save()
