using System.Numerics;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// A bat-and-ball game played on the front of the tree, as the person standing there sees it: the tree's outline is the
    /// court, with its sloping sides as the walls. Rows of bricks are stacked in the upper part (in the shape of the tree),
    /// and a paddle runs along the bottom, following where the phone points left and right. A tap launches the ball; each
    /// brick it knocks out scores (more for several in a row before the ball comes back to the paddle), and the ball speeds
    /// up a little with each one (and starts slow again with each new ball). Where the ball lands on the paddle sets the
    /// angle it goes back up at, and tilting the phone (rolling it round the way it points) steers it further, with a faint
    /// marker above the paddle showing which way. Miss the ball and you
    /// lose one of <see cref="StartingLives"/> lives; clear every brick for the next level (another row, and a faster ball).
    /// The phone's page shows the score, lives and best score (see <see cref="PhoneGameStatus"/>). With no phone connected it
    /// plays itself. Only the lights facing the front are used, so everything's seen flat on.
    /// Its colours: "Bricks" (the palette's colours, or the one colour they've been given), "Paddle", "Ball", "Miss" and
    /// "Top brick" (the big one filling the tip of the tree, worth more, for aiming at by tilting the phone).
    /// </summary>
    public sealed class BrickBreakerEffect(
        TreeGeometry tree,
        PhoneMotion motion,
        Func<TreeOrientation> orientation,
        AnimationColours colours) : ITreeEffect
    {
        public const int StartingLives = 3;
        private const float RestartDelay = 1.5f;
        private const float LostDelay = 1.2f;
        private const float ClearedDelay = 2.5f;
        private const float DemoServeDelay = 1.2f;
        private const float MaxBounceAngle = 1.05f;   // radians from straight up, off the very end of the paddle

        private enum State { Serve, Playing, Lost, Cleared, Over }

        private sealed class Brick
        {
            public float Left, Right, Bottom, Top;
            public Rgb Colour;
            public bool Alive = true;
            /// <summary>The big brick filling the tip of the tree, above where the ball fits: worth more, and hit from below.</summary>
            public bool IsTip;
        }

        private readonly PhoneTrigger _trigger = new(tree, motion, orientation, chargeSeconds: 0.3f, flickFires: false);
        private readonly SparkSystem _sparks = new(tree, maxSparks: 500);

        // The court, in the front view: x across (to the viewer's right, from the trunk) and z up, in tree units
        private readonly float _ballRadius = MathF.Max(0.06f, tree.BaseRadius * 0.15f);
        private readonly float _paddleHalfWidth = MathF.Max(0.12f, tree.BaseRadius * 0.34f);
        private readonly float _paddleBottom = tree.ZMax * -0.02f;
        private readonly float _paddleTop = tree.ZMax * 0.09f;
        private readonly float _wallSlope = WallScale * tree.BaseRadius / (tree.ZMax * 1.06f);
        // The sides of the court, as a multiple of the radius of the cone through the middle of the layer of lights: a little
        // outside it, so the lights furthest out at the sides are in the court too
        private const float WallScale = 1.05f;

        private readonly List<Brick> _bricks = [];
        private float _courtTop;
        private int[] _ledBrick = [];

        // Each light's place in the front view (and how much it faces the front), for the way the tree's turned now
        private Vector3 _viewTowards = new(float.NaN, 0, 0);
        private float[] _ledX = [], _ledZ = [], _ledFront = [];

        private State _state = State.Serve;
        private float _stateStart;
        private Vector2 _ball, _velocity;
        private float _paddleX;
        private float _speed;
        private int _level = 1, _lives = StartingLives, _score, _broken, _lost, _combo;
        private string _message = "Tap to launch the ball!";
        private bool _started;
        private float _demoOffset;
        private float _tiltAngle;   // how far (radians, + to the right) tilting the phone steers the ball off the paddle
        private const float TiltDeadZone = 5f, FullTilt = 40f;   // degrees of tilt ignored, and that steers it the most

        public void Render(float t, float dt, ColourBuffer frame)
        {
            var fire = _trigger.Update(t, dt, demoDown: _ => false);
            var control = _trigger.Control;
            UpdateView(control);

            if (!_started)
            {
                _started = true;
                StartLevel(t);
            }

            MovePaddle(dt, control);
            ReadTilt();

            var age = t - _stateStart;
            switch (_state)
            {
                case State.Serve:
                    _ball = new Vector2(_paddleX, _paddleTop + _ballRadius);
                    if (fire > 0f || !_trigger.IsLive && age > DemoServeDelay)
                    {
                        Serve(t);
                    }
                    break;
                case State.Playing:
                    Play(t, dt);
                    break;
                case State.Lost:
                    if (age > LostDelay) Enter(State.Serve, t, _trigger.IsLive ? "Tap to launch the ball!" : _message);
                    break;
                case State.Cleared:
                    if (age > ClearedDelay)
                    {
                        _level++;
                        StartLevel(t);
                    }
                    break;
                case State.Over:
                    if (fire > 0f && age > RestartDelay || !_trigger.IsLive && age > 5f)
                    {
                        _level = 1;
                        _lives = StartingLives;
                        _score = _broken = _lost = _combo = 0;
                        StartLevel(t);
                    }
                    break;
            }

            var total = _bricks.Count;
            var cleared = total == 0 ? 0 : _bricks.Count(b => !b.Alive) / (double)total;
            motion.Game.Update(_state switch { State.Over => "over", State.Serve => "ready", _ => "playing" },
                               _score, 0, _broken, _lost, _combo, _message, lives: _lives, level: _level, progress: cleared,
                               game: nameof(TreePatterns.BrickBreaker));

            _sparks.Simulate(dt);
            Draw(t, frame);
        }

        private void Enter(State state, float t, string message)
        {
            _state = state;
            _stateStart = t;
            _message = message;
        }

        /// <summary>Stacks up the bricks for the current level, and puts the ball back on the paddle.</summary>
        private void StartLevel(float t)
        {
            _bricks.Clear();
            var rows = Math.Min(3 + _level, 7);
            var bottom = tree.ZMax * 0.36f;
            // The top of the court: as high as the ball still fits between the walls
            var top = MathF.Min(tree.ZMax * 0.9f, tree.ZMax * 1.06f * (1f - 2.4f * _ballRadius / (WallScale * tree.BaseRadius)));
            top = MathF.Max(top, bottom + tree.ZMax * 0.15f);
            _courtTop = top;
            var rowHeight = (top - bottom) / rows;
            var brickWidth = tree.BaseRadius * 0.4f;
            for (var row = 0; row < rows; row++)
            {
                var rowBottom = bottom + row * rowHeight;
                var halfWidth = WallHalfWidth(rowBottom + rowHeight * 0.5f);
                var count = Math.Max(1, (int)MathF.Round(2f * halfWidth / brickWidth));
                var width = 2f * halfWidth / count;
                for (var column = 0; column < count; column++)
                {
                    _bricks.Add(new Brick
                    {
                        Left = -halfWidth + column * width,
                        Right = -halfWidth + (column + 1) * width,
                        Bottom = rowBottom,
                        Top = rowBottom + rowHeight,
                        // Each row its own colour along the palette, every other brick in a row a paler shade so they're told apart
                        Colour = Rgb.Lerp(colours.Through("Bricks", (rows - 1 - row) / (float)rows), Rgb.White, column % 2 * 0.4f),
                    });
                }
            }
            // The tip of the tree, too narrow for the ball, is one big gold brick to aim for: across the full width at its
            // base (and beyond, so it takes in every light up there), from the top of the court to the top of the tree
            var tipHalfWidth = WallHalfWidth(top) * 1.5f;
            _bricks.Add(new Brick
            {
                Left = -tipHalfWidth,
                Right = tipHalfWidth,
                Bottom = top,
                Top = tree.ZMax * 1.05f,
                Colour = colours["Top brick"],
                IsTip = true,
            });
            AssignLights();
            // A brick with no lights on it couldn't be seen, so leave it out
            for (var k = _bricks.Count - 1; k >= 0; k--)
            {
                if (!_ledBrick.Contains(k)) _bricks.RemoveAt(k);
            }
            AssignLights();

            _combo = 0;
            Enter(State.Serve, t, _level == 1
                ? (_trigger.IsLive ? "Tap to launch the ball!" : "Watch the demo, or start it on your phone")
                : $"Level {_level}! Tap to launch.");
        }

        /// <summary>
        /// How fast each ball starts on the current level: slow enough on the first that it's easy to get going while the
        /// bricks are still low (so the ball comes back quickly), a little faster each level after.
        /// </summary>
        private float StartSpeed => tree.ZMax * MathF.Min(0.32f + 0.04f * (_level - 1), 0.6f);

        private void Serve(float t)
        {
            _speed = StartSpeed;
            // Up and off to one side, so it doesn't just bounce straight up and down
            var angle = MathF.Abs(_tiltAngle) > 0.05f
                ? _tiltAngle
                : (_sparks.Random.NextSingle() < 0.5f ? -1f : 1f) * (0.35f + 0.25f * _sparks.Random.NextSingle());
            _velocity = new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * _speed;
            PickDemoOffset();
            Enter(State.Playing, t, "Go!");
        }

        /// <summary>
        /// How far the phone's tilted (rolled round the way it's pointing: right edge down tilts right), as the angle it'll
        /// steer the ball off the paddle. A little tilt is ignored, so holding it roughly level plays as normal.
        /// </summary>
        private void ReadTilt()
        {
            _tiltAngle = 0f;
            if (!_trigger.IsLive || motion.Read().Gamma is not float gamma || !float.IsFinite(gamma)) return;
            var tilt = Math.Clamp((MathF.Abs(gamma) - TiltDeadZone) / (FullTilt - TiltDeadZone), 0f, 1f);
            _tiltAngle = MathF.Sign(gamma) * tilt * MaxBounceAngle;
        }

        private void MovePaddle(float dt, PhoneControl control)
        {
            float wanted;
            if (_trigger.IsLive)
            {
                // Across to where the phone's pointing (a little more, so the corners can be reached without pointing off the tree)
                wanted = Vector3.Dot(_trigger.Aim, control.Right) * 1.25f;
            }
            else
            {
                // The demo heads for where the ball will come down, landing it off-centre to angle it back up
                wanted = _state == State.Playing && _velocity.Y < 0 ? _ball.X + _demoOffset * _paddleHalfWidth
                       : _state == State.Serve ? MathF.Sin(_stateStart * 1.7f) * _paddleHalfWidth
                       : _paddleX;
                var maxMove = tree.BaseRadius * 2.2f * dt;
                wanted = _paddleX + Math.Clamp(wanted - _paddleX, -maxMove, maxMove);
            }
            var limit = MathF.Max(0f, WallHalfWidth(_paddleTop) - _paddleHalfWidth * 0.5f);
            wanted = Math.Clamp(wanted, -limit, limit);
            // Smoothed a touch, to take out the phone's jitter
            _paddleX += (wanted - _paddleX) * MathF.Min(1f, dt * 25f);
        }

        private void Play(float t, float dt)
        {
            // In small steps, so the ball can't jump through a brick or the paddle
            var distance = _speed * dt;
            var steps = Math.Max(1, (int)MathF.Ceiling(distance / (_ballRadius * 0.4f)));
            var stepDt = dt / steps;
            for (var s = 0; s < steps && _state == State.Playing; s++)
            {
                _ball += _velocity * stepDt;
                BounceOffWalls();
                BounceOffPaddle();
                HitBricks(t);

                if (_ball.Y < _paddleBottom - _ballRadius * 2f)
                {
                    LoseBall(t);
                }
            }
        }

        private void BounceOffWalls()
        {
            // The sloping sides: the ball's kept inside them, and bounces back as if off an upright wall (bouncing square off a
            // sloping one would turn it back down whenever it hit one on the way up, so it'd never reach the bricks)
            var r = _ballRadius * 0.8f;
            var slopeScale = MathF.Sqrt(1f + _wallSlope * _wallSlope);
            foreach (var side in new[] { 1f, -1f })
            {
                // How far the ball's edge is past the wall, measured square to it
                var past = (side * _ball.X - WallHalfWidth(_ball.Y)) / slopeScale + r;
                if (past <= 0f) continue;
                _ball.X -= side * past * slopeScale;
                if (side * _velocity.X > 0f) _velocity.X = -_velocity.X;
            }

            // The top of the court (the bottom of the tip brick, or where it was): a bit inside so the ball touches the tip brick
            if (_ball.Y > _courtTop - r * 0.95f && _velocity.Y > 0f)
            {
                _ball.Y = _courtTop - r * 0.95f;
                _velocity.Y = -_velocity.Y;
            }
            KeepMoving();
        }

        private void BounceOffPaddle()
        {
            if (_velocity.Y >= 0f) return;
            if (_ball.Y - _ballRadius > _paddleTop || _ball.Y < _paddleTop - _ballRadius) return;
            var offset = (_ball.X - _paddleX) / _paddleHalfWidth;
            if (MathF.Abs(offset) > 1f + _ballRadius / _paddleHalfWidth * 0.6f) return;

            // Where it lands on the paddle sets the angle, as usual, and tilting the phone steers it further
            var angle = Math.Clamp(Math.Clamp(offset, -1f, 1f) * MaxBounceAngle * 0.6f + _tiltAngle, -MaxBounceAngle, MaxBounceAngle);
            _velocity = new Vector2(MathF.Sin(angle), MathF.Cos(angle)) * _speed;
            _ball.Y = _paddleTop + _ballRadius;
            PickDemoOffset();
            if (_combo > 1) _message = $"{_combo} in a row!";
            _combo = 0;
            _sparks.Wave(OnTree(_ball.X, _paddleTop), colours["Paddle"], 0f, 0.35f);
        }

        /// <summary>
        /// Where on its paddle the demo will next try to catch the ball: off-centre, to angle it back up, and now and then
        /// so far off it misses (so the demo loses a ball sometimes, and the game goes round).
        /// </summary>
        private void PickDemoOffset()
        {
            var random = _sparks.Random;
            _demoOffset = (random.NextSingle() * 2f - 1f) * 0.7f;
            if (random.NextSingle() < 0.08f) _demoOffset = MathF.Sign(_demoOffset) * 1.8f;
        }

        private void HitBricks(float t)
        {
            var r = _ballRadius * 0.8f;
            foreach (var brick in _bricks)
            {
                if (!brick.Alive) continue;
                var nearestX = Math.Clamp(_ball.X, brick.Left, brick.Right);
                var nearestZ = Math.Clamp(_ball.Y, brick.Bottom, brick.Top);
                var dx = _ball.X - nearestX;
                var dz = _ball.Y - nearestZ;
                if (dx * dx + dz * dz > r * r) continue;

                // Bounce off whichever side it went in through least far
                var overlapX = MathF.Min(_ball.X + r - brick.Left, brick.Right - (_ball.X - r));
                var overlapZ = MathF.Min(_ball.Y + r - brick.Bottom, brick.Top - (_ball.Y - r));
                if (overlapX < overlapZ) _velocity.X = _ball.X < (brick.Left + brick.Right) / 2 ? -MathF.Abs(_velocity.X) : MathF.Abs(_velocity.X);
                else _velocity.Y = _ball.Y < (brick.Bottom + brick.Top) / 2 ? -MathF.Abs(_velocity.Y) : MathF.Abs(_velocity.Y);

                brick.Alive = false;
                _broken++;
                _combo++;
                var points = (brick.IsTip ? 50 : 10) * _level * Math.Min(_combo, 5);
                _score += points;
                _message = (brick.IsTip ? "Top brick! " : "") + $"+{points}" + (_combo > 1 ? $" (x{Math.Min(_combo, 5)})" : "");
                _speed = MathF.Min(_speed * 1.015f, tree.ZMax * 0.9f);
                _velocity = Vector2.Normalize(_velocity) * _speed;
                _sparks.Burst(OnTree((brick.Left + brick.Right) / 2, (brick.Bottom + brick.Top) / 2), brick.Colour, null, 0f, 0.35f);
                if (brick.IsTip) _sparks.Burst(OnTree(0f, _courtTop + (tree.ZMax - _courtTop) * 0.4f), brick.Colour, Rgb.White, 0.4f, 0.5f);

                if (_bricks.All(b => !b.Alive))
                {
                    var bonus = 100 * _level;
                    _score += bonus;
                    Enter(State.Cleared, t, $"Level {_level} cleared! +{bonus}");
                    for (var k = 0; k < 6; k++)
                    {
                        var x = (k - 2.5f) / 2.5f * WallHalfWidth(tree.ZMax * 0.5f) * 0.8f;
                        _sparks.Burst(OnTree(x, tree.ZMax * (0.45f + 0.08f * (k % 3))), colours.Through("Bricks", k / 6f), Rgb.White, 0.3f, 0.5f);
                    }
                }
                return; // one brick a step
            }
        }

        private void LoseBall(float t)
        {
            _lives--;
            _lost++;
            _combo = 0;
            _sparks.Burst(OnTree(Math.Clamp(_ball.X, -WallHalfWidth(0), WallHalfWidth(0)), 0f), colours["Miss"], null, 0f, 0.3f);
            if (_lives <= 0)
            {
                Enter(State.Over, t, $"Game over! You scored {_score}.");
            }
            else
            {
                Enter(State.Lost, t, _lives == 1 ? "Missed! Last ball…" : $"Missed! {_lives} balls left.");
            }
        }

        /// <summary>Stops the ball getting stuck going (nearly) straight across, which would never come back down.</summary>
        private void KeepMoving()
        {
            var minUp = 0.45f * _speed;
            if (MathF.Abs(_velocity.Y) < minUp)
            {
                _velocity.Y = (_velocity.Y < 0 ? -1 : 1) * minUp;
                _velocity = Vector2.Normalize(_velocity) * _speed;
            }
        }

        /// <summary>Half the width of the court at height <paramref name="z"/>: just inside the sloping sides of the tree.</summary>
        private float WallHalfWidth(float z) => MathF.Max(0f, WallScale * tree.BaseRadius * (1f - z / (tree.ZMax * 1.06f)));

        /// <summary>The point on the front of the tree that's at (x, z) in the front view.</summary>
        private Vector3 OnTree(float x, float z)
        {
            var control = _trigger.Control;
            var radius = tree.ConeRadius(Math.Clamp(z, 0f, tree.ZMax));
            var depth = MathF.Sqrt(MathF.Max(0f, radius * radius - x * x));
            return control.Right * x + control.Towards * depth + new Vector3(0, 0, z);
        }

        /// <summary>Works out where each light is in the front view (again, if the tree's been turned).</summary>
        private void UpdateView(PhoneControl control)
        {
            if (control.Towards == _viewTowards && _ledX.Length == tree.Count) return;
            _viewTowards = control.Towards;
            _ledX = new float[tree.Count];
            _ledZ = new float[tree.Count];
            _ledFront = new float[tree.Count];
            for (var i = 0; i < tree.Count; i++)
            {
                var p = tree.Coordinates[i];
                _ledX[i] = Vector3.Dot(p, control.Right);
                _ledZ[i] = p.Z;
                // Lights round the back can't be seen, and ones right on the sides only side-on
                _ledFront[i] = SmoothStep(-0.05f, 0.35f, tree.R[i] < 1e-3f ? 1f : Vector3.Dot(p, control.Towards) / tree.R[i]);
            }
            if (_bricks.Count > 0) AssignLights();
        }

        /// <summary>
        /// Which brick (if any) each light belongs to, leaving a thin gap between bricks so they're told apart. Every light
        /// facing the front in a row's band of height belongs to one of its bricks (the end ones take in any lights beyond
        /// the court's sides, as the tree isn't a perfect cone), and every light in the tip, front or back, to the top brick.
        /// </summary>
        private void AssignLights()
        {
            _ledBrick = new int[tree.Count];
            for (var i = 0; i < tree.Count; i++)
            {
                _ledBrick[i] = -1;
                if (_ledFront.Length != tree.Count) continue;
                var x = _ledX[i];
                var z = _ledZ[i];
                for (var k = 0; k < _bricks.Count; k++)
                {
                    var brick = _bricks[k];
                    if (brick.IsTip)
                    {
                        if (z > brick.Bottom + tree.ZMax * 0.015f)
                        {
                            _ledBrick[i] = k;
                            break;
                        }
                        continue;
                    }
                    if (_ledFront[i] <= 0f) continue;
                    var gapZ = (brick.Top - brick.Bottom) * 0.08f;
                    if (z <= brick.Bottom + gapZ || z >= brick.Top - gapZ) continue;
                    // A gap only between neighbouring bricks, not at the ends of a row
                    var gapX = (brick.Right - brick.Left) * 0.06f;
                    var isLeftEnd = !_bricks.Any(o => !o.IsTip && o.Bottom == brick.Bottom && o.Right <= brick.Left + 1e-4f);
                    var isRightEnd = !_bricks.Any(o => !o.IsTip && o.Bottom == brick.Bottom && o.Left >= brick.Right - 1e-4f);
                    if ((isLeftEnd || x > brick.Left + gapX) && (isRightEnd || x < brick.Right - gapX))
                    {
                        _ledBrick[i] = k;
                        break;
                    }
                }
            }
        }

        /// <summary>How much of a light shows from the front: the tip's thin enough to see right through, so all of it shows.</summary>
        private float Visible(int i) => _ledZ[i] > _courtTop ? MathF.Max(_ledFront[i], 0.6f) : _ledFront[i];

        private void Draw(float t, ColourBuffer frame)
        {
            frame.Clear();
            var age = t - _stateStart;

            // Bricks dim slowly away once the game's over; a lost life dips them briefly
            var brickLevel = _state switch
            {
                State.Over => 0.7f * MathF.Max(0.15f, 1f - age / 3f),
                State.Lost => 0.7f * (0.55f + 0.45f * SmoothStep(0f, LostDelay, age)),
                _ => 0.7f,
            };
            var paddle = colours["Paddle"];
            var ball = colours["Ball"];
            var showBall = _state is State.Serve or State.Playing;
            var ballGlow = _ballRadius * 1.25f;
            var paddleLevel = _state == State.Over ? MathF.Max(0.2f, 1f - age / 2f) : 1f;

            for (var i = 0; i < tree.Count; i++)
            {
                var front = Visible(i);
                if (front <= 0f) continue;
                var x = _ledX[i];
                var z = _ledZ[i];

                var k = _ledBrick[i];
                if (k >= 0 && _bricks[k].Alive)
                {
                    // (the top brick shimmers gently, to mark it out as the prize)
                    var shimmer = _bricks[k].IsTip ? 0.85f + 0.15f * MathF.Sin(t * 2.3f + x * 9f) : 1f;
                    frame.Add(i, _bricks[k].Colour, brickLevel * shimmer * front);
                }

                // The paddle: a bright bar along the bottom
                if (z < _paddleTop && MathF.Abs(x - _paddleX) < _paddleHalfWidth)
                {
                    var edge = SmoothStep(_paddleHalfWidth, _paddleHalfWidth * 0.75f, MathF.Abs(x - _paddleX));
                    frame.Add(i, paddle, paddleLevel * (0.35f + 0.65f * edge) * front);
                }

                if (showBall)
                {
                    var dx = x - _ball.X;
                    var dz = z - _ball.Y;
                    var d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d < ballGlow)
                    {
                        // Waiting on the paddle, it pulses gently to say "launch me"
                        var pulse = _state == State.Serve ? 0.65f + 0.35f * MathF.Sin(t * 5f) : 1f;
                        frame.Add(i, ball, (1f - d / ballGlow) * 1.6f * pulse * front);
                    }
                }
            }

            // While the phone's tilted, a faint marker above the paddle shows which way the ball will go off it
            if (MathF.Abs(_tiltAngle) > 0.01f && (_state == State.Serve || _state == State.Playing && _velocity.Y < 0f))
            {
                var guide = new Vector2(_paddleX, _paddleTop) + new Vector2(MathF.Sin(_tiltAngle), MathF.Cos(_tiltAngle)) * tree.ZMax * 0.16f;
                var guideRadius = _ballRadius * 0.9f;
                for (var i = 0; i < tree.Count; i++)
                {
                    if (_ledFront[i] <= 0f) continue;
                    var d = Vector2.Distance(new Vector2(_ledX[i], _ledZ[i]), guide);
                    if (d < guideRadius) frame.Add(i, paddle, (1f - d / guideRadius) * 0.5f * _ledFront[i]);
                }
            }

            _sparks.Draw(frame);
        }
    }
}
