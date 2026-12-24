"""
The choreography for the songs that come with the Song Light Show: their sections (looks, colours, who's singing) and
one-off moments (the songs without a function here are in songs/), timed against each song's audio. It reads each song's beat map from TreeLightsWeb/SongData/(id).json
(made by analyse_song.py from the audio, exactly as the YouTube video plays it; sound_curves.py makes the .audio.json
beside it, which the lights follow for the song's volume and voices) and writes the sections and moments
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

    def section(self, t, look, label=None, colours=None, exact=False, cues=None):
        start = 0 if t == 0 else round(t if exact else self.bar(t), 2)
        self.sections.append(dict(start=start, look=look, label=label, colours=colours, cues=cues))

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


# ---- Six: Ex-Wives (the studio cast recording). Each fate in the rhyme is in its queen's colour, all six share the
# choruses, and near the end each queen has the tree to herself: her voice lights it, in her colour, with something of her
# story. Line times are the recording's timed lyrics ----
ARAGON, BOLEYN, SEYMOUR, CLEVES, HOWARD, PARR = '#FFB000', '#10D040', '#E8E8FF', '#FF1010', '#FF40B0', '#1848FF'
QUEENS = [ARAGON, BOLEYN, SEYMOUR, CLEVES, HOWARD, PARR]


def ex_wives():
    s = Song('six')
    x = dict(exact=True)
    s.section(0, 'Glow', None, QUEENS)
    # "Divorced, beheaded, died...": a queen a word, swelling with each chant; the two beheaded ones have the
    # top of the tree cut off, as it is whenever someone loses her head
    for t, name, colour in [(6.5, 'Divorced', ARAGON), (10.34, 'Beheaded', BOLEYN), (13.79, 'Died', SEYMOUR),
                            (18.91, 'Divorced', CLEVES), (22.45, 'Beheaded', HOWARD), (25.82, 'Survived', PARR)]:
        s.section(t, 'Swell', name, [colour, colour], **x)
    s.moment(11.2, 'Behead')
    s.moment(23.6, 'Behead')
    s.section(29.7, 'Aurora', 'Tonight...', [HOWARD, PARR])
    s.section(36.4, 'TakeTurns', 'Live!', QUEENS)
    s.moment(s.bar(36.4), 'Burst', [ARAGON])
    # The story so far, told to the audience
    s.section(40.3, 'Voice', 'Listen up', [ARAGON, HOWARD], **x)
    s.section(54.1, 'Voice', 'Tired of being a rhyme', [CLEVES, HOWARD], **x)
    s.section(60.8, 'Swell', 'Picking up the pen', [HOWARD, PARR], **x)
    s.section(67.6, 'LineUp', 'Divorced, beheaded, died...', QUEENS, cues=[67.75, 68.6, 69.6, 71.35, 72.15, 73.4], **x)
    s.moment(68.8, 'Behead')
    s.moment(72.4, 'Behead')
    s.section(74.7, 'Duet', 'Tonight, just for you', [ARAGON, HOWARD], **x)
    s.section(81.9, 'Aurora', 'Welcome to the show', [HOWARD, PARR])
    s.section(88.9, 'TakeTurns', 'Six wives!', QUEENS)
    s.moment(s.bar(88.9), 'Sparkles', QUEENS)
    s.section(95.9, 'Swell', 'Getting the party going', [HOWARD, ARAGON], **x)
    s.section(103.0, 'TakeTurns', 'Six wives!', QUEENS)
    s.section(113.4, 'Duet', 'Ex-wives!', [HOWARD, ARAGON])
    s.moment(s.bar(113.5), 'Burst')
    # What the history books say; then the thorns
    s.section(120.9, 'Voice', 'What you think you know', [PARR, SEYMOUR], **x)
    s.section(134.8, 'Voice', 'Setting it straight', [CLEVES, ARAGON], **x)
    s.section(141.35, 'Spiral', 'Roses with thorns', ['#FF1010', '#10A030'], **x)
    s.section(146.3, 'Swell', 'Ready?', [CLEVES, ARAGON])
    s.section(148.1, 'LineUp', 'Divorced, beheaded, died...', QUEENS, cues=[148.3, 149.0, 150.2, 151.9, 152.6, 153.8], **x)
    s.moment(149.2, 'Behead')
    s.moment(152.85, 'Behead')
    s.section(155.2, 'Duet', 'Tonight, just for you', [ARAGON, HOWARD], **x)
    s.section(162.5, 'Aurora', 'Welcome to the show', [HOWARD, PARR])
    s.section(169.5, 'TakeTurns', 'Six wives!', QUEENS)
    s.moment(s.bar(169.5), 'Sparkles', QUEENS)
    s.section(176.5, 'Fireworks', 'Dancing until dawn', [ARAGON, HOWARD], **x)
    s.section(183.5, 'TakeTurns', 'Six wives!', QUEENS)
    s.section(191.6, 'Aurora', 'Ex-wives', [HOWARD, ARAGON], **x)
    # Each queen in turn, alone in her own colour
    s.section(193.85, 'Voice', 'Catherine of Aragon', [ARAGON, '#FFE080'], **x)       # regal gold
    s.moment(193.85, 'Shine', [ARAGON])
    s.section(208.23, 'Voice', 'Anne Boleyn', [BOLEYN, '#80FF60'], **x)
    s.moment(208.3, 'SweepRight', [BOLEYN])
    s.moment(217.5, 'Behead')                                                         # why she lost her head
    s.moment(220.3, 'Sparkles', ['#FF1020'])                                          # red lipstick
    s.section(222.48, 'Aurora', 'Jane Seymour', [SEYMOUR, '#A0B0FF'], **x)            # the gentle one
    s.section(227.47, 'Voice', 'Jane Seymour', [SEYMOUR, '#A0B0FF'], **x)
    s.section(236.64, 'Swell', 'Anna of Cleves', [CLEVES, '#FF5010'], **x)
    s.section(243.5, 'Voice', 'Anna of Cleves', [CLEVES, '#FF5010'], **x)
    s.section(250.89, 'Voice', 'Katherine Howard', [HOWARD, '#FFA0E0'], **x)
    s.moment(253.7, 'Behead')                                                         # she lost hers too
    s.moment(261.13, 'Sparkles', [HOWARD, '#FFA0E0'])
    s.section(265.10, 'Voice', 'Catherine Parr', [PARR, '#40B0FF'], **x)
    s.moment(272.23, 'LiftOff', [PARR, '#40B0FF'])                                    # the survivor
    # All six
    s.section(278.5, 'Swell', 'All six', [PARR, HOWARD])
    s.moment(s.bar(278.5), 'Burst', QUEENS)
    s.section(286.5, 'Aurora', 'Welcome to the show', [HOWARD, PARR], **x)
    s.section(293.3, 'TakeTurns', 'Six wives!', QUEENS, **x)
    s.section(300.5, 'Fireworks', 'Party time', [ARAGON, HOWARD], **x)
    s.section(307.5, 'TakeTurns', 'Six wives!', QUEENS, **x)
    s.section(317.1, 'Swell', 'Holding the note', [HOWARD, ARAGON], **x)
    s.section(321.5, 'TakeTurns', 'Ex-wives!', QUEENS)
    s.moment(s.bar(321.5), 'LiftOff', QUEENS)
    s.moment(332.0, 'Sparkles', QUEENS)
    s.section(338.1, 'LineUp', 'Counting to six', QUEENS, **x)
    s.moment(341.91, 'Burst', QUEENS)
    s.section(343.4, 'Glow', exact=True)
    s.save()


# ---- Defying Gravity (the film soundtrack). The lights are the singers: whoever's singing has the tree in their colour
# (Elphaba green, Glinda pink), with a light that climbs and swells with their voice (the Voice look, from the song's
# .audio.json) rather than moving on the beat, and two ribbons twining together when they sing together. It's staged on
# what's being sung: eyes closing before the leap, streaks rushing up whenever she flies, the guards' and crowd's torches
# below with Elphaba's green above them. Line times are the soundtrack's timed lyrics, which match this audio ----
ELPHABA, GLINDA = '#10E030', '#FF3CA0'
GREENS, PINKS, BOTH = [ELPHABA, '#60FF40'], [GLINDA, '#FFA0E0'], [ELPHABA, GLINDA]
FLYING, MOB = [ELPHABA, '#C0FF60'], ['#FF4008', '#FFB020', ELPHABA]


def defying_gravity():
    s = Song('defying-gravity')

    def line(t, look, label, colours):
        s.section(t, look, label, colours, exact=True)  # sung freely, so on the lines rather than the bars

    # The quarrel: one, then the other, then both at once
    line(0, 'Voice', 'Glinda: scolding', PINKS)
    line(13.38, 'Voice', 'Elphaba: answering back', GREENS)
    line(22.59, 'Duet', 'Both: quarrelling', BOTH)
    line(39.4, 'Voice', 'Glinda: just say sorry', PINKS)
    line(60.3, 'Voice', "Elphaba: I don't want it", GREENS)
    # Something's changed: a dim green glow, growing, until she shuts her eyes and jumps
    line(84.3, 'Aurora', 'Elphaba: something has changed', GREENS)
    line(107.2, 'Swell', 'Elphaba: no going back', GREENS)
    line(116.0, 'Voice', 'Elphaba: trusting her instincts', GREENS)
    s.moment(120.41, 'CloseEyes')
    s.moment(124.63, 'LiftOff', GREENS)
    line(126.2, 'Soar', 'Elphaba: defying gravity', FLYING)
    line(142.7, 'Voice', 'Glinda: delusions of grandeur', PINKS)
    line(147.3, 'Spiral', 'Elphaba: no more limits', GREENS)
    line(160.7, 'Voice', 'Elphaba: the love she lost', GREENS)
    s.moment(173.64, 'Burst', FLYING)
    line(173.5, 'Soar', 'Elphaba: defying gravity', FLYING)
    # Asking Glinda along: green alone, then pink joins it
    line(190.5, 'Voice', 'Elphaba: come with me', GREENS)
    line(200.4, 'Duet', 'Elphaba: the two of them together', BOTH)
    line(212.6, 'Voice', 'Elphaba: their dreams', GREENS)
    line(215.8, 'Voice', 'Glinda: joining in', PINKS)
    line(219.0, 'Duet', 'Both: just the two of us', BOTH)
    line(231.0, 'Soar', 'Both: defying gravity', BOTH)
    line(242.0, 'Aurora', 'Glinda has to choose', BOTH)
    line(253.3, 'Voice', 'Elphaba: are you coming?', GREENS)
    # The goodbye
    line(261.2, 'Voice', 'Glinda: letting her go', PINKS)
    s.moment(262.0, 'Bubble', PINKS)
    line(268.6, 'Voice', 'Elphaba: you too', GREENS)
    line(273.2, 'Duet', 'Both: goodbye, my friend', BOTH)
    # The guards burst in: torches, with her green growing above them until it takes the whole tree on "me!"
    line(293.6, 'Torches', "The guards! Elphaba: it's me you want", MOB)
    line(303.88, 'Voice', "Elphaba: it's me!", FLYING)
    s.moment(303.88, 'LiftOff', FLYING)
    s.moment(310.75, 'SweepLeft', FLYING)  # west
    line(321.6, 'Soar', 'Elphaba: flying free', FLYING)
    line(340.6, 'Voice', 'Elphaba: flying high', FLYING)
    line(346.5, 'Swell', "Elphaba: she'll be their equal", FLYING)
    line(353.7, 'Soar', 'Flying', FLYING)
    # Three long held notes, each climbing higher
    line(363.1, 'Voice', 'Elphaba: unlimited', FLYING)
    s.moment(380.95, 'Shine', FLYING)
    line(389.0, 'Soar', 'Elphaba: nobody can stop her', FLYING)
    line(399.0, 'Voice', "Elphaba: they'll never bring her down", FLYING)
    line(406.2, 'Voice', 'Glinda: be happy', PINKS)
    s.moment(406.2, 'Bubble', PINKS)
    line(408.4, 'Torches', 'The crowd below, Elphaba above', MOB)
    line(421.2, 'Soar', 'Elphaba: her battle cry', FLYING)
    s.moment(421.4, 'LiftOff', FLYING)
    line(434.0, 'Torches', 'The crowd: bring her down', MOB)
    s.moment(438.64, 'Drop', MOB[:2])
    line(442.8, 'Finale', 'Elphaba flies away', FLYING)
    s.moment(442.9, 'LiftOff', FLYING)
    s.moment(446.4, 'LiftOff', FLYING)  # the top of her last cry
    # The music cuts out at 7:30.3: so do the lights, then they come back softly
    line(450.3, 'Off', None, GREENS)
    line(452.5, 'Glow', None, GREENS)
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

    # Riff Raff, with Magenta cutting in; their voices light the tree. Then the darkness closes in on them
    s.section(0, 'Aurora', None, RIFFRAFF)
    s.section(5.2, 'Voice', "Riff Raff: madness", RIFFRAFF, exact=True)
    s.section(19.3, 'Voice', 'Magenta: not for long', MAGENTA, exact=True)
    s.section(22.7, 'Swell', 'Riff Raff: keeping control', RIFFRAFF)
    s.section(28.0, 'Voice', 'Riff Raff: remembering the dance', RIFFRAFF)
    s.moment(s.bar(28.0), 'Burst', RIFFRAFF)
    s.section(38.16, 'Duet', 'Both: into the void', [RIFFRAFF[0], MAGENTA[0]], exact=True)
    s.moment(38.4, 'CloseEyes')
    s.section(44.5, 'Spiral', "Let's do the Time Warp again!")
    s.moment(s.bar(44.5), 'Sparkles')
    dance(55.15)
    s.section(71.3, 'Spiral', "Let's do the Time Warp again!")
    s.moment(s.bar(71.3), 'Sparkles')
    # Magenta's dreamy verse, then she and Riff Raff trade lines
    s.section(82.1, 'Aurora', "Magenta: dreamy", MAGENTA)
    s.section(92.7, 'Voice', 'Magenta: another dimension', MAGENTA, exact=True)
    s.section(103.5, 'Voice', 'Riff Raff: a mind flip', RIFFRAFF, exact=True)
    s.section(106.4, 'Voice', 'Magenta: a time slip', MAGENTA, exact=True)
    s.section(109.4, 'Voice', 'Riff Raff: never the same', RIFFRAFF, exact=True)
    s.section(114.4, 'Voice', 'Magenta: spaced out', MAGENTA, exact=True)
    s.section(117.1, 'Voice', 'Riff Raff: sedated', RIFFRAFF, exact=True)
    s.section(120.9, 'Spiral', "Let's do the Time Warp again!")
    s.moment(s.bar(120.9), 'Sparkles')
    # Columbia's story
    s.section(132.0, 'Voice', 'Columbia: walking down the street', COLUMBIA)
    s.moment(135.0, 'Sparkles', ['#10E030'])                 # the evil wink
    s.section(137.7, 'Bounce', 'Columbia: shaken up', COLUMBIA)
    s.section(143.1, 'Aurora', 'Columbia: a change', COLUMBIA + RIFFRAFF[:1], exact=True)
    s.section(147.2, 'Spin', "Let's do the Time Warp again!")
    s.moment(s.bar(147.2), 'Sparkles')
    dance(157.9)
    s.section(173.9, 'Spiral', "Let's do the Time Warp again!")
    s.moment(174.45, 'Burst')  # the band's big hit into the chorus
    # Columbia's tap dance: her gold twinkles on each tap
    s.section(184.6, 'Sparkle', 'Columbia: tap dance', COLUMBIA)
    s.section(193.3, 'Swell', 'Building up', DANCE)
    s.section(201.4, 'Spin', "Let's do the Time Warp again!")
    s.moment(s.bar(201.4), 'Burst')
    dance(212.2)
    s.section(228.2, 'Finale', "Let's do the Time Warp again!")
    s.moment(s.bar(228.2), 'LiftOff', DANCE)
    # Everyone falls to the floor
    s.moment(243.6, 'Drop', DANCE)
    s.section(244.0, 'Glow', exact=True)
    s.save()


# The other songs each have their own file in songs/ (so their colour names don't clash), with a choreograph(Song)
SONG_MODULES = ['the_greatest_show', 'this_is_me', 'mamma_mia', 'youre_the_one_that_i_want', 'all_i_want_for_christmas',
                'rockin_around_the_christmas_tree', 'dont_stop_me_now']


if __name__ == '__main__':
    import importlib, sys
    sys.path.insert(0, HERE)
    ex_wives()
    for name in SONG_MODULES:
        importlib.import_module('songs.' + name).choreograph(Song)
    defying_gravity()
    time_warp()
