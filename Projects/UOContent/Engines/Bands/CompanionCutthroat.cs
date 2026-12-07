using ModernUO.Serialization;
using Server.Engines.Companions;
using Server.Items;

namespace Server.Engines.Bands;

/// <summary>
/// A band's cut-throat: a fencer in leathers who bandages the band, and a braggart. Takes the bard's
/// place in a band but carries no instrument, so never sings: a bard's songs turned monsters on each
/// other, and bands won every fight. Only bands have one; the guild never hires one out.
/// </summary>
[SerializationGenerator(0)]
public partial class CompanionCutthroat : CompanionBard
{
    private static readonly CompanionProfile _profile = new()
    {
        Role = CompanionRole.Bard,
        Title = "the cut-throat",
        Str = new StatCurve(70, 1.75),
        Dex = new StatCurve(70, 1.5),
        Int = new StatCurve(30, 0.5),
        BonusHitsPerLevel = 2,
        Skills =
        [
            new(SkillName.Fencing, 10), new(SkillName.Tactics, 5), SkillName.Anatomy, SkillName.Healing,
            SkillName.MagicResist
        ]
    };

    [Constructible]
    public CompanionCutthroat()
    {
    }

    public override CompanionProfile Profile => _profile;

    protected override bool IsSupply(Item item) => item is Bandage || base.IsSupply(item);

    protected override void DressForRole()
    {
        AddItem(Issue<BaseWeapon>(Utility.RandomBool() ? new Kryss() : new Dagger()));
        AddItem(Issue(new Shirt(Utility.RandomDyedHue())));
        AddItem(Issue(new LeatherChest()));
        AddItem(Issue(new LeatherLegs()));
        AddItem(Issue(new LeatherGloves()));
        AddItem(Issue(new Boots()));
        AddItem(Issue(new Bandana(Utility.RandomRedHue())));
        AddItem(Issue(new Cloak(Utility.RandomNeutralHue())));

        PackItem(new Bandage(25));
        PackItem(new HealPotion());
        PackItem(new HealPotion());
    }

    protected override void CheckSupplies() =>
        ReportShortage(1, "bandages", Backpack?.GetAmount(typeof(Bandage)) ?? 0, 5);
}
