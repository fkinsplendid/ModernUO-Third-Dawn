using Server.Collections;
using Server.Logging;

namespace Server.Engines.Bands;

/// <summary>
/// [GenBands places a band marker on each dungeon level in the table, replacing any already near
/// the spot; [GenBands clear removes every band. A new band musters once no player is in sight.
/// </summary>
public static class BandGenerator
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(BandGenerator));

    // Markers already this near a spot are taken to be that spot's, and replaced.
    private const int ReplaceRange = 10;

    private record BandSpot(string Name, Point3D Location, int Level, int PatrolRange);

    // Trammel. Each marker stands on a spawner of its level; the patrol range reaches that level's
    // other spawners, and the marker's height keeps out the levels above and below.
    private static readonly BandSpot[] _spots =
    [
        new("Despise level 1", new Point3D(5435, 589, 47), 3, 70),
        new("Despise level 2", new Point3D(5441, 680, 20), 10, 70),
        new("Despise level 3, upper", new Point3D(5482, 791, 60), 18, 125),
        new("Despise level 3, lower", new Point3D(5504, 939, 20), 22, 115)
    ];

    public static void Configure()
    {
        CommandSystem.Register("GenBands", AccessLevel.Developer, GenBands_OnCommand);
    }

    [Usage("GenBands [clear]")]
    [Description("Places the adventuring bands' markers in the dungeons, or with 'clear' removes every band.")]
    private static void GenBands_OnCommand(CommandEventArgs e)
    {
        var from = e.Mobile;

        if (e.Length > 0 && e.GetString(0).InsensitiveEquals("clear"))
        {
            var removed = BandSystem.RemoveAll();
            from.SendMessage($"Removed {removed} band{(removed == 1 ? "" : "s")}.");
            logger.Information("{Name} removed {Count} adventuring bands", from.Name, removed);
            return;
        }

        foreach (var spot in _spots)
        {
            Place(spot);
        }

        from.SendMessage($"Placed {_spots.Length} band markers. Each band musters once no player is in sight of it.");
        logger.Information("{Name} placed {Count} adventuring band markers", from.Name, _spots.Length);
    }

    private static void Place(BandSpot spot)
    {
        var map = Map.Trammel;

        using var queue = PooledRefQueue<AdventurerBand>.Create();

        foreach (var old in map.GetItemsInRange<AdventurerBand>(spot.Location, ReplaceRange))
        {
            queue.Enqueue(old);
        }

        while (queue.Count > 0)
        {
            queue.Dequeue().Delete();
        }

        var band = new AdventurerBand
        {
            Level = spot.Level,
            PatrolRange = spot.PatrolRange
        };

        band.MoveToWorld(spot.Location, map);
    }
}
