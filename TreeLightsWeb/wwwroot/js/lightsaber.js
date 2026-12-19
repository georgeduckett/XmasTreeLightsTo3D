// Uses the reusable PhoneMotionSensor to stream this phone's 3D orientation and accelerometer to the Lightsaber animation.
// Permission is only requested when the user taps Start.
(() => {
    const startBtn = document.getElementById('startBtn');
    const recenterBtn = document.getElementById('recenterBtn');
    const stopBtn = document.getElementById('stopBtn');
    const status = document.getElementById('status');
    const readout = document.getElementById('saberReadout');
    const preview = document.getElementById('saberPreview');
    const blade = document.getElementById('saberBlade');

    const sensor = new PhoneMotionSensor({
        includeOrientation: true,
        onStatus: message => { status.textContent = message; },
        onReading: reading => {
            const mag = Math.hypot(reading.x, reading.y, reading.z);
            const swingG = mag > 0.5 ? Math.abs(mag - 9.81) / 9.81 : 0;
            const glowBoost = Math.min(1, swingG / 1.2);

            blade.style.boxShadow =
                `0 0 ${(12 + glowBoost * 16).toFixed(1)}px #00c8ff, 0 0 ${(20 + glowBoost * 28).toFixed(1)}px rgba(255,69,0,${(0.35 + glowBoost * 0.55).toFixed(2)})`;

            if (reading.alpha !== null && reading.beta !== null && reading.gamma !== null) {
                readout.textContent =
                    `Yaw: ${reading.alpha.toFixed(0)}°   Pitch: ${reading.beta.toFixed(0)}°   Roll: ${reading.gamma.toFixed(0)}°   Swing: ${swingG.toFixed(1)} g`;
                preview.style.transform =
                    `rotateZ(${(-reading.alpha).toFixed(1)}deg) rotateX(${(reading.beta - 45).toFixed(1)}deg) rotateY(${reading.gamma.toFixed(1)}deg)`;
                return;
            }

            readout.textContent =
                `X: ${reading.x.toFixed(2)}   Y: ${reading.y.toFixed(2)}   Z: ${reading.z.toFixed(2)} m/s²   Swing: ${swingG.toFixed(1)} g`;

            if (mag > 0.5) {
                const ux = reading.x / mag;
                const uy = reading.y / mag;
                const uz = reading.z / mag;
                const pitchDeg = Math.atan2(uy, uz) * (180 / Math.PI);
                const rollDeg = Math.atan2(-ux, Math.hypot(uy, uz)) * (180 / Math.PI);
                preview.style.transform = `rotateX(${(pitchDeg - 45).toFixed(1)}deg) rotateY(${rollDeg.toFixed(1)}deg)`;
            }
        }
    });

    startBtn.addEventListener('click', async () => {
        startBtn.disabled = true;
        const started = await sensor.start();
        if (!started) {
            startBtn.disabled = false;
            return;
        }
        recenterBtn.disabled = false;
        stopBtn.disabled = false;
        status.textContent = "Point the top of your phone at the tree and slice through it! Tap Recenter if the aim feels off.";
        fetch('/Home/StartLightsaber').catch(err => {
            status.textContent = "Couldn't start the animation on the tree: " + err;
        });
    });

    recenterBtn.addEventListener('click', () => {
        sensor.recenter();
        status.textContent = "Recentered! Straight ahead now points at the tree.";
    });

    stopBtn.addEventListener('click', () => {
        sensor.stop();
        recenterBtn.disabled = true;
        stopBtn.disabled = true;
        startBtn.disabled = false;
        fetch('/Home/Stop', { method: 'POST' }).catch(() => {});
    });

    window.addEventListener('pagehide', () => sensor.destroy());
})();
