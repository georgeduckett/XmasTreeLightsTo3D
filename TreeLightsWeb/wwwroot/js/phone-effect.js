// The shared page for phone-controlled animations (Views/Home/PhoneEffect.cshtml): streams this phone's orientation and
// accelerometer to the tree with PhoneMotionSensor, plus a big hold-down button, and shows a small preview on the button.
// Permission to use the motion sensors is only requested when the user taps Start.
(() => {
    const page = document.querySelector('.phone-effect');
    const startUrl = page.dataset.startUrl;
    const preview = page.dataset.preview;
    const startBtn = document.getElementById('startBtn');
    const recenterBtn = document.getElementById('recenterBtn');
    const stopBtn = document.getElementById('stopBtn');
    const actionBtn = document.getElementById('actionBtn');
    const actionLabel = document.getElementById('actionLabel');
    const status = document.getElementById('status');
    const readout = document.getElementById('readout');

    const baseLabel = actionLabel.textContent;
    let held = false;
    let heldSince = 0;
    let latest = null;

    const swingG = r => {
        const mag = Math.hypot(r.x, r.y, r.z);
        return mag > 0.5 ? Math.abs(mag - 9.81) / 9.81 : 0;
    };

    // What the big button shows for each animation
    const previews = {
        // The paint colour, from how far the phone is twisted (the same as the tree works it out)
        paint(r) {
            if (r.gamma === null) return;
            const hue = (((r.gamma / 120) % 1) + 1) % 1 * 360;
            const colour = `hsl(${hue.toFixed(0)}, 100%, 50%)`;
            actionBtn.style.background = `radial-gradient(circle at 35% 30%, #ffffff 0%, ${colour} 55%)`;
            actionBtn.style.setProperty('--glow', colour);
            readout.textContent = `Twist: ${r.gamma.toFixed(0)}°   Shake: ${swingG(r).toFixed(1)} g`;
        },
        // How charged the spell is
        wand(r) {
            const charge = held ? Math.min(1, (performance.now() - heldSince) / 1400) : 0;
            actionLabel.textContent = held ? `${Math.round(charge * 100)}%` : baseLabel;
            const colour = `rgba(185, 140, 255, ${(0.4 + 0.6 * charge).toFixed(2)})`;
            actionBtn.style.setProperty('--glow', colour);
            actionBtn.style.boxShadow = held ? `0 0 ${(10 + 40 * charge).toFixed(0)}px ${(4 + 16 * charge).toFixed(0)}px ${colour}` : '';
            readout.textContent = `Flick: ${swingG(r).toFixed(1)} g`;
        },
        // Which way is down for the snow
        globe(r) {
            const mag = Math.hypot(r.x, r.y, r.z);
            if (mag < 0.5) return;
            const side = Math.atan2(-r.x, r.y) * 180 / Math.PI;
            const forward = Math.atan2(r.z, r.y) * 180 / Math.PI;
            readout.textContent = `Tilt: ${side.toFixed(0)}°   Lean: ${forward.toFixed(0)}°   Shake: ${swingG(r).toFixed(1)} g`;
            actionBtn.style.setProperty('--glow', 'rgba(200, 220, 255, 0.9)');
        },
        // The stripes turning with the phone while it's grabbed
        spin(r) {
            if (r.alpha === null) return;
            actionBtn.style.background =
                `conic-gradient(from ${(-r.alpha).toFixed(1)}deg, #d93025 0 45deg, #fff 45deg 90deg, #1e8e3e 90deg 135deg, #fff 135deg 180deg, #d93025 180deg 225deg, #fff 225deg 270deg, #1e8e3e 270deg 315deg, #fff 315deg 360deg)`;
            actionBtn.style.setProperty('--glow', 'rgba(255, 215, 0, 0.8)');
            readout.textContent = `Turn: ${r.alpha.toFixed(0)}°   Tip: ${(r.beta ?? 0).toFixed(0)}°`;
        },
    };

    const sensor = new PhoneMotionSensor({
        includeOrientation: true,
        onStatus: message => { status.textContent = message; },
        onReading: reading => {
            latest = reading;
            previews[preview]?.(reading);
        },
    });

    sensor.bindHoldButton(actionBtn, down => {
        held = down;
        if (down) heldSince = performance.now();
        if (navigator.vibrate) navigator.vibrate(down ? 15 : 8);
        if (!down && latest) previews[preview]?.(latest);
    });

    const setRunning = running => {
        startBtn.disabled = running;
        stopBtn.disabled = !running;
        actionBtn.disabled = !running;
        if (recenterBtn) recenterBtn.disabled = !running;
    };

    startBtn.addEventListener('click', async () => {
        startBtn.disabled = true;
        const started = await sensor.start();
        if (!started) {
            startBtn.disabled = false;
            return;
        }
        setRunning(true);
        status.textContent = recenterBtn
            ? "Point the top of your phone at the tree. Tap Recenter while pointing straight at it if the aim feels off."
            : "Go! " + document.getElementById('actionHint').textContent + ".";
        fetch(startUrl).catch(err => {
            status.textContent = "Couldn't start the animation on the tree: " + err;
        });
    });

    recenterBtn?.addEventListener('click', () => {
        sensor.recenter();
        status.textContent = "Recentered! Straight ahead now points at the tree.";
    });

    stopBtn.addEventListener('click', () => {
        sensor.stop();
        setRunning(false);
        fetch('/Home/Stop', { method: 'POST' }).catch(() => {});
    });

    window.addEventListener('pagehide', () => sensor.destroy());
})();
