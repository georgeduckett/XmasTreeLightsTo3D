# ---- All I Want for Christmas Is You (the official video). Christmas red, green, gold and white. The opening's sung freely
# (no steady beat), so its sections start exactly on the sung lines; the bells come in at 0:49.9 and the drums at 0:56.9.
# Lines are from lrclib's timings: they match this audio up to 2:23, but the video drops about 6 s (an ad-lib) before
# "All the lights", so lrclib's times from 2:29 on are 6 s later than here ----
RED, GREEN, GOLD, WHITE = '#FF1010', '#10C040', '#FFB020', '#FFF0D8'
XMAS = [RED, GREEN, GOLD, WHITE]
CANDLE = [GOLD, WHITE]


def choreograph(Song):
    s = Song('all-i-want-for-christmas')
    x = dict(exact=True)
    s.section(0, 'Glow', None, [GOLD, RED])
    # The slow opening: a soft candle-like glow, warming to red as she reaches the title line
    s.section(6.5, 'Glow', 'Slow opening', CANDLE, **x)
    s.section(17.0, 'Glow', None, [WHITE, GOLD], **x)
    s.moment(17.0, 'Shine', CANDLE)               # the line's long held note
    s.section(24.3, 'Glow', None, [GOLD, GREEN], **x)
    s.section(33.1, 'Glow', 'All I want for Christmas is you', [RED, GOLD], **x)
    s.moment(34.66, 'Shine', [RED, GOLD])         # the held "you"
    s.moment(39.12, 'Shine', [GOLD, WHITE])       # her big swell on "baby"
    s.section(44.2, 'Glow', None, [RED, GOLD], **x)
    # The bells and piano come in (sleigh-bell sparkle), the build, then the drums drop in
    s.section(49.88, 'Sparkle', 'The bells', CANDLE, **x)
    s.moment(49.9, 'Sparkles', [GOLD, WHITE])
    s.section(53.67, 'Fill', None, XMAS)
    s.section(56.85, 'Bounce', "I don't want a lot for Christmas", [RED, GREEN])
    s.moment(56.72, 'Burst', [WHITE, RED])
    s.section(63.2, 'Spin', 'Presents under the tree', XMAS)
    s.section(70.4, 'Pulse', 'Stockings by the fireplace', [RED, GOLD])
    s.section(76.8, 'Bounce', 'Santa Claus', [RED, WHITE])
    s.section(83.2, 'Rise', 'Just you for my own', CANDLE)
    s.section(88.9, 'Fill', 'Make my wish come true', XMAS)
    s.section(91.2, 'Spin', 'All I want for Christmas is you', XMAS)
    s.moment(94.4, 'Shine', [GOLD, WHITE])        # the held "you"
    s.section(97.6, 'Glow', None, [RED, GOLD])
    # Second verse
    s.section(99.2, 'Spiral', "I won't ask for much", [GREEN, WHITE])
    s.moment(105.59, 'Sparkles', [WHITE])          # "...wish for snow"
    s.section(108.8, 'Pulse', 'Under the mistletoe', [GREEN, RED])
    s.section(115.2, 'Bounce', 'A list for the North Pole', [RED, WHITE])
    s.section(121.6, 'Rise', 'Magic reindeer', [GOLD, WHITE])
    s.section(128.0, 'Spiral', 'Just want you here tonight', [RED, GOLD])
    s.section(132.8, 'Fill', 'What more can I do?', XMAS)
    s.section(136.0, 'Spin', 'All I want for Christmas is you', XMAS)
    s.moment(136.78, 'Shine', [GOLD, WHITE])       # the held "you"
    # "All the lights are shining": fireworks in gold and white, and a sparkle shower for the sleigh bells
    s.section(143.95, 'Fireworks', 'All the lights are shining', [GOLD, WHITE, RED])
    s.moment(143.95, 'Sparkles', [GOLD, WHITE])
    s.section(150.3, 'Spiral', "Children's laughter", [GREEN, GOLD])
    s.section(153.5, 'Sparkle', 'Sleigh bells ringing', [GOLD, WHITE])
    s.moment(157.54, 'Sparkles', [GOLD, WHITE])   # "...sleigh bells ringing"
    s.section(159.9, 'Rise', "Santa, won't you bring me...", [RED, WHITE])
    s.section(166.7, 'Fill', 'Bring my baby to me', XMAS)
    # The band drops out for a moment, then the last chorus builds back up
    s.section(173.1, 'Glow', None, [RED, GOLD])
    s.section(175.5, 'Pulse', "I don't want a lot for Christmas", [RED, GREEN], **x)
    s.section(181.1, 'Bounce', 'My baby at the door', [RED, WHITE])
    s.section(185.9, 'Fill', 'Make my wish come true', XMAS)
    s.section(190.3, 'Spin', 'All I want for Christmas is you', XMAS)
    s.moment(194.37, 'Shine', [GOLD, WHITE])      # the last big held "you"
    s.section(196.7, 'Rise', None, [GOLD, RED])
    # The closing chant, again and again as it fades
    s.section(199.9, 'Finale', 'All I want for Christmas is you, baby', XMAS)
    s.moment(199.76, 'LiftOff', [GOLD, WHITE])
    s.moment(214.3, 'Shine', XMAS)
    s.section(215.9, 'Sparkle', None, [GOLD, WHITE])
    s.section(222.3, 'Glow', None, [RED, GOLD])
    s.save()
