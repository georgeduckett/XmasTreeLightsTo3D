// Reusable browser class for streaming a phone's accelerometer (and optional orientation) to TreeHub.
// Only requests sensor permissions when start() is called from a user gesture (e.g. a button click).
(() => {
    const isIos = /iPad|iPhone|iPod/.test(navigator.userAgent) ||
        (navigator.platform === 'MacIntel' && navigator.maxTouchPoints > 1);

    class PhoneMotionSensor {
        /**
         * @param {object} options
         * @param {object} [options.connection] - Existing SignalR HubConnection (one targeting /treehub is created if omitted).
         * @param {number} [options.intervalMs=33] - How often to send readings to the server (~30 Hz by default).
         * @param {boolean} [options.includeOrientation=false] - Also listen to deviceorientation angles (alpha, beta, gamma).
         * @param {function(object):void} [options.onReading] - Called with each normalized reading sent.
         * @param {function(string):void} [options.onStatus] - Called with user-facing status messages.
         */
        constructor(options = {}) {
            this.connection = options.connection || new signalR.HubConnectionBuilder()
                .withUrl('/treehub')
                .withAutomaticReconnect()
                .build();
            this._ownsConnection = !options.connection;
            this.intervalMs = options.intervalMs ?? 33;
            this.includeOrientation = options.includeOrientation ?? false;
            this.onReading = options.onReading || (() => {});
            this.onStatus = options.onStatus || (() => {});

            this._running = false;
            this._timer = null;
            this._latest = null;
            this._orientation = { alpha: null, beta: null, gamma: null };
            this._alphaOrigin = null;
            this._receivedAny = false;
            this._noDataTimer = null;

            this._handleMotion = this._handleMotion.bind(this);
            this._handleOrientation = this._handleOrientation.bind(this);
            this._sendLatest = this._sendLatest.bind(this);
        }

        static isSupported() {
            return typeof window.DeviceMotionEvent !== 'undefined';
        }

        static requiresPermissionPrompt() {
            return typeof window.DeviceMotionEvent !== 'undefined' &&
                typeof window.DeviceMotionEvent.requestPermission === 'function';
        }

        get isRunning() {
            return this._running;
        }

        /** Ensures the SignalR connection is open. */
        async connect() {
            if (this.connection.state === signalR.HubConnectionState.Disconnected) {
                await this.connection.start();
            }
        }

        /**
         * Requests motion sensor permission (only needed on iOS 13+ Safari).
         * Must be called directly inside a user gesture handler (such as a click event).
         * @returns {Promise<'granted'|'denied'|'unsupported'|'insecure'>}
         */
        async requestPermission() {
            if (!window.isSecureContext) {
                return 'insecure';
            }
            if (!PhoneMotionSensor.isSupported()) {
                return 'unsupported';
            }
            const motionPromise = typeof DeviceMotionEvent.requestPermission === 'function'
                ? DeviceMotionEvent.requestPermission()
                : Promise.resolve('granted');
            const orientationPromise = (this.includeOrientation &&
                typeof DeviceOrientationEvent !== 'undefined' &&
                typeof DeviceOrientationEvent.requestPermission === 'function')
                ? DeviceOrientationEvent.requestPermission().catch(() => 'denied')
                : Promise.resolve('granted');

            const [motionState] = await Promise.all([motionPromise, orientationPromise]);
            if (motionState !== 'granted') {
                return 'denied';
            }
            return 'granted';
        }

        /**
         * Requests permission (when required), connects to the hub, claims control of the motion stream,
         * and starts streaming readings. Call from a button click so browsers allow the permission prompt.
         * @returns {Promise<boolean>} true if motion listening started.
         */
        async start() {
            if (this._running) return true;

            let permission;
            try {
                permission = await this.requestPermission();
            } catch (err) {
                this.onStatus("Couldn't get permission to use the accelerometer: " + (err?.message || err));
                return false;
            }

            if (permission === 'insecure') {
                this.onStatus("The browser will only share motion sensors when this page is opened over HTTPS (or on localhost).");
                return false;
            }
            if (permission === 'unsupported') {
                this.onStatus("This browser or device doesn't provide accelerometer access.");
                return false;
            }
            if (permission === 'denied') {
                this.onStatus("Permission to use motion sensors was denied. Enable it in your browser settings and try again.");
                return false;
            }

            try {
                await this.connect();
                await this.connection.invoke('ClaimPhoneMotion');
            } catch (err) {
                this.onStatus("Couldn't connect to the server: " + (err?.message || err));
                return false;
            }

            this._running = true;
            this._receivedAny = false;
            this._latest = null;
            this._alphaOrigin = null;

            window.addEventListener('devicemotion', this._handleMotion, true);
            if (this.includeOrientation) {
                window.addEventListener('deviceorientation', this._handleOrientation, true);
            }
            this._timer = setInterval(this._sendLatest, this.intervalMs);

            this._noDataTimer = setTimeout(() => {
                if (this._running && !this._receivedAny) {
                    this.onStatus("Listening, but no accelerometer readings have arrived yet. Try opening this page on a phone over HTTPS.");
                }
            }, 1500);

            this.onStatus("Tilt your phone to move the plane on the tree (keep this page open in front).");
            return true;
        }

        /** Stops listening and releases control of the shared phone motion stream. */
        stop() {
            if (!this._running) return;
            this._running = false;

            window.removeEventListener('devicemotion', this._handleMotion, true);
            window.removeEventListener('deviceorientation', this._handleOrientation, true);

            if (this._timer !== null) {
                clearInterval(this._timer);
                this._timer = null;
            }
            if (this._noDataTimer !== null) {
                clearTimeout(this._noDataTimer);
                this._noDataTimer = null;
            }

            if (this.connection.state === signalR.HubConnectionState.Connected) {
                this.connection.invoke('ReleasePhoneMotion').catch(() => {});
            }
            this.onStatus("Stopped.");
        }

        /**
         * Tells the tree the page's on-screen button has been pressed (true) or let go (false).
         * Only does anything while streaming.
         */
        setButton(down) {
            if (!this._running) return;
            if (this.connection.state === signalR.HubConnectionState.Connected) {
                this.connection.invoke('SetPhoneButton', !!down).catch(() => {});
            }
        }

        /**
         * Makes an element behave as a hold-down button for the tree: pressed while a finger (or mouse button) is on it,
         * let go when it's lifted, slides off or is cancelled. Adds the 'pressed' class while held.
         * @param {HTMLElement} element
         * @param {function(boolean):void} [onChange] - Called with true when pressed and false when let go.
         * @param {string} [ignoreSelector] - Presses starting on something inside the element that matches this (such as other
         *     buttons on top of it) don't count.
         */
        bindHoldButton(element, onChange = () => {}, ignoreSelector = null) {
            let held = false;
            const set = down => {
                if (held === down) return;
                held = down;
                element.classList.toggle('pressed', down);
                this.setButton(down);
                onChange(down);
            };
            element.addEventListener('pointerdown', e => {
                if (element.disabled) return;
                if (ignoreSelector && e.target.closest?.(ignoreSelector)) return;
                e.preventDefault();
                element.setPointerCapture?.(e.pointerId);
                set(true);
            });
            for (const type of ['pointerup', 'pointercancel', 'lostpointercapture']) {
                element.addEventListener(type, () => set(false));
            }
            element.addEventListener('contextmenu', e => e.preventDefault());
            return () => set(false);
        }

        /** Tells the tree a colour picked on the screen (#RRGGBB), or null to stop using one. */
        setColour(colour) {
            if (!this._running) return;
            if (this.connection.state === signalR.HubConnectionState.Connected) {
                this.connection.invoke('SetPhoneColour', colour || null).catch(() => {});
            }
        }

        /** Tells the tree a brush size picked on the screen (a multiple of the usual size), or null for the usual size. */
        setBrushSize(size) {
            if (!this._running) return;
            if (this.connection.state === signalR.HubConnectionState.Connected) {
                this.connection.invoke('SetPhoneBrushSize', size ?? null).catch(() => {});
            }
        }

        destroy() {
            this.stop();
            if (this._ownsConnection && this.connection) {
                this.connection.stop().catch(() => {});
            }
        }

        _handleMotion(event) {
            const acc = event.accelerationIncludingGravity;
            if (!acc || acc.x === null || acc.y === null || acc.z === null) return;

            // iOS Safari reports the opposite sign on accelerationIncludingGravity compared to the W3C / Android convention.
            const sign = isIos ? -1 : 1;
            const reading = {
                x: acc.x * sign,
                y: acc.y * sign,
                z: acc.z * sign,
                alpha: this._orientation.alpha,
                beta: this._orientation.beta,
                gamma: this._orientation.gamma,
            };
            this._latest = reading;
            this._receivedAny = true;
        }

        /** Resets the current heading (alpha) as facing the front of the tree. */
        recenter() {
            if (this._orientation.alpha !== null && Number.isFinite(this._orientation.alpha)) {
                this._alphaOrigin = this._orientation.alpha;
            } else {
                this._alphaOrigin = null;
            }
        }

        _handleOrientation(event) {
            let alpha = event.alpha;
            if (alpha !== null && Number.isFinite(alpha)) {
                if (this._alphaOrigin === null) {
                    this._alphaOrigin = alpha;
                }
                alpha = ((alpha - this._alphaOrigin) % 360 + 360) % 360;
            }
            this._orientation = {
                alpha,
                beta: event.beta,
                gamma: event.gamma,
            };
            if (this._latest) {
                this._latest.alpha = alpha;
                this._latest.beta = event.beta;
                this._latest.gamma = event.gamma;
            } else if (alpha !== null || event.beta !== null || event.gamma !== null) {
                this._latest = {
                    x: 0,
                    y: 0,
                    z: 0,
                    alpha,
                    beta: event.beta,
                    gamma: event.gamma,
                };
                this._receivedAny = true;
            }
        }

        _sendLatest() {
            if (!this._running || !this._latest) return;
            const r = this._latest;
            this.onReading(r);
            if (this.connection.state === signalR.HubConnectionState.Connected) {
                this.connection.send('SendPhoneMotion', r.x, r.y, r.z, r.alpha, r.beta, r.gamma).catch(() => {});
            }
        }
    }

    window.PhoneMotionSensor = PhoneMotionSensor;
})();
