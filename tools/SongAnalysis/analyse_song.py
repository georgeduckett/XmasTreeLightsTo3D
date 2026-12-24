"""
Works out a song's beat map and a first choreography from its audio, for the Song Light Show.

    pip install librosa soundfile
    python analyse_song.py song.mp3 TreeLightsWeb/SongData/my-song.json --bpm 120 [--keep-choreography]

Use the audio exactly as the YouTube video plays it (not trimmed), so the times match the video.

It writes:
  beats       every beat's time (seconds into the video), tracked so it follows a song that speeds up or slows down
  downbeats   which beats start a bar (indexes into beats)
  sections    where the song changes (found from how the music repeats and how loud it is), each with a look:
              repeated loud parts (choruses) share a look, quiet parts glow or sparkle, a part that builds into a
              much louder one fills, and the last loud part is the finale
  moments     a burst where the music suddenly gets much louder, and a sparkle shower at the start of each chorus

With --keep-choreography, an existing file's sections and moments are kept (only the beats are updated), for a song
whose choreography was written by hand.
"""
import argparse, json, os
import numpy as np
import librosa

SR, HOP = 22050, 256


def frames(t):
    return np.round(np.asarray(t) * SR / HOP).astype(int)


def track_beats(y, bpm):
    env = librosa.onset.onset_strength(y=y, sr=SR, hop_length=HOP)
    _, beats = librosa.beat.beat_track(onset_envelope=env, sr=SR, hop_length=HOP, start_bpm=bpm, tightness=300, trim=False)
    return librosa.frames_to_time(beats, sr=SR, hop_length=HOP)


def beat_features(y, bt):
    S = np.abs(librosa.stft(y, hop_length=HOP))
    freqs = librosa.fft_frequencies(sr=SR)
    low = librosa.onset.onset_strength(S=librosa.amplitude_to_db(S[freqs < 150]), sr=SR, hop_length=HOP)
    chroma = librosa.feature.chroma_stft(S=S ** 2, sr=SR, hop_length=HOP)
    mfcc = librosa.feature.mfcc(S=librosa.power_to_db(librosa.feature.melspectrogram(S=S ** 2, sr=SR)), n_mfcc=13)
    rms = librosa.feature.rms(S=S)[0]
    idx = np.clip(frames(bt), 0, chroma.shape[1] - 1)
    bounds = np.r_[idx, chroma.shape[1]]
    sync = lambda m: np.array([m[..., a:max(a + 1, b)].mean(axis=-1) for a, b in zip(bounds[:-1], bounds[1:])])
    bchroma, bmfcc, brms = sync(chroma), sync(mfcc), sync(rms)
    norm = bchroma / (np.linalg.norm(bchroma, axis=1, keepdims=True) + 1e-9)
    change = np.r_[0, 1 - np.sum(norm[1:] * norm[:-1], axis=1)]
    lo = np.array([low[max(0, i - 1):i + 2].max() for i in idx])
    z = lambda v: (v - np.median(v)) / (np.std(v) + 1e-9)
    return z(change), z(lo), bchroma, bmfcc, brms


def find_downbeats(change, lo, beats_per_bar=4, switch_cost=3.0, window=8):
    """Which beats start bars: the phase (mod beats_per_bar) where the harmony changes and the bass hits, allowed to
    shift now and then (for a bar of 2 or 6 beats), found with the Viterbi algorithm."""
    n = len(change)
    feature = change + 0.5 * lo
    evidence = np.zeros((n, beats_per_bar))
    for k in range(beats_per_bar):
        m = np.zeros(n)
        m[k::beats_per_bar] = feature[k::beats_per_bar]
        evidence[:, k] = np.convolve(m, np.ones(2 * window * beats_per_bar + 1), 'same') / (2 * window)
    cost = np.zeros(beats_per_bar)
    back = np.zeros((n, beats_per_bar), int)
    for i in range(n):
        new = np.zeros(beats_per_bar)
        for k in range(beats_per_bar):
            options = cost + np.where(np.arange(beats_per_bar) == k, 0, switch_cost)
            j = int(np.argmin(options))
            back[i, k] = j
            new[k] = options[j] - evidence[i, k]
        cost = new
    k = int(np.argmin(cost))
    path = [0] * n
    for i in range(n - 1, -1, -1):
        path[i] = k
        k = back[i, k]
    downs = []
    for i in range(n):
        if i % beats_per_bar == path[i] and (not downs or i - downs[-1] >= 2):
            downs.append(i)
    return downs


def find_sections(bt, downs, bchroma, bmfcc, brms, duration):
    """Splits the song into parts at bar lines, groups parts that sound alike, and picks a look for each."""
    feats = np.hstack([librosa.util.normalize(bchroma, axis=1), librosa.util.normalize(bmfcc[:, 1:], axis=1)])
    k = max(4, int(round(duration / 22)))
    bounds = librosa.segment.agglomerative(feats.T, k)
    # Snap each boundary to the nearest bar line, and drop ones closer than 4 bars
    snapped = []
    for b in bounds:
        d = min(downs, key=lambda x: abs(x - b))
        if not snapped or d - snapped[-1] >= 4 * 4:
            snapped.append(d)
    if snapped[0] != 0:
        snapped.insert(0, 0)
    parts = []
    for a, b in zip(snapped, snapped[1:] + [len(bt)]):
        parts.append(dict(start=a, end=b, loud=float(brms[a:b].mean()), sound=feats[a:b].mean(axis=0)))
    loudness = np.array([p['loud'] for p in parts])
    quiet, loud = np.percentile(loudness, 30), np.percentile(loudness, 70)
    # Group parts that sound alike (choruses come back sounding the same)
    groups = []
    for p in parts:
        for g, members in enumerate(groups):
            q = members[0]
            sim = np.dot(p['sound'], q['sound']) / (np.linalg.norm(p['sound']) * np.linalg.norm(q['sound']) + 1e-9)
            if sim > 0.97:
                p['group'] = g
                members.append(p)
                break
        else:
            p['group'] = len(groups)
            groups.append([p])
    loud_looks = ['Rise', 'Spin', 'Fireworks', 'Spiral']
    mid_looks = ['Pulse', 'Bounce', 'TakeTurns', 'Spiral']
    quiet_looks = ['Glow', 'Sparkle']
    used = {}
    sections, moments = [], []
    last_loud = max(i for i, p in enumerate(parts) if p['loud'] >= np.median(loudness))
    for i, p in enumerate(parts):
        nxt = parts[i + 1] if i + 1 < len(parts) else None
        repeated = len(groups[p['group']]) > 1
        if p['group'] in used:
            look = used[p['group']]
        elif p['loud'] <= quiet:
            look = quiet_looks[len(used) % 2]
        elif p['loud'] >= loud:
            look = loud_looks[sum(1 for l in used.values() if l in loud_looks) % len(loud_looks)]
        else:
            look = mid_looks[sum(1 for l in used.values() if l in mid_looks) % len(mid_looks)]
        used.setdefault(p['group'], look)
        if i == last_loud and i >= len(parts) - 3:
            look = 'Finale'
        start = float(bt[p['start']]) if i else 0.0
        sections.append(dict(start=round(start, 2), look=look))
        # A part that builds into a much louder one fills over its last 2 bars
        if nxt and nxt['loud'] > 1.4 * p['loud'] and p['end'] - p['start'] >= 16:
            sections.append(dict(start=round(float(bt[max(p['start'], p['end'] - 8)]), 2), look='Fill'))
        if repeated and p['loud'] >= loud and i:
            moments.append(dict(time=round(start, 2), kind='Sparkles'))
    # Bursts where it suddenly gets much louder (bar on bar)
    bar_loud = [float(brms[a:b].mean()) for a, b in zip(downs, downs[1:] + [len(bt)])]
    for j in range(1, len(downs)):
        if bar_loud[j] > 1.8 * bar_loud[j - 1] and bar_loud[j] > np.median(bar_loud):
            t = round(float(bt[downs[j]]), 2)
            if all(abs(t - m['time']) > 4 for m in moments):
                moments.append(dict(time=t, kind='Burst'))
    sections.sort(key=lambda s: s['start'])
    moments.sort(key=lambda m: m['time'])
    return sections, moments


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('audio')
    parser.add_argument('output')
    parser.add_argument('--bpm', type=float, default=120, help="roughly how fast the song is (to help find the right beat)")
    parser.add_argument('--keep-choreography', action='store_true')
    args = parser.parse_args()
    y, _ = librosa.load(args.audio, sr=SR, mono=True)
    bt = track_beats(y, args.bpm)
    change, lo, bchroma, bmfcc, brms = beat_features(y, bt)
    downs = find_downbeats(change, lo)
    data = dict(beats=[round(float(t), 3) for t in bt], downbeats=[int(d) for d in downs])
    if args.keep_choreography and os.path.exists(args.output):
        old = json.load(open(args.output))
        data['sections'], data['moments'] = old.get('sections', []), old.get('moments', [])
    else:
        data['sections'], data['moments'] = find_sections(bt, downs, bchroma, bmfcc, brms, len(y) / SR)
    ibi = np.diff(bt)
    print(f"{len(bt)} beats (about {60 / np.median(ibi):.1f} a minute), {len(downs)} bars, "
          f"{len(data['sections'])} sections, {len(data['moments'])} moments")
    with open(args.output, 'w') as f:
        json.dump(data, f, separators=(',', ':'))


if __name__ == '__main__':
    main()
