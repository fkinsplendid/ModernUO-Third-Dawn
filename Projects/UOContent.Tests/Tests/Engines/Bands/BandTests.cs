using System;
using System.Collections.Generic;
using Server;
using Server.Engines.Bands;
using Server.Engines.Companions;
using Server.Engines.TownLife;
using Server.Items;
using Server.Mobiles;
using Server.Spells;
using Xunit;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public class BandTests : IDisposable
{
    private readonly Expansion _expansion;

    // Felucca, away from the coordinates the companion tests use.
    private static readonly Point3D Origin = new(5280, 3880, 0);

    public BandTests()
    {
        _expansion = Core.Expansion;
        Core.Expansion = Expansion.UOTD;

        CompanionSettings.Configure();
        BandSystem.Configure();
        BandNews.Configure();
        Server.Spells.Initializer.Configure();

        NPCSpeeds.RegisterSpeed(
            new NPCSpeeds.SpeedClassEntry { Level = SpeedLevel.Medium, ActiveSpeed = 0.2, PassiveSpeed = 0.4, Types = [] }
        );
    }

    public void Dispose() => Core.Expansion = _expansion;

    private static void Run(Action<AdventurerBand, BandCaptain> test)
    {
        var band = new AdventurerBand { Level = 12 };
        band.MoveToWorld(Origin, Map.Felucca);

        try
        {
            band.Muster();
            test(band, band.Captain);
        }
        finally
        {
            band.Delete();
        }
    }

    private static PlayerMobile CreatePlayer()
    {
        var player = new PlayerMobile(World.NewMobile);
        player.DefaultMobileInit();
        player.Player = true;
        World.AddEntity(player);
        player.MoveToWorld(Origin, Map.Felucca);
        return player;
    }

    private static T Place<T>(T creature) where T : Mobile
    {
        creature.MoveToWorld(Origin, Map.Felucca);
        return creature;
    }

    [Fact]
    public void Muster_RaisesACaptainWithAWarriorCutthroatAndMage()
    {
        Run((band, captain) =>
        {
            Assert.NotNull(captain);
            Assert.Same(band, captain.Band);

            var party = band.Members;
            Assert.NotNull(party);

            foreach (var role in new[] { CompanionRole.Warrior, CompanionRole.Bard, CompanionRole.Mage })
            {
                var member = party[role];

                Assert.NotNull(member);
                Assert.True(member.InBand);
                Assert.Same(captain, member.Employer);
                Assert.Equal(CompanionState.Active, member.State);
                Assert.Equal(BandSystem.Team, member.Team);
                Assert.Equal(12, member.Level);
            }

            // A cut-throat in the bard's place, with no instrument, so no songs.
            Assert.IsType<CompanionCutthroat>(party[CompanionRole.Bard]);
            Assert.Equal("the cut-throat", party[CompanionRole.Bard].Title);
            Assert.Null(party[CompanionRole.Bard].Backpack?.FindItemByType<BaseInstrument>());
        });
    }

    [Fact]
    public void MonstersAndBands_AreFoes()
    {
        Run((band, captain) =>
        {
            var zombie = Place(new Zombie());
            var warrior = band.Members[CompanionRole.Warrior];

            try
            {
                Assert.True(zombie.IsEnemy(captain));
                Assert.True(zombie.IsEnemy(warrior));
                Assert.True(captain.IsEnemy(zombie));
                Assert.False(captain.IsEnemy(warrior));
            }
            finally
            {
                zombie.Delete();
            }
        });
    }

    [Fact]
    public void Captain_NeverTurnsOnPlayersOrTheirPets()
    {
        Run((_, captain) =>
        {
            var player = CreatePlayer();
            var pet = Place(new Horse());

            try
            {
                player.Karma = -5000;
                pet.SetControlMaster(player);

                Assert.False(captain.IsEnemy(player));
                Assert.False(captain.IsEnemy(pet));
            }
            finally
            {
                pet.Delete();
                player.Delete();
            }
        });
    }

    [Fact]
    public void FallenMembers_AreRaisedOnceTheCaptainIsBackAtCamp()
    {
        Run((band, captain) =>
        {
            var members = new List<BaseCompanion>();

            foreach (var member in band.Members.Members)
            {
                if (member != null)
                {
                    members.Add(member);
                }
            }

            Assert.NotEmpty(members);

            foreach (var member in members)
            {
                member.Kill();
                Assert.True(member.IsDeadPet);
            }

            // The first tick notes the dead; at camp, with no fight on, the next raises them,
            // long before the usual wait is up.
            band.OnTick();
            band.OnTick();

            foreach (var member in members)
            {
                Assert.False(member.IsDeadPet);
            }
        });
    }

    [Fact]
    public void TheTownsHear_OfABandSettingOut_ItsGreatKills_AndItsLoss()
    {
        TownNews.Clear();

        try
        {
            Run((band, captain) =>
            {
                Assert.Contains(TownNews.Items, n => n.Kind == NewsKind.BandSetOut && n.WhoName == captain.Name);

                var ogreLord = Place(new OgreLord());
                var zombie = Place(new Zombie());

                try
                {
                    // A zombie is no news; an ogre lord is, but only once in a while for the same band.
                    BandNews.OnKill(captain, zombie);
                    BandNews.OnKill(captain, ogreLord);
                    BandNews.OnKill(captain, ogreLord);

                    Assert.Single(TownNews.Items, n => n.Kind == NewsKind.BandBigKill);
                    Assert.Contains(TownNews.Items, n => n.Kind == NewsKind.BandBigKill && n.What == ogreLord.Name);

                    // The captain falls: the band is lost, and the crier has words for it.
                    var name = captain.Name;
                    captain.Kill();

                    // The band hears of it before the captain is gone: a new band waits its turn.
                    Assert.Null(band.Captain);
                    Assert.True(band.NextMuster > Core.Now + BandSystem.RespawnDelay - TimeSpan.FromMinutes(1));

                    var lost = Assert.Single(TownNews.Items, n => n.Kind == NewsKind.BandLost);
                    Assert.Equal(name, lost.WhoName);
                    Assert.NotNull(TownCrierNews.Proclaim(lost, "Britain"));
                }
                finally
                {
                    ogreLord.Delete();
                    zombie.Delete();
                }
            });
        }
        finally
        {
            TownNews.Clear();
        }
    }

    [Fact]
    public void MonsterAPlayerIsFighting_IsLeftToThePlayer()
    {
        Run((_, captain) =>
        {
            var player = CreatePlayer();
            var zombie = Place(new Zombie());

            try
            {
                Assert.True(captain.IsEnemy(zombie));

                // Setting a combatant trips over the test host's bare player, so record the fight directly.
                zombie.Aggressed.Add(AggressorInfo.Create(zombie, player, false));

                Assert.True(BandRules.IsClaimedByPlayer(zombie));
                Assert.False(captain.IsEnemy(zombie));
            }
            finally
            {
                zombie.Delete();
                player.Delete();
            }
        });
    }

    [Fact]
    public void Blows_BendTowardsAnEvenFight()
    {
        Run((band, captain) =>
        {
            var zombie = Place(new Zombie());
            var warrior = band.Members[CompanionRole.Warrior];

            try
            {
                // No fight read yet: an even match, blows land in full.
                Assert.Equal(20, Taken(warrior, zombie));
                Assert.Equal(20, Dealt(captain, zombie));

                // The test host's clock can stand at zero, which reads as "never"; a read needs a time.
                var now = Math.Max(1, Core.TickCount);

                // Far weaker foes: the band's blows are weakened, theirs land in full.
                band.Members.NoteThreatRatio(0.1, now);
                Assert.Equal((int)Math.Round(20 * BandSystem.MinDamageDealtScale), Dealt(captain, zombie));
                Assert.Equal(20, Taken(warrior, zombie));

                // Far stronger foes: their blows are softened a little, the band's land in full.
                band.Members.NoteThreatRatio(10, now);
                Assert.Equal((int)Math.Round(20 * BandSystem.MinDamageTakenScale), Taken(warrior, zombie));
                Assert.Equal(20, Dealt(captain, zombie));

                // Bandmates are never scaled.
                var spell = 20;
                warrior.AlterSpellDamageFrom(captain, ref spell);
                Assert.Equal(20, spell);
            }
            finally
            {
                zombie.Delete();
            }
        });

        static int Taken(BaseCreature member, Mobile monster)
        {
            var damage = 20;
            member.AlterMeleeDamageFrom(monster, ref damage);
            return damage;
        }

        static int Dealt(BaseCreature member, Mobile monster)
        {
            var damage = 20;
            member.AlterMeleeDamageTo(monster, ref damage);
            return damage;
        }
    }

    [Fact]
    public void Bands_CarrySilver_ButTheSharedFistsStayPlain()
    {
        Run((band, captain) =>
        {
            Assert.Equal(SlayerName.Silver, WornWeapon(captain).Slayer);
            Assert.Equal(SlayerName.Silver, WornWeapon(band.Members[CompanionRole.Warrior]).Slayer);
            Assert.Equal(SlayerName.Silver, WornWeapon(band.Members[CompanionRole.Bard]).Slayer);

            // Silver bites the dead, not the living.
            var zombie = Place(new Zombie());
            var ettin = Place(new Ettin());

            try
            {
                var silver = SlayerGroup.GetEntryByName(WornWeapon(captain).Slayer);
                Assert.True(silver.Slays(zombie));
                Assert.False(silver.Slays(ettin));
            }
            finally
            {
                zombie.Delete();
                ettin.Delete();
            }

            // An unarmed creature's fists are shared by them all: never silvered.
            var unarmed = new Zombie();
            BandRules.ArmWithSilver(unarmed);
            Assert.True(Mobile.DefaultWeapon is not BaseWeapon fists || fists.Slayer == SlayerName.None);
            unarmed.Delete();
        });
    }

    // The test host has no tile data, so items have no layer: found among what's worn instead.
    private static BaseWeapon WornWeapon(Mobile m) => m.Items.Find(item => item is BaseWeapon) as BaseWeapon;

    [Fact]
    public void ABandOfPower_CarriesMagicBlades_ARollEitherSide()
    {
        var band = new AdventurerBand { Level = 17, WeaponGrade = WeaponDamageLevel.Power };
        band.MoveToWorld(Origin, Map.Felucca);

        try
        {
            band.Muster();

            var fighters = new Mobile[]
                { band.Captain, band.Members[CompanionRole.Warrior], band.Members[CompanionRole.Bard] };

            foreach (var fighter in fighters)
            {
                var weapon = WornWeapon(fighter);
                Assert.InRange(weapon.DamageLevel, WeaponDamageLevel.Force, WeaponDamageLevel.Vanq);
                Assert.InRange(weapon.AccuracyLevel, WeaponAccuracyLevel.Eminently, WeaponAccuracyLevel.Supremely);
                Assert.Equal(SlayerName.Silver, weapon.Slayer);
            }
        }
        finally
        {
            band.Delete();
        }

        // A band of plain steel stays plain.
        Run((plain, captain) => Assert.Equal(WeaponDamageLevel.Regular, WornWeapon(captain).DamageLevel));
    }

    [Fact]
    public void ABandThatFled_PatchesUpOutside_AndGoesBackIn()
    {
        Run((band, captain) =>
        {
            var warrior = band.Members[CompanionRole.Warrior];
            var mage = band.Members[CompanionRole.Mage];
            var inside = new Point3D(Origin.X + 5, Origin.Y, Origin.Z);
            var outside = new Point3D(Origin.X + 40, Origin.Y + 40, Origin.Z);

            // A hard fight: the mage fell, the captain is badly hurt.
            mage.Kill();
            captain.Hits = captain.HitsMax / 4;
            Assert.True(mage.IsDeadPet);

            var start = Core.TickCount;
            band.StepOut(new AdventurerBand.BandExit(inside, outside, Map.Felucca));

            // All of them out, the ghost too.
            Assert.True(band.IsOutside);
            Assert.Equal(outside, captain.Location);
            Assert.Equal(outside, warrior.Location);
            Assert.Equal(outside, mage.Location);

            // A breather first: nobody raised yet.
            band.TendOutside(start + 1000);
            Assert.True(mage.IsDeadPet);

            // Then the dead raised and the wounds bound.
            band.TendOutside(start + 25000);
            Assert.False(mage.IsDeadPet);
            Assert.Equal(captain.HitsMax, captain.Hits);
            Assert.True(band.IsOutside);

            // And back in, by the way they came.
            band.TendOutside(start + 25000 + (long)BandSystem.EscapeRest.TotalMilliseconds);
            Assert.False(band.IsOutside);
            Assert.Equal(inside, captain.Location);
            Assert.Equal(inside, mage.Location);
        });
    }

    [Fact]
    public void Captain_CountsTheLosses_WithoutAnOutmatchedRead()
    {
        Run((band, captain) =>
        {
            var ai = Assert.IsType<BandCaptainAI>(captain.AIObject);
            var warrior = band.Members[CompanionRole.Warrior];
            var mage = band.Members[CompanionRole.Mage];

            // Fresh band: not losing.
            Assert.False(ai.IsLosing(band.Members));

            // One down of three, the rest whole: fight on.
            mage.Kill();
            Assert.False(ai.IsLosing(band.Members));

            // Two of three down: get out, the captain unhurt or not.
            warrior.Kill();
            Assert.True(ai.IsLosing(band.Members));
        });
    }

    [Fact]
    public void Captain_CountsPoisonAgainstTheBand()
    {
        // The test host skips startup, where the poison levels are registered.
        if (Poison.Lethal == null)
        {
            PoisonImpl.Configure();
        }

        Run((band, captain) =>
        {
            var ai = Assert.IsType<BandCaptainAI>(captain.AIObject);

            // Everyone at half: hurt, but not yet beaten.
            captain.Hits = captain.HitsMax / 2;

            foreach (var member in band.Members.Members)
            {
                member.Hits = member.HitsMax / 2;
            }

            Assert.False(ai.IsLosing(band.Members));

            // The same wounds with lethal poison working: the fight is lost.
            captain.Poison = Poison.Lethal;

            foreach (var member in band.Members.Members)
            {
                member.Poison = Poison.Lethal;
            }

            Assert.True(ai.IsLosing(band.Members));
        });
    }

    [Fact]
    public void BandKit_NeverWears()
    {
        Run((band, captain) =>
        {
            var zombie = Place(new Zombie());
            var club = new Club();
            var bandArmor = new RingmailChest();
            var zombieArmor = new RingmailChest();

            try
            {
                band.Members[CompanionRole.Warrior].AddItem(bandArmor);
                zombie.AddItem(zombieArmor);

                // Each piece rolls its own starting durability.
                var bandFull = bandArmor.HitPoints;
                var zombieFull = zombieArmor.HitPoints;

                for (var i = 0; i < 200; i++)
                {
                    bandArmor.OnHit(club, 20);
                    zombieArmor.OnHit(club, 20);
                }

                Assert.True(captain.ImperviousGear);
                Assert.Equal(bandFull, bandArmor.HitPoints);
                Assert.True(zombieArmor.Deleted || zombieArmor.HitPoints < zombieFull);
            }
            finally
            {
                club.Delete();
                zombie.Delete();
            }
        });
    }

    [Fact]
    public void BandMembers_DrawNoWages_AndNeverRunDry()
    {
        Run((band, _) =>
        {
            var warrior = band.Members[CompanionRole.Warrior];
            var mage = band.Members[CompanionRole.Mage];
            var purse = warrior.Purse;

            for (var i = 0; i <= CompanionSettings.WageDayMinutes * 2; i++)
            {
                warrior.OnMinuteElapsed();
            }

            Assert.Equal(CompanionState.Active, warrior.State);
            Assert.Equal(purse, warrior.Purse);

            warrior.Backpack.ConsumeTotal(typeof(Bandage), warrior.Backpack.GetAmount(typeof(Bandage)));
            warrior.Backpack.ConsumeTotal(typeof(HealPotion), warrior.Backpack.GetAmount(typeof(HealPotion)));
            mage.Backpack.ConsumeTotal(typeof(BlackPearl), mage.Backpack.GetAmount(typeof(BlackPearl)));

            warrior.RestockForBand();
            mage.RestockForBand();

            Assert.Equal(50, warrior.Backpack.GetAmount(typeof(Bandage)));
            Assert.Equal(2, warrior.Backpack.GetAmount(typeof(HealPotion)));
            Assert.Equal(30, mage.Backpack.GetAmount(typeof(BlackPearl)));
        });
    }

    [Fact]
    public void AreaSpells_NeverCatchBandmates()
    {
        Run((band, captain) =>
        {
            var zombie = Place(new Zombie());
            var mage = band.Members[CompanionRole.Mage];

            try
            {
                Assert.False(SpellHelper.ValidIndirectTarget(mage, captain));
                Assert.False(SpellHelper.ValidIndirectTarget(mage, band.Members[CompanionRole.Warrior]));
                Assert.False(SpellHelper.ValidIndirectTarget(captain, mage));
                Assert.True(SpellHelper.ValidIndirectTarget(mage, zombie));
            }
            finally
            {
                zombie.Delete();
            }
        });
    }

    [Fact]
    public void AStrayBlowFromABandmate_IsNeverAnswered()
    {
        Run((band, captain) =>
        {
            var mage = band.Members[CompanionRole.Mage];
            var warrior = band.Members[CompanionRole.Warrior];

            captain.AggressiveAction(mage, false);
            warrior.AggressiveAction(mage, false);

            Assert.Null(captain.Combatant);
            Assert.Equal(OrderType.Follow, warrior.ControlOrder);
            Assert.Same(captain, warrior.ControlTarget);
        });
    }

    [Fact]
    public void AnOrderToAttackABandmate_IsForgotten()
    {
        Run((band, captain) =>
        {
            var warrior = band.Members[CompanionRole.Warrior];

            warrior.ControlTarget = band.Members[CompanionRole.Bard];
            warrior.ControlOrder = OrderType.Attack;
            warrior.ForgiveBandmates();

            Assert.Equal(OrderType.Follow, warrior.ControlOrder);
            Assert.Same(captain, warrior.ControlTarget);
        });
    }

    [Fact]
    public void CaptainFalls_TheBandBreaksUp_AndANewOneIsDue()
    {
        Run((band, captain) =>
        {
            band.OnCaptainFell(captain);

            Assert.Null(band.Captain);
            Assert.True(band.NextMuster > Core.Now);
        });
    }
}
