// The Fix a Failed LED page. Four steps: find the last working LED (by answering yes/no questions, which halve the
// LEDs it could be each time, or by moving a marker along the string), cut out the failed LED, check the repair (cutting
// out the LED before it too if the LEDs after the join still don't work), and take the LEDs cut out of the coordinates
// file (LedRepairController). Progress is kept in localStorage, so the page can be left (to go and cut the LED out, say)
// and come back to. LEDs are numbered from 0 along the string.
(() => {
    const storageKey = 'ledRepair';
    const $ = id => document.getElementById(id);
    const errorBox = $('repairError');

    let info = null;      // from /LedRepair/Info: { connected, wledLedCount, wledLedSettings, coordinates, orientation, backups, showing }
    let ledCount = 0;     // how many LEDs the tree has (as WLED drives them)
    let showing = null;   // what's on the tree: { mode: 'WholeString' | 'Marker', index }

    // ---- State (kept between visits)

    const freshState = () => ({
        step: 1,
        findMode: 'guided',
        search: null,          // the yes/no questions: { lo, hi, history: [{ lo, hi }] } (the first failed LED is in lo..hi; hi = ledCount means none)
        manualIndex: 0,
        lastWorking: null,     // the last working LED, the one blinking (-1 if even LED 0 doesn't work), once found
        allWorking: false,     // every LED's working (nothing to fix)
        cutCount: 1,           // how many LEDs to cut out, from the blinking one: 1 (just it) or 2 (and the next one)
        secondCut: false,      // the LEDs after the join still didn't work, so the next one's being cut out too
        checked: null,         // what the check found: 'good' | 'further'
        removeFirst: null,     // step 4's inputs, if changed by hand (otherwise from what was found)
        removeCount: null,
        applied: null,         // the coordinates file was updated: { first, count, ledCount, wled }
        updateWled: null,      // whether to update WLED too, if chosen (otherwise yes, when it can be)
    });

    let state = load();

    function load() {
        try {
            const saved = JSON.parse(localStorage.getItem(storageKey));
            if (saved && typeof saved === 'object') return { ...freshState(), ...saved };
        } catch { }
        return freshState();
    }

    function save() {
        localStorage.setItem(storageKey, JSON.stringify(state));
    }

    const found = () => state.lastWorking !== null;
    // The LEDs to cut out / that were cut out: the blinking (last working) LED, and maybe the next one (just LED 0 if it's failed)
    const cutFirst = () => Math.max(0, state.lastWorking);
    const cutCountNow = () => state.lastWorking < 0 ? 1 : state.cutCount;
    const suggestedRemoveFirst = () => found() ? Math.max(0, cutFirst()) : null;
    const removeFirst = () => state.removeFirst ?? suggestedRemoveFirst();
    const removeCount = () => state.removeCount ?? cutCountNow();

    // ---- Helpers

    function showError(message) {
        errorBox.textContent = message || '';
        errorBox.classList.toggle('d-none', !message);
    }

    async function request(method, url, body) {
        showError('');
        const response = await fetch(url, {
            method,
            headers: body === undefined ? {} : { 'Content-Type': 'application/json' },
            body: body === undefined ? undefined : JSON.stringify(body),
        });
        if (!response.ok) {
            const text = await response.text();
            showError(text || `That didn't work (error ${response.status}).`);
            throw new Error(text);
        }
        return (response.headers.get('Content-Type') || '').includes('json') ? response.json() : null;
    }

    const quietly = action => (...args) => Promise.resolve(action(...args)).catch(() => { });

    const range = (first, count) => count === 1 ? `LED ${first}` : `LEDs ${first} to ${first + count - 1}`;
    const plural = (n, word) => `${n} ${word}${n === 1 ? '' : 's'}`;
    const clampLed = i => Math.max(0, Math.min(Math.max(0, ledCount - 1), Math.round(Number(i) || 0)));

    function setResult(element, kind, ...content) {
        element.className = `alert alert-${kind} ${element.id === 'removeResult' ? 'mt-3' : 'mt-3 mb-0'}`;
        element.replaceChildren(...content);
    }

    function el(tag, props = {}, ...children) {
        const element = document.createElement(tag);
        for (const [key, value] of Object.entries(props)) {
            if (key === 'class') element.className = value;
            else if (key.startsWith('on')) element.addEventListener(key.slice(2), value);
            else element.setAttribute(key, value);
        }
        element.append(...children.flat().filter(c => c !== null && c !== undefined));
        return element;
    }

    // ---- The tree

    let showTimer = null;
    let pendingShow = null;

    // Puts a test pattern on the tree (straight away, or after a moment if `soon`, so holding an arrow key doesn't flood it)
    function show(mode, index = 0, soon = false) {
        showing = { mode, index };
        renderTreeStatus();
        drawMap();
        pendingShow = { mode, index };
        clearTimeout(showTimer);
        const send = () => {
            const body = pendingShow;
            pendingShow = null;
            if (body) request('POST', '/LedRepair/Show', body).catch(() => { showing = null; renderTreeStatus(); });
        };
        if (soon) showTimer = setTimeout(send, 120);
        else send();
    }

    const showMarker = (index, soon) => show('Marker', clampLed(index), soon);
    const showWhole = () => show('WholeString');

    function renderTreeStatus() {
        $('treeStatus').classList.toggle('d-none', !showing);
        if (!showing) return;
        const marker = showing.mode === 'Marker';
        $('treeStatusText').textContent = marker
            ? 'On the tree: one LED blinking white, steady green before it and steady red after it.'
            : 'On the tree: the whole string, changing colour every couple of seconds.';
        $('markerNudge').classList.toggle('d-none', !marker);
        if (marker) $('markerNumber').textContent = `LED ${showing.index}`;
    }

    // The LED the map circles: the one blinking on the tree, or the one the current step is about
    function mapIndex() {
        if (showing?.mode === 'Marker') return showing.index;
        if (state.step === 1) return state.findMode === 'guided' ? searchMid() : state.manualIndex;
        if (found()) return Math.max(0, state.lastWorking);
        return null;
    }

    // The LEDs being cut out (circled on the map in steps 2 and 3)
    function mapCut() {
        if (!found() || (state.step !== 2 && state.step !== 3)) return [];
        return Array.from({ length: cutCountNow() }, (_, i) => cutFirst() + i);
    }

    // Moves the blinking LED (the −1 / +1 buttons and the arrow keys). Once the failed LED's been found, that changes which
    // LED is taken as the last working one (and so which is cut out); before then it's the "find it myself" marker.
    function nudgeMarker(by) {
        if (state.step === 1 && !found()) {
            if (state.findMode === 'guided') {
                // (Leaves the questions for moving it by hand, from where they'd got to)
                state.manualIndex = showing?.mode === 'Marker' ? showing.index : searchMid();
                state.findMode = 'manual';
            }
            setManual(state.manualIndex + by, true);
            render();
            return;
        }
        if (found() && !state.secondCut) {
            state.lastWorking = clampLed(Math.max(0, state.lastWorking) + by);
            state.manualIndex = state.lastWorking;
            state.removeFirst = null;
            save();
            showMarker(state.lastWorking, true);
            render();
            return;
        }
        if (showing?.mode === 'Marker') showMarker(showing.index + by, true);
    }

    // ---- Step 1: finding the last working LED

    function ensureSearch() {
        if (!state.search || state.search.hi > ledCount) state.search = { lo: 0, hi: ledCount, history: [] };
    }

    // The LED the next question's about (the middle of those the failed LED could still be)
    const searchMid = () => state.search ? Math.floor((state.search.lo + state.search.hi) / 2) : 0;
    const searchDone = () => state.search && state.search.lo >= state.search.hi;

    function answer(canSee) {
        ensureSearch();
        if (searchDone()) return;
        const s = state.search;
        const mid = searchMid();
        s.history.push({ lo: s.lo, hi: s.hi });
        if (canSee) s.lo = mid + 1; // the marked LED works, so the failed one's after it
        else s.hi = mid;            // it doesn't, so it's this one or before
        if (searchDone()) {
            foundLastWorking(s.lo - 1);
        } else {
            save();
            showMarker(searchMid());
            render();
        }
    }

    function searchBack() {
        const s = state.search;
        if (!s || s.history.length === 0) return;
        Object.assign(s, s.history.pop());
        state.lastWorking = null;
        state.allWorking = false;
        save();
        showMarker(searchMid());
        render();
    }

    function searchRestart() {
        state.search = null;
        ensureSearch();
        state.lastWorking = null;
        state.allWorking = false;
        save();
        showMarker(searchMid());
        render();
    }

    // The last working LED's been found (-1 if not even LED 0 works; ledCount - 1 if they all do)
    function foundLastWorking(index) {
        state.allWorking = index >= ledCount - 1;
        state.lastWorking = state.allWorking ? null : index;
        state.manualIndex = Math.max(0, index);
        state.cutCount = 1;
        state.secondCut = false;
        state.checked = null;
        state.removeFirst = state.removeCount = null;
        state.applied = null;
        save();
        if (state.allWorking) showWhole();
        else showMarker(Math.max(0, index));
        render();
    }

    function setManual(index, soon = true) {
        state.manualIndex = clampLed(index);
        save();
        showMarker(state.manualIndex, soon);
        renderFind();
    }

    function setFindMode(mode) {
        state.findMode = mode;
        save();
        if (mode === 'guided') {
            ensureSearch();
            if (!searchDone()) showMarker(searchMid());
        } else {
            showMarker(state.manualIndex);
        }
        render();
    }

    function renderFind() {
        document.querySelectorAll('[data-find-mode]').forEach(b => b.classList.toggle('active', b.dataset.findMode === state.findMode));
        document.querySelectorAll('[data-find-panel]').forEach(p => p.classList.toggle('d-none', p.dataset.findPanel !== state.findMode));

        ensureSearch();
        const s = state.search;
        const done = searchDone();
        const onTree = showing?.mode === 'Marker' && showing.index === searchMid();
        $('answerYes').disabled = $('answerNo').disabled = done || ledCount === 0 || !onTree;
        // (The question's about the LED blinking on the tree, so it has to be showing first)
        $('searchStart').classList.toggle('d-none', done || ledCount === 0 || onTree);
        $('answers').classList.toggle('d-none', !done && ledCount > 0 && !onTree);
        $('searchBack').classList.toggle('d-none', s.history.length === 0);
        $('searchRestart').classList.toggle('d-none', s.history.length === 0);
        if (ledCount === 0) {
            $('searchProgress').textContent = 'The tree needs to be connected to find the LED.';
        } else if (done) {
            $('searchProgress').textContent = `Done, after ${plural(s.history.length, 'question')}.`;
        } else {
            const left = Math.max(1, Math.ceil(Math.log2(s.hi - s.lo + 1)));
            const where = s.hi >= ledCount
                ? `The failed LED is somewhere from LED ${s.lo} on`
                : `The failed LED is one of LEDs ${s.lo} to ${s.hi}`;
            $('searchProgress').textContent = `${where}. About ${plural(left, 'more question')}` +
                (onTree ? `: the blinking LED is LED ${searchMid()}.` : '.');
        }

        const manual = $('manualIndex');
        if (document.activeElement !== manual) manual.value = state.manualIndex;
        manual.max = $('manualSlider').max = Math.max(0, ledCount - 1);
        $('manualSlider').value = state.manualIndex;

        const result = $('findResult');
        result.classList.toggle('d-none', !found() && !state.allWorking);
        if (state.allWorking) {
            setResult(result, 'success', el('b', {}, 'Every LED is working, '), 'so there\'s nothing to fix. ',
                'If some still look wrong, try lighting the whole string again, or find the LED yourself.');
        } else if (state.lastWorking === -1) {
            setResult(result, 'warning', el('b', {}, 'Not even LED 0 is working. '),
                'Check the power and the data wire from the controller to the first LED first. If they\'re fine, LED 0 has failed. ',
                el('div', { class: 'mt-2' }, el('button', { type: 'button', class: 'btn btn-dark', onclick: () => go(2) }, 'Next: cut out LED 0')));
        } else if (found()) {
            setResult(result, 'success',
                el('div', {}, el('b', {}, `Found it: LED ${state.lastWorking} is the last one working `),
                    `(it's blinking on the tree now), and LED ${state.lastWorking + 1} is the first that's failed. ` +
                    'If the blinking LED isn\'t quite right, move it with −1 / +1.'),
                el('div', { class: 'mt-2' }, el('button', { type: 'button', class: 'btn btn-dark', onclick: () => go(2) }, 'Next: cut it out')));
        }
    }

    // ---- Step 2: cutting it out

    function renderCut() {
        $('cutNeedsFind').classList.toggle('d-none', found());
        $('cutCallout').classList.toggle('d-none', !found());
        if (!found()) return;
        const k = state.lastWorking;
        const main = $('cutMain'), sub = $('cutSub');
        document.querySelectorAll('[data-show="cutMarker"]').forEach(b => b.classList.toggle('d-none', k < 0));
        $('cutNextOption').classList.toggle('d-none', k < 0 || state.secondCut);
        $('cutNext').checked = state.cutCount === 2;
        $('cutNextLabel').textContent = `Also cut out the next LED (LED ${k + 1}): the sure fix, as either could be the faulty one.`;
        if (k < 0) {
            main.replaceChildren('Cut out ', el('b', {}, 'LED 0'), ', the first LED on the string.');
            sub.textContent = 'It\'s the one nearest the controller. (It can\'t blink, as it\'s not working.)';
        } else if (state.secondCut) {
            main.replaceChildren('Now also cut out ', el('b', {}, 'the LED just after your join'), ` (it was LED ${k + 1}).`);
            sub.textContent = k >= 1
                ? `The blinking LED (LED ${k - 1}) is the one just before your join; cut out the LED just after the join.`
                : 'It\'s the LED just after your join.';
        } else if (state.cutCount === 2) {
            main.replaceChildren('Cut out ', el('b', {}, 'the blinking white LED'), ` (LED ${k}) `, el('b', {}, 'and the next one'), ` (LED ${k + 1}).`);
            sub.textContent = 'The next one is the LED after it along the wire: the first that isn\'t steady red.';
        } else {
            main.replaceChildren('Cut out ', el('b', {}, 'the blinking white LED'), ` (LED ${k}).`);
            sub.textContent = 'The LEDs before it are steady green; the ones after it are steady red (or flickering, from the failed one on).';
        }
    }

    function setCutNext(on) {
        state.cutCount = on ? 2 : 1;
        state.removeFirst = state.removeCount = null;
        save();
        render();
    }

    // ---- Step 3: checking it

    // The LED just before the join
    const beforeJoin = () => found() && state.lastWorking >= 1 ? state.lastWorking - 1 : null;

    function renderCheck() {
        const before = beforeJoin();
        document.querySelectorAll('[data-show="joinMarker"]').forEach(b => b.disabled = before === null || before < 0);
        document.querySelectorAll('[data-text="joinHint"]').forEach(e => e.textContent = before === null || before < 0
            ? 'Every LED should change colour together.'
            : `Marking LED ${before} (the one before the join): every LED after it should be steady red now.`);
        const result = $('checkResult');
        result.classList.add('d-none');
    }

    function checkAllGood() {
        state.checked = 'good';
        save();
        go(4);
    }

    function checkSameSpot() {
        const result = $('checkResult');
        if (!found()) {
            setResult(result, 'warning', 'Find the failed LED first (step 1).');
            return;
        }
        if (state.cutCount === 1 && state.lastWorking >= 0) {
            // The fault wasn't the blinking LED, so it was the next one (it wasn't taking the signal in)
            state.cutCount = 2;
            state.secondCut = true;
            state.removeFirst = state.removeCount = null;
            save();
            go(2);
            return;
        }
        setResult(result, 'warning', el('b', {}, 'Cutting out more LEDs is unlikely to help. '),
            'Check each join: that every wire goes to the same wire on the other side, that the data wire runs the same way ' +
            '(from the controller\'s end), and that nothing\'s touching. Then look again. Once it works, carry on to step 4.',
            el('div', { class: 'mt-2' }, el('button', { type: 'button', class: 'btn btn-sm btn-outline-dark', onclick: () => go(4) }, 'Go to step 4')));
        result.classList.remove('d-none');
    }

    function checkFurther() {
        state.checked = 'further';
        save();
        go(4);
    }

    // ---- Step 4: updating the coordinates file

    const coordinateCount = () => info?.coordinates?.length ?? 0;

    // What updating WLED would change, for the LEDs in step 4: { key, data: { available, oldLedCount, newLedCount, presets, problem } }
    let wledPreview = null;
    let previewTimer = null;
    let removing = false;

    function wledPreviewFor(first, count) {
        const key = `${first}x${count}`;
        if (wledPreview?.key === key) return wledPreview.data;
        clearTimeout(previewTimer);
        previewTimer = setTimeout(async () => {
            try {
                const response = await fetch(`/LedRepair/WledPreview?first=${first}&count=${count}`);
                wledPreview = { key, data: await response.json() };
            } catch {
                wledPreview = { key, data: { available: false, problem: 'Couldn\'t ask WLED.' } };
            }
            renderRemove();
        }, 250);
        return null;
    }

    const canUpdateWled = preview => !!preview && preview.available && !preview.problem;
    const wantsWled = preview => canUpdateWled(preview) && state.updateWled !== false;

    function renderWledOption(first, count, problem, already) {
        const box = $('updateWled');
        const text = $('wledPreview');
        $('wledOption').classList.toggle('d-none', !!problem || already || !info?.connected);
        if (problem || already || !info?.connected) return null;
        const preview = wledPreviewFor(first, count);
        box.disabled = !canUpdateWled(preview);
        box.checked = wantsWled(preview);
        if (!preview) {
            text.textContent = 'Checking WLED\'s settings…';
        } else if (!preview.available) {
            text.textContent = `Can't update WLED: ${preview.problem}`;
        } else if (preview.problem) {
            text.textContent = `${preview.problem} So it's best changed by hand, in WLED's LED settings.`;
        } else {
            const presets = preview.presets.length === 0
                ? 'No presets need changing.'
                : `Presets that will change: ${preview.presets.join(', ')}.`;
            text.textContent = `WLED goes from ${preview.oldLedCount} LEDs to ${preview.newLedCount}. ${presets} Copies of its settings are saved first, and Undo puts them back.`;
        }
        return preview;
    }

    function renderRemove() {
        const first = removeFirst();
        const count = removeCount();
        const firstInput = $('removeFirst');
        if (document.activeElement !== firstInput) firstInput.value = first ?? '';
        document.querySelectorAll('input[name="removeCount"]').forEach(r => r.checked = Number(r.value) === count);

        const total = coordinateCount();
        const summary = $('removeSummary');
        const button = $('removeLeds');
        let problem = null;
        if (!info?.coordinates) problem = 'There\'s no coordinates file yet (process the tree\'s photos first).';
        else if (first === null || first === '' || !Number.isInteger(first)) problem = 'Enter the number of the first LED you cut out.';
        else if (first < 0 || first + count > total) problem = `The coordinates file has LEDs 0 to ${total - 1}.`;

        const already = state.applied && state.applied.first === first && state.applied.count === count;
        if (problem) {
            summary.textContent = problem;
        } else if (already) {
            summary.replaceChildren(el('b', {}, `Done: ${range(first, count)} taken out of the coordinates file.`),
                ' To take out more, change the numbers above.');
        } else {
            const after = first + count;
            summary.replaceChildren(
                el('b', {}, `${range(first, count)} will be taken out of the coordinates file`),
                after < total ? `, and LEDs ${after} to ${total - 1} become LEDs ${first} to ${total - 1 - count}. ` : ' (the last in the file). ',
                `The file goes from ${total} LEDs to ${total - count}. A copy is saved first, so you can undo it.`);
            if (state.applied && !already) {
                summary.append(el('div', { class: 'text-danger mt-2' },
                    `You've already updated the file for this repair (took out ${range(state.applied.first, state.applied.count)}). ` +
                    'Only do it again if you cut out more LEDs.'));
            }
        }
        const preview = renderWledOption(first, count, problem, already);
        button.disabled = !!problem || already || removing;
        button.textContent = removing
            ? (wantsWled(preview) ? 'Updating… (WLED restarts, which takes a few seconds)' : 'Updating…')
            : already ? 'Updated' : wantsWled(preview) ? 'Update the coordinates file and WLED' : 'Update the coordinates file';

        const result = $('removeResult');
        result.classList.toggle('d-none', !state.applied);
        if (state.applied) {
            const parts = [el('b', {}, `Done: the coordinates file now has ${state.applied.ledCount} LEDs`), ', and the tree\'s using them already.'];
            const wled = state.applied.wled;
            if (wled?.error) {
                parts.push(el('div', { class: 'mt-2 text-danger' }, wled.error));
            } else if (wled) {
                parts.push(el('div', { class: 'mt-2 small' }, `WLED now has ${wled.newLedCount} LEDs and has restarted. ` +
                    (wled.presets.length === 0 ? 'No presets needed changing.' : `Presets changed: ${wled.presets.join(', ')}.`)));
            } else if (info?.wledLedCount && info.wledLedCount > state.applied.ledCount) {
                const settings = info.wledLedSettings
                    ? el('a', { href: info.wledLedSettings, target: '_blank', rel: 'noopener' }, 'WLED\'s LED settings')
                    : 'WLED\'s LED settings (Config, LED Preferences)';
                parts.push(el('div', { class: 'mt-2 small' },
                    `WLED is still set up for ${info.wledLedCount} LEDs. That does no harm, but you can change its LED count to ${state.applied.ledCount} in `, settings, '.'));
            }
            const next = state.checked === 'further'
                ? el('button', { type: 'button', class: 'btn btn-dark', onclick: () => startAgain(true) }, 'Find the next failed LED')
                : el('button', { type: 'button', class: 'btn btn-outline-dark', onclick: () => startAgain(false) }, 'Finished');
            parts.push(el('div', { class: 'mt-2 d-flex flex-wrap gap-2' }, next,
                el('button', { type: 'button', class: 'btn btn-outline-dark', onclick: showWhole }, 'Light the whole string')));
            setResult(result, 'success', ...parts);
        }

        const last = info?.backups?.[0];
        $('undoBox').classList.toggle('d-none', !last);
        if (last) {
            const when = new Date(last.savedAt);
            $('undoText').textContent = `Last change: took out ${range(last.firstRemoved, last.countRemoved)} ` +
                (last.wledChanged ? 'and changed WLED to match ' : '') +
                `(${when.toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}, ${when.toLocaleDateString([], { day: 'numeric', month: 'short' })}).`;
        }
    }

    async function removeLeds() {
        const first = removeFirst();
        const count = removeCount();
        const updateWled = wantsWled(wledPreview?.key === `${first}x${count}` ? wledPreview.data : null);
        removing = true;
        renderRemove();
        try {
            const result = await request('POST', '/LedRepair/Remove', { first, count, updateWled });
            state.applied = { first, count, ledCount: result.ledCount, wled: result.wled };
            save();
            setInfo(result.info);
            wledPreview = null;
            if (showing && result.wled) showing = null; // (WLED restarted, so the test pattern's gone)
        } finally {
            removing = false;
            render();
        }
    }

    async function undoRemove() {
        const last = info?.backups?.[0];
        if (!last || !confirm(`Put back ${range(last.firstRemoved, last.countRemoved)} in the coordinates file` +
            (last.wledChanged ? ', and WLED\'s LED count and presets as they were (WLED restarts)?' : '?'))) return;
        $('undoRemove').disabled = true;
        $('undoRemove').textContent = last.wledChanged ? 'Undoing… (WLED restarts)' : 'Undoing…';
        let result;
        try {
            result = await request('POST', '/LedRepair/Undo');
        } finally {
            $('undoRemove').disabled = false;
            $('undoRemove').textContent = 'Undo it';
        }
        if (result.wled?.error) showError(result.wled.error);
        wledPreview = null;
        if (state.applied && state.applied.first === last.firstRemoved && state.applied.count === last.countRemoved) state.applied = null;
        save();
        setInfo(result.info);
        render();
    }

    // Back to step 1, to find another failed LED (or after finishing)
    function startAgain(findNext) {
        state = freshState();
        save();
        if (findNext) {
            ensureSearch();
            save();
            showMarker(searchMid());
        } else {
            showWhole();
        }
        render();
    }

    // ---- The map: the tree seen from the front, with the marked LED circled

    const canvas = $('treeMap');

    function drawMap() {
        const ctx = canvas.getContext('2d');
        const ratio = window.devicePixelRatio || 1;
        const width = canvas.clientWidth || 360, height = canvas.clientHeight || 440;
        if (canvas.width !== Math.round(width * ratio)) { canvas.width = Math.round(width * ratio); canvas.height = Math.round(height * ratio); }
        ctx.setTransform(ratio, 0, 0, ratio, 0, 0);
        ctx.clearRect(0, 0, width, height);

        const caption = $('mapCaption');
        const coords = info?.coordinates;
        if (!coords || coords.length === 0) {
            ctx.fillStyle = '#8899aa';
            ctx.font = '14px sans-serif';
            ctx.textAlign = 'center';
            ctx.fillText('No LED coordinates yet', width / 2, height / 2);
            caption.textContent = '';
            return;
        }

        // Seen from the front (as the Configuration page has it): across is along `right`, depth along `towards` (the viewer)
        const front = info.orientation?.frontDirection ?? 0;
        const angle = (-90 + front) * Math.PI / 180;
        const towards = [Math.cos(angle), Math.sin(angle)];
        let right = [-towards[1], towards[0]];
        if (info.orientation?.mirrored) right = [-right[0], -right[1]];
        const points = coords.map(([x, y, z]) => ({ across: x * right[0] + y * right[1], depth: x * towards[0] + y * towards[1], z }));
        const maxAcross = Math.max(0.01, ...points.map(p => Math.abs(p.across)));
        const minZ = Math.min(...points.map(p => p.z)), maxZ = Math.max(...points.map(p => p.z));
        const pad = 18;
        const scale = Math.min((width - 2 * pad) / (2 * maxAcross), (height - 2 * pad) / Math.max(0.01, maxZ - minZ));
        const sx = p => width / 2 + p.across * scale;
        const sy = p => height - pad - (p.z - minZ) * scale;

        const marked = mapIndex();
        const markedValid = marked !== null && marked >= 0 && marked < points.length;
        // Back LEDs first (dimmer and smaller), so the front ones are drawn over them
        const order = points.map((p, i) => i).sort((a, b) => points[a].depth - points[b].depth);
        for (const i of order) {
            if (markedValid && i === marked) continue;
            const p = points[i];
            const isFront = p.depth >= 0;
            const colour = !markedValid ? '#9fb3c8' : i < marked ? '#2fbf4a' : '#c0392b';
            ctx.globalAlpha = isFront ? 0.95 : 0.3;
            ctx.fillStyle = colour;
            ctx.beginPath();
            ctx.arc(sx(p), sy(p), isFront ? 2.6 : 1.8, 0, 2 * Math.PI);
            ctx.fill();
        }
        ctx.globalAlpha = 1;

        if (!markedValid) {
            caption.textContent = marked !== null && marked >= points.length
                ? `LED ${marked} isn't in the coordinates file (it has ${points.length} LEDs).`
                : '';
            return;
        }
        const p = points[marked];
        const x = sx(p), y = sy(p);
        ctx.fillStyle = '#fff';
        ctx.beginPath(); ctx.arc(x, y, 5, 0, 2 * Math.PI); ctx.fill();
        ctx.strokeStyle = '#ffd43b';
        ctx.lineWidth = 2.5;
        ctx.beginPath(); ctx.arc(x, y, 13, 0, 2 * Math.PI); ctx.stroke();
        if (p.depth < 0) ctx.setLineDash([4, 4]);
        ctx.beginPath(); ctx.arc(x, y, 19, 0, 2 * Math.PI); ctx.stroke();
        ctx.setLineDash([]);

        // The LEDs being cut out: an orange square round each
        const cut = mapCut().filter(i => i >= 0 && i < points.length);
        ctx.strokeStyle = '#ff922b';
        ctx.lineWidth = 2;
        for (const i of cut) {
            const c = points[i];
            ctx.strokeRect(sx(c) - 8, sy(c) - 8, 16, 16);
        }

        const up = Math.round(100 * (p.z - minZ) / Math.max(0.01, maxZ - minZ));
        const side = Math.abs(p.across) < maxAcross * 0.25 ? 'middle' : p.across < 0 ? 'left' : 'right';
        const facing = p.depth >= 0 ? 'on the front' : 'round the back';
        caption.replaceChildren(el('b', {}, `LED ${marked}`),
            ` is about ${up}% of the way up, ${facing}, ${side === 'middle' ? 'near the middle' : `towards the ${side}`}` +
            (p.depth < 0 ? ' (dashed circle: it\'s behind the tree from here).' : '.'),
            cut.length ? el('div', { class: 'mt-1' }, el('span', { style: 'color:#e8590c' }, '■ '), `Cutting out ${range(cut[0], cut.length)}.`) : null);
    }

    window.addEventListener('resize', drawMap);

    // ---- Steps

    function go(step) {
        state.step = step;
        save();
        // Put the pattern the step's about on the tree
        if (step === 1) {
            if (state.findMode === 'guided') { ensureSearch(); if (!searchDone()) showMarker(searchMid()); }
            else showMarker(state.manualIndex);
        } else if (step === 2 && found()) {
            if (state.secondCut && beforeJoin() !== null) showMarker(beforeJoin());
            else if (!state.secondCut && state.lastWorking >= 0) showMarker(state.lastWorking);
        }
        render();
        document.querySelector('.repair-steps').scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    }

    function renderSteps() {
        const summaries = {
            1: state.allWorking ? 'All working' : found() ? (state.lastWorking < 0 ? 'LED 0 failed' : `Last working: LED ${state.lastWorking}`) : '',
            2: found() ? range(cutFirst(), cutCountNow()) : '',
            3: state.checked === 'good' ? 'All working' : state.checked === 'further' ? 'Another fault' : '',
            4: state.applied ? `${state.applied.ledCount} LEDs now` : '',
        };
        const done = { 1: found() || state.allWorking, 2: state.step > 2 && found(), 3: !!state.checked, 4: !!state.applied };
        document.querySelectorAll('[data-step]').forEach(b => {
            const step = Number(b.dataset.step);
            b.classList.toggle('active', step === state.step);
            b.classList.toggle('done', step !== state.step && done[step]);
            b.setAttribute('aria-current', step === state.step ? 'step' : 'false');
            b.querySelector('[data-summary]').textContent = summaries[step];
        });
        document.querySelectorAll('[data-panel]').forEach(p => p.classList.toggle('active', Number(p.dataset.panel) === state.step));
    }

    function render() {
        renderSteps();
        renderFind();
        renderCut();
        renderCheck();
        renderRemove();
        renderTreeStatus();
        drawMap();
    }

    function setInfo(newInfo) {
        info = newInfo;
        ledCount = info.wledLedCount ?? info.coordinates?.length ?? 0;
        if (!info.connected) showError('The tree isn\'t connected, so the test patterns can\'t be shown. You can still update the coordinates file (step 4).');
    }

    // ---- Wiring up

    document.querySelectorAll('[data-step]').forEach(b => b.addEventListener('click', () => go(Number(b.dataset.step))));
    document.querySelectorAll('[data-go]').forEach(b => b.addEventListener('click', () => go(Number(b.dataset.go))));
    document.querySelectorAll('[data-find-mode]').forEach(b => b.addEventListener('click', () => setFindMode(b.dataset.findMode)));
    document.querySelectorAll('[data-show]').forEach(b => b.addEventListener('click', () => {
        const what = b.dataset.show;
        if (what === 'whole') showWhole();
        else if (what === 'cutMarker') showMarker(state.secondCut ? (beforeJoin() ?? 0) : Math.max(0, state.lastWorking));
        else if (what === 'joinMarker') showMarker(beforeJoin());
    }));
    document.querySelectorAll('[data-marker-nudge]').forEach(b => b.addEventListener('click', () => nudgeMarker(Number(b.dataset.markerNudge))));
    $('cutNext').addEventListener('change', e => setCutNext(e.target.checked));
    $('stopPattern').addEventListener('click', quietly(async () => {
        await request('POST', '/LedRepair/Stop');
        showing = null;
        render();
    }));

    $('answerYes').addEventListener('click', () => answer(true));
    $('answerNo').addEventListener('click', () => answer(false));
    $('searchStart').addEventListener('click', () => { ensureSearch(); showMarker(searchMid()); renderFind(); });
    $('searchBack').addEventListener('click', searchBack);
    $('searchRestart').addEventListener('click', searchRestart);

    document.querySelectorAll('[data-nudge]').forEach(b => b.addEventListener('click', () => setManual(state.manualIndex + Number(b.dataset.nudge))));
    $('manualIndex').addEventListener('input', e => { if (e.target.value !== '') setManual(e.target.value); });
    $('manualIndex').addEventListener('change', () => renderFind());
    $('manualSlider').addEventListener('input', e => setManual(e.target.value));
    $('manualFound').addEventListener('click', () => foundLastWorking(state.manualIndex));

    $('checkAllGood').addEventListener('click', checkAllGood);
    $('checkSameSpot').addEventListener('click', checkSameSpot);
    $('checkFurther').addEventListener('click', checkFurther);

    $('removeFirst').addEventListener('input', e => {
        state.removeFirst = e.target.value === '' ? null : Math.round(Number(e.target.value));
        save();
        renderRemove();
        renderSteps();
    });
    document.querySelectorAll('input[name="removeCount"]').forEach(r => r.addEventListener('change', () => {
        state.removeCount = Number(r.value);
        if (state.removeFirst === null) state.removeFirst = suggestedRemoveFirst();
        save();
        renderRemove();
    }));
    $('removeLeds').addEventListener('click', quietly(removeLeds));
    $('updateWled').addEventListener('change', e => { state.updateWled = e.target.checked; save(); renderRemove(); });
    $('undoRemove').addEventListener('click', quietly(undoRemove));

    // Keys: Y / N answer the question, ← / → move the marker (Shift for ten), when not typing in a box
    document.addEventListener('keydown', e => {
        if (e.ctrlKey || e.metaKey || e.altKey) return;
        const typing = e.target.matches('input:not([type=range]):not([type=checkbox]):not([type=radio]), textarea, select');
        if ((e.key === 'ArrowLeft' || e.key === 'ArrowRight') && (!typing || e.target.id === 'manualIndex')
            && (showing?.mode === 'Marker' || (state.step === 1 && state.findMode === 'manual' && !found()))) {
            e.preventDefault();
            nudgeMarker((e.key === 'ArrowLeft' ? -1 : 1) * (e.shiftKey ? 10 : 1));
            return;
        }
        if (state.step !== 1) return;
        if (state.findMode === 'guided' && !typing && !found()) {
            if (e.key === 'y' || e.key === 'Y') { e.preventDefault(); if (!$('answerYes').disabled) answer(true); }
            else if (e.key === 'n' || e.key === 'N') { e.preventDefault(); if (!$('answerNo').disabled) answer(false); }
            else if (e.key === 'Backspace') { e.preventDefault(); searchBack(); }
        } else if (state.findMode === 'manual' && e.key === 'Enter' && e.target.id === 'manualIndex') {
            foundLastWorking(state.manualIndex);
        }
    });

    (async () => {
        try {
            setInfo(await request('GET', '/LedRepair/Info'));
        } catch {
            info = { coordinates: null, backups: [] };
        }
        // Carry on with whatever's on the tree, if it's this page's pattern
        if (info.showing) showing = { mode: info.showing.mode, index: info.showing.index };
        if (state.search && state.search.hi > ledCount) state.search = null;
        state.manualIndex = clampLed(state.manualIndex);
        render();
    })();
})();
