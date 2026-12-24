"""
The choreography for the songs that come with the Song Light Show: their sections (looks, colours, who's singing) and
one-off moments, timed against each song's audio. It reads each song's beat map from TreeLightsWeb/SongData/(id).json
(made by analyse_song.py from the audio, exactly as the YouTube video plays it) and writes the sections and moments
back into it.

Times here are seconds into the video, found by looking at the audio: where its loudness jumps, which bars repeat
(the choruses), and its big hits, plus where lines are sung (from the songs' timed lyrics, where they match the audio).
Sections start on the nearest bar line unless given exact=True; moments are put exactly where they're given, or on a
beat (beat=...) counted from the bar nearest a time.

    python choreography.py
"""
import json, os

HERE = os.path.dirname(os.path.abspath(__file__))
DATA = os.path.join(HERE, '..', '..', 'TreeLightsWeb', 'SongData')


class Song:
    def __init__(self, song_id):
        self.id = song_id
        self.path = os.path.join(DATA, song_id + '.json')
        self.data = json.load(open(self.path))
        self.beats = self.data['beats']
        self.bars = [self.beats[d] for d in self.data['downbeats']]
        self.sections, self.moments = [], []

    def bar(self, t):
        """The time of the bar line nearest t."""
        return min(self.bars, key=lambda b: abs(b - t))

    def beat(self, t, after=0):
        """The time of the beat `after` beats on from the bar line nearest t."""
        i = self.beats.index(self.bar(t)) + after
        return self.beats[min(i, len(self.beats) - 1)]

    def section(self, t, look, label=None, colours=None, exact=False):
        start = 0 if t == 0 else round(t if exact else self.bar(t), 2)
        self.sections.append(dict(start=start, look=look, label=label, colours=colours))

    def moment(self, t, kind, colours=None):
        self.moments.append(dict(time=round(t, 2), kind=kind, colours=colours))

    def save(self):
        self.sections.sort(key=lambda s: s['start'])
        self.moments.sort(key=lambda m: m['time'])
        self.data['sections'] = [{k: v for k, v in s.items() if v is not None} for s in self.sections]
        self.data['moments'] = [{k: v for k, v in m.items() if v is not None} for m in self.moments]
        with open(self.path, 'w') as f:
            json.dump(self.data, f, separators=(',', ':'))
        print(f"{self.id}: {len(self.sections)} sections, {len(self.moments)} moments")


# ---- Six: Ex-Wives (the studio cast recording). The six queens' colours, and their solos in turn near the end ----
ARAGON, BOLEYN, SEYMOUR, CLEVES, HOWARD, PARR = '#FFB000', '#10D040', '#E8E8FF', '#FF1010', '#FF40B0', '#1848FF'
QUEENS = [ARAGON, BOLEYN, SEYMOUR, CLEVES, HOWARD, PARR]


def ex_wives():
    s = Song('six')
    s.section(0, 'Glow')
    s.section(6.5, 'TakeTurns', 'Divorced, beheaded, died...', QUEENS)
    s.section(29.7, 'Fill')
    s.section(36.4, 'Spin', 'Divorced, beheaded, survived!')
    s.moment(s.bar(36.4), 'Burst')
    s.section(43.4, 'Pulse', 'Welcome to the show')
    s.section(67.7, 'TakeTurns', 'Divorced, beheaded, died...', QUEENS)
    s.moment(s.bar(68.8), 'Burst')
    s.section(81.9, 'Rise')
    s.section(88.9, 'Spin', 'Ex-wives!')
    s.moment(s.bar(88.9), 'Sparkles')
    s.section(101.2, 'Bounce')
    s.section(111.7, 'Rise')
    s.moment(s.bar(113.5), 'Burst')
    s.section(124.4, 'Spiral', 'Verse')
    s.section(146.3, 'Fill')
    s.section(148.1, 'TakeTurns', 'Divorced, beheaded, died...', QUEENS)
    s.moment(s.bar(148.1), 'Burst')
    s.section(162.5, 'Rise')
    s.section(169.5, 'Spin', 'Ex-wives!')
    s.moment(s.bar(169.5), 'Sparkles')
    s.section(183.5, 'Spiral')
    # Each queen sings in turn (8 bars each), in her own colour
    for t, look, name, colour in [(193.85, 'Pulse', 'Catherine of Aragon', ARAGON), (208.23, 'Bounce', 'Anne Boleyn', BOLEYN),
                                  (222.48, 'Sparkle', 'Jane Seymour', SEYMOUR), (236.64, 'Spin', 'Anna of Cleves', CLEVES),
                                  (250.89, 'Bounce', 'Katherine Howard', HOWARD), (265.10, 'Rise', 'Catherine Parr', PARR)]:
        s.section(t, look, name, [colour, colour])
        s.moment(s.bar(t), 'Shine', [colour])
    s.section(278.5, 'Spin', 'All six', QUEENS)
    s.moment(s.bar(278.5), 'LiftOff', QUEENS)
    s.section(296.1, 'Rise', None, QUEENS)
    s.section(311.0, 'TakeTurns', None, QUEENS)
    s.section(321.5, 'Finale', None, QUEENS)
    s.moment(339.06, 'Shine', QUEENS)
    s.moment(341.91, 'Sparkles', QUEENS)
    s.section(343.4, 'Glow', exact=True)
    s.save()


def greatest_show():
    s = Song('the-greatest-show')
    s.section(0, 'Pulse', 'Woah')
    s.section(15.7, 'Bounce', 'Ladies and gents')
    s.moment(s.bar(15.7), 'Burst')
    s.section(37.6, 'Rise')
    s.section(53.1, 'Sparkle')
    s.section(74.2, 'Fill', 'Building up')
    s.section(102.86, 'Spin', 'The greatest show!', exact=True)
    s.moment(102.86, 'LiftOff')  # the band crashes in (loudness doubles)
    s.moment(s.bar(115.2), 'Sparkles')
    s.section(131.9, 'Bounce')
    s.section(153.2, 'Rise', 'The greatest show!')
    s.moment(s.bar(153.2), 'Sparkles')
    s.section(171.4, 'Fireworks')
    s.section(183.5, 'Spin')
    s.section(203.3, 'Glow', 'Quiet bit')
    s.section(218.5, 'Fill', 'Building up')
    s.section(235.2, 'Spin', 'The greatest show!')
    s.moment(s.bar(235.2), 'LiftOff')
    s.section(253.4, 'Fireworks')
    s.section(274.7, 'Finale')
    s.section(298.6, 'Glow')
    s.save()


def this_is_me():
    s = Song('this-is-me')
    s.section(0, 'Glow', "I'm not a stranger to the dark")
    s.section(32.6, 'Sparkle')
    s.section(61.6, 'Rise', 'I am brave, I am bruised')
    s.moment(s.bar(61.6), 'Burst')
    s.section(71.6, 'Pulse')
    s.section(86.6, 'Fill', 'Building up')
    s.section(91.4, 'Spin', 'This is me!')
    s.moment(s.bar(91.4), 'LiftOff')
    s.section(103.9, 'Fireworks')
    s.section(119.0, 'Spiral')
    s.section(151.5, 'Rise', 'This is me!')
    s.moment(s.bar(151.5), 'Sparkles')
    s.section(166.5, 'Spin')
    s.section(181.5, 'Glow', 'Quiet bit')
    s.section(196.0, 'Fill', 'Building up')
    s.section(198.4, 'Spin', 'This is me!')
    s.moment(s.bar(198.4), 'LiftOff')
    s.section(215.3, 'Finale')
    s.section(227.8, 'Glow')
    s.save()


def mamma_mia():
    s = Song('mamma-mia')
    s.section(0, 'Sparkle', 'Tick tock')
    s.section(15.0, 'Bounce', "I've been cheated by you")
    s.section(31.3, 'Fill', 'Building up')
    s.section(42.7, 'Spin', 'Mamma mia!')
    s.moment(s.bar(42.7), 'Sparkles')
    s.section(51.4, 'Sparkle', 'Tick tock')
    s.section(64.6, 'Pulse')
    s.section(82.0, 'Sparkle')
    s.section(88.2, 'Bounce')
    s.section(109.1, 'Fill', 'Building up')
    s.section(112.6, 'Spin', 'Mamma mia!')
    s.moment(s.bar(112.6), 'Sparkles')
    s.section(124.8, 'Sparkle', 'Tick tock')
    s.section(137.0, 'Rise')
    s.section(147.5, 'Spin', 'Mamma mia!')
    s.moment(s.bar(147.5), 'Burst')
    s.section(164.8, 'Fireworks')
    s.section(181.2, 'Finale')
    s.section(193.4, 'Sparkle', 'Tick tock')
    s.section(207.0, 'Glow')
    s.save()


def grease():
    s = Song('youre-the-one-that-i-want')
    s.section(0, 'Bounce', 'I got chills')
    s.section(14.0, 'Pulse')
    s.section(28.3, 'Fill', 'Building up')
    s.section(46.3, 'Spin', "You're the one that I want")
    s.moment(s.bar(46.3), 'Burst')
    s.section(60.9, 'TakeTurns', 'Ooh ooh ooh')
    s.section(65.4, 'Bounce')
    s.section(90.0, 'Fill', 'Building up')
    s.section(99.0, 'Spin', "You're the one that I want")
    s.moment(s.bar(99.0), 'Sparkles')
    s.section(122.0, 'Rise')
    s.moment(122.58, 'Burst')
    s.section(140.0, 'Finale')
    s.section(155.7, 'Glow')
    s.save()


def all_i_want():
    s = Song('all-i-want-for-christmas')
    # The opening's slow and free (no steady beat), so it glows; the beat kicks in at about 50 seconds
    s.section(0, 'Glow', 'Slow opening', exact=True)
    s.section(12.2, 'Sparkle', exact=True)
    s.moment(34.7, 'Shine')
    s.section(42.7, 'Glow', exact=True)
    s.section(50.5, 'Bounce', "I don't want a lot for Christmas")
    s.moment(s.bar(50.5), 'Burst')
    s.section(63.2, 'Spin')
    s.section(80.0, 'Pulse')
    s.section(89.6, 'Rise')
    s.section(99.2, 'Spin')
    s.moment(s.bar(99.2), 'Sparkles')
    s.section(112.0, 'Bounce')
    s.section(121.6, 'Spin')
    s.section(129.6, 'Spiral')
    s.section(144.0, 'Fireworks')
    s.moment(s.bar(144.0), 'Burst')
    s.section(158.3, 'TakeTurns')
    s.section(166.7, 'Rise')
    s.moment(s.bar(166.7), 'Sparkles')
    s.section(173.1, 'Pulse')
    s.section(185.9, 'Spin')
    s.section(201.5, 'Finale', 'All I want for Christmas is you, baby')
    s.section(215.9, 'Sparkle')
    s.section(225.5, 'Glow')
    s.save()


def rockin():
    s = Song('rockin-around-the-christmas-tree')
    s.section(0, 'Bounce', "Rockin' around the Christmas tree")
    s.section(14.4, 'Spin')
    s.section(28.0, 'Bounce')
    s.section(41.6, 'Spiral', 'A sentimental feeling')
    s.section(55.3, 'Bounce')
    s.section(60.4, 'Fireworks', 'Saxophone solo')
    s.moment(s.bar(60.4), 'Burst')
    s.moment(72.08, 'Sparkles')
    s.section(87.9, 'Bounce')
    s.section(96.4, 'Spin')
    s.section(101.6, 'TakeTurns')
    s.section(115.3, 'Finale', 'Have a happy holiday')
    s.moment(s.bar(116.9), 'Burst')
    s.moment(s.bar(122.0), 'Shine')
    s.section(123.6, 'Glow', exact=True)
    s.save()


def dont_stop_me_now():
    s = Song('dont-stop-me-now')
    # The piano opening is slow and free, so it glows; the band comes in at about 35 seconds
    s.section(0, 'Glow', 'Tonight I\'m gonna have myself a real good time', exact=True)
    s.section(15.8, 'Sparkle', exact=True)
    s.section(28.1, 'Glow', "Don't stop me now", exact=True)
    s.section(34.9, 'Rise', "I'm a shooting star")
    s.moment(s.bar(34.9), 'LiftOff')
    s.section(56.6, 'Spiral')
    s.section(65.8, 'Spin', "Don't stop me now")
    s.moment(s.bar(65.8), 'Sparkles')
    s.section(88.6, 'Fireworks')
    s.section(105.5, 'Bounce')
    s.section(120.8, 'TakeTurns', "Don't stop me, don't stop me")
    s.section(134.4, 'Fireworks', 'Guitar solo')
    s.moment(s.bar(134.4), 'Burst')
    s.section(151.2, 'Rise')
    s.section(164.9, 'Spin', "Don't stop me now")
    s.moment(s.bar(164.9), 'Sparkles')
    s.section(184.6, 'Finale')
    s.section(189.6, 'Sparkle', 'Da da da')
    s.section(201.9, 'Glow')
    s.save()


# ---- Defying Gravity (the film soundtrack): Elphaba green, Glinda pink, both, and the crowd's torches. Line times are
# the soundtrack's timed lyrics (which match this audio); the lift-off is on the orchestra's big hit at 5:03.9 ----
ELPHABA, GLINDA = '#10E030', '#FF3CA0'
GREENS, PINKS, BOTH, TORCHES = [ELPHABA, '#70FF50'], [GLINDA, '#FFA0E0'], [ELPHABA, GLINDA], ['#FF6010', '#FFC020', ELPHABA]


def defying_gravity():
    s = Song('defying-gravity')
    x = dict(exact=True)  # the opening's sung freely, so sections start on the lines rather than bars
    s.section(0, 'Glow', 'Glinda', PINKS)
    s.section(5.86, 'Pulse', "Glinda: I hope you're happy", PINKS, **x)
    s.section(13.38, 'Pulse', "Elphaba: I hope you're happy too", GREENS, **x)
    s.section(22.59, 'Spin', 'Both', BOTH, **x)
    s.moment(27.9, 'Shine', BOTH)
    s.section(30.1, 'Glow', 'Both', BOTH, **x)
    s.section(39.71, 'Glow', 'Glinda: Elphie, listen to me', PINKS, **x)
    s.section(60.53, 'Glow', 'Elphaba', GREENS, **x)
    s.section(76.2, 'Sparkle', 'Elphaba: Something has changed', GREENS)
    s.section(106.6, 'Fill', 'Elphaba: Too late for second-guessing', GREENS)
    s.section(116.09, 'Rise', 'Elphaba: Defying gravity', GREENS, **x)
    s.moment(116.4, 'Sparkles', GREENS)
    s.section(141.3, 'Glow', "Glinda: Can't I make you understand?", PINKS)
    s.section(147.47, 'Bounce', "Elphaba: I'm through accepting limits", GREENS, **x)
    s.section(169.4, 'Spiral', "Elphaba: I'd sooner buy defying gravity", GREENS)
    s.moment(169.66, 'Sparkles', GREENS)
    s.section(190.5, 'TakeTurns', 'Elphaba: Come with me', BOTH)
    s.moment(197.9, 'Shine', BOTH)
    s.section(209.5, 'Pulse', 'Together', BOTH)
    s.section(221.0, 'Rise', 'Just you and I', BOTH)
    s.section(235.3, 'Spin', "They'll never bring us down", BOTH)
    s.moment(s.bar(235.3), 'Sparkles', BOTH)
    s.section(242.3, 'Glow', 'Are you coming?', BOTH)
    s.section(261.36, 'Pulse', "Glinda: I hope you're happy", PINKS, **x)
    s.section(268.72, 'Pulse', 'Elphaba: You too', GREENS, **x)
    s.section(273.33, 'TakeTurns', "Both: I hope you're happy", BOTH, **x)
    s.section(287.1, 'Glow', 'My friend', BOTH)
    s.section(294.2, 'Fill', 'Glinda: Leave her alone! It\'s me!', [GLINDA, '#FF7010'])
    s.moment(303.88, 'LiftOff', GREENS)  # the orchestra's huge hit as she rises
    s.section(303.88, 'Rise', 'Elphaba: So if you care to find me', GREENS, **x)
    s.moment(309.94, 'Burst', GREENS)    # "look to the western sky"
    s.section(322.0, 'Spiral', 'Elphaba: Flying free', GREENS)
    s.section(333.9, 'Rise', 'Elphaba: Defying gravity', GREENS)
    s.moment(335.3, 'Sparkles', GREENS)
    s.section(346.0, 'Fill', 'Elphaba: Match them in renown', GREENS)
    s.section(353.7, 'Spin', 'Elphaba: Unlimited', GREENS)
    for t in (363.26, 372.27, 382.04):
        s.moment(t, 'Shine', GREENS)
    s.section(389.0, 'Rise', 'Elphaba: Nobody in all of Oz', GREENS)
    s.moment(406.3, 'Shine', PINKS)
    s.section(408.11, 'Sparkle', "Crowd: Look at her, she's wicked!", TORCHES, **x)
    for t in (411.35, 415.39):
        s.moment(t, 'Drop', TORCHES)
    s.section(421.26, 'Finale', 'Elphaba', GREENS, **x)
    s.moment(421.4, 'LiftOff', GREENS)
    s.moment(424.79, 'Drop', TORCHES)
    s.moment(438.64, 'Drop', TORCHES)
    s.section(443.25, 'Finale', 'The last note', GREENS)
    s.moment(446.8, 'Shine', GREENS)
    # The music cuts out at 7:30.3: so do the lights, then they come back softly
    s.section(450.3, 'Off', None, GREENS, exact=True)
    s.section(452.5, 'Glow', None, GREENS, exact=True)
    s.save()


# ---- Time Warp (this video is the film's longer version: a third dance near the end). Riff Raff purple, Magenta
# red, Columbia gold. Each dance is six lines of a bar each; the step lands on the line's third beat ("left") ----
RIFFRAFF, MAGENTA, COLUMBIA, DANCE = ['#8020FF', '#4030C0'], ['#FF1020', '#FF5070'], ['#FFB000', '#FFE070'], ['#FF1020', '#FFB000', '#8020FF']


def time_warp():
    s = Song('time-warp')

    def dance(start):
        s.section(start, 'Glow', 'The dance', DANCE)
        first = s.beats.index(s.bar(start))
        for line, kind in enumerate(['SweepLeft', 'SweepRight', 'Sides', 'Squeeze', 'Burst', 'Sparkles']):
            s.moment(s.beats[first + 4 * line + 2], kind)

    s.section(0, 'Glow', None, RIFFRAFF)
    s.section(5.2, 'Sparkle', "Riff Raff: It's astounding", RIFFRAFF, exact=True)
    s.section(22.7, 'Fill', 'Riff Raff', RIFFRAFF)
    s.section(28.0, 'Pulse', 'Riff Raff', RIFFRAFF)
    s.moment(s.bar(28.0), 'Burst', RIFFRAFF)
    s.section(38.16, 'Pulse', 'Magenta', MAGENTA, exact=True)
    s.section(44.5, 'Spiral', "Let's do the Time Warp again!")
    s.moment(s.bar(44.5), 'Sparkles')
    dance(55.15)
    s.section(71.3, 'Spiral', "Let's do the Time Warp again!")
    s.moment(s.bar(71.3), 'Sparkles')
    s.section(82.1, 'Glow', "Magenta: It's so dreamy", MAGENTA)
    s.section(109.1, 'Sparkle', 'Riff Raff', RIFFRAFF)
    s.section(114.5, 'Pulse', 'Magenta', MAGENTA)
    s.section(120.9, 'Spiral', "Let's do the Time Warp again!")
    s.moment(s.bar(120.9), 'Sparkles')
    s.section(132.0, 'Bounce', 'Columbia: Walking down the street', COLUMBIA)
    s.section(147.2, 'Spin', "Let's do the Time Warp again!")
    s.moment(s.bar(147.2), 'Sparkles')
    dance(157.9)
    s.section(173.9, 'Spiral', "Let's do the Time Warp again!")
    s.moment(174.45, 'Burst')  # the band's big hit into the chorus
    s.section(184.6, 'Glow', None, RIFFRAFF)
    s.section(193.3, 'Fill', 'Building up')
    s.section(201.4, 'Spin', "Let's do the Time Warp again!")
    s.moment(s.bar(201.4), 'Burst')
    dance(212.2)
    s.section(228.2, 'Finale', "Let's do the Time Warp again!")
    s.section(244.0, 'Glow', exact=True)
    s.save()


if __name__ == '__main__':
    for choreograph in (ex_wives, greatest_show, this_is_me, mamma_mia, grease, all_i_want, rockin, dont_stop_me_now,
                        defying_gravity, time_warp):
        choreograph()
