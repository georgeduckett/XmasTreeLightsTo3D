"""
Works out how a song sounds all the way through, for the Song Light Show's lights to follow as well as the beat, and saves
it to TreeLightsWeb/SongData/(id).audio.json. There are five curves, each a byte (0-255) every 1/20 second, in base64:

  volume  how loud it is (in decibels, from the song's quietest to its loudest)
  voice   how strongly someone's singing: the sound in the middle of the stereo picture, where it holds a clear note
  pitch   how high they're singing, from the lowest to the highest notes sung in the song (held through the gaps)
  hits    the attack of each note, drum or chord, wherever it falls (on the beat or not)
  bright  how much of the sound is high up (cymbals, strings, bells)

and "pulses": the times it suddenly gets louder than it's just been (a drum hit, a chord crashing in), and how strongly
(0-1), for the lights to pulse on. Hits that are just like the ones around them count for less, so a steady drum beat
doesn't pulse on every beat.

    pip install librosa soundfile onnxruntime
    pip install --no-deps basic-pitch        (Spotify's note finder: only its small model file is used)
    python sound_curves.py song.mp3 ../../TreeLightsWeb/SongData/my-song.audio.json
    python sound_curves.py --pulses-only ...      (just works out the pulses again, in a file that's already there)
"""
import argparse, base64, glob, importlib.util, json, os

import librosa
import numpy as np
import onnxruntime
import soundfile
from scipy.ndimage import median_filter, uniform_filter1d
from scipy.signal import find_peaks

RATE = 20
SR, HOP = 22050, 256
WINDOW, TRIM = 43844, 15              # the model's window (samples), and the frames dropped from each end of one
LOWEST, HIGHEST = 48, 84              # the range of sung notes looked for (MIDI: C3 to C6)


def middle(stereo, sr):
    """What's in the middle of the stereo picture (mostly the singing)."""
    left, right = (librosa.stft(stereo[:, c], n_fft=4096, hop_length=1024) for c in (0, 1))
    smooth = lambda a: uniform_filter1d(a, 5, axis=1)
    cross = left * np.conj(right)
    cross = smooth(cross.real) + 1j * smooth(cross.imag)
    alike = 2 * np.abs(cross) / (smooth(abs(left) ** 2) + smooth(abs(right) ** 2) + 1e-9) * np.cos(np.angle(cross))
    mask = np.clip((alike - 0.6) / 0.35, 0, 1) ** 2
    f = librosa.fft_frequencies(sr=sr, n_fft=4096)
    mask[(f < 130) | (f > 8000)] = 0
    return librosa.istft((left + right) / 2 * mask, hop_length=1024, n_fft=4096, length=len(stereo))


def sung_notes(y):
    """The most likely sung note (MIDI, to a third of a semitone) and how clear it is, and the frames a second."""
    folder = importlib.util.find_spec('basic_pitch').submodule_search_locations[0]
    model = onnxruntime.InferenceSession(glob.glob(os.path.join(folder, '**', '*.onnx'), recursive=True)[0])
    hop = WINDOW - 2 * TRIM * HOP
    y = np.concatenate([np.zeros(TRIM * HOP), y]).astype('f4')
    found = []
    for a in range(0, len(y), hop):
        w = y[a:a + WINDOW]
        w = np.pad(w, (0, WINDOW - len(w)))
        found.append(model.run(['StatefulPartitionedCall:0'], {'serving_default_input_2:0': w[None, :, None]})[0][0][TRIM:-TRIM])
    fps = len(found[0]) / (hop / SR)
    notes = np.concatenate(found)
    lo, hi = 3 * (LOWEST - 21), 3 * (HIGHEST - 21)
    # A note counts for more if its octave's there too, and jumping between notes costs (so it follows one tune)
    clear = notes[:, lo:hi] + 0.4 * np.pad(notes, ((0, 0), (0, 36)))[:, lo + 36:hi + 36]
    n = hi - lo
    cost = np.minimum(0.06 * np.abs(np.arange(n)[:, None] - np.arange(n)[None]), 0.9)
    score = np.log(clear + 0.03)
    best, back = score[0].copy(), np.zeros((len(score), n), int)
    for t in range(1, len(score)):
        q = best[None] - cost
        back[t] = q.argmax(1)
        best = q.max(1) + score[t]
    path = np.zeros(len(score), int)
    path[-1] = best.argmax()
    for t in range(len(score) - 1, 0, -1): path[t - 1] = back[t][path[t]]
    return LOWEST + path / 3, notes[np.arange(len(notes)), path + lo], fps


def follow(x, attack, release):
    """Smooths a curve, rising quickly and falling slowly (seconds)."""
    out, v = np.zeros(len(x)), 0.0
    up, down = (1 - np.exp(-1 / (RATE * s)) for s in (attack, release))
    for i, a in enumerate(x):
        v += (a - v) * (up if a > v else down)
        out[i] = v
    return out


def pulses(path, most_a_minute=28, apart=0.45):
    y, _ = librosa.load(path, sr=SR, mono=True)
    hop = 220
    power = np.abs(librosa.stft(y, n_fft=1024, hop_length=hop)) ** 2
    f = librosa.fft_frequencies(sr=SR, n_fft=1024)

    def db(p):
        d = 10 * np.log10(np.maximum(p.sum(axis=0), 1e-10))
        return np.maximum(d, np.percentile(d, 98) - 40)

    def jump(d):
        # How much louder than the 0.7 seconds before
        n = int(0.7 * SR / hop)
        return d - np.array([d[max(0, i - n - 3):max(1, i - 3)].mean() for i in range(len(d))])

    full = db(power)
    # (Drums and cymbals can jump out without the whole mix getting much louder)
    drums = jump(db(power[f < 160]))
    sudden = jump(full) + 0.25 * np.clip(drums, 0, 12) + 0.25 * np.clip(jump(db(power[f > 1500])), 0, 12)
    at, _ = find_peaks(sudden, height=6, distance=int(0.3 * SR / hop), prominence=4)
    loud = full[at] - np.percentile(full, 98)
    # A drum in a quiet part only has to be loud for that part (but not a voice, or every line would pulse)
    around = int(8 * SR / hop)
    here = np.array([full[i] - np.percentile(full[max(0, i - around):i + around], 97) for i in at])
    loud = np.where((drums[at] > 9) & (loud > -30), np.maximum(loud, here - 3), loud)
    at, loud = at[loud > -18], loud[loud > -18]
    times, sudden = at * hop / SR, sudden[at]
    usual = np.array([np.median(sudden[abs(times - t) < 5]) for t in times])
    strength = np.clip((sudden - 7 - 0.65 * np.maximum(usual - 7, 0)) / 8, 0, 1) * np.clip((loud + 18) / 11, 0, 1)
    chosen = []
    for i in np.argsort(-strength):
        if strength[i] < 0.2 or len(chosen) >= most_a_minute * len(y) / SR / 60: break
        if all(abs(times[i] - times[c]) >= apart for c in chosen): chosen.append(i)
    # (The loudest point's a little after the start of the hit)
    return [dict(time=round(max(0, float(times[i]) - 0.03), 2), strength=round(float(strength[i]), 2)) for i in sorted(chosen)]


def curves(path):
    stereo, sr = soundfile.read(path, always_2d=True)
    if stereo.shape[1] == 1: stereo = np.repeat(stereo, 2, axis=1)
    y = librosa.resample(stereo.mean(axis=1), orig_sr=sr, target_sr=SR)
    n = int(len(y) / SR * RATE)
    at = np.arange(n) / RATE
    sample = lambda x, fps: np.interp(at, np.arange(len(x)) / fps, x)
    fps = SR / HOP
    power = np.abs(librosa.stft(y, n_fft=2048, hop_length=HOP)) ** 2
    f = librosa.fft_frequencies(sr=SR)
    heard = power * librosa.db_to_power(librosa.A_weighting(np.maximum(f, 20)))[:, None]

    def level(p, low, high):
        db = 10 * np.log10(np.maximum(sample(uniform_filter1d(p, 9), fps), 1e-10))
        return np.clip((db - np.percentile(db, low)) / (np.percentile(db, high) - np.percentile(db, low)), 0, 1)

    loud = (0.5 * power + heard).sum(axis=0)
    db = 10 * np.log10(np.maximum(sample(uniform_filter1d(loud, 9), fps), 1e-10))
    top = np.percentile(db, 98)
    bottom = max(np.percentile(db, 4), top - 36)
    volume = follow(np.clip((db - bottom) / (top - bottom), 0, 1), 0.06, 0.35)

    onset = librosa.onset.onset_strength(S=librosa.power_to_db(librosa.feature.melspectrogram(S=power, sr=SR)), sr=SR)
    onset = uniform_filter1d(onset, 3)
    peaks = np.array([onset[int(t * fps):int((t + 1 / RATE) * fps) + 1].max(initial=0) for t in at])
    # (Quiet notes' attacks count for less)
    hits = follow(np.clip((peaks / np.percentile(peaks, 98) - 0.25) / 0.75, 0, 1) * (0.3 + 0.7 * volume), 0.005, 0.22)

    share = heard[f > 3000].sum(axis=0) / (heard.sum(axis=0) + 1e-9)
    share = sample(uniform_filter1d(share, 15), fps)
    bright = np.clip(share / np.percentile(share, 97), 0, 1) * volume

    singing = librosa.resample(middle(stereo, sr), orig_sr=sr, target_sr=SR)
    note, clear, note_fps = sung_notes(singing)
    note, clear = median_filter(note, 25), uniform_filter1d(clear, 13)
    note, clear = sample(note, note_fps), sample(clear, note_fps)
    sung = level(librosa.feature.rms(y=singing, hop_length=HOP)[0] ** 2, 10, 97)
    voice = follow(np.clip((clear - 0.13) / 0.3, 0, 1) * sung, 0.08, 0.3)
    held = clear > 0.24
    low, high = np.percentile(note[held], 3), np.percentile(note[held], 99)
    pitch = np.interp(at, at[held], np.clip((note[held] - low) / (high - low), 0, 1))
    pitch = uniform_filter1d(pitch, 3)
    return dict(volume=volume, voice=voice, pitch=pitch, hits=hits, bright=bright)


if __name__ == '__main__':
    parser = argparse.ArgumentParser()
    parser.add_argument('audio')
    parser.add_argument('output')
    parser.add_argument('--pulses-only', action='store_true')
    args = parser.parse_args()
    if args.pulses_only:
        with open(args.output) as file: data = json.load(file)
        data['pulses'] = pulses(args.audio)
        with open(args.output, 'w') as out: json.dump(data, out, separators=(',', ':'))
        print(args.output, len(data['pulses']), 'pulses')
        raise SystemExit
    found = curves(args.audio)
    data = {'rate': RATE, **{k: base64.b64encode(np.round(v * 255).astype('u1').tobytes()).decode() for k, v in found.items()},
            'pulses': pulses(args.audio)}
    with open(args.output, 'w') as out: json.dump(data, out, separators=(',', ':'))
    print(args.output, {k: round(float(v.mean()), 2) for k, v in found.items()})
