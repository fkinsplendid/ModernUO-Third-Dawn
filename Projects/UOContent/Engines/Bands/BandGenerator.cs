using Server.Logging;

namespace Server.Engines.Bands;

/// <summary>
/// [GenBands removes every band, wherever it is, then places a band marker on each dungeon level in
/// the table; [GenBands clear only removes. A new band musters once no player is in sight.
/// </summary>
public static class BandGenerator
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(BandGenerator));

    private record BandSpot(string Name, Point3D Location, int Level, int PatrolRange);

    // Trammel. Each marker stands on a spawner of its level; the patrol range reaches that level's
    // other spawners, and the marker's height keeps out the levels above and below.
    private static readonly BandSpot[] _spots =
    [
        new("Despise level 1", new Point3D(5435, 589, 47), 3, 70),
        new("Despise level 2", new Point3D(5441, 680, 20), 10, 70),
        new("Despise level 3, upper", new Point3D(5482, 791, 60), 12, 125),
        new("Despise level 3, lower", new Point3D(5504, 939, 20), 15, 115)
    ];

    public static void Configure()
    {
        CommandSystem.Register("GenBands", AccessLevel.Developer, GenBands_OnCommand);
    }

    [Usage("GenBands [clear]")]
    [Description("Replaces every adventuring band with fresh markers in the dungeons, or with 'clear' only removes them.")]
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

        // Every band goes first, moved and hand-placed ones too, so a re-run never leaves extras.
        var replaced = BandSystem.RemoveAll();

        foreach (var spot in _spots)
        {
            Place(spot);
        }

        from.SendMessage(
            $"Removed {replaced} and placed {_spots.Length} band markers. Each band musters once no player is in sight of it."
        );
        logger.Information(
            "{Name} removed {Removed} adventuring bands and placed {Count} band markers",
            from.Name,
            replaced,
            _spots.Length
        );
    }

    private static void Place(BandSpot spot)
    {
        var band = new AdventurerBand
        {
            Level = spot.Level,
            PatrolRange = spot.PatrolRange
        };

        band.MoveToWorld(spot.Location, Map.Trammel);
    }
}
