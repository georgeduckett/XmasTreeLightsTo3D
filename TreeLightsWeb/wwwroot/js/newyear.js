// The Configuration page's New Year countdown section: its settings, when it'll run (by the server's clock, which is
// compared with this device's), and rehearsals with a pretend midnight (NewYearController).
(() => {
    const $ = id => document.getElementById(id);
    const enabled = $('nyEnabled'), startTime = $('nyStartTime'), fireworks = $('nyFireworks'), timeZone = $('nyTimeZone'), offset = $('nyOffset');
    const status = $('nyStatus'), rehearsal = $('nyRehearsal'), errorBox = $('configError');
    let info = null;        // the last status from the server
    let clockDiff = 0;      // the server's clock minus this device's, in ms
    let rehearsalMidnight = null; // when a rehearsal's pretend midnight is (this device's clock)

    function showError(message) {
        errorBox.textContent = message;
        errorBox.classList.toggle('d-none', !message);
        if (message) errorBox.scrollIntoView({ behavior: 'smooth' });
    }

    function fill(data) {
        enabled.checked = data.enabled;
        startTime.value = data.startTime;
        fireworks.value = data.fireworksMinutes;
        timeZone.value = data.timeZone;
        offset.value = data.offsetSeconds;
    }

    async function load(fillInputs) {
        const sent = Date.now();
        const data = await (await fetch('/NewYear/Status', { cache: 'no-store' })).json();
        const received = Date.now();
        // The server read its clock about halfway through the request
        clockDiff = data.serverUtcMs - (sent + received) / 2;
        info = data;
        if (fillInputs) fill(data);
        render();
    }

    function duration(ms) {
        const negative = ms < 0;
        let s = Math.round(Math.abs(ms) / 1000);
        const d = Math.floor(s / 86400); s -= d * 86400;
        const h = Math.floor(s / 3600); s -= h * 3600;
        const m = Math.floor(s / 60); s -= m * 60;
        const parts = d ? [`${d}d`, `${h}h`, `${m}m`] : h ? [`${h}h`, `${m}m`, `${s}s`] : m ? [`${m}m`, `${s}s`] : [`${s}s`];
        return (negative ? '-' : '') + parts.join(' ');
    }

    function render() {
        if (!info) return;
        const serverNow = Date.now() + clockDiff;
        const lines = [];
        if (!info.timeZoneFound) lines.push(`<b class="text-danger">The time zone ${info.timeZone} isn't known on the server, so UTC is being used.</b>`);
        if (!info.enabled) {
            lines.push('It won\'t start by itself (tick <b>Start by itself</b> and save to switch it on).');
        } else if (serverNow < info.startsUtcMs) {
            lines.push(`It starts by itself at <b>${info.startsLocal}</b> (in ${duration(info.startsUtcMs - serverNow)}).`);
        } else if (serverNow < info.endsUtcMs) {
            lines.push('<b>It\'s running now</b> (or was stopped).');
        }
        lines.push(`Midnight for ${info.year}: <b>${info.midnightLocal}</b> ${serverNow < info.midnightUtcMs ? `(in ${duration(info.midnightUtcMs - serverNow)})` : ''}. Fireworks until ${info.endsLocal}.`);
        const diff = clockDiff / 1000;
        const clockNote = Math.abs(diff) < 0.5
            ? 'within half a second of this device\'s, so it\'s right if this device\'s is.'
            : `<b class="${Math.abs(diff) >= 2 ? 'text-danger' : ''}">${Math.abs(diff).toFixed(1)}s ${diff > 0 ? 'ahead of' : 'behind'}</b> this device's. Phones set their clocks from the network, so if this is a phone, the server's clock is probably out (check the host's time sync).`;
        lines.push(`The server's clock reads ${new Date(serverNow).toLocaleTimeString()} here: ${clockNote}`);
        status.innerHTML = lines.map(l => `<div>${l}</div>`).join('');

        if (rehearsalMidnight) {
            const left = rehearsalMidnight - Date.now();
            rehearsal.textContent = left > 0 ? `Rehearsal: pretend midnight in ${duration(left)}.` : `Rehearsal: ${duration(-left)} after pretend midnight.`;
            if (left < -(info.rehearsalFireworksSeconds + 2) * 1000) { rehearsalMidnight = null; rehearsal.textContent = ''; }
        }
    }

    $('nySave').addEventListener('click', async () => {
        showError('');
        const response = await fetch('/NewYear/Save', {
            method: 'POST', headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                enabled: enabled.checked, startTime: startTime.value, fireworksMinutes: Number(fireworks.value),
                timeZone: timeZone.value, offsetSeconds: Number(offset.value || 0),
            }),
        });
        if (!response.ok) { showError(await response.text() || `That didn't work (error ${response.status}).`); return; }
        info = await response.json();
        fill(info);
        render();
    });

    for (const button of document.querySelectorAll('.ny-rehearse')) {
        button.addEventListener('click', async () => {
            const seconds = Number(button.dataset.seconds);
            showError('');
            const response = await fetch(`/NewYear/Rehearse?seconds=${seconds}`, { method: 'POST' });
            if (!response.ok) { showError(`Couldn't start the rehearsal (error ${response.status}).`); return; }
            rehearsalMidnight = Date.now() + seconds * 1000;
            render();
        });
    }

    $('nyStop').addEventListener('click', async () => {
        await fetch('/Home/StopAnimation');
        rehearsalMidnight = null;
        rehearsal.textContent = '';
    });

    load(true).catch(err => showError("Couldn't load the New Year settings: " + err));
    setInterval(render, 250);
    setInterval(() => load(false).catch(() => { }), 60000);
})();
