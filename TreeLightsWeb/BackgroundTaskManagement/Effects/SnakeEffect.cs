using System.Numerics;
using System.Runtime.CompilerServices;
using static TreeLightsWeb.BackgroundTaskManagement.Effects.EffectMaths;

namespace TreeLightsWeb.BackgroundTaskManagement.Effects
{
    /// <summary>
    /// Where the snake can move from each LED: to up to 6 nearby LEDs in different directions (at least 45° apart), none
    /// more than 4 times the usual gap between LEDs away (so it doesn't jump across the tree), and always both ways (so it
    /// can't be led into a one-way trap). Any LEDs that can't be reached that way are joined to the rest by their nearest
    /// link. Worked out once for each set of LED positions.
    /// </summary>
    public sealed class SnakeMoves
    {
        private const int MostDirections = 6;
        private const float MostGapsPerMove = 4;
        private static readonly float SameDirection = MathF.Cos(MathF.PI / 4);
        private static readonly ConditionalWeakTable<TreeGeometry, SnakeMoves> Cache = new();

        /// <summary>The moves for the tree's LEDs (worked out the first time they're wanted).</summary>
        public static SnakeMoves For(TreeGeometry tree) => Cache.GetValue(tree, t => new SnakeMoves(t));

        private SnakeMoves(TreeGeometry tree)
        {
            var count = tree.Count;
            var nearest = Enumerable.Range(0, count)
                                    .Where(i => tree.Neighbours[i].Length > 0)
                                    .Select(i => Vector3.Distance(tree.Coordinates[i], tree.Coordinates[tree.Neighbours[i][0]]))
                                    .Where(d => d > 0)
                                    .Order()
                                    .ToArray();
            Gap = nearest.Length == 0 ? 0 : nearest[nearest.Length / 2];

            var links = Enumerable.Range(0, count).Select(_ => new HashSet<int>()).ToArray();
            var reach = MostGapsPerMove * Gap;
            var candidates = new List<(float Distance, int Led)>();
            var directions = new List<Vector3>(MostDirections);
            for (var i = 0; i < count; i++)
            {
                // The LEDs within reach, nearest first (leaving out any in the same place as this one)
                candidates.Clear();
                for (var j = 0; j < count; j++)
                {
                    var distance = Vector3.Distance(tree.Coordinates[i], tree.Coordinates[j]);
                    if (j != i && distance > 0 && distance <= reach) candidates.Add((distance, j));
                }
                candidates.Sort();

                // Keep the nearest in each direction
                directions.Clear();
                foreach (var (distance, j) in candidates)
                {
                    if (directions.Count == MostDirections) break;
                    var direction = (tree.Coordinates[j] - tree.Coordinates[i]) / distance;
                    if (directions.Any(d => Vector3.Dot(d, direction) > SameDirection)) continue;
                    directions.Add(direction);
                    links[i].Add(j);
                    links[j].Add(i);
                }
            }

            // An LED with fewer than two moves would be a dead end (the snake could go in but not back out), so it's linked
            // to its nearest LEDs, however far, until it has two
            for (var i = 0; i < count; i++)
            {
                if (links[i].Count >= 2) continue;
                var nearestFirst = Enumerable.Range(0, count)
                                             .Where(j => j != i && !links[i].Contains(j) && tree.Coordinates[j] != tree.Coordinates[i])
                                             .OrderBy(j => Vector3.Distance(tree.Coordinates[i], tree.Coordinates[j]));
                foreach (var j in nearestFirst)
                {
                    links[i].Add(j);
                    links[j].Add(i);
                    if (links[i].Count >= 2) break;
                }
            }
            JoinUp(tree, links);
            From = links.Select(l => l.ToArray()).ToArray();
        }

        /// <summary>The LEDs the snake can move to from each LED.</summary>
        public int[][] From { get; }

        /// <summary>The usual gap between neighbouring LEDs (the median distance from an LED to its nearest).</summary>
        public float Gap { get; }

        /// <summary>Links any parts of the tree the snake couldn't otherwise get to, to the biggest part, by their nearest LEDs.</summary>
        private static void JoinUp(TreeGeometry tree, HashSet<int>[] links)
        {
            var count = links.Length;
            var part = new int[count];
            Array.Fill(part, -1);
            var sizes = new List<int>();
            var queue = new Queue<int>();
            for (var start = 0; start < count; start++)
            {
                if (part[start] >= 0) continue;
                var label = sizes.Count;
                var size = 0;
                part[start] = label;
                queue.Enqueue(start);
                while (queue.TryDequeue(out var led))
                {
                    size++;
                    foreach (var next in links[led])
                    {
                        if (part[next] >= 0) continue;
                        part[next] = label;
                        queue.Enqueue(next);
                    }
                }
                sizes.Add(size);
            }
            if (sizes.Count < 2) return;

            var biggest = sizes.IndexOf(sizes.Max());
            for (var label = 0; label < sizes.Count; label++)
            {
                if (label == biggest) continue;
                var best = (Distance: float.MaxValue, A: -1, B: -1);
                for (var a = 0; a < count; a++)
                {
                    if (part[a] != label) continue;
                    for (var b = 0; b < count; b++)
                    {
                        if (part[b] != biggest) continue;
                        var distance = Vector3.Distance(tree.Coordinates[a], tree.Coordinates[b]);
                        if (distance < best.Distance) best = (distance, a, b);
                    }
                }
                links[best.A].Add(best.B);
                links[best.B].Add(best.A);
            }
        }
    }

    /// <summary>
    /// The game of Snake with several snakes on the tree at once, a move at a time (nothing about drawing it). Each snake
    /// starts on a random LED and heads for the nearest apple (there's one for each snake) by the shortest way that doesn't
    /// go through any of them, worked out afresh at every move; if there's no way, it moves the way that takes it furthest
    /// towards the nearest apple. A snake grows by one each time it eats, and another apple appears somewhere else. If a
    /// snake's gone 50 moves without eating, the apple it's after moves somewhere else, and after 250 it gives up. A snake
    /// that can't move, or gives up, is out: it's erased from the head, an LED a move, which leaves room for the others,
    /// and then (if they come back) it starts again on a random LED, a couple of seconds later.
    /// </summary>
    public sealed class SnakeGame
    {
        public const int AppleMovesAfter = 50, GivesUpAfter = 250, ComeBackAfter = 12;

        /// <summary>One of the snakes, and what it did in the last move.</summary>
        public sealed class Snake
        {
            internal readonly List<int> Leds = [];
            internal int Length = 2, MovesWithoutApple, Target = -1, Waiting;

            /// <summary>The LEDs it's on, head first (once it's out, it loses them from the head, an LED a move).</summary>
            public IReadOnlyList<int> Body => Leds;

            /// <summary>Whether it's out of the game.</summary>
            public bool IsOut { get; internal set; }

            /// <summary>How many LEDs have been erased from its head since it went out.</summary>
            public int Erased { get; internal set; }

            /// <summary>Whether it moved in the last move (it doesn't once it's out).</summary>
            public bool Moved { get; internal set; }

            /// <summary>Whether it started (or started again) in the last move.</summary>
            public bool Arrived { get; internal set; }

            /// <summary>Whether it ate an apple in the last move.</summary>
            public bool Ate { get; internal set; }

            /// <summary>The LED its tail left in the last move (-1 if none: it grew, or didn't move).</summary>
            public int TailLeft { get; internal set; } = -1;

            /// <summary>The LED erased from its head in the last move (-1 if none).</summary>
            public int ErasedLed { get; internal set; } = -1;
        }

        private readonly TreeGeometry _tree;
        private readonly SnakeMoves _moves;
        private readonly Random _random;
        private readonly List<Snake> _snakes = [];
        private readonly List<int> _apples = [], _newApples = [], _goneApples = [], _freeFromNextMove = [];
        private readonly bool[] _occupied, _done;
        private readonly float[] _wayLength;
        private readonly int[] _cameFrom;
        private readonly PriorityQueue<int, float> _queue = new();
        private readonly bool _comeBack;
        private int _movesMade;

        /// <param name="comeBack">Whether snakes that are out start again (otherwise the game's over when they're all out).</param>
        public SnakeGame(TreeGeometry tree, SnakeMoves moves, Random random, int snakes, bool comeBack)
        {
            _comeBack = comeBack;
            _tree = tree;
            _moves = moves;
            _random = random;
            _occupied = new bool[tree.Count];
            _done = new bool[tree.Count];
            _wayLength = new float[tree.Count];
            _cameFrom = new int[tree.Count];
            for (var s = 0; s < snakes && tree.Count >= 2 * snakes; s++)
            {
                var snake = new Snake();
                var start = RandomFreeLed();
                snake.Leds.Add(start);
                _occupied[start] = true;
                _snakes.Add(snake);
            }
            for (var a = 0; a < _snakes.Count; a++) PlaceApple(duringMove: false);
        }

        public IReadOnlyList<Snake> Snakes => _snakes;

        /// <summary>The apples' LEDs.</summary>
        public IReadOnlyList<int> Apples => _apples;

        /// <summary>The apples that appeared in the last move.</summary>
        public IReadOnlyList<int> NewApples => _newApples;

        /// <summary>Where there were apples before the last move that have gone (eaten, or moved somewhere else).</summary>
        public IReadOnlyList<int> GoneApples => _goneApples;

        /// <summary>Whether every snake's out (they may still be being erased).</summary>
        public bool AllOut => _snakes.All(s => s.IsOut);

        /// <summary>Whether the game's over: every snake's out, and erased (never, if they come back).</summary>
        public bool IsOver => !_comeBack && _snakes.All(s => s.IsOut && s.Leds.Count == 0);

        /// <summary>Makes the next move: each snake in turn (starting with a different one each time) moves, or is erased a bit more.</summary>
        public void Step()
        {
            _newApples.Clear();
            _goneApples.Clear();
            for (var k = 0; k < _snakes.Count; k++)
            {
                var snake = _snakes[(_movesMade + k) % _snakes.Count];
                snake.Moved = false;
                snake.Arrived = false;
                snake.Ate = false;
                snake.TailLeft = -1;
                snake.ErasedLed = -1;
                if (!snake.IsOut) Move(snake);
                else if (snake.Leds.Count > 0) Erase(snake);
                else if (_comeBack && ++snake.Waiting >= ComeBackAfter) ComeBack(snake);
            }
            _movesMade++;
            // The LEDs left in this move, and where apples appeared or went, are free from the next (so no LED's fading out
            // and being moved into at once, and no apple's eaten as it appears)
            foreach (var led in _freeFromNextMove) _occupied[led] = false;
            _freeFromNextMove.Clear();
        }

        private void Erase(Snake snake)
        {
            snake.ErasedLed = snake.Leds[0];
            snake.Leds.RemoveAt(0);
            snake.Erased++;
            _freeFromNextMove.Add(snake.ErasedLed);
        }

        private void ComeBack(Snake snake)
        {
            var start = RandomFreeLed();
            if (start < 0) return;
            snake.Leds.Add(start);
            _occupied[start] = true;
            snake.Length = 2;
            snake.MovesWithoutApple = 0;
            snake.Target = -1;
            snake.Waiting = 0;
            snake.Erased = 0;
            snake.IsOut = false;
            snake.Arrived = true;
        }

        private void Move(Snake snake)
        {
            var head = snake.Leds[0];
            var next = FirstStepToNearestApple(head, out var target);
            if (next < 0) next = FurthestTowards(head, target);
            if (next < 0)
            {
                snake.IsOut = true; // (it can't move)
                return;
            }

            snake.Target = target;
            snake.Leds.Insert(0, next);
            _occupied[next] = true;
            snake.Moved = true;
            var apple = _apples.IndexOf(next);
            if (apple >= 0)
            {
                snake.Ate = true;
                snake.Length++;
                snake.MovesWithoutApple = 0;
                _apples.RemoveAt(apple);
                _goneApples.Add(next);
                PlaceApple(duringMove: true);
            }
            else if (snake.MovesWithoutApple > GivesUpAfter)
            {
                snake.IsOut = true;
            }
            else if (snake.MovesWithoutApple++ == AppleMovesAfter && _apples.IndexOf(snake.Target) is var chased and >= 0 &&
                     !_newApples.Contains(snake.Target))
            {
                // The apple it's after moves somewhere else
                var elsewhere = RandomFreeLed();
                if (elsewhere >= 0)
                {
                    var was = _apples[chased];
                    _apples[chased] = elsewhere;
                    _goneApples.Add(was);
                    _newApples.Add(elsewhere);
                    Block(was);
                    Block(elsewhere);
                }
            }

            if (snake.Leds.Count > snake.Length)
            {
                snake.TailLeft = snake.Leds[^1];
                snake.Leds.RemoveAt(snake.Leds.Count - 1);
                _freeFromNextMove.Add(snake.TailLeft);
            }
        }

        /// <summary>
        /// The first move on the shortest way from <paramref name="head"/> to the nearest apple that doesn't go through any
        /// snake (-1 if there's no way to any), and that apple (or, if there's no way, the nearest in a straight line).
        /// </summary>
        private int FirstStepToNearestApple(int head, out int apple)
        {
            apple = -1;
            if (_apples.Count == 0) return -1;
            Array.Fill(_wayLength, float.PositiveInfinity);
            Array.Fill(_cameFrom, -1);
            Array.Clear(_done);
            _queue.Clear();
            _wayLength[head] = 0;
            _queue.Enqueue(head, ToNearestApple(head));
            // (A*: the LEDs nearest an apple by the way there so far plus a straight line on are looked at first, so the
            // first apple reached is the nearest)
            while (_queue.TryDequeue(out var led, out _))
            {
                if (_done[led]) continue;
                if (led != head && _apples.Contains(led))
                {
                    apple = led;
                    var step = led;
                    while (_cameFrom[step] != head) step = _cameFrom[step];
                    return step;
                }
                _done[led] = true;
                foreach (var next in _moves.From[led])
                {
                    if (_occupied[next] || _done[next]) continue;
                    var length = _wayLength[led] + Vector3.Distance(_tree.Coordinates[led], _tree.Coordinates[next]);
                    if (length >= _wayLength[next]) continue;
                    _wayLength[next] = length;
                    _cameFrom[next] = led;
                    _queue.Enqueue(next, length + ToNearestApple(next));
                }
            }
            apple = _apples.MinBy(a => Vector3.Distance(_tree.Coordinates[a], _tree.Coordinates[head]));
            return -1;
        }

        private float ToNearestApple(int led)
        {
            var nearest = float.MaxValue;
            foreach (var apple in _apples) nearest = MathF.Min(nearest, Vector3.Distance(_tree.Coordinates[led], _tree.Coordinates[apple]));
            return nearest;
        }

        /// <summary>The free move from <paramref name="head"/> that takes it furthest towards <paramref name="apple"/> (any free move if there's no apple; -1 if it can't move).</summary>
        private int FurthestTowards(int head, int apple)
        {
            var towards = apple < 0 ? Vector3.Zero : Vector3.Normalize(_tree.Coordinates[apple] - _tree.Coordinates[head]);
            var best = -1;
            var furthest = float.MinValue;
            foreach (var led in _moves.From[head])
            {
                if (_occupied[led]) continue;
                var progress = Vector3.Dot(_tree.Coordinates[led] - _tree.Coordinates[head], towards);
                if (progress > furthest)
                {
                    furthest = progress;
                    best = led;
                }
            }
            return best;
        }

        private void PlaceApple(bool duringMove)
        {
            var led = RandomFreeLed();
            if (led < 0) return;
            _apples.Add(led);
            _newApples.Add(led);
            if (duringMove) Block(led);
        }

        /// <summary>Keeps snakes off an LED for the rest of this move.</summary>
        private void Block(int led)
        {
            _occupied[led] = true;
            _freeFromNextMove.Add(led);
        }

        /// <summary>A random LED that hasn't a snake or an apple on it (-1 if there's none).</summary>
        private int RandomFreeLed()
        {
            var free = 0;
            for (var i = 0; i < _occupied.Length; i++)
            {
                if (!_occupied[i] && !_apples.Contains(i)) free++;
            }
            if (free == 0) return -1;
            var pick = _random.Next(free);
            for (var i = 0; i < _occupied.Length; i++)
            {
                if (!_occupied[i] && !_apples.Contains(i) && pick-- == 0) return i;
            }
            return -1;
        }
    }

    /// <summary>
    /// The game of Snake in 3D, with three snakes playing themselves (see <see cref="SnakeGame"/>), drawn every frame so they
    /// glide from LED to LED: over each move a snake's head fades into the next LED as it leaves the last, its body fades
    /// from the head towards the tail, the last few LEDs of its tail fade away (and the one it leaves fades out), and when
    /// it eats, the apple's colour runs down its body. A snake that's out fades away from the head, and a couple of seconds
    /// later starts again; in the Showcase they don't, and its turn ends when the last one's out. Its colours are Snake's
    /// "First snake", "Second snake", "Third snake" and "Apple" (usually the palette's colours after its first, and its
    /// first), with each head a paler version of its snake's colour; they're looked up each frame, so a change shows
    /// straight away.
    /// </summary>
    public sealed class SnakeEffect(TreeGeometry tree, AnimationColours colours, bool singleRound) : ICompletableEffect
    {
        private static readonly string[] SnakeColours = ["First snake", "Second snake", "Third snake"];
        private const float MoveSeconds = 0.15f;          // each move (at speed 1)
        private const float StartPause = 1f;              // dark, before it starts (not in the Showcase)
        private const float TailLevel = 0.35f;            // how bright a body is at the tail, compared with by the head
        private const float ShortestFade = 12;            // a shorter snake fades as if it were this long (so it isn't dim at once)
        private const float TailFadeLeds = 4;             // the tail fades away over this many LEDs
        private const float PulseLedsPerSecond = 4 / MoveSeconds; // how fast an apple a snake's eaten runs down its body (4 LEDs a move)
        private const float PulseWidth = 1.2f;            // LEDs

        private readonly SnakeMoves _moves = SnakeMoves.For(tree);
        private readonly Random _random = new();
        private readonly List<float>[] _pulses = SnakeColours.Select(_ => new List<float>()).ToArray(); // when each apple a snake's eaten left its head
        private SnakeGame? _game;
        private float _moveStart;
        private bool _starting;                           // it's just started: the snakes and apples fade in before the first move
        private bool _finished;

        public bool IsFinished => _finished;

        public void Render(float t, float dt, ColourBuffer frame)
        {
            frame.Clear();
            if (_game == null)
            {
                if (t < (singleRound ? 0 : StartPause)) return;
                _game = new SnakeGame(tree, _moves, _random, SnakeColours.Length, comeBack: !singleRound);
                _moveStart = t;
                _starting = true;
            }
            Play(t);
            Draw(t, frame);
        }

        /// <summary>Makes the moves that are due by <paramref name="t"/> (more than one a frame when it's sped up).</summary>
        private void Play(float t)
        {
            var game = _game!;
            while (t >= _moveStart + MoveSeconds)
            {
                var due = _moveStart + MoveSeconds;
                game.Step();
                _moveStart = due;
                _starting = false;
                for (var s = 0; s < game.Snakes.Count; s++)
                {
                    if (game.Snakes[s].Ate) _pulses[s].Add(due + MoveSeconds); // (when its head reaches the apple)
                }
                // In the Showcase, its turn ends when the last snake's out (it's erased as the next effect comes in)
                if (singleRound && game.AllOut) _finished = true;
            }
        }

        private void Draw(float t, ColourBuffer frame)
        {
            var game = _game!;
            // How far through the move it is
            var p = Clamp01((t - _moveStart) / MoveSeconds);
            var apple = colours["Apple"];
            for (var s = 0; s < game.Snakes.Count; s++)
            {
                var body = colours[SnakeColours[s]];
                DrawSnake(game.Snakes[s], new BodyShape(Rgb.Lerp(body, Rgb.White, 0.6f), body, apple, _pulses[s]), p, t, frame);
            }

            // The apples: new ones fade in over the move, and ones that have gone (eaten, or moved) fade out
            foreach (var gone in game.GoneApples) frame.Add(gone, apple, 1 - p);
            foreach (var led in game.Apples) frame.Add(led, apple, _starting || game.NewApples.Contains(led) ? p : 1);
        }

        private sealed record BodyShape(Rgb Head, Rgb Body, Rgb Apple, List<float> Pulses)
        {
            public float End, FadeLength, TailFade;
        }

        private void DrawSnake(SnakeGame.Snake snake, BodyShape shape, float p, float t, ColourBuffer frame)
        {
            var leds = snake.Body;
            // Its head glides from the LED it's leaving (1 LED behind it) to the next (0) over the move (or fades in, if it's
            // just started); a snake that didn't move (it's out) is still, and one that's out keeps its shape as it's erased
            var glide = snake.Moved || snake.Arrived || _starting ? p : 1;
            var grows = snake.Moved && snake.TailLeft < 0;
            // Where the end of its tail is, in LEDs behind the head (it moves back by one over a move in which it grows)
            shape.End = leds.Count + snake.Erased - (grows ? 1 - glide : 0);
            shape.FadeLength = MathF.Max(shape.End - 1, ShortestFade);
            shape.TailFade = Math.Clamp(shape.End / 2, 1, TailFadeLeds);
            shape.Pulses.RemoveAll(start => PulseAt(start, t) > shape.End + 3 * PulseWidth);

            for (var i = 0; i < leds.Count; i++)
            {
                frame.Set(leds[i], ColourAt(i - 1 + glide + snake.Erased, shape, t));
            }
            if (snake.TailLeft >= 0) frame.Set(snake.TailLeft, ColourAt(leds.Count - 1 + glide, shape, t));
            if (snake.ErasedLed >= 0) frame.Set(snake.ErasedLed, ColourAt(snake.Erased - 1, shape, t) * (1 - p));
        }

        /// <summary>A snake's colour <paramref name="u"/> LEDs behind its head (from -1 to 0, where its head's arriving).</summary>
        private static Rgb ColourAt(float u, BodyShape shape, float t)
        {
            if (u < 0) return shape.Head * Clamp01(1 + u);
            // Fading from the head to the tail, and away over the last few LEDs
            var tailEnd = Clamp01((shape.End - u) / shape.TailFade);
            var level = (1 - (1 - TailLevel) * Clamp01((u - 1) / shape.FadeLength)) * tailEnd;
            var colour = shape.Body * level;
            if (u < 1) colour = Rgb.Lerp(shape.Head, colour, u);
            // Apples it's eaten, running down its body (and fading away with the end of the tail)
            var pulse = 0f;
            foreach (var start in shape.Pulses)
            {
                var x = (u - PulseAt(start, t)) / PulseWidth;
                pulse = MathF.Max(pulse, MathF.Exp(-x * x));
            }
            pulse *= tailEnd;
            return pulse > 0.001f ? Rgb.Lerp(colour, shape.Apple, pulse) : colour;
        }

        /// <summary>
        /// How many LEDs behind the head the middle of an apple a snake's eaten is (it comes in from just in front of the
        /// head, so it doesn't appear all at once).
        /// </summary>
        private static float PulseAt(float start, float t) => (t - start) * PulseLedsPerSecond - 2 * PulseWidth;
    }
}
