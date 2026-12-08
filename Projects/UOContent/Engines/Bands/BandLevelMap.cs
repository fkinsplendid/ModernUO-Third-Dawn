using System;
using System.Collections.Generic;

namespace Server.Engines.Bands;

/// <summary>
/// The tiles of one dungeon level a band can walk to from its marker, found a few hundred at a time,
/// with every step between them that can be taken. The pathfinder only plans short walks, so a band
/// crossing its level follows the shortest way across the map, tile by tile.
/// <para>
/// The level is also cut into patches, for the band's sweep: each patch has a goal, its spawner if
/// it has one, else its farthest corner from the marker, so dead ends and nooks get visited too. The
/// band goes to the nearest patch it hasn't swept yet, and once every patch is swept, starts again.
/// </para>
/// </summary>
public sealed class BandLevelMap
{
    /// <summary>Whether a step from a tile in a direction can be taken, and the height it ends at.</summary>
    public delegate bool StepCheck(Point3D from, Direction d, out int newZ);

    private const sbyte Unseen = -1;
    private const sbyte Root = 8;

    // A map smaller than this found its marker boxed in, or standing off the floor.
    public const int MinUsefulTiles = 50;

    /// <summary>The side of a sweep patch, in tiles.</summary>
    public const int PatchSize = 10;

    // A step onto a found tile counts only if it lands at about the height that tile was found at:
    // otherwise it leads onto another floor, above or below, that this map doesn't hold.
    private const int SameFloor = 4;

    // Sweep goals within this many steps of the nearest are as good as the nearest: one is picked
    // at random, so no two sweeps go quite the same way.
    private const int NearEnough = 3;

    private static readonly int[] _dx = new int[8];
    private static readonly int[] _dy = new int[8];

    static BandLevelMap()
    {
        for (var d = 0; d < 8; d++)
        {
            int x = 0, y = 0;
            Movement.Movement.Offset((Direction)d, ref x, ref y);
            _dx[d] = x;
            _dy[d] = y;
        }
    }

    private readonly Point3D _origin;
    private readonly int _range;
    private readonly int _height;
    private readonly int _size;

    // Per tile of the box around the marker: the way back towards the marker, the floor height, the
    // steps from the marker, and the directions a step can be taken in from it.
    private readonly sbyte[] _back;
    private readonly short[] _z;
    private readonly int[] _depth;
    private readonly byte[] _steps;
    private readonly Queue<int> _frontier = new();

    // Steps off the level by height, a stair up or down past what the map holds: the tile and direction.
    private readonly List<(int Index, int Direction)> _edges = [];

    // Scratch for searching the map, made on the first search. A tile is reached in this search
    // when its stamp is the current one.
    private int[] _reachedStamp;
    private int[] _distance;
    private sbyte[] _cameBy;
    private Queue<int> _open;
    private int _stamp;

    // Per patch: its deepest tile, its goal (tile indexes, -1 for an empty patch), and the sweep it
    // was last swept in.
    private int _patchesAcross;
    private int[] _patchDeepest;
    private int[] _patchGoal;
    private int[] _patchSwept;
    private int _sweep = 1;

    public BandLevelMap(Point3D origin, int range, int height)
    {
        _origin = origin;
        _range = Math.Max(1, range);
        _height = height;
        _size = _range * 2 + 1;

        _back = new sbyte[_size * _size];
        _z = new short[_size * _size];
        _depth = new int[_size * _size];
        _steps = new byte[_size * _size];
        Array.Fill(_back, Unseen);

        var start = IndexOf(origin.X, origin.Y);
        _back[start] = Root;
        _z[start] = (short)origin.Z;
        _frontier.Enqueue(start);
        Tiles = 1;
    }

    public bool Complete => _frontier.Count == 0;

    public int Tiles { get; private set; }

    public bool IsUseful => Complete && Tiles >= MinUsefulTiles;

    /// <summary>How many patches have a goal: every patch with floor in it.</summary>
    public int Patches { get; private set; }

    /// <summary>Explores up to <paramref name="budget"/> tiles' worth of steps. True once the level is all found.</summary>
    public bool Explore(StepCheck canStep, int budget)
    {
        while (budget-- > 0 && _frontier.Count > 0)
        {
            var index = _frontier.Dequeue();
            var from = PointOf(index);

            for (var d = 0; d < 8; d++)
            {
                if (!canStep(from, (Direction)d, out var newZ))
                {
                    continue;
                }

                int x = from.X + _dx[d], y = from.Y + _dy[d];

                if (!InBox(x, y))
                {
                    continue;
                }

                if (Math.Abs(newZ - _origin.Z) > _height)
                {
                    _edges.Add((index, d));
                    continue;
                }

                var next = IndexOf(x, y);

                if (_back[next] != Unseen)
                {
                    if (Math.Abs(newZ - _z[next]) <= SameFloor)
                    {
                        _steps[index] |= (byte)(1 << d);
                    }

                    continue;
                }

                _steps[index] |= (byte)(1 << d);
                _back[next] = (sbyte)((d + 4) & 0x7);
                _z[next] = (short)newZ;
                _depth[next] = _depth[index] + 1;
                _frontier.Enqueue(next);
                Tiles++;
            }
        }

        if (Complete && _patchGoal == null)
        {
            CutPatches();
        }

        return Complete;
    }

    /// <summary>The found tile nearest <paramref name="p"/>, within <paramref name="reach"/> and at about its height.</summary>
    public bool TryFindTile(Point3D p, int reach, out Point3D tile)
    {
        var best = -1;
        var bestDistance = int.MaxValue;

        for (var dy = -reach; dy <= reach; dy++)
        {
            for (var dx = -reach; dx <= reach; dx++)
            {
                int x = p.X + dx, y = p.Y + dy;

                if (!InBox(x, y))
                {
                    continue;
                }

                var index = IndexOf(x, y);
                var distance = Math.Max(Math.Abs(dx), Math.Abs(dy));

                if (_back[index] != Unseen && Math.Abs(_z[index] - p.Z) <= 16 && distance < bestDistance)
                {
                    best = index;
                    bestDistance = distance;
                }
            }
        }

        tile = best >= 0 ? PointOf(best) : Point3D.Zero;
        return best >= 0;
    }

    /// <summary>
    /// Every tile of the shortest walk from <paramref name="from"/> to <paramref name="to"/>, both
    /// found tiles. False if either isn't on the map.
    /// </summary>
    public bool TryRoute(Point3D from, Point3D to, List<Point3D> route)
    {
        route.Clear();

        if (!InBox(from.X, from.Y) || !InBox(to.X, to.Y))
        {
            return false;
        }

        var a = IndexOf(from.X, from.Y);
        var b = IndexOf(to.X, to.Y);

        if (_back[a] == Unseen || _back[b] == Unseen)
        {
            return false;
        }

        Search(a, b);

        // Every step taken on the way out is known, so there's always a way: a drop that can't be
        // climbed back up might still hide it, and then the way back to the marker and out again does.
        if (_reachedStamp[b] != _stamp)
        {
            TreeRoute(a, b, route);
            return true;
        }

        for (var i = b; ; i = Neighbour(i, (_cameBy[i] + 4) & 0x7))
        {
            route.Add(PointOf(i));

            if (i == a)
            {
                break;
            }
        }

        route.Reverse();
        return true;
    }

    /// <summary>
    /// The stairs off the level: for each patch the map leaves by, one tile at the stair's foot (or
    /// head) and the direction of the step off.
    /// </summary>
    public void GetStairs(List<(Point3D From, Direction Direction)> stairs)
    {
        stairs.Clear();

        if (_patchGoal == null)
        {
            return;
        }

        var seen = new HashSet<int>();

        foreach (var (index, d) in _edges)
        {
            var p = PointOf(index);

            if (seen.Add(PatchOf(p.X, p.Y)))
            {
                stairs.Add((p, (Direction)d));
            }
        }
    }

    // ---------- The sweep ----------

    /// <summary>
    /// Makes the patrol stops the goals of their patches. Stops must be found tiles; the other
    /// patches keep their farthest corner.
    /// </summary>
    public void SetStops(List<Point3D> stops)
    {
        if (_patchGoal == null)
        {
            return;
        }

        Array.Copy(_patchDeepest, _patchGoal, _patchGoal.Length);

        foreach (var stop in stops)
        {
            if (InBox(stop.X, stop.Y) && _back[IndexOf(stop.X, stop.Y)] != Unseen)
            {
                _patchGoal[PatchOf(stop.X, stop.Y)] = IndexOf(stop.X, stop.Y);
            }
        }
    }

    /// <summary>Patches whose goal is within <paramref name="sight"/> of <paramref name="p"/>, on its floor, are swept.</summary>
    public void MarkSwept(Point3D p, int sight)
    {
        if (_patchGoal == null)
        {
            return;
        }

        int col0 = Math.Max(0, p.X - sight - _origin.X + _range) / PatchSize;
        int col1 = Math.Min(_size - 1, p.X + sight - _origin.X + _range) / PatchSize;
        int row0 = Math.Max(0, p.Y - sight - _origin.Y + _range) / PatchSize;
        int row1 = Math.Min(_size - 1, p.Y + sight - _origin.Y + _range) / PatchSize;

        for (var row = row0; row <= row1; row++)
        {
            for (var col = col0; col <= col1; col++)
            {
                var patch = row * _patchesAcross + col;
                var goal = _patchGoal[patch];

                if (goal < 0 || _patchSwept[patch] == _sweep)
                {
                    continue;
                }

                var g = PointOf(goal);

                if (Math.Max(Math.Abs(g.X - p.X), Math.Abs(g.Y - p.Y)) <= sight && Math.Abs(g.Z - p.Z) <= 16)
                {
                    _patchSwept[patch] = _sweep;
                }
            }
        }
    }

    /// <summary>The patch whose goal is <paramref name="goal"/> counts as swept: the band gave up on it.</summary>
    public void MarkGoalSwept(Point3D goal)
    {
        if (_patchGoal != null && InBox(goal.X, goal.Y))
        {
            _patchSwept[PatchOf(goal.X, goal.Y)] = _sweep;
        }
    }

    /// <summary>How many patches with a goal are swept in this sweep.</summary>
    public int SweptPatches
    {
        get
        {
            var count = 0;

            if (_patchGoal != null)
            {
                for (var i = 0; i < _patchGoal.Length; i++)
                {
                    if (_patchGoal[i] >= 0 && _patchSwept[i] == _sweep)
                    {
                        count++;
                    }
                }
            }

            return count;
        }
    }

    /// <summary>
    /// The goal of the nearest patch not yet swept, by the walk from <paramref name="from"/>, leaving
    /// out any <paramref name="avoid"/> rules out. With every patch swept, a new sweep starts from
    /// here. False before the level is mapped, or with nowhere left to go.
    /// </summary>
    public bool TryNextSweepGoal(Point3D from, Predicate<Point3D> avoid, int sight, out Point3D goal)
    {
        goal = Point3D.Zero;

        if (_patchGoal == null || !TryFindTile(from, 3, out var start))
        {
            return false;
        }

        Search(IndexOf(start.X, start.Y), -1);

        for (var pass = 0; pass < 2; pass++)
        {
            var nearest = int.MaxValue;

            for (var patch = 0; patch < _patchGoal.Length; patch++)
            {
                var g = _patchGoal[patch];

                if (IsSweepCandidate(patch, g, avoid) && _distance[g] < nearest)
                {
                    nearest = _distance[g];
                }
            }

            if (nearest != int.MaxValue)
            {
                var count = 0;

                // One of those near enough to the nearest, picked at random.
                for (var patch = 0; patch < _patchGoal.Length; patch++)
                {
                    var g = _patchGoal[patch];

                    if (IsSweepCandidate(patch, g, avoid) && _distance[g] <= nearest + NearEnough &&
                        Utility.Random(++count) == 0)
                    {
                        goal = PointOf(g);
                    }
                }

                return true;
            }

            // All swept: a new sweep, starting from here.
            _sweep++;
            MarkSwept(start, sight);
        }

        return false;
    }

    private bool IsSweepCandidate(int patch, int goal, Predicate<Point3D> avoid) =>
        goal >= 0 && _patchSwept[patch] != _sweep && _reachedStamp[goal] == _stamp && !avoid(PointOf(goal));

    private void CutPatches()
    {
        _patchesAcross = (_size + PatchSize - 1) / PatchSize;
        var count = _patchesAcross * _patchesAcross;

        _patchDeepest = new int[count];
        _patchGoal = new int[count];
        _patchSwept = new int[count];
        Array.Fill(_patchDeepest, -1);

        for (var index = 0; index < _back.Length; index++)
        {
            if (_back[index] == Unseen)
            {
                continue;
            }

            var patch = index / _size / PatchSize * _patchesAcross + index % _size / PatchSize;
            var deepest = _patchDeepest[patch];

            if (deepest < 0)
            {
                Patches++;
            }

            if (deepest < 0 || _depth[index] > _depth[deepest])
            {
                _patchDeepest[patch] = index;
            }
        }

        Array.Copy(_patchDeepest, _patchGoal, count);
    }

    // ---------- Searching ----------

    /// <summary>
    /// Walks the map outwards from <paramref name="start"/>, step by step, until <paramref name="goal"/>
    /// is reached, or everywhere is with a goal of -1.
    /// </summary>
    private void Search(int start, int goal)
    {
        if (_reachedStamp == null)
        {
            _reachedStamp = new int[_back.Length];
            _distance = new int[_back.Length];
            _cameBy = new sbyte[_back.Length];
            _open = new Queue<int>();
        }

        _stamp++;
        _open.Clear();
        _reachedStamp[start] = _stamp;
        _distance[start] = 0;
        _cameBy[start] = Root;
        _open.Enqueue(start);

        while (_open.Count > 0)
        {
            var index = _open.Dequeue();

            if (index == goal)
            {
                return;
            }

            var steps = _steps[index];

            for (var d = 0; d < 8; d++)
            {
                if ((steps & (1 << d)) == 0)
                {
                    continue;
                }

                var next = Neighbour(index, d);

                if (_reachedStamp[next] == _stamp)
                {
                    continue;
                }

                _reachedStamp[next] = _stamp;
                _distance[next] = _distance[index] + 1;
                _cameBy[next] = (sbyte)d;
                _open.Enqueue(next);
            }
        }
    }

    /// <summary>The walk along the tree: up to the branch the two tiles share, then down.</summary>
    private void TreeRoute(int a, int b, List<Point3D> route)
    {
        var tail = new List<Point3D>();

        while (a != b)
        {
            if (_depth[a] >= _depth[b])
            {
                route.Add(PointOf(a));
                a = Neighbour(a, _back[a]);
            }
            else
            {
                tail.Add(PointOf(b));
                b = Neighbour(b, _back[b]);
            }
        }

        route.Add(PointOf(a));

        for (var i = tail.Count - 1; i >= 0; i--)
        {
            route.Add(tail[i]);
        }
    }

    private int Neighbour(int index, int d) => index + _dy[d] * _size + _dx[d];

    private int PatchOf(int x, int y) =>
        (y - _origin.Y + _range) / PatchSize * _patchesAcross + (x - _origin.X + _range) / PatchSize;

    private bool InBox(int x, int y) => Math.Abs(x - _origin.X) <= _range && Math.Abs(y - _origin.Y) <= _range;

    private int IndexOf(int x, int y) => (y - _origin.Y + _range) * _size + (x - _origin.X + _range);

    private Point3D PointOf(int index) =>
        new(index % _size - _range + _origin.X, index / _size - _range + _origin.Y, _z[index]);
}
