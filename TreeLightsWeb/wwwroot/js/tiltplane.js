// Uses the reusable PhoneMotionSensor to stream this phone's accelerometer to the Tilt Plane animation.
// Permission is only requested when the user taps Start.
(() => {
    const startBtn = document.getElementById('startBtn');
    const stopBtn = document.getElementById('stopBtn');
    const status = document.getElementById('status');
    const readout = document.getElementById('accelReadout');
    const preview = document.getElementById('phonePreview');

    const sensor = new PhoneMotionSensor({
        includeOrientation: true,
        onStatus: message => { status.textContent = message; },
        onReading: reading => {
            if (reading.alpha !== null && reading.beta !== null && reading.gamma !== null) {
                readout.textContent =
                    `Yaw: ${reading.alpha.toFixed(0)}°   Pitch: ${reading.beta.toFixed(0)}°   Roll: ${reading.gamma.toFixed(0)}°`;
                preview.style.transform =
                    `rotateZ(${(-reading.alpha).toFixed(1)}deg) rotateX(${reading.beta.toFixed(1)}deg) rotateY(${reading.gamma.toFixed(1)}deg)`;
                return;
            }

            readout.textContent =
                `X: ${reading.x.toFixed(2)}   Y: ${reading.y.toFixed(2)}   Z: ${reading.z.toFixed(2)} m/s²`;

            const mag = Math.hypot(reading.x, reading.y, reading.z);
            if (mag > 0.5) {
                const ux = reading.x / mag;
                const uy = reading.y / mag;
                const uz = reading.z / mag;
                const pitchDeg = Math.atan2(uy, uz) * (180 / Math.PI);
                const rollDeg = Math.atan2(-ux, Math.hypot(uy, uz)) * (180 / Math.PI);
                preview.style.transform = `rotateX(${pitchDeg.toFixed(1)}deg) rotateY(${rollDeg.toFixed(1)}deg)`;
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
        stopBtn.disabled = false;
        fetch('/Home/StartTiltPlane').catch(err => {
            status.textContent = "Couldn't start the animation on the tree: " + err;
        });
    });

    stopBtn.addEventListener('click', () => {
        sensor.stop();
        stopBtn.disabled = true;
        startBtn.disabled = false;
        fetch('/Home/Stop', { method: 'POST' }).catch(() => {});
    });

    window.addEventListener('pagehide', () => sensor.destroy());
})();
