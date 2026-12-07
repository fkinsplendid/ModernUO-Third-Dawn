using System;
using System.Collections.Generic;

namespace Server.Engines.Bands;

/// <summary>
/// The tiles of one dungeon level a band can walk to from its marker, found a few hundred at a time
/// and kept as a tree rooted at the marker. The pathfinder only plans short walks, so a band crossing
/// its level follows the tree from tile to tile: up from where it stands to the branch it shares
/// with its goal, then down to the goal.
/// </summary>
public sealed class BandLevelMap
{
    /// <summary>Whether a step from a tile in a direction can be taken, and the height it ends at.</summary>
    public delegate bool StepCheck(Point3D from, Direction d, out int newZ);

    private const sbyte Unseen = -1;
    private const sbyte Root = 8;

    // A map smaller than this found its marker boxed in, or standing off the floor.
    public const int MinUsefulTiles = 50;

    private readonly Point3D _origin;
    private readonly int _range;
    private readonly int _height;
    private readonly int _size;

    // Per tile of the box around the marker: the way back towards the marker, the floor height, and
    // the steps from the marker.
    private readonly sbyte[] _back;
    private readonly short[] _z;
    private readonly int[] _depth;
    private readonly Queue<int> _frontier = new();

    public BandLevelMap(Point3D origin, int range, int height)
    {
        _origin = origin;
        _range = Math.Max(1, range);
        _height = height;
        _size = _range * 2 + 1;

        _back = new sbyte[_size * _size];
        _z = new short[_size * _size];
        _depth = new int[_size * _size];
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

                int x = from.X, y = from.Y;
                Movement.Movement.Offset((Direction)d, ref x, ref y);

                if (!InBox(x, y) || Math.Abs(newZ - _origin.Z) > _height)
                {
                    continue;
                }

                var next = IndexOf(x, y);

                if (_back[next] != Unseen)
                {
                    continue;
                }

                _back[next] = (sbyte)((d + 4) & 0x7);
                _z[next] = (short)newZ;
                _depth[next] = _depth[index] + 1;
                _frontier.Enqueue(next);
                Tiles++;
            }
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
    /// Every tile of a walk from <paramref name="from"/> to <paramref name="to"/>, both found tiles,
    /// along the tree: up to the branch they share, then down. False if either isn't on the map.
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

        var tail = new List<Point3D>();

        while (a != b)
        {
            if (_depth[a] >= _depth[b])
            {
                route.Add(PointOf(a));
                a = Parent(a);
            }
            else
            {
                tail.Add(PointOf(b));
                b = Parent(b);
            }
        }

        route.Add(PointOf(a));

        for (var i = tail.Count - 1; i >= 0; i--)
        {
            route.Add(tail[i]);
        }

        return true;
    }

    private int Parent(int index)
    {
        var p = PointOf(index);
        int x = p.X, y = p.Y;
        Movement.Movement.Offset((Direction)_back[index], ref x, ref y);
        return IndexOf(x, y);
    }

    private bool InBox(int x, int y) => Math.Abs(x - _origin.X) <= _range && Math.Abs(y - _origin.Y) <= _range;

    private int IndexOf(int x, int y) => (y - _origin.Y + _range) * _size + (x - _origin.X + _range);

    private Point3D PointOf(int index) =>
        new(index % _size - _range + _origin.X, index / _size - _range + _origin.Y, _z[index]);
}
