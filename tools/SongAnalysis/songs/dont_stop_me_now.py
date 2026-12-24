# Don't Stop Me Now (Queen, official video remastered). The audio starts 3.2 s into the video; the piano opening is free
# (exact=True sections), the band comes in at 34.95 ("I'm a shooting star"). lrclib's timings match this audio to within
# about half a second once the band is in (its free-time intro doesn't, so the opening is timed from the audio).
GOLD, RED, PURPLE = '#FFB000', '#FF1818', '#8020FF'
QUEEN = [GOLD, RED, PURPLE]
STARRY = [GOLD, '#FFF0C0']                  # the shooting star
FIRE = ['#FF2000', '#FF8000', '#FFC000']    # burning through the sky, two hundred degrees
SPACE = [PURPLE, '#2040FF']                 # rocket ship to Mars, the satellite
PIANO = ['#FFB000', '#FF7000']


def choreograph(Song):
    s = Song('dont-stop-me-now')
    x = dict(exact=True)
    # The piano opening: Freddie alone, warm gold, building as he gets going
    s.section(0, 'Glow', None, PIANO)
    s.section(3.2, 'Voice', 'Freddie at the piano', PIANO, **x)
    s.section(15.8, 'Voice', 'I feel alive', STARRY, **x)
    s.section(22.0, 'Aurora', 'Floating', QUEEN, **x)
    # The stop-start "so don't stop me now... don't stop me": each stab of the piano, with silence after it
    s.section(28.05, 'Voice', "Don't stop me now", QUEEN, **x)
    s.moment(28.07, 'Shine', QUEEN)          # soft: fills the silence after the stab
    s.moment(32.69, 'Burst', [GOLD])
    # The band comes in: a shooting star leaping through the sky (the drums' full entry is on "leaping")
    s.section(34.95, 'Soar', "I'm a shooting star", STARRY)
    s.moment(36.52, 'LiftOff', STARRY)
    s.section(42.75, 'Voice', 'A racing car passing by', [RED, GOLD])
    s.moment(43.9, 'SweepRight', [RED])      # "passing by"
    s.section(51.99, 'Torches', 'Burning through the sky', [FIRE[0], FIRE[2]])
    s.moment(55.07, 'Burst', FIRE)           # "two hundred degrees"
    s.section(58.14, 'Soar', 'Mister Fahrenheit, at the speed of light', FIRE)
    # Chorus
    s.section(65.79, 'Spin', "Don't stop me now", QUEEN)
    s.moment(66.56, 'Sparkles', QUEEN)       # the band's hit on "now"
    s.section(76.47, 'Voice', "Don't stop me now", [GOLD, RED])
    # Into space
    s.section(88.64, 'Soar', 'Rocket ship to Mars', SPACE)
    s.moment(88.08, 'LiftOff', SPACE)        # the band's hit into the line
    s.section(93.24, 'Spiral', 'A satellite out of control', SPACE)
    s.section(97.85, 'Swell', 'About to explode', [PURPLE, RED])
    s.moment(103.6, 'Burst', [RED, GOLD])  # "explode"
    s.section(105.5, 'Torches', 'Burning through the sky', [FIRE[0], FIRE[2]])
    s.section(111.59, 'Soar', 'Mister Fahrenheit, at the speed of light', FIRE)
    # The call and response: "don't stop me, don't stop me..." passed round the tree
    s.section(120.78, 'TakeTurns', "Don't stop me, don't stop me", QUEEN)
    s.moment(121.56, 'Sides', [GOLD])
    s.moment(128.58, 'Sparkles', QUEEN)
    # Brian May's guitar solo
    s.section(134.44, 'Voice', 'Guitar solo', [RED, GOLD])     # the light follows the guitar's tune
    s.moment(134.44, 'Burst', [RED, GOLD])
    s.section(142.04, 'Fireworks', 'Guitar solo', [RED, GOLD])
    s.section(149.66, 'Torches', 'Burning through the sky', [FIRE[0], FIRE[2]])
    s.section(157.26, 'Soar', 'Mister Fahrenheit, at the speed of light', FIRE)
    # Last chorus
    s.section(164.86, 'Spin', "Don't stop me now", QUEEN)
    s.moment(164.1, 'Sparkles', QUEEN)
    s.section(174.04, 'Voice', "Don't stop me now", [GOLD, RED])
    s.section(184.63, 'Finale', "Don't want to stop", QUEEN)
    s.moment(184.64, 'LiftOff', QUEEN)
    # The "da da da" outro winds down and fades
    s.section(189.57, 'Voice', 'Da da da', [GOLD, PURPLE])
    s.section(201.91, 'Glow', None, QUEEN)
    s.section(211.2, 'Glow', None, PIANO, **x)
    s.save()
