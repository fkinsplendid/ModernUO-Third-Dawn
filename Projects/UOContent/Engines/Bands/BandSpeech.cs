using System;
using System.Collections.Generic;
using Server.Engines.Companions;

namespace Server.Engines.Bands;

/// <summary>Who speaks a band line: the captain or one of the three companions.</summary>
public enum BandSeat
{
    Captain,
    Warrior,
    Cutthroat,
    Mage
}

/// <summary>Single lines a band says, as opposed to the conversations in <see cref="SceneKind"/>.</summary>
public enum BandLine
{
    // The captain leading.
    Engage,
    Rest,
    Straggler,
    MoveOn,
    Regroup,
    Yield,
    Retreat,
    CaptainIdle,

    // Fled out through an exit, patching up outside, and going back in.
    Escaped,
    PatchedUp,
    BackIn,

    // The members, when the captain falls.
    CaptainDown,

    // To passing players.
    Greet,
    MemberGreet,
    GreetGhost,
    Warn,
    AllClear,
    Blocked,
    GiftRefused,
    Farewell,

    // The captain answering a player.
    AnswerWho,
    AnswerNews,
    AnswerNewsQuiet,
    AnswerHire,
    AnswerThanks,
    AnswerHelp,
    AnswerTrade,

    // A member cheering on a bandmate in a fight; {arg} is the bandmate.
    Encourage,

    Count
}

/// <summary>
/// The band voice: what a band says on its own, over and above what its companions already say.
/// Tokens: {captain}, {warrior}, {cutthroat}, {mage} (the members' names), {place} (where they are),
/// {player} (a player spoken to), {dir} (a compass direction), {foe} (a foe's bare name),
/// {arg} (depends on the line).
/// </summary>
public static partial class BandSpeech
{
    private static readonly string[][] _lines = new string[(int)BandLine.Count][];
    private static readonly string[][] _fightCalls = new string[3][];
    private static readonly string[][] _taunts = new string[(int)FoeKind.Count][];
    private static readonly Dictionary<SpeechContext, string[]> _memberOverrides = [];

    // Companion talk that belongs to a hired life: wages, moods, towns, waiting on an employer.
    // A band has none of it. Victory is the band's after-fight talk instead.
    private static readonly HashSet<SpeechContext> _silentInBand =
    [
        SpeechContext.Victory, SpeechContext.Waiting, SpeechContext.IdleTown, SpeechContext.IdleWild,
        SpeechContext.IdleNight, SpeechContext.Dawn, SpeechContext.Dusk, SpeechContext.IdleWeary,
        SpeechContext.IdleUnhappy, SpeechContext.IdleDevoted, SpeechContext.Greeting, SpeechContext.GreetingWarm,
        SpeechContext.GreetingCold, SpeechContext.LootGold, SpeechContext.LootFind, SpeechContext.ShareLoot,
        SpeechContext.Laden, SpeechContext.LowSupplies, SpeechContext.OutOfSupplies, SpeechContext.Equip,
        SpeechContext.EmployerRevived, SpeechContext.EmployerDied
    ];

    static BandSpeech()
    {
        CaptainLines();
        PlayerLines();
        MemberLines();
        TauntLines();
        SceneLines();
    }

    // ---------- Picking ----------

    public static string Line(BandLine line) => _lines[(int)line]?.RandomElement();

    public static string FightCall(CompanionRole role) => _fightCalls[(int)role]?.RandomElement();

    /// <summary>An insult for a foe of <paramref name="kind"/>, or a general one.</summary>
    public static string Taunt(FoeKind kind) =>
        (_taunts[(int)kind] is { } own && Utility.RandomBool() ? own : _taunts[(int)FoeKind.None]).RandomElement();

    /// <summary>
    /// What a band member says for a companion speech context: the band's own line where it has
    /// one, nothing for talk that only makes sense when hired, otherwise the companion's own.
    /// </summary>
    public static string ForMember(
        SpeechContext context, CompanionPersonality personality, CompanionRole role, bool cutthroat = false
    )
    {
        if (_memberOverrides.TryGetValue(context, out var lines))
        {
            return lines.RandomElement();
        }

        if (_silentInBand.Contains(context))
        {
            return null;
        }

        // The cut-throat sits in the bard's place but brags instead of singing.
        return cutthroat
            ? CompanionSpeech.Pick(context, personality, _cutthroatTrade.GetValueOrDefault(context))
            : CompanionSpeech.Pick(context, personality, role);
    }

    // The cut-throat's own trade talk, in place of a bard's.
    private static readonly Dictionary<SpeechContext, string[]> _cutthroatTrade = new()
    {
        [SpeechContext.IdleDungeon] =
        [
            "I cleared a dungeon like this single-handed once. Well, one-and-a-half handed. Long story.",
            "Smells like the cellar under the Den where I fought nine pirates. Or was it twelve?",
            "Dark down here. Good. I do my best work in the dark."
        ],
        [SpeechContext.CombatStart] =
        [
            "Stand back, this one's mine!",
            "Ha! I've fought worse in a tavern queue!",
            "Watch and learn, all of you!"
        ],
        [SpeechContext.Kill] = ["Did everyone see that? Somebody say they saw that.", "Another one for the tally!"],
        [SpeechContext.BigKill] = ["The {arg}'s down! That one's mine, I'm telling everyone.", "They'll sing of this in every tavern. Mostly I'll sing it."],
        [SpeechContext.Victory] = ["Easy. I've had harder fights over a pie.", "That's how it's done. You're welcome."],
        [SpeechContext.Healing] = ["Hold still. I've stitched up worse in a back alley.", "There. Good as new. Better, even."]
    };

    private static void Add(BandLine line, params string[] lines) => _lines[(int)line] = lines;

    // ---------- The captain ----------

    private static void CaptainLines()
    {
        Add(BandLine.Engage,
            "There! {arg}! Form on me!",
            "{arg} ahead. Weapons out!",
            "Look lively, that {arg} has seen us.",
            "{arg}. {warrior}, with me. {mage}, from the back.",
            "Steady now. Take the {arg}.",
            "That {arg} is ours. Go!",
            "On my word... now! At the {arg}!",
            "{cutthroat}, get round its back! We've a {arg} to put down.",
            "Here's one for the tally. Take it!"
        );
        Add(BandLine.Rest,
            "We stop here. Bind your wounds.",
            "Rest. Nobody moves till we're whole.",
            "Catch your breath. {cutthroat}, see to the hurt.",
            "Not another step till we've patched up.",
            "Sit. Drink. Heal. In that order.",
            "We're no use bleeding. Rest a moment."
        );
        Add(BandLine.Straggler,
            "{arg}! Keep up!",
            "Where's {arg} got to?",
            "Wait for {arg}. We go together or not at all.",
            "Hold up. {arg}'s fallen behind.",
            "Stay close, {arg}. These halls swallow stragglers."
        );
        Add(BandLine.MoveOn,
            "On we go.",
            "Right. Next stretch.",
            "This way. Stay sharp.",
            "Move out. Quietly, if you can manage it, {warrior}.",
            "Onward. There's more of them deeper in.",
            "Keep moving. Standing still gets you eaten down here.",
            "Follow me. Mind your feet."
        );
        Add(BandLine.Regroup,
            "Catch your breath. We go back when we're whole.",
            "We lost that one. We won't lose the next.",
            "Regroup on me. Count heads.",
            "Everyone here? Good. Bind up and think.",
            "No shame in running from that. Shame's in dying for nothing."
        );
        Add(BandLine.Yield,
            "All yours, friend.",
            "Leave the {arg}, lads. It's spoken for.",
            "Stand down. That one's theirs.",
            "Back off, all of you. Someone else's fight.",
            "Good hunting, friend. We'll find our own."
        );
        Add(BandLine.Retreat,
            "Fall back! Fall back!",
            "Too many of them! Back, all of you!",
            "Out! Get out, now!",
            "Retreat! Run, and don't look back!",
            "Break off! We're done here!"
        );
        Add(BandLine.Escaped,
            "Through! Everyone through!",
            "We're out. Breathe. Just breathe.",
            "Out! Count heads. Who's still with us?",
            "Made it. Gods, that was close.",
            "Clear of it. Sit down before you fall down."
        );
        Add(BandLine.PatchedUp,
            "Raise the fallen, bind the wounds. Then we go back.",
            "On your feet. Drink something. We're not finished.",
            "Everyone whole? Good. Check your kit.",
            "Up you get. Nobody stays dead on my watch.",
            "Patch up quick. I want that hall back."
        );
        Add(BandLine.BackIn,
            "Right. Back in, and this time we stay together.",
            "Back down. Slow and careful.",
            "Again. And nobody charges ahead of me.",
            "Back in. They'll not catch us napping twice.",
            "In we go. Steel out."
        );
        Add(BandLine.CaptainIdle,
            "Eyes open. This place likes to surprise you.",
            "Check your straps. I'll not lose a man to a loose buckle.",
            "Quiet stretch. I don't trust it.",
            "We've cleared this hall twice this week. It keeps filling up.",
            "Stay together. Nobody wanders off.",
            "Count your bandages, {cutthroat}. Then count them again.",
            "{mage}, how are your reagents?",
            "Torches low. We'll make them last.",
            "Remember the plan: hit hard, heal fast, live long.",
            "{place} doesn't forgive mistakes. Make none."
        );
        Add(BandLine.CaptainDown,
            "The captain's down! Get out, now!",
            "We've lost the captain! Run!",
            "{captain}! No! ...Everyone out!",
            "Captain's fallen! It's over, run!"
        );
    }

    // ---------- To players ----------

    private static void PlayerLines()
    {
        Add(BandLine.Greet,
            "Well met, friend.",
            "Another brave soul in {place}! Good luck to you.",
            "Hail, traveller. Mind how you go.",
            "Ah, company! It's been nothing but monsters all day.",
            "Good day to you. If there is such a thing down here.",
            "Watch yourself, friend. This place bites.",
            "Hail! You look like you know which end of a sword to hold.",
            "Greetings. Room enough for all of us in {place}, I reckon."
        );
        Add(BandLine.MemberGreet,
            "Hail, stranger!",
            "Oh, hello! A friendly face, for once.",
            "Evening. Or morning. Who can tell down here?",
            "Hail and well met.",
            "Mind the captain. They bark, but they don't bite.",
            "Another adventurer! We're practically a town."
        );
        Add(BandLine.GreetGhost,
            "Ah, poor soul. {place} took another one.",
            "A ghost... Find a healer, friend. Don't linger here.",
            "Rest easy, wanderer. There's a healer up top, if you can reach one.",
            "Another lost spirit. This place is cruel.",
            "*bows their head to the passing ghost*"
        );
        Add(BandLine.Warn,
            "Mind the {arg} to the {dir}, friend.",
            "There's a {arg} off to the {dir}. Give it room.",
            "Careful. Something big to the {dir}. A {arg}, I think.",
            "If you're heading {dir}, there's a {arg} waiting.",
            "Word of warning: {arg}, {dir} of here. Don't go alone."
        );
        Add(BandLine.AllClear,
            "Quiet enough around here, for now. We saw to that.",
            "We've cleared this stretch. Won't stay clear for long.",
            "Nothing nearby worth worrying about. Deeper in is another matter.",
            "You picked a good moment. We've just swept through."
        );
        Add(BandLine.Blocked,
            "Out of the way, {player}!",
            "Step aside, friend. Coming through.",
            "Mind yourself, {player}, we're on patrol.",
            "Pardon us. Can't stop, we've monsters to see to.",
            "You're in the way, friend. Shift."
        );
        Add(BandLine.GiftRefused,
            "Keep it, friend. We want for nothing.",
            "No need for that. Spend it on bandages.",
            "Kind of you, but keep your coin."
        );
        Add(BandLine.Farewell,
            "Fare well, {player}.",
            "Go carefully.",
            "Safe paths, friend.",
            "May the Virtues watch over you.",
            "Don't die. It's bad for morale."
        );
        Add(BandLine.AnswerWho,
            "I'm {captain}. That's {warrior} with the blade, {cutthroat} with the knives and the stories, and {mage}, who reads too much.",
            "{captain}'s band. We keep {place} from overflowing.",
            "Name's {captain}. These three are mine: {warrior}, {cutthroat} and {mage}.",
            "Just a band of sellswords who'd rather be paid in glory. It hasn't worked yet."
        );
        Add(BandLine.AnswerNews,
            "We've put down {arg} of them since we came in. They keep coming.",
            "{arg} kills today, and none of us dead for good. A fair day.",
            "Not bad. {arg} beasts down, and the worst of it was a {foe}.",
            "{arg} so far. {cutthroat} claims half of them."
        );
        Add(BandLine.AnswerNewsQuiet,
            "Quiet so far. Too quiet.",
            "Nothing yet. We've only just come down.",
            "Not a blade drawn yet. Give it time."
        );
        Add(BandLine.AnswerHire,
            "We're not for hire, friend. Try the adventurers' guild in town.",
            "We fight for our own reasons. The guild has swords for rent.",
            "Kind offer. But I've a band already, and they're trouble enough."
        );
        Add(BandLine.AnswerThanks,
            "Think nothing of it.",
            "Any time, friend.",
            "That's what we're here for.",
            "Thank us by staying alive."
        );
        Add(BandLine.AnswerHelp,
            "We've our own hurts to tend. There's a healer up top.",
            "Get yourself to the surface, friend. You'll find help there.",
            "Stay near us for a bit if you like. Just don't get in the way."
        );
        Add(BandLine.AnswerTrade,
            "We're not merchants, friend. Everything we carry, we need.",
            "Nothing to sell, I'm afraid. Try the town.",
            "Our kit's not for sale. Our stories are free."
        );
    }

    // ---------- The members ----------

    private static void MemberLines()
    {
        _fightCalls[(int)CompanionRole.Warrior] =
        [
            "On your left!",
            "I've got this one!",
            "Behind you!",
            "Hold the line!",
            "Come on, then! Come on!",
            "Here! Over here, you brute!",
            "Watch the flank!",
            "I'll hold it, finish it!",
            "Shields up!"
        ];
        _fightCalls[(int)CompanionRole.Bard] =
        [
            "Keep fighting, I'm on the bandages!",
            "Hold still, I'll patch you!",
            "Did you see that? Did anyone see that?",
            "I've gutted bigger than you before breakfast!",
            "Mind your footing!",
            "That's another for my tally!",
            "Keep your blood on the inside!"
        ];
        _fightCalls[(int)CompanionRole.Mage] =
        [
            "Stand clear!",
            "Get down!",
            "Hold them there, I've a spell ready!",
            "Out of my line of fire!",
            "Give me room to work!",
            "Keep it off me!",
            "Here it comes!"
        ];

        Add(BandLine.Encourage,
            "Good hit, {arg}!",
            "That's the way, {arg}!",
            "Nicely done, {arg}!",
            "Keep at it, {arg}!",
            "Hold on, {arg}, nearly there!",
            "{arg}, you beauty!"
        );

        _memberOverrides[SpeechContext.Outmatched] =
        [
            "Captain! That {arg} is too much for us!",
            "We can't hold this, captain!",
            "Captain, that {arg}... we should go!",
            "There's too many! Captain, your call!"
        ];
        _memberOverrides[SpeechContext.EmployerHurt] =
        [
            "The captain's hurt!",
            "Cover the captain!",
            "{owner}! Get back, you're bleeding!",
            "To the captain! Now!"
        ];
    }

    // ---------- Insults ----------

    private static void Taunts(FoeKind kind, params string[] lines) => _taunts[(int)kind] = lines;

    private static void TauntLines()
    {
        Taunts(FoeKind.None,
            "Is that all you've got?",
            "My grandmother hits harder than you!",
            "Ugly AND slow. Bad luck.",
            "You'll make a fine rug.",
            "Come here and say that!",
            "You smell worse than you fight!",
            "Is that a growl or an apology?",
            "Lie down, you're embarrassing yourself."
        );
        Taunts(FoeKind.Undead,
            "Back in the ground with you!",
            "You've been dead for years, take the hint!",
            "Rattle all you like, bonebag!",
            "I've seen livelier corpses at a wake!"
        );
        Taunts(FoeKind.Dragon,
            "Big lizard, big target!",
            "Your hoard's mine, worm!",
            "Breathe on me again and I'll have your teeth!"
        );
        Taunts(FoeKind.Daemon,
            "Back to whatever pit spat you out!",
            "I'm not afraid of you! ...Much!",
            "Smells like brimstone and cowardice!"
        );
        Taunts(FoeKind.Orc,
            "Orc breath! I can smell it from here!",
            "Go back to your mud hut!",
            "Call that a war cry? Pathetic!"
        );
        Taunts(FoeKind.Crawler,
            "Too many legs, not enough brains!",
            "Squash it! Squash it!",
            "Stay off me, you eight-legged horror!"
        );
        Taunts(FoeKind.Giant,
            "The bigger they are...",
            "Down here, lump!",
            "All muscle and no sense!"
        );
        Taunts(FoeKind.Troll,
            "Grow that back, I dare you!",
            "Ugly troll, uglier smell!",
            "Hit it till it stops getting up!"
        );
        Taunts(FoeKind.Reptile,
            "Cold blood, cold heart, cold corpse soon!",
            "Hiss at me again, I dare you!",
            "Lizard boots, that's what you'll be!"
        );
        Taunts(FoeKind.Elemental,
            "You're nothing but rocks and weather!",
            "Back where you came from, you walking storm!"
        );
        Taunts(FoeKind.Ooze,
            "Get it off my boots!",
            "Disgusting! Just disgusting!",
            "Stop dividing, you revolting puddle!"
        );
        Taunts(FoeKind.Gargoyle,
            "Stone breaks, gargoyle!",
            "Go back to sitting on a roof!"
        );
        Taunts(FoeKind.Harpy,
            "Shut that screeching!",
            "Pluck it! Pluck it!"
        );
        Taunts(FoeKind.Vermin,
            "Shoo! Go on, shoo!",
            "Vermin! Stamp on it!",
            "There's always more of you, isn't there!"
        );
        Taunts(FoeKind.Beast,
            "Easy, beast. Easy... now die!",
            "Bad dog!",
            "Off with you, fleabag!"
        );
        Taunts(FoeKind.Human,
            "Drop it and run, while you can!",
            "You picked the wrong band to cross!",
            "Brigands! Show them the door!"
        );
    }

    // ---------- Formatting ----------

    /// <summary>Fills a band line's tokens. A missing member's name reads as "friend".</summary>
    public static string Format(
        string line, BandCaptain captain, string arg = null, string player = null, string dir = null, string foe = null
    )
    {
        if (line == null || !line.Contains('{'))
        {
            return line;
        }

        var party = CompanionSystem.GetParty(captain);

        return line
            .Replace("{captain}", captain.Name, StringComparison.Ordinal)
            .Replace("{owner}", captain.Name, StringComparison.Ordinal)
            .Replace("{warrior}", MemberName(party, CompanionRole.Warrior), StringComparison.Ordinal)
            .Replace("{cutthroat}", MemberName(party, CompanionRole.Bard), StringComparison.Ordinal)
            .Replace("{mage}", MemberName(party, CompanionRole.Mage), StringComparison.Ordinal)
            .Replace("{place}", CompanionSpeech.PlaceOf(captain.Region) ?? "this place", StringComparison.Ordinal)
            .Replace("{player}", player ?? "friend", StringComparison.Ordinal)
            .Replace("{dir}", dir ?? "ahead", StringComparison.Ordinal)
            .Replace("{foe}", foe ?? "beast", StringComparison.Ordinal)
            .Replace("{arg}", arg ?? "", StringComparison.Ordinal);
    }

    private static string MemberName(CompanionParty party, CompanionRole role) => party?[role]?.Name ?? "friend";

    /// <summary>"north", "south-east" and so on.</summary>
    public static string DirectionWord(Direction d) =>
        (d & Direction.Mask) switch
        {
            Direction.North => "north",
            Direction.Right => "north-east",
            Direction.East  => "east",
            Direction.Down  => "south-east",
            Direction.South => "south",
            Direction.Left  => "south-west",
            Direction.West  => "west",
            _               => "north-west"
        };
}
