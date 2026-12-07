using System;
using System.Text.RegularExpressions;
using Server;
using Server.Engines.Bands;
using Server.Engines.Companions;
using Server.Mobiles;
using Xunit;

namespace UOContent.Tests;

[Collection("Sequential UOContent Tests")]
public class BandVoiceTests : IDisposable
{
    private readonly Expansion _expansion;

    // Felucca, away from the coordinates the other band and companion tests use.
    private static readonly Point3D Origin = new(5340, 3940, 0);

    private static readonly Regex _token = new(@"\{(\w+)\}");

    private static readonly string[] _knownTokens =
        ["captain", "owner", "warrior", "cutthroat", "mage", "place", "player", "dir", "foe", "arg"];

    public BandVoiceTests()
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

    private static void Run(Action<AdventurerBand, BandCaptain> test)
    {
        var band = new AdventurerBand { Level = 12 };
        band.MoveToWorld(Origin, Map.Felucca);

        try
        {
            band.Muster();

            // The test host has no name lists.
            var party = band.Members;
            band.Captain.Name = "Brannoc";
            party[CompanionRole.Warrior].Name = "Edda";
            party[CompanionRole.Bard].Name = "Tamsin";
            party[CompanionRole.Mage].Name = "Orrin";

            test(band, band.Captain);
        }
        finally
        {
            band.Delete();
        }
    }

    private static PlayerMobile CreatePlayer(Point3D at)
    {
        var player = new PlayerMobile(World.NewMobile);
        player.DefaultMobileInit();
        player.Player = true;
        World.AddEntity(player);
        player.MoveToWorld(at, Map.Felucca);
        return player;
    }

    private static void AssertKnownTokens(string line)
    {
        foreach (Match match in _token.Matches(line))
        {
            Assert.Contains(match.Groups[1].Value, _knownTokens);
        }
    }

    [Fact]
    public void EveryLine_HasSomethingToSay_AndOnlyKnownTokens()
    {
        for (var line = (BandLine)0; line < BandLine.Count; line++)
        {
            for (var i = 0; i < 20; i++)
            {
                var text = BandSpeech.Line(line);
                Assert.False(string.IsNullOrWhiteSpace(text), $"{line} has no lines");
                AssertKnownTokens(text);
            }
        }

        foreach (var role in new[] { CompanionRole.Warrior, CompanionRole.Bard, CompanionRole.Mage })
        {
            Assert.False(string.IsNullOrWhiteSpace(BandSpeech.FightCall(role)));
        }
    }

    [Fact]
    public void EveryConversation_IsTwoToFourLines_WithKnownTokens()
    {
        for (var kind = (SceneKind)0; kind < SceneKind.Count; kind++)
        {
            Assert.True(BandSpeech.SceneCount(kind) >= 3, $"{kind} needs more conversations");

            foreach (var scene in BandSpeech.AllScenes(kind))
            {
                Assert.InRange(scene.Length, 2, 4);

                foreach (var line in scene)
                {
                    AssertKnownTokens(line.Text);
                }
            }
        }
    }

    [Fact]
    public void Mourning_NeverHasTheFallenSpeakOfThemselves()
    {
        // The fallen member's seat is left out; every mourning scene must still be playable without
        // each member in turn, or a fall goes unremarked.
        foreach (var fallen in new[] { BandSeat.Warrior, BandSeat.Cutthroat, BandSeat.Mage })
        {
            Assert.NotNull(BandSpeech.Scene(SceneKind.Mourn, seat => seat != fallen));
        }

        foreach (var scene in BandSpeech.AllScenes(SceneKind.Mourn))
        {
            Assert.Contains(scene, line => line.Text.Contains("{arg}"));
        }
    }

    [Fact]
    public void AConversation_IsOnlyPickedIfEveryoneInItCanSpeak()
    {
        for (var i = 0; i < 50; i++)
        {
            var scene = BandSpeech.Scene(SceneKind.Banter, seat => seat != BandSeat.Mage);

            if (scene != null)
            {
                Assert.DoesNotContain(scene, line => line.Seat == BandSeat.Mage);
            }
        }

        Assert.Null(BandSpeech.Scene(SceneKind.Banter, _ => false));
    }

    [Theory]
    [InlineData("Hail, captain!", "Hail")]
    [InlineData("hi there", "Hail")]
    [InlineData("Are you lot for hire?", "Hire")]
    [InlineData("Who are you?", "Who")]
    [InlineData("Any danger ahead?", "Danger")]
    [InlineData("Any news?", "News")]
    [InlineData("Thanks!", "Thanks")]
    [InlineData("Farewell", "Farewell")]
    [InlineData("Do you sell reagents?", "Trade")]
    [InlineData("this is the way", null)]
    [InlineData("nice weather", null)]
    public void PlayersWords_AreReadAsTheRightTopic(string speech, string topic) =>
        Assert.Equal(topic, BandVoice.TopicOf(speech));

    [Fact]
    public void Lines_NameTheBand()
    {
        Run((band, captain) =>
        {
            var text = BandSpeech.Format("{captain}, {warrior}, {cutthroat}, {mage}, {place}", captain);

            Assert.Equal("Brannoc, Edda, Tamsin, Orrin, this place", text);
        });
    }

    [Fact]
    public void BandMembers_DropAHiredCompanionsTalk()
    {
        Assert.Null(BandSpeech.ForMember(SpeechContext.Victory, CompanionPersonality.Cheerful, CompanionRole.Bard));
        Assert.Null(BandSpeech.ForMember(SpeechContext.Waiting, CompanionPersonality.Gruff, CompanionRole.Warrior));
        Assert.Null(BandSpeech.ForMember(SpeechContext.LootGold, CompanionPersonality.Witty, CompanionRole.Mage));

        for (var i = 0; i < 20; i++)
        {
            Assert.Contains(
                "aptain",
                BandSpeech.ForMember(SpeechContext.Outmatched, CompanionPersonality.Stoic, CompanionRole.Warrior)
            );
        }

        // Talk that fits a band still comes from the companions' own lines.
        Assert.NotNull(BandSpeech.ForMember(SpeechContext.IdleDungeon, CompanionPersonality.Stoic, CompanionRole.Mage));
    }

    [Fact]
    public void TheCaptain_AnswersPlayersNearby_OrWhoNameThem()
    {
        Run((_, captain) =>
        {
            var near = CreatePlayer(new Point3D(Origin.X + 2, Origin.Y, Origin.Z));
            var far = CreatePlayer(new Point3D(Origin.X + 9, Origin.Y, Origin.Z));

            try
            {
                Assert.True(captain.Voice.OnHeard(near, "Hail!"));
                Assert.False(captain.Voice.OnHeard(near, "nice weather we're having"));

                // Further off, a greeting is taken as meant for someone else, unless it names them.
                Assert.False(captain.Voice.OnHeard(far, "Hail!"));
                Assert.True(captain.Voice.OnHeard(far, $"Hail, {captain.Name}!"));
                Assert.True(captain.Voice.OnHeard(far, "Any news, captain?"));
            }
            finally
            {
                near.Delete();
                far.Delete();
            }
        });
    }

    [Fact]
    public void TheBand_KeepsATallyOfItsKills()
    {
        Run((band, captain) =>
        {
            var zombie = new Zombie();
            var ogre = new Ogre();

            try
            {
                captain.Voice.OnKill(zombie);
                captain.Voice.OnKill(ogre);
                Assert.Equal(2, captain.Voice.Kills);
            }
            finally
            {
                zombie.Delete();
                ogre.Delete();
            }
        });
    }

    [Fact]
    public void TheBand_StepsThroughItsOwn_ButNotThroughStrangers()
    {
        Run((band, captain) =>
        {
            var warrior = band.Members[CompanionRole.Warrior];
            var stranger = new Zombie();

            try
            {
                Assert.True(warrior.OnMoveOver(captain));
                Assert.True(captain.OnMoveOver(warrior));
                Assert.False(warrior.OnMoveOver(stranger));
            }
            finally
            {
                stranger.Delete();
            }
        });
    }

    [Fact]
    public void TheCutthroat_BragsInsteadOfSinging()
    {
        string[] bardOnly = ["A battle hymn, then!", "Let me find the right tune for this...", "Music to their ears. Or not."];

        for (var i = 0; i < 200; i++)
        {
            var line = BandSpeech.ForMember(SpeechContext.CombatStart, CompanionPersonality.Stoic, CompanionRole.Bard, true);
            Assert.DoesNotContain(line, bardOnly);
        }

        // Its own lines do turn up.
        var bragged = false;

        for (var i = 0; i < 200 && !bragged; i++)
        {
            bragged = BandSpeech.ForMember(SpeechContext.CombatStart, CompanionPersonality.Stoic, CompanionRole.Bard, true) is
                "Stand back, this one's mine!" or "Ha! I've fought worse in a tavern queue!" or "Watch and learn, all of you!";
        }

        Assert.True(bragged);
    }

    [Fact]
    public void AHiredCompanion_KeepsItsOwnVoice()
    {
        var companion = new CompanionBard();

        try
        {
            Assert.False(companion.InBand);
            Assert.False(companion.SayForBand("Not for you.", false));
        }
        finally
        {
            companion.Delete();
        }
    }
}
