using System;
using Server;
using Server.Engines.Bands;
using Server.Engines.Companions;
using Server.Mobiles;
using Server.Spells;
using Xunit;
using static Server.Misc.NotorietyHandlers;

namespace UOContent.Tests;

/// <summary>Bands live in Trammel, where players, their pets and their summons may not fight a band, nor it them.</summary>
[Collection("Sequential UOContent Tests")]
public class BandTrammelTests : IDisposable
{
    private readonly Expansion _expansion;

    // Trammel, away from the coordinates the other band and companion tests use.
    private static readonly Point3D Origin = new(5300, 3900, 0);

    public BandTrammelTests()
    {
        _expansion = Core.Expansion;
        Core.Expansion = Expansion.UOTD;

        CompanionSettings.Configure();
        BandSystem.Configure();
        Server.Spells.Initializer.Configure();

        NPCSpeeds.RegisterSpeed(
            new NPCSpeeds.SpeedClassEntry { Level = SpeedLevel.Medium, ActiveSpeed = 0.2, PassiveSpeed = 0.4, Types = [] }
        );
    }

    public void Dispose() => Core.Expansion = _expansion;

    private static T Place<T>(T m) where T : Mobile
    {
        m.MoveToWorld(Origin, Map.Trammel);
        return m;
    }

    [Fact]
    public void PlayersAndBands_NeverHarmEachOther_NorTheirSummons()
    {
        var band = new AdventurerBand { Level = 12 };
        band.MoveToWorld(Origin, Map.Trammel);

        var player = new PlayerMobile(World.NewMobile);
        player.DefaultMobileInit();
        player.Player = true;
        World.AddEntity(player);

        BladeSpirits playerSpirits = null, bandSpirits = null, lichSpirits = null;
        EnergyVortex playerVortex = null;
        Horse pet = null;
        Lich lich = null;

        try
        {
            band.Muster();
            var captain = band.Captain;
            var warrior = band.Members[CompanionRole.Warrior];
            var mage = band.Members[CompanionRole.Mage];

            Place(player);
            playerSpirits = Place(new BladeSpirits { Summoned = true, SummonMaster = player });
            playerVortex = Place(new EnergyVortex { Summoned = true, SummonMaster = player });
            pet = Place(new Horse { Controlled = true, ControlMaster = player });
            bandSpirits = Place(new BladeSpirits { Summoned = true, SummonMaster = mage });
            lich = Place(new Lich());
            lichSpirits = Place(new BladeSpirits { Summoned = true, SummonMaster = lich });

            // A player and anything of theirs leave the band alone, the captain included.
            Assert.False(Mobile_AllowHarmful(player, captain));
            Assert.False(Mobile_AllowHarmful(player, warrior));
            Assert.False(Mobile_AllowHarmful(playerSpirits, captain));
            Assert.False(Mobile_AllowHarmful(playerVortex, captain));
            Assert.False(Mobile_AllowHarmful(pet, captain));

            // The band's summons leave the player and theirs alone, and never turn on the band.
            Assert.False(Mobile_AllowHarmful(bandSpirits, player));
            Assert.False(Mobile_AllowHarmful(bandSpirits, pet));
            Assert.False(Mobile_AllowHarmful(bandSpirits, playerSpirits));
            Assert.False(SpellHelper.ValidIndirectTarget(mage, captain));
            Assert.False(captain.IsEnemy(playerSpirits));

            // A monster's summons are monsters: they and the band fight.
            Assert.True(Mobile_AllowHarmful(lichSpirits, captain));
            Assert.True(Mobile_AllowHarmful(captain, lichSpirits));
            Assert.True(captain.IsEnemy(lichSpirits));
            Assert.True(Mobile_AllowHarmful(bandSpirits, lich));
        }
        finally
        {
            playerSpirits?.Delete();
            playerVortex?.Delete();
            pet?.Delete();
            bandSpirits?.Delete();
            lichSpirits?.Delete();
            lich?.Delete();
            player.Delete();
            band.Delete();
        }
    }
}
