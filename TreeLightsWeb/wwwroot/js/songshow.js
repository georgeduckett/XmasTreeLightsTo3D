// The Song Light Show page: lists the songs, plays the chosen one's YouTube video, and tells the server where the video
// is (a few times a second, and straight away when it's played, paused, moved or ends) so the lights keep in time with it.
// It also has the tools to tune a song (tap along to find its beat, choose its looks, sections and colours) and to add
// new songs.
(() => {
    const $ = id => document.getElementById(id);
    const AUTO = 'Auto';
    let songs = [], looks = [], momentKinds = [], lightsLead = 150;
    let song = null;        // the song showing (as saved)
    let editing = null;     // a copy of it being changed in the tuner
    let player = null, playerReady = false, pendingVideo = null;
    let lastSample = { time: 0, at: performance.now(), playing: false };
    let taps = [];

    // ----- Talking to the server -----

    async function post(url, body) {
        const response = await fetch(url, {
            method: 'POST',
            headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
            body: body === undefined ? undefined : JSON.stringify(body),
        });
        if (!response.ok) throw new Error(await response.text() || response.statusText);
        return response.json();
    }

    async function load() {
        const response = await fetch('/Songs/List', { cache: 'no-store' });
        const data = await response.json();
        songs = data.songs;
        looks = data.looks;
        momentKinds = data.moments;
        lightsLead = data.lightsLeadMs;
        showLead();
        drawSongList();
    }

    function playerState() {
        if (!player || !playerReady || !song) return null;
        const state = player.getPlayerState();
        return {
            songId: song.id,
            seconds: player.getCurrentTime() || 0,
            playing: state === YT.PlayerState.PLAYING,
            ended: state === YT.PlayerState.ENDED,
        };
    }

    let sending = false;
    async function sendPosition(start) {
        const position = playerState();
        if (!position || (sending && !start)) return;
        sending = true;
        try {
            const result = await post('/Songs/Position', { ...position, start: !!start });
            $('treeStatus').textContent = result.showing ? '' : 'The tree is showing something else: press play again to bring it back.';
        } catch (err) {
            $('treeStatus').textContent = "Couldn't reach the tree: " + err.message;
        } finally {
            sending = false;
        }
    }
    setInterval(() => sendPosition(false), 400);

    // ----- The song list -----

    function drawSongList() {
        const list = $('songList');
        list.innerHTML = '';
        const groups = [...new Set(songs.map(s => s.group))];
        for (const group of groups) {
            const heading = document.createElement('h2');
            heading.className = 'h5 mt-3';
            heading.textContent = group;
            list.appendChild(heading);
            const row = document.createElement('div');
            row.className = 'd-flex flex-wrap gap-2';
            for (const s of songs.filter(x => x.group === group)) {
                const tile = document.createElement('button');
                tile.type = 'button';
                tile.className = 'song-tile' + (song && song.id === s.id ? ' active' : '');
                tile.innerHTML = '<div class="fw-bold"></div><div class="small text-muted"></div><div class="dots mt-1"></div>';
                tile.children[0].textContent = s.title;
                tile.children[1].textContent = s.artist + (s.tuned ? '' : ' · not tuned yet');
                for (const colour of s.colours) {
                    const dot = document.createElement('span');
                    dot.style.background = colour;
                    dot.style.border = '1px solid #999';
                    tile.children[2].appendChild(dot);
                }
                tile.addEventListener('click', () => {
                    choose(s.id, true);
                    $('stage').scrollIntoView({ behavior: 'smooth', block: 'start' });
                });
                row.appendChild(tile);
            }
            list.appendChild(row);
        }
    }

    function choose(id, play) {
        const found = songs.find(s => s.id === id);
        if (!found) return;
        const videoChanged = !song || song.videoId !== found.videoId;
        song = found;
        editing = structuredClone(found);
        taps = [];
        $('stage').classList.remove('d-none');
        $('songTitle').textContent = song.title;
        $('songArtist').textContent = song.artist;
        const badge = $('tunedBadge');
        badge.className = 'badge ' + (song.tuned ? 'bg-success' : 'bg-warning text-dark');
        badge.textContent = song.tuned ? 'Beat tuned' : 'Beat not tuned yet: tap along below';
        $('videoError').classList.add('d-none');
        history.replaceState(null, '', '?song=' + encodeURIComponent(song.id));
        drawSongList();
        drawTuner();
        showTaps();
        if (videoChanged) loadVideo(song.videoId, play);
        else if (play && playerReady) player.playVideo();
    }

    // ----- The video -----

    window.onYouTubeIframeAPIReady = () => {
        player = new YT.Player('player', {
            playerVars: { rel: 0, playsinline: 1 },
            events: {
                onReady: () => {
                    playerReady = true;
                    if (pendingVideo) {
                        loadVideo(pendingVideo.id, pendingVideo.play);
                        pendingVideo = null;
                    }
                },
                onStateChange: event => {
                    sample();
                    sendPosition(event.data === YT.PlayerState.PLAYING);
                },
                onError: event => {
                    const box = $('videoError');
                    box.classList.remove('d-none');
                    box.textContent = event.data === 101 || event.data === 150
                        ? "This video's owner doesn't let it play on other sites. Find another upload of the song on YouTube (an official audio or lyric video often works) and paste its link under Tune this song."
                        : "YouTube couldn't play this video (error " + event.data + "). Check the link under Tune this song.";
                },
            },
        });
    };

    function loadVideo(id, play) {
        if (!playerReady) {
            pendingVideo = { id, play };
            return;
        }
        if (play) player.loadVideoById(id); else player.cueVideoById(id);
    }

    (() => {
        const tag = document.createElement('script');
        tag.src = 'https://www.youtube.com/iframe_api';
        document.head.appendChild(tag);
    })();

    // The video's time, worked out smoothly between readings (YouTube's own only moves on every so often)
    function sample() {
        if (!player || !playerReady) return;
        const playing = player.getPlayerState() === YT.PlayerState.PLAYING;
        lastSample = { time: player.getCurrentTime() || 0, at: performance.now(), playing };
    }
    setInterval(sample, 250);

    function videoTime() {
        return lastSample.time + (lastSample.playing ? (performance.now() - lastSample.at) / 1000 : 0);
    }

    // ----- What the lights are doing (worked out here the same way as on the server, to show on the page) -----

    function sectionAt(s, time) {
        let index = -1;
        for (let i = 0; i < s.sections.length && s.sections[i].start <= time; i++) index = i;
        return index < 0 ? null : s.sections[index];
    }

    // Where a time is in a song's beat map (worked out from its audio), as on the server
    function momentFromBeats(s, time) {
        const b = s.beats, d = s.downbeats, n = b.length;
        let lo = 0, hi = n - 1;
        while (lo < hi) { const mid = (lo + hi + 1) >> 1; if (b[mid] <= time) lo = mid; else hi = mid - 1; }
        const i = b[0] > time ? -1 : lo;
        const beat = i < 0 ? (time - b[0]) / (b[1] - b[0])
            : i >= n - 1 ? n - 1 + (time - b[n - 1]) / (b[n - 1] - b[n - 2])
            : i + (time - b[i]) / (b[i + 1] - b[i]);
        const beatIndex = Math.floor(beat);
        let j = -1;
        for (let k = 0; k < d.length && d[k] <= beatIndex; k++) j = k;
        let bar, barStart;
        if (j < 0) {
            const first = d.length ? d[0] : 0;
            bar = Math.floor((beat - first) / s.beatsPerBar);
            barStart = first + bar * s.beatsPerBar;
        } else {
            bar = j;
            barStart = d[j];
        }
        return { beat, beatIndex, beatPhase: beat - beatIndex, bar, beatInBar: beatIndex - barStart };
    }

    function moment(s, time) {
        const section = sectionAt(s, time);
        if (!(section && section.bpm) && s.beats && s.beats.length >= 2) return momentFromBeats(s, time);
        const [first, bpm] = section && section.bpm ? [section.start, section.bpm] : [s.firstBeat, s.bpm];
        const beat = (time - first) * bpm / 60;
        const beatIndex = Math.floor(beat);
        const bar = Math.floor(beat / s.beatsPerBar);
        return { beat, beatIndex, beatPhase: beat - beatIndex, bar, beatInBar: ((beatIndex % s.beatsPerBar) + s.beatsPerBar) % s.beatsPerBar };
    }

    function lookAt(s, time) {
        const m = moment(s, time);
        const section = sectionAt(s, time);
        const look = s.sections.length ? (section ? section.look : 'Glow') : AUTO;
        if (look !== AUTO) return look;
        if (m.beat < 0 || !s.looks.length) return 'Glow';
        return s.looks[Math.floor(m.bar / Math.max(1, s.barsPerLook)) % s.looks.length];
    }

    function lookLabel(name) {
        if (name === AUTO) return 'Take turns';
        return (looks.find(l => l.name === name) || { label: name }).label;
    }

    function animate() {
        requestAnimationFrame(animate);
        const s = editing;
        if (!s || !playerReady) return;
        const time = videoTime();
        const m = moment(s, time);
        const light = $('beatLight');
        if (m.beat < 0) {
            light.style.backgroundColor = 'transparent';
            $('barCount').textContent = '-';
            $('beatCount').textContent = '-';
        } else {
            const section = sectionAt(s, time);
            const colours = section && section.colours && section.colours.length ? section.colours : s.colours.length ? s.colours : ['#888888'];
            light.style.backgroundColor = colours[m.beatIndex % colours.length];
            light.style.opacity = (0.25 + 0.75 * Math.exp(-m.beatPhase * 4)).toFixed(2);
            $('barCount').textContent = m.bar + 1;
            $('beatCount').textContent = m.beatInBar + 1;
        }
        $('lookName').textContent = lookLabel(lookAt(s, time));
        const section = sectionAt(s, time);
        $('sectionLabel').textContent = section && section.label ? '(' + section.label + ')' : '';
    }
    requestAnimationFrame(animate);

    // ----- How far ahead the lights run -----

    function showLead() {
        $('leadText').textContent = `(lights ${lightsLead} ms ahead)`;
    }

    async function changeLead(by) {
        lightsLead += by;
        showLead();
        try {
            lightsLead = (await post('/Songs/LightsLead?milliseconds=' + lightsLead)).lightsLeadMs;
            showLead();
        } catch { }
    }
    $('lightsLate').addEventListener('click', () => changeLead(25));
    $('lightsEarly').addEventListener('click', () => changeLead(-25));

    // ----- Tapping along -----

    // Fits a straight line through the taps (beat number against time), working out which beat each tap was from the fit so
    // far (so taps can stop and start again later in the song) and leaving out taps too far off the beat
    function fitTaps() {
        if (taps.length < 2) return null;
        const diffs = [];
        for (let i = 1; i < Math.min(taps.length, 9); i++) {
            const d = taps[i] - taps[i - 1];
            if (d > 0.2 && d < 2) diffs.push(d);
        }
        if (!diffs.length) return null;
        diffs.sort((a, b) => a - b);
        let period = diffs[Math.floor(diffs.length / 2)];
        let start = taps[0];
        const points = [[0, taps[0]]];
        for (let i = 1; i < taps.length; i++) {
            const n = Math.round((taps[i] - start) / period);
            const off = Math.abs(taps[i] - (start + n * period));
            if (n <= 0 || off > period * 0.35 || points.some(p => p[0] === n)) continue;
            points.push([n, taps[i]]);
            if (points.length >= 3) [start, period] = line(points);
        }
        if (points.length < 4) return { count: points.length };
        return { count: points.length, start, period, bpm: 60 / period };
    }

    function line(points) {
        const n = points.length;
        const mx = points.reduce((a, p) => a + p[0], 0) / n, my = points.reduce((a, p) => a + p[1], 0) / n;
        let sxy = 0, sxx = 0;
        for (const [x, y] of points) { sxy += (x - mx) * (y - my); sxx += (x - mx) * (x - mx); }
        const slope = sxy / sxx;
        return [my - slope * mx, slope];
    }

    function tap() {
        if (!song || !playerReady) return;
        sample();
        taps.push(videoTime());
        showTaps();
        const button = $('tap');
        button.classList.replace('btn-dark', 'btn-secondary');
        setTimeout(() => button.classList.replace('btn-secondary', 'btn-dark'), 80);
    }

    function showTaps() {
        const fit = fitTaps();
        const result = $('tapResult');
        $('useTaps').disabled = !(fit && fit.bpm);
        if (!taps.length) result.textContent = 'No taps yet.';
        else if (!fit || !fit.bpm) result.textContent = `${taps.length} tap${taps.length === 1 ? '' : 's'}: keep going…`;
        else result.textContent = `${fit.count} beats: ${fit.bpm.toFixed(2)} beats a minute, first beat at ${fit.start.toFixed(2)}s.`;
    }

    // (A click from the keyboard is left to the Space handler below, so a tap isn't counted twice)
    $('tap').addEventListener('click', event => { if (event.detail !== 0) tap(); });
    document.addEventListener('keydown', event => {
        if (event.code !== 'Space' || !$('tuner').open) return;
        // (Space taps wherever the focus is, unless it's somewhere to type)
        if (['INPUT', 'SELECT', 'TEXTAREA'].includes(document.activeElement?.tagName)) return;
        event.preventDefault();
        if (!event.repeat) tap();
    });
    $('clearTaps').addEventListener('click', () => { taps = []; showTaps(); });
    $('useTaps').addEventListener('click', () => {
        const fit = fitTaps();
        if (!fit || !fit.bpm) return;
        editing.bpm = Math.round(fit.bpm * 100) / 100;
        editing.firstBeat = Math.round(Math.max(0, fit.start) * 100) / 100;
        // (A steady beat from tapping replaces a beat map from the song's audio)
        editing.beats = [];
        editing.downbeats = [];
        editing.tuned = true;
        drawTuner();
        save('Beat saved.');
    });

    // ----- The rest of the tuner -----

    function drawTuner() {
        const s = editing;
        $('bpm').value = s.bpm;
        $('beatMapNote').textContent = s.beats && s.beats.length
            ? `This song's beat comes from its audio (${s.beats.length} beats in ${s.downbeats.length} bars, following any speeding up or slowing down), so the speed and first beat below aren't used. Tapping along replaces it with a steady beat.`
            : '';
        $('firstBeat').value = s.firstBeat;
        $('beatsPerBar').value = s.beatsPerBar;
        $('barsPerLook').value = s.barsPerLook;
        $('editTitle').value = s.title;
        $('editArtist').value = s.artist;
        $('editVideo').value = s.videoId;
        $('deleteSong').textContent = s.builtIn ? 'Put back as it came' : 'Delete song';
        $('saveStatus').textContent = '';

        const lookList = $('looks');
        lookList.innerHTML = '';
        s.looks.forEach((name, index) => {
            const chip = document.createElement('span');
            chip.className = 'look-chip';
            chip.title = (looks.find(l => l.name === name) || {}).description || '';
            chip.append(lookLabel(name));
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.textContent = '×';
            remove.setAttribute('aria-label', 'Remove ' + lookLabel(name));
            remove.addEventListener('click', () => { s.looks.splice(index, 1); drawTuner(); });
            chip.appendChild(remove);
            lookList.appendChild(chip);
        });
        const addSelect = $('addLookSelect');
        if (!addSelect.options.length) {
            for (const look of looks) addSelect.add(new Option(look.label, look.name));
        }

        const rows = $('sections');
        rows.innerHTML = '';
        if (!s.sections.length) {
            rows.innerHTML = '<tr><td colspan="6" class="small text-muted">No sections: the looks take turns.</td></tr>';
        }
        s.sections.forEach((section, index) => {
            const row = document.createElement('tr');
            const time = timeInput(section.start, value => { section.start = value; sortSections(); });
            const select = document.createElement('select');
            select.className = 'form-select form-select-sm';
            select.add(new Option('Take turns', AUTO));
            for (const look of looks) select.add(new Option(look.label, look.name));
            select.value = section.look;
            select.title = (looks.find(l => l.name === section.look) || {}).description || '';
            select.addEventListener('change', () => { section.look = select.value; drawTuner(); });
            const go = document.createElement('button');
            go.type = 'button';
            go.className = 'btn btn-sm btn-outline-secondary me-1';
            go.textContent = 'Go';
            go.addEventListener('click', () => { if (playerReady) player.seekTo(Math.max(0, section.start - 2), true); });
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'btn btn-sm btn-outline-danger';
            remove.textContent = '×';
            remove.addEventListener('click', () => { s.sections.splice(index, 1); drawTuner(); });
            const label = document.createElement('input');
            label.type = 'text';
            label.className = 'form-control form-control-sm';
            label.placeholder = 'e.g. Glinda';
            label.value = section.label || '';
            label.addEventListener('change', () => { section.label = label.value.trim() || null; });
            const bpm = document.createElement('input');
            bpm.type = 'number';
            bpm.step = '0.01';
            bpm.className = 'form-control form-control-sm';
            bpm.placeholder = 'song\'s';
            bpm.value = section.bpm || '';
            bpm.addEventListener('change', () => { section.bpm = Number(bpm.value) || null; });
            [time, select, label, swatches(section), bpm].forEach(input => { const cell = row.insertCell(); cell.appendChild(input); });
            const buttons = row.insertCell();
            buttons.append(go, remove);
            rows.appendChild(row);
        });

        const momentRows = $('moments');
        momentRows.innerHTML = '';
        if (!s.moments.length) {
            momentRows.innerHTML = '<tr><td colspan="4" class="small text-muted">No moments.</td></tr>';
        }
        s.moments.forEach((m, index) => {
            const row = document.createElement('tr');
            const time = timeInput(m.time, value => { m.time = value; sortMoments(); });
            const select = document.createElement('select');
            select.className = 'form-select form-select-sm';
            for (const kind of momentKinds) select.add(new Option(kind.label, kind.name));
            select.value = m.kind;
            select.title = (momentKinds.find(k => k.name === m.kind) || {}).description || '';
            select.addEventListener('change', () => { m.kind = select.value; drawTuner(); });
            const go = document.createElement('button');
            go.type = 'button';
            go.className = 'btn btn-sm btn-outline-secondary me-1';
            go.textContent = 'Go';
            go.addEventListener('click', () => { if (playerReady) player.seekTo(Math.max(0, m.time - 3), true); });
            const remove = document.createElement('button');
            remove.type = 'button';
            remove.className = 'btn btn-sm btn-outline-danger';
            remove.textContent = '×';
            remove.addEventListener('click', () => { s.moments.splice(index, 1); drawTuner(); });
            [time, select, swatches(m)].forEach(input => { const cell = row.insertCell(); cell.appendChild(input); });
            row.insertCell().append(go, remove);
            momentRows.appendChild(row);
        });
        const momentSelect = $('addMomentSelect');
        if (!momentSelect.options.length) {
            for (const kind of momentKinds) momentSelect.add(new Option(kind.label, kind.name));
        }

        const colours = $('colours');
        colours.innerHTML = '';
        s.colours.forEach((colour, index) => {
            const input = document.createElement('input');
            input.type = 'color';
            input.className = 'form-control form-control-color';
            input.value = colour;
            input.addEventListener('input', () => { s.colours[index] = input.value; });
            input.addEventListener('contextmenu', event => { event.preventDefault(); s.colours.splice(index, 1); drawTuner(); });
            input.title = 'Right-click to remove';
            colours.appendChild(input);
        });
        const addColour = document.createElement('button');
        addColour.type = 'button';
        addColour.className = 'btn btn-sm btn-outline-dark';
        addColour.textContent = '+ colour';
        addColour.addEventListener('click', () => { s.colours.push('#ffffff'); drawTuner(); });
        const removeColour = document.createElement('button');
        removeColour.type = 'button';
        removeColour.className = 'btn btn-sm btn-outline-secondary';
        removeColour.textContent = '− colour';
        removeColour.disabled = s.colours.length <= 1;
        removeColour.addEventListener('click', () => { s.colours.pop(); drawTuner(); });
        colours.append(addColour, removeColour);
    }

    // A time in the video as m:ss.xx (typed that way or as seconds)
    function formatTime(seconds) {
        const minutes = Math.floor(seconds / 60);
        return minutes + ':' + (seconds - minutes * 60).toFixed(2).padStart(5, '0');
    }

    function parseTime(text) {
        const parts = String(text).trim().split(':');
        const value = parts.length === 2 ? Number(parts[0]) * 60 + Number(parts[1]) : Number(parts[0]);
        return Number.isFinite(value) ? Math.max(0, Math.round(value * 100) / 100) : null;
    }

    function timeInput(seconds, changed) {
        const input = document.createElement('input');
        input.type = 'text';
        input.inputMode = 'decimal';
        input.className = 'form-control form-control-sm';
        input.value = formatTime(seconds);
        input.title = 'Minutes:seconds into the video';
        input.addEventListener('change', () => {
            const value = parseTime(input.value);
            if (value === null) input.value = formatTime(seconds); else changed(value);
        });
        return input;
    }

    // Colour pickers for a section's or moment's own colours (none means the song's or the section's)
    function swatches(owner) {
        const box = document.createElement('div');
        box.className = 'swatches d-flex flex-wrap align-items-center gap-1';
        const colours = owner.colours || [];
        colours.forEach((colour, index) => {
            const input = document.createElement('input');
            input.type = 'color';
            input.value = colour;
            input.title = 'Right-click to remove';
            input.addEventListener('input', () => { owner.colours[index] = input.value; });
            input.addEventListener('contextmenu', event => {
                event.preventDefault();
                owner.colours.splice(index, 1);
                if (!owner.colours.length) owner.colours = null;
                drawTuner();
            });
            box.appendChild(input);
        });
        if (!colours.length) {
            const note = document.createElement('span');
            note.className = 'small text-muted';
            note.textContent = 'usual';
            box.appendChild(note);
        }
        const add = document.createElement('button');
        add.type = 'button';
        add.className = 'btn btn-sm btn-outline-secondary py-0';
        add.textContent = '+';
        add.title = 'Add a colour';
        add.addEventListener('click', () => {
            owner.colours = [...colours, colours.length ? colours[colours.length - 1] : (editing.colours[0] || '#ffffff')];
            drawTuner();
        });
        box.appendChild(add);
        return box;
    }

    function sortMoments() {
        editing.moments.sort((a, b) => a.time - b.time);
        drawTuner();
    }

    $('addMoment').addEventListener('click', () => {
        if (!playerReady) return;
        sample();
        editing.moments.push({ time: Math.round(videoTime() * 100) / 100, kind: $('addMomentSelect').value, colours: null });
        sortMoments();
    });

    document.querySelectorAll('[data-shift]').forEach(button => button.addEventListener('click', () => {
        const by = Number(button.dataset.shift);
        const move = t => Math.max(0, Math.round((t + by) * 100) / 100);
        editing.firstBeat = move(editing.firstBeat);
        editing.sections.forEach(section => {
            if (section.start > 0) section.start = move(section.start);
            if (section.cues) section.cues = section.cues.map(move);
        });
        editing.moments.forEach(m => { m.time = move(m.time); });
        if (editing.beats) editing.beats = editing.beats.map(t => Math.round((t + by) * 1000) / 1000);
        drawTuner();
        $('saveStatus').textContent = 'Moved: press Save to keep it.';
    }));

    function sortSections() {
        editing.sections.sort((a, b) => a.start - b.start);
        drawTuner();
    }

    $('bpm').addEventListener('change', () => { editing.bpm = Number($('bpm').value) || editing.bpm; });
    $('firstBeat').addEventListener('change', () => { editing.firstBeat = Math.max(0, Number($('firstBeat').value) || 0); });
    $('beatsPerBar').addEventListener('change', () => { editing.beatsPerBar = Math.round(Number($('beatsPerBar').value)) || 4; });
    $('barsPerLook').addEventListener('change', () => { editing.barsPerLook = Math.round(Number($('barsPerLook').value)) || 8; });
    $('editTitle').addEventListener('change', () => { editing.title = $('editTitle').value; });
    $('editArtist').addEventListener('change', () => { editing.artist = $('editArtist').value; });
    $('editVideo').addEventListener('change', () => { editing.videoId = $('editVideo').value; });

    $('addLook').addEventListener('click', () => { editing.looks.push($('addLookSelect').value); drawTuner(); });

    $('addSection').addEventListener('click', () => {
        if (!playerReady) return;
        sample();
        let time = videoTime();
        // Snap to the nearest bar (once the beat's going)
        const barLength = editing.beatsPerBar * 60 / editing.bpm;
        if (editing.beats && editing.beats.length && editing.downbeats.length) {
            const bars = editing.downbeats.map(d => editing.beats[d]);
            time = bars.reduce((best, t) => Math.abs(t - time) < Math.abs(best - time) ? t : best, bars[0]);
        } else if (time > editing.firstBeat) {
            time = editing.firstBeat + Math.round((time - editing.firstBeat) / barLength) * barLength;
        }
        editing.sections.push({ start: Math.round(time * 100) / 100, look: lookAt(editing, time + 0.01) === 'Glow' ? 'Pulse' : AUTO });
        sortSections();
    });

    async function save(message) {
        const status = $('saveStatus');
        try {
            const saved = await post('/Songs/Save', editing);
            await load();
            choose(saved.id, false);
            $('saveStatus').textContent = message || 'Saved.';
        } catch (err) {
            status.textContent = "Couldn't save: " + err.message;
        }
    }
    $('saveSong').addEventListener('click', () => save());

    $('deleteSong').addEventListener('click', async () => {
        const builtIn = editing.builtIn;
        if (!confirm(builtIn ? `Put ${editing.title} back as it came (losing its tuning)?` : `Delete ${editing.title}?`)) return;
        await post('/Songs/Delete?id=' + encodeURIComponent(editing.id));
        const id = editing.id;
        await load();
        if (builtIn) choose(id, false);
        else {
            song = editing = null;
            $('stage').classList.add('d-none');
            if (playerReady) player.stopVideo();
            history.replaceState(null, '', location.pathname);
        }
    });

    // ----- Adding a song -----

    $('addSong').addEventListener('click', async () => {
        const status = $('addStatus');
        status.textContent = '';
        try {
            const saved = await post('/Songs/Save', {
                id: '', title: $('newTitle').value, artist: $('newArtist').value, videoId: $('newVideo').value,
                bpm: 120, firstBeat: 0, beatsPerBar: 4, barsPerLook: 8, colours: [], looks: [], sections: [], moments: [],
            });
            $('newVideo').value = $('newTitle').value = $('newArtist').value = '';
            $('addSongCard').open = false;
            await load();
            choose(saved.id, true);
            $('tuner').open = true;
        } catch (err) {
            status.textContent = err.message;
        }
    });

    load().then(() => {
        if (window.songShowStart) choose(window.songShowStart, false);
    });
})();
