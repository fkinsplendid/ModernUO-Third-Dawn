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
}
