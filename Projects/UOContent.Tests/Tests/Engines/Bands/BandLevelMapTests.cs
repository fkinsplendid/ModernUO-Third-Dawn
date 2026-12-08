using System;
using System.Collections.Generic;
using Server;
using Server.Engines.Bands;
using Xunit;

namespace UOContent.Tests;

public class BandLevelMapTests
{
    // A level drawn by hand: '#' is wall, anything else floor. The floor tile at the bottom right is
    // walled in, out of reach. Row 0 is the top. Steps are the
    // eight directions; a diagonal needs both of its sides open, as in the game.
    private static readonly string[] Maze =
    [
        "###############",
        "#.....#.......#",
        "#.###.#.#####.#",
        "#.#...#.#...#.#",
        "#.#.###.#.#.#.#",
        "#.#.....#.#...#",
        "#.#######.#####",
        "#.............#",
        "###########.###",
        "#####.......#.#",
        "###############"
    ];

    private static readonly Point3D Origin = new(1000, 1000, 10);

    private static Point3D At(int col, int row) => new(Origin.X + col, Origin.Y + row, Origin.Z);

    private static bool IsFloor(int x, int y)
    {
        int col = x - Origin.X, row = y - Origin.Y;
        return row >= 0 && row < Maze.Length && col >= 0 && col < Maze[row].Length && Maze[row][col] != '#';
    }

    private static bool CanStep(Point3D from, Direction d, out int newZ)
    {
        newZ = from.Z;
        int x = from.X, y = from.Y;
        Server.Movement.Movement.Offset(d, ref x, ref y);

        if (!IsFloor(x, y))
        {
            return false;
        }

        // No cutting corners.
        return ((int)d & 1) == 0 || IsFloor(x, from.Y) && IsFloor(from.X, y);
    }

    private static BandLevelMap Mapped(Point3D origin)
    {
        var map = new BandLevelMap(origin, 20, 25);

        // A small budget, as in the game: the work is spread over many calls.
        for (var calls = 0; !map.Explore(CanStep, 7); calls++)
        {
            Assert.True(calls < 1000);
        }

        return map;
    }

    private static int CountFloor(int fromRow)
    {
        var count = 0;

        for (var row = fromRow; row < Maze.Length; row++)
        {
            foreach (var c in Maze[row])
            {
                if (c != '#')
                {
                    count++;
                }
            }
        }

        return count;
    }

    [Fact]
    public void Explore_FindsEveryFloorTileJoinedToTheMarker()
    {
        var map = Mapped(At(1, 1));

        // All the floor but the walled-in tile.
        Assert.True(map.Complete);
        Assert.Equal(CountFloor(0) - 1, map.Tiles);
    }

    [Fact]
    public void TryRoute_WalksTheMazeOneLegalStepAtATime()
    {
        var map = Mapped(At(1, 1));
        var route = new List<Point3D>();

        // From the far end of the top-right passage to the bottom room: a long way round.
        Assert.True(map.TryRoute(At(13, 5), At(6, 9), route));

        Assert.Equal(At(13, 5), route[0]);
        Assert.Equal(At(6, 9), route[^1]);

        for (var i = 1; i < route.Count; i++)
        {
            var a = route[i - 1];
            var b = route[i];
            Assert.True(Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)) == 1, $"{a} to {b} is not one step");
            Assert.True(IsFloor(b.X, b.Y), $"{b} is a wall");
        }

        // The only way there, round through the middle: 20 tiles, against 7 as the crow flies.
        Assert.Equal(20, route.Count);
    }

    [Fact]
    public void Tiles_ShutAwayFromTheMarker_AreNotOnTheMap()
    {
        var map = Mapped(At(1, 1));

        // The walled-in tile, a wall tile, and a tile outside the maze altogether.
        Assert.False(map.TryRoute(At(1, 1), At(13, 9), new List<Point3D>()));
        Assert.False(map.TryRoute(At(1, 1), At(0, 0), new List<Point3D>()));
        Assert.False(map.TryFindTile(At(-5, -5), 3, out _));
    }

    [Fact]
    public void TryFindTile_FindsTheNearestFloorBesideAPoint()
    {
        var map = Mapped(At(1, 1));

        // A spawner set in the wall beside the corridor.
        Assert.True(map.TryFindTile(At(0, 3), 3, out var tile));
        Assert.Equal(Origin.X + 1, tile.X);
        Assert.InRange(tile.Y, Origin.Y + 2, Origin.Y + 4);

        // Too far above the floor: another level.
        Assert.False(map.TryFindTile(new Point3D(Origin.X + 1, Origin.Y + 3, Origin.Z + 40), 3, out _));
    }

    [Fact]
    public void AMarkerInTheWall_FindsTooLittleToUse()
    {
        var map = Mapped(At(0, 0));

        Assert.True(map.Complete);
        Assert.False(map.IsUseful);
    }

    // A ring round a block of rock, with the marker at its top left. Mapped outwards from the
    // marker, the two ways round meet at the far corner, so along the map's tree two tiles side by
    // side there are a whole lap apart.
    private static readonly string[] Ring =
    [
        "#############",
        "#...........#",
        "#.#########.#",
        "#.#########.#",
        "#.#########.#",
        "#...........#",
        "#############"
    ];

    private static bool IsRingFloor(int x, int y)
    {
        int col = x - Origin.X, row = y - Origin.Y;
        return row >= 0 && row < Ring.Length && col >= 0 && col < Ring[row].Length && Ring[row][col] != '#';
    }

    private static bool CanStepRing(Point3D from, Direction d, out int newZ)
    {
        newZ = from.Z;
        int x = from.X, y = from.Y;
        Server.Movement.Movement.Offset(d, ref x, ref y);

        return IsRingFloor(x, y) && (((int)d & 1) == 0 || IsRingFloor(x, from.Y) && IsRingFloor(from.X, y));
    }

    [Fact]
    public void TryRoute_TakesTheShortWayRoundALoop()
    {
        var map = new BandLevelMap(At(1, 1), 20, 25);

        while (!map.Explore(CanStepRing, 7))
        {
        }

        var route = new List<Point3D>();

        // Round the bottom right corner, where the two ways round from the marker meet: three tiles
        // (the rock's corner blocks the diagonal), where the map's tree goes nearly a lap.
        Assert.True(map.TryRoute(At(10, 5), At(11, 4), route));
        Assert.Equal(3, route.Count);
    }

    /// <summary>
    /// Sweeps <paramref name="map"/> as a captain would: on to each goal along its route, seeing
    /// what's in sight of every step. Every tile stood on is noted in <paramref name="walked"/>.
    /// </summary>
    private static int Sweep(BandLevelMap map, Point3D start, HashSet<Point3D> walked, int sight)
    {
        var at = start;
        var legs = 0;
        var route = new List<Point3D>();
        map.MarkSwept(at, sight);

        while (map.SweptPatches < map.Patches)
        {
            Assert.True(map.TryNextSweepGoal(at, _ => false, sight, out var goal));
            Assert.True(map.TryRoute(at, goal, route));

            foreach (var step in route)
            {
                walked.Add(step);
                map.MarkSwept(step, sight);
            }

            at = goal;
            Assert.True(++legs < 100, "the sweep never ends");
        }

        return legs;
    }

    [Fact]
    public void Sweep_LooksIntoEveryDeadEnd()
    {
        var map = Mapped(At(1, 1));
        var walked = new HashSet<Point3D>();

        Assert.True(map.Patches > 1);
        Sweep(map, At(1, 1), walked, 2);

        // Every dead end of the maze, a floor tile with only one way out, was in sight.
        for (var row = 0; row < Maze.Length; row++)
        {
            for (var col = 0; col < Maze[row].Length; col++)
            {
                if (!IsFloor(At(col, row).X, At(col, row).Y) || (col, row) == (13, 9))
                {
                    continue;
                }

                var ways = 0;
                ways += IsFloor(At(col + 1, row).X, At(col + 1, row).Y) ? 1 : 0;
                ways += IsFloor(At(col - 1, row).X, At(col - 1, row).Y) ? 1 : 0;
                ways += IsFloor(At(col, row + 1).X, At(col, row + 1).Y) ? 1 : 0;
                ways += IsFloor(At(col, row - 1).X, At(col, row - 1).Y) ? 1 : 0;

                if (ways == 1)
                {
                    var end = At(col, row);
                    Assert.Contains(walked, w => Math.Max(Math.Abs(w.X - end.X), Math.Abs(w.Y - end.Y)) <= 2);
                }
            }
        }
    }

    [Fact]
    public void Sweep_StartsAgainOnceAllIsSwept()
    {
        var map = Mapped(At(1, 1));
        Sweep(map, At(1, 1), new HashSet<Point3D>(), 2);

        Assert.Equal(map.Patches, map.SweptPatches);
        Assert.True(map.TryNextSweepGoal(At(6, 9), _ => false, 2, out _));
        Assert.True(map.SweptPatches < map.Patches);
    }

    [Fact]
    public void Sweep_HeadsForAStopAsItsPatchesGoal()
    {
        var map = Mapped(At(1, 1));

        // A spawner in the bottom room: its patch's goal, in place of the patch's farthest corner.
        var stop = At(6, 9);
        map.SetStops([stop]);

        var found = false;

        for (var i = 0; i < map.Patches && !found; i++)
        {
            Assert.True(map.TryNextSweepGoal(At(1, 1), _ => false, 2, out var goal));
            found = goal == stop;
            map.MarkGoalSwept(goal);
        }

        Assert.True(found);
    }

    // A floor 60 tiles long, flat for its first 30, then a stair climbing 6 a step.
    private static int StairZ(int col) => col < 30 ? 0 : (col - 29) * 6;

    private static bool CanStepStair(Point3D from, Direction d, out int newZ)
    {
        int x = from.X, y = from.Y;
        Server.Movement.Movement.Offset(d, ref x, ref y);
        int col = x - Origin.X, row = y - Origin.Y;
        newZ = StairZ(col);

        // One row wide: only east and west.
        return row == 0 && col is >= 0 and < 60 && (d == Direction.East || d == Direction.West);
    }

    [Fact]
    public void GetStairs_FindsTheStepWhereTheLevelClimbsAway()
    {
        var origin = new Point3D(Origin.X, Origin.Y, 0);
        var map = new BandLevelMap(origin, 40, 25);

        while (!map.Explore(CanStepStair, 7))
        {
        }

        var stairs = new List<(Point3D From, Direction Direction)>();
        map.GetStairs(stairs);

        // The last stair tile the level holds is 24 up; the next, 30 up, is off it.
        var stair = Assert.Single(stairs);
        Assert.Equal(new Point3D(Origin.X + 33, Origin.Y, 24), stair.From);
        Assert.Equal(Direction.East, stair.Direction);
    }

    [Fact]
    public void Sweep_SkipsGoalsToAvoid()
    {
        var map = Mapped(At(1, 1));

        Assert.True(map.TryNextSweepGoal(At(1, 1), _ => false, 2, out var first));
        Assert.True(map.TryNextSweepGoal(At(1, 1), p => p == first, 2, out var other));
        Assert.NotEqual(first, other);
    }
}
