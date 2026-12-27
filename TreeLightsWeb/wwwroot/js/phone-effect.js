// The shared page for phone-controlled animations (Views/Home/PhoneEffect.cshtml): streams this phone's orientation and
// accelerometer to the tree with PhoneMotionSensor. Once started, the whole screen is a hold-down button (apart from the
// controls along the top), with a small preview in the middle. Permission to use the motion sensors is only requested when
// the user taps Start.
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
    const touchArea = document.getElementById('touchArea');
    const touchStatus = document.getElementById('touchStatus');
    const swatches = document.querySelectorAll('.paint-swatch');
    const brushButtons = document.querySelectorAll('.brush-size');
    const readout = document.getElementById('readout');

    const baseLabel = actionLabel.textContent;
    let held = false;
    let heldSince = 0;
    let latest = null;
    // Spray Paint's colour and brush size, as picked on the screen (starting with whichever's marked as picked)
    let pickedColour = document.querySelector('.paint-swatch.selected')?.dataset.colour ?? '';
    let brushSize = parseFloat(document.querySelector('.brush-size.selected')?.dataset.size ?? '1');
    const brushName = () => document.querySelector('.brush-size.selected')?.title ?? '';
    const showPaintOnBrushes = () => brushButtons.forEach(b => b.style.setProperty('--paint', pickedColour || '#FF0000'));

    const swingG = r => {
        const mag = Math.hypot(r.x, r.y, r.z);
        return mag > 0.5 ? Math.abs(mag - 9.81) / 9.81 : 0;
    };

    // What the big button shows for each animation
    const previews = {
        // The paint colour picked on the screen
        paint(r) {
            const colour = pickedColour || '#FF0000';
            actionBtn.style.background = `radial-gradient(circle at 35% 30%, #ffffff 0%, ${colour} 55%)`;
            actionBtn.style.setProperty('--glow', colour);
            readout.textContent = `${brushName()}   Shake: ${swingG(r).toFixed(1)} g`;
        },
        // How charged the spell is
        wand: r => showCharge(r, '185, 140, 255', 1400),
        rocket: r => showCharge(r, '255, 140, 40', 1200),
        lightning: r => showCharge(r, '150, 170, 255', 1500),
        game: r => { readout.textContent = `Flick: ${swingG(r).toFixed(1)} g`; },
        // Brick Breaker: how far the phone's tilted, which steers the ball off the paddle
        bricks: r => { readout.textContent = r.gamma === null ? '' : `Tilt: ${r.gamma.toFixed(0)}°`; },
        // Water spraying while held
        hose(r) {
            actionBtn.style.setProperty('--glow', 'rgba(30, 144, 255, 0.9)');
            actionBtn.style.background = held
                ? 'radial-gradient(circle at 35% 30%, #ffffff 0%, #1e90ff 60%)'
                : '';
        },
    };

    // Shows how charged the button is (held for chargeMs is fully charged) as a growing glow and a percentage
    function showCharge(r, rgb, chargeMs) {
        const charge = held ? Math.min(1, (performance.now() - heldSince) / chargeMs) : 0;
        actionLabel.textContent = held ? `${Math.round(charge * 100)}%` : baseLabel;
        const colour = `rgba(${rgb}, ${(0.4 + 0.6 * charge).toFixed(2)})`;
        actionBtn.style.setProperty('--glow', colour);
        actionBtn.style.boxShadow = held ? `0 0 ${(10 + 40 * charge).toFixed(0)}px ${(4 + 16 * charge).toFixed(0)}px ${colour}` : '';
        readout.textContent = `Flick: ${swingG(r).toFixed(1)} g`;
    }

    // For a game: shows the score from the tree a few times a second
    const gamePanel = document.getElementById('gamePanel');
    const roundSeconds = 45;
    let gameTimer = null;
    let clockTimer = null;
    let lastGame = null;
    let lastGameAt = 0;
    const showGame = async () => {
        try {
            lastGame = await sensor.connection.invoke('GetPhoneGame');
            lastGameAt = performance.now();
            document.getElementById('gameScore').textContent = lastGame.score;
            document.getElementById('gameBest').textContent = lastGame.best;
            document.getElementById('gameMessage').textContent =
                lastGame.state === 'over' ? `${lastGame.message} Tap to play again.` : lastGame.message;
            showClock();
        } catch { /* (try again next time) */ }
    };
    // The countdown to the end of the round, ticking smoothly between updates from the tree (or, for a game played with
    // lives, the lives left and how much of the level's cleared)
    const showClock = () => {
        if (!lastGame) return;
        const timeEl = document.getElementById('gameTime');
        const bar = document.getElementById('gameTimeBar');
        const levelEl = document.getElementById('gameLevel');
        if (lastGame.lives !== null && lastGame.lives !== undefined) {
            timeEl.textContent = lastGame.state === 'over' ? 'Game over' : '♥'.repeat(Math.max(0, lastGame.lives)) || '♡';
            timeEl.classList.toggle('text-danger', lastGame.state !== 'over');
            bar.style.width = `${((lastGame.progress ?? 0) * 100).toFixed(1)}%`;
            bar.className = 'progress-bar bg-info';
            levelEl.hidden = !lastGame.level;
            levelEl.textContent = `Level ${lastGame.level} · ${Math.round((lastGame.progress ?? 0) * 100)}% cleared`;
            return;
        }
        let left = lastGame.secondsLeft;
        if (lastGame.state === 'playing') left = Math.max(0, left - (performance.now() - lastGameAt) / 1000);
        if (lastGame.state === 'countdown') {
            timeEl.textContent = 'Ready…';
        } else if (lastGame.state === 'over') {
            timeEl.textContent = 'Time!';
        } else {
            const whole = Math.ceil(left);
            timeEl.textContent = `${Math.floor(whole / 60)}:${String(whole % 60).padStart(2, '0')}`;
        }
        const fraction = lastGame.state === 'countdown' ? 1 : left / roundSeconds;
        bar.style.width = `${(fraction * 100).toFixed(1)}%`;
        bar.className = 'progress-bar ' + (left <= 5 ? 'bg-danger' : left <= 15 ? 'bg-warning' : 'bg-success');
        timeEl.classList.toggle('text-danger', lastGame.state === 'playing' && left <= 5);
    };
    const watchGame = running => {
        if (!gamePanel) return;
        gamePanel.hidden = !running;
        clearInterval(gameTimer);
        clearInterval(clockTimer);
        gameTimer = running ? setInterval(showGame, 250) : null;
        clockTimer = running ? setInterval(showClock, 100) : null;
    };

    const sensor = new PhoneMotionSensor({
        includeOrientation: true,
        onStatus: message => {
            status.textContent = message;
            if (touchStatus) touchStatus.textContent = message;
        },
        onReading: reading => {
            latest = reading;
            previews[preview]?.(reading);
        },
    });

    // Anywhere on the screen is the button, except the controls along the top
    sensor.bindHoldButton(touchArea, down => {
        held = down;
        if (down) heldSince = performance.now();
        if (navigator.vibrate) navigator.vibrate(down ? 15 : 8);
        if (!down && latest) previews[preview]?.(latest);
    }, '.no-press');

    const restingReading = { x: 0, y: 9.81, z: 0, alpha: null, beta: null, gamma: null };

    // Picking a paint colour on the screen
    swatches.forEach(swatch => swatch.addEventListener('click', () => {
        pickedColour = swatch.dataset.colour;
        swatches.forEach(s => s.classList.toggle('selected', s === swatch));
        showPaintOnBrushes();
        sensor.setColour(pickedColour);
        previews[preview]?.(latest ?? restingReading);
    }));

    // Picking a brush size on the screen
    brushButtons.forEach(button => button.addEventListener('click', () => {
        brushSize = parseFloat(button.dataset.size);
        brushButtons.forEach(b => b.classList.toggle('selected', b === button));
        sensor.setBrushSize(brushSize);
        previews[preview]?.(latest ?? restingReading);
    }));
    showPaintOnBrushes();

    const setRunning = running => {
        startBtn.disabled = running;
        touchArea.hidden = !running;
        watchGame(running);
        if (running && pickedColour) sensor.setColour(pickedColour);
        if (running && brushButtons.length) sensor.setBrushSize(brushSize);
    };

    startBtn.addEventListener('click', async () => {
        startBtn.disabled = true;
        const started = await sensor.start();
        if (!started) {
            startBtn.disabled = false;
            return;
        }
        setRunning(true);
        touchStatus.textContent = recenterBtn
            ? "Point the top of your phone at the tree. Tap Recenter while pointing straight at it if the aim feels off."
            : "";
        fetch(startUrl).catch(err => {
            status.textContent = "Couldn't start the animation on the tree: " + err;
        });
    });

    recenterBtn?.addEventListener('click', () => {
        sensor.recenter();
        touchStatus.textContent = "Recentered! Straight ahead now points at the tree.";
    });

    stopBtn.addEventListener('click', () => {
        sensor.stop();
        setRunning(false);
        fetch('/Home/Stop', { method: 'POST' }).catch(() => {});
    });

    window.addEventListener('pagehide', () => sensor.destroy());
})();
