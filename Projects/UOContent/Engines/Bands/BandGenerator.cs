using System;
using Server.Items;
using Server.Logging;

namespace Server.Engines.Bands;

/// <summary>
/// [GenBands removes every band, wherever it is, then places a band marker on each dungeon level in
/// the table; [GenBands clear only removes. A new band musters once no player is in sight.
/// </summary>
public static class BandGenerator
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(BandGenerator));

    private record BandSpot(
        string Name, Point3D Location, int Level, int PatrolRange,
        WeaponDamageLevel WeaponGrade = WeaponDamageLevel.Regular
    );

    // Trammel. Each marker stands on a spawner of its level; the patrol range reaches that level's
    // other spawners, and the marker's height keeps out the levels above and below.
    private static readonly BandSpot[] _spots =
    [
        new("Despise level 1", new Point3D(5435, 589, 47), 3, 70),
        new("Despise level 2", new Point3D(5441, 680, 20), 10, 70),
        new("Despise level 3, upper", new Point3D(5482, 791, 60), 12, 125),
        new("Despise level 3, lower", new Point3D(5504, 939, 20), 15, 115),

        // Covetous is one floor height throughout: its levels are cut off from each other by rock, and
        // the level map keeps each band to its own. The dragon's nook and a mummy pocket are too
        // small to patrol.
        new("Covetous, entrance level", new Point3D(5443, 1918, 0), 5, 65),
        new("Covetous, southern caves", new Point3D(5498, 1998, 0), 11, 115),
        new("Covetous, undead halls", new Point3D(5560, 1876, 0), 13, 60),

        // Shame's treasure nooks and kraken pools are left out.
        new("Shame level 1", new Point3D(5477, 67, 20), 8, 95),
        new("Shame level 2", new Point3D(5568, 36, 0), 10, 85),
        new("Shame level 3", new Point3D(5477, 183, 0), 16, 140),
        new("Shame level 4", new Point3D(5760, 99, 0), 18, 120),

        // Deceit's first level runs from a pit 50 below up to the main floor: its marker stands
        // halfway down the ramp, so the band's map takes in both.
        new("Deceit level 1", new Point3D(5170, 536, -25), 6, 90),
        new("Deceit level 2", new Point3D(5318, 578, 0), 9, 50),
        // Deceit 3 and 4: graded weapons, as in Destard (poison elemental packs below).
        new("Deceit level 3", new Point3D(5196, 695, 0), 14, 55, WeaponDamageLevel.Power),
        new("Deceit level 4", new Point3D(5320, 708, 0), 16, 55, WeaponDamageLevel.Power),

        // On this shard Wrong is a Juka stronghold: packs of Juka lords, mages and warriors, and golems.
        new("Wrong, west halls", new Point3D(5690, 534, 0), 16, 45),
        new("Wrong, east halls", new Point3D(5828, 530, 0), 17, 65),

        // Destard's main level runs down a long stair to a floor 40 below, split by height like
        // Despise's third. The shadow wyrms' nook and the ancient wyrm's lair are left to players.
        // Dragons outlast plain steel: these bands carry weapons of power.
        // The upper halls reach out to the entrance, the band's way out when it flees.
        new("Destard, upper halls", new Point3D(5250, 869, 0), 21, 140, WeaponDamageLevel.Power),
        new("Destard, lower halls", new Point3D(5247, 956, -40), 23, 70, WeaponDamageLevel.Power),

        new("Fire, west halls", new Point3D(5689, 1387, 1), 16, 100),
        new("Fire, east halls", new Point3D(5787, 1427, 17), 17, 110),

        // Hythloth's four levels lie side by side, joined by teleporters; within each, floors at 0, 22
        // and 44 stack up. The elder gazer's nook off the third is left to players. Balrons and
        // daemon packs on the lower two: weapons of power.
        new("Hythloth level 1", new Point3D(5970, 80, 0), 10, 70),
        new("Hythloth level 2", new Point3D(5954, 225, 22), 14, 85),
        new("Hythloth level 3", new Point3D(6086, 178, 0), 17, 65, WeaponDamageLevel.Power),
        new("Hythloth level 4", new Point3D(6081, 83, 21), 18, 55, WeaponDamageLevel.Power),

        // Ice is one great cave, with the ratmen's lair off it by teleporter. The ice fiends'
        // nook is left to players.
        new("Ice, the great cave", new Point3D(5785, 161, -6), 16, 115),
        new("Ice, the ratmen's lair", new Point3D(5831, 358, -1), 12, 40)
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
            PatrolRange = spot.PatrolRange,
            WeaponGrade = spot.WeaponGrade != WeaponDamageLevel.Regular ? spot.WeaponGrade : GradeFor(spot.Level)
        };

        band.MoveToWorld(StandingPlace(spot), Map.Trammel);
    }

    /// <summary>
    /// Every band carries magic weapons, better the deeper it goes: ruin for novices, power for the
    /// veterans. Each weapon rolls a grade either side of this.
    /// </summary>
    private static WeaponDamageLevel GradeFor(int level) =>
        level switch
        {
            <= 6  => WeaponDamageLevel.Ruin,
            <= 11 => WeaponDamageLevel.Might,
            <= 16 => WeaponDamageLevel.Force,
            _     => WeaponDamageLevel.Power
        };

    // How far a marker may be moved to find it somewhere to stand.
    private const int StandingSearch = 5;

    /// <summary>
    /// The spot's location if a band can stand there, else the nearest place within a few tiles that
    /// it can. A spawner can sit in a pond, and a band mustered in one never gets out.
    /// </summary>
    private static Point3D StandingPlace(BandSpot spot)
    {
        var map = Map.Trammel;
        var p = spot.Location;

        if (map.CanSpawnMobile(p))
        {
            return p;
        }

        for (var r = 1; r <= StandingSearch; r++)
        {
            for (var dy = -r; dy <= r; dy++)
            {
                for (var dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == r &&
                        map.CanSpawnMobile(p.X + dx, p.Y + dy, p.Z - 5, p.Z + 5, false, false, out var z))
                    {
                        var moved = new Point3D(p.X + dx, p.Y + dy, z);
                        logger.Warning("Band marker for {Spot} can't stand at {Location}: moved to {Moved}", spot.Name, p, moved);
                        return moved;
                    }
                }
            }
        }

        logger.Warning("Band marker for {Spot} can't stand at {Location}, nor anywhere near", spot.Name, p);
        return p;
    }
}
