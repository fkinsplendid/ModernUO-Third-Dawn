using System;
using System.Collections.Generic;

namespace Server.Engines.Bands;

/// <summary>The moments a band talks among itself.</summary>
public enum SceneKind
{
    // Out of a fight, any time.
    Banter,
    Story,

    // Setting off for the next stretch of the patrol.
    Route,

    // Stopped to heal.
    Rest,

    // After a fight: an easy win, a hard one, a notable kill ({arg} is the foe), someone fell,
    // a retreat, and grumbling over the loot.
    Won,
    HardWon,
    BigKill,
    Mourn,
    Retreated,
    Grumble,

    Count
}

/// <summary>One line of a conversation.</summary>
public readonly record struct SceneLine(BandSeat Seat, string Text);

/// <summary>Conversations: two to four lines between band members, said a few seconds apart.</summary>
public static partial class BandSpeech
{
    private static readonly List<SceneLine[]>[] _scenes = new List<SceneLine[]>[(int)SceneKind.Count];

    /// <summary>A conversation of <paramref name="kind"/> whose speakers all pass <paramref name="canSpeak"/>.</summary>
    public static SceneLine[] Scene(SceneKind kind, Predicate<BandSeat> canSpeak)
    {
        var scenes = _scenes[(int)kind];

        if (scenes == null)
        {
            return null;
        }

        // One at random from those that fit: random tries alone could miss the few that do.
        SceneLine[] chosen = null;
        var fits = 0;

        foreach (var scene in scenes)
        {
            if (Array.TrueForAll(scene, line => canSpeak(line.Seat)) && Utility.Random(++fits) == 0)
            {
                chosen = scene;
            }
        }

        return chosen;
    }

    public static int SceneCount(SceneKind kind) => _scenes[(int)kind]?.Count ?? 0;

    public static IEnumerable<SceneLine[]> AllScenes(SceneKind kind) => _scenes[(int)kind] ?? [];

    private static SceneLine C(string text) => new(BandSeat.Captain, text);
    private static SceneLine W(string text) => new(BandSeat.Warrior, text);
    private static SceneLine K(string text) => new(BandSeat.Cutthroat, text);
    private static SceneLine M(string text) => new(BandSeat.Mage, text);

    private static void Scene(SceneKind kind, params SceneLine[] lines) => (_scenes[(int)kind] ??= []).Add(lines);

    private static void SceneLines()
    {
        BanterScenes();
        StoryScenes();
        RouteScenes();
        RestScenes();
        AfterFightScenes();
    }

    private static void BanterScenes()
    {
        const SceneKind k = SceneKind.Banter;

        Scene(k,
            K("{warrior}, you snore like a bear with a head cold."),
            W("At least I don't brag in my sleep. 'Seven brigands, one knife...'"),
            K("That wasn't sleep talk. That was my memoirs.")
        );
        Scene(k,
            M("If anyone touches my reagent pouch again, they'll be a toad by morning."),
            W("It was one bit of garlic! I was hungry!"),
            M("It was black pearl, {warrior}.")
        );
        Scene(k,
            W("How many have I got now? Twelve?"),
            K("Nine. And two of those were rats. I'm on forty."),
            W("Forty?! Since when?"),
            C("Since never. Watch your flanks, the pair of you.")
        );
        Scene(k,
            K("When they tell the tale of this band, I'm the hero."),
            M("And me?"),
            K("You're the bit where everything catches fire."),
            M("...That's fair.")
        );
        Scene(k,
            W("Why do these places always smell of wet dog?"),
            M("Because of you, mostly."),
            W("Charming.")
        );
        Scene(k,
            C("Who packed the bread?"),
            K("I did."),
            C("Then why is it all crusts?"),
            K("...I got hungry on the stairs.")
        );
        Scene(k,
            M("Did you know these halls were dug long before Britain was a city?"),
            W("Did you know nobody asked?"),
            M("Philistine.")
        );
        Scene(k,
            K("{captain}, can we stop somewhere with a fire tonight? A proper one?"),
            C("You'll have your fire when we're out of here."),
            K("Promises, promises.")
        );
        Scene(k,
            W("Swap you my boots for your cloak, {cutthroat}."),
            K("Your boots smell like a tannery fell in a bog."),
            W("That's how you know they're broken in.")
        );
        Scene(k,
            M("I've been thinking."),
            W("Uh oh."),
            M("...Never mind. You wouldn't follow it.")
        );
        Scene(k,
            C("Who left the torch behind at the last stairs?"),
            W("Not me."),
            K("Not me."),
            M("*coughs*")
        );
        Scene(k,
            K("That dripping. Just like the sewers under Magincia. Fought a dozen thugs down there."),
            M("A dozen."),
            K("Eleven. One was a big rat. In a hat.")
        );
        Scene(k,
            W("When this is done I'm buying a farm. Goats. Lots of goats."),
            C("You said that last year."),
            W("And I meant it last year, too.")
        );
        Scene(k,
            M("My spellbook's getting damp down here."),
            K("Mine's getting damp too."),
            M("You don't have a spellbook."),
            K("I meant my socks. Same principle.")
        );
        Scene(k,
            K("Which of you said they knew the way?"),
            W("{captain} did."),
            C("I said I knew A way.")
        );
        Scene(k,
            W("Wager you a gold piece I get the next kill."),
            M("Done."),
            K("I'll hold the bets. For a small fee.")
        );
        Scene(k,
            C("Everyone still got all their fingers?"),
            W("Last I counted."),
            K("I've got eleven. Is that bad?"),
            C("Count again, {cutthroat}.")
        );
    }

    private static void StoryScenes()
    {
        const SceneKind k = SceneKind.Story;

        Scene(k,
            W("Did I ever tell you about the ettin at Vesper?"),
            K("Twice. Did I tell you about the two ettins at Yew? Bare hands."),
            W("It was one ettin, {cutthroat}. And it was asleep.")
        );
        Scene(k,
            C("First time I came down a dungeon, I lost my sword on the stairs."),
            M("How?"),
            C("Dropped it running from a bat. A single bat."),
            W("Ha! Our fearless leader.")
        );
        Scene(k,
            K("Lord British himself once asked me to guard his treasury."),
            M("Did he really?"),
            K("Well. He asked me to step away from it. Close enough.")
        );
        Scene(k,
            M("I studied at the Lycaeum for six years."),
            W("And now you're here, in a hole, with us."),
            M("Every day I ask myself the same question.")
        );
        Scene(k,
            W("I grew up in Minoc. Miners' town."),
            K("That explains the knuckles."),
            W("And the temper. Keep talking.")
        );
        Scene(k,
            C("I met {warrior} in a tavern brawl in Jhelom."),
            W("I was winning."),
            C("You were under a table."),
            W("Tactically.")
        );
        Scene(k,
            K("I've been in deeper holes than this. Fought my way out of one with a spoon."),
            M("A spoon."),
            K("A sharp spoon. Very sharp. Legendary, in some taverns.")
        );
        Scene(k,
            M("I once saw a gate open onto nothing. Just grey, forever."),
            W("What did you do?"),
            M("Closed it. Very quickly.")
        );
        Scene(k,
            W("My father said a sword's only as good as the arm swinging it."),
            K("And your arm?"),
            W("Not as good as the sword, some days.")
        );
        Scene(k,
            C("We were five once, you know. Before you two joined."),
            K("What happened to the others?"),
            C("One married. One retired. Don't ask about the third.")
        );
        Scene(k,
            K("Ever been to Buccaneer's Den? I'm famous there."),
            M("Famous, or wanted?"),
            K("In the Den, there's no difference.")
        );
        Scene(k,
            M("Trinsic paladins tried to recruit me once."),
            W("You? A paladin?"),
            M("I lasted a week. Too much marching, not enough reading.")
        );
    }

    private static void RouteScenes()
    {
        const SceneKind k = SceneKind.Route;

        Scene(k,
            C("This way."),
            W("We came from this way."),
            C("And now we're going back. Keep up.")
        );
        Scene(k,
            M("Left is shorter."),
            W("Left is where that thing was."),
            C("Left. We'll deal with the thing.")
        );
        Scene(k,
            K("Are we lost?"),
            C("No."),
            K("Are we a little bit lost?"),
            C("...No.")
        );
        Scene(k,
            W("Why do we always take the long way?"),
            C("Because the short way has more teeth in it.")
        );
        Scene(k,
            C("Next stretch. Tight passages, so single file."),
            M("Who goes first?"),
            C("{warrior}. Always {warrior}."),
            W("My favourite job.")
        );
        Scene(k,
            M("I've marked the walls as we go."),
            K("With what?"),
            M("A little chalk. I'm not a barbarian.")
        );
        Scene(k,
            K("I think we've passed this rock before."),
            W("All the rocks look the same."),
            K("This one looks like a frog."),
            C("Then we're going the right way. Frog rock's on the route.")
        );
        Scene(k,
            W("Can we not stop for a moment?"),
            C("We stop when we've earned it."),
            W("I earned it three rooms ago.")
        );
    }

    private static void RestScenes()
    {
        const SceneKind k = SceneKind.Rest;

        Scene(k,
            K("Hold still, I've nearly got it."),
            W("Ow. Ow! That's not still, that's stabbing."),
            K("It's called a needle, you great baby.")
        );
        Scene(k,
            M("Anyone else's ears still ringing?"),
            W("What?"),
            M("Exactly.")
        );
        Scene(k,
            C("Two minutes. Then we move."),
            K("Can it be three?"),
            C("It's two now that you've asked.")
        );
        Scene(k,
            W("Pass me a bandage."),
            K("That's my last clean one."),
            W("Then pass me a dirty one, I'm not proud.")
        );
        Scene(k,
            M("I need a moment to clear my head. All the words are tangled."),
            C("Take it. We'll need you sharp.")
        );
        Scene(k,
            K("Rest your feet. Did I ever tell you how I bested six brigands?"),
            W("It was four last time."),
            K("It's grown. Like the brigands.")
        );
    }

    private static void AfterFightScenes()
    {
        Scene(SceneKind.Won,
            W("That's how it's done!"),
            C("Don't get cocky. Check your kit.")
        );
        Scene(SceneKind.Won,
            K("Not a scratch on me."),
            W("Because you were hiding behind me."),
            K("Strategically positioned behind you.")
        );
        Scene(SceneKind.Won,
            M("Clean work, everyone."),
            C("Good. Again, just like that, every time.")
        );
        Scene(SceneKind.Won,
            W("Did you see that swing? Did anyone see that swing?"),
            M("We saw. We'll be hearing about it all week, I expect.")
        );
        Scene(SceneKind.Won,
            C("Good. Everyone whole?"),
            W("Whole."),
            K("Whole, and magnificent."),
            M("Whole, if a little singed.")
        );
        Scene(SceneKind.Won,
            K("Mark that one down as mine."),
            W("I hit it first!"),
            K("And I hit it best.")
        );
        Scene(SceneKind.Won,
            M("Barely needed a spell for that one."),
            W("Barely needed you, then."),
            M("Say that again next time something breathes fire.")
        );

        Scene(SceneKind.HardWon,
            W("That... was closer than I'd like."),
            C("Closer than I'd like too. Bind up."),
            K("I'm on it.")
        );
        Scene(SceneKind.HardWon,
            K("I've used half my bandages on that."),
            C("Then it was worth half your bandages. Rest."),
            K("Easy for you to say.")
        );
        Scene(SceneKind.HardWon,
            M("I'm nearly out of mana. Give me a minute."),
            W("Take five. I'll stand watch."),
            C("We'll all take five.")
        );
        Scene(SceneKind.HardWon,
            W("I'll feel that one in the morning."),
            K("You'll feel it in an hour. Sit down, let me look.")
        );
        Scene(SceneKind.HardWon,
            C("Well fought. Everyone. That could have gone badly."),
            M("It nearly did."),
            C("Nearly is a fine word. It means we're still here.")
        );

        Scene(SceneKind.BigKill,
            W("A {arg}! We killed a {arg}!"),
            K("I'm telling everyone I did that. Alone. Blindfolded."),
            C("Quiet. Its friends might be listening.")
        );
        Scene(SceneKind.BigKill,
            M("Do you know how rare a {arg} is? I'd love to study it."),
            W("Study it from over there. It might twitch."),
            M("It won't. I made sure.")
        );
        Scene(SceneKind.BigKill,
            C("A {arg}. That's a story for the tavern."),
            K("I'll tell it. You'll all be ten feet tall."),
            W("Eleven.")
        );
        Scene(SceneKind.BigKill,
            K("Did that really just happen? A {arg}?"),
            W("Pinch me."),
            M("Happily.")
        );

        // {arg} is the one who fell. They never speak in these: the scene is about them.
        Scene(SceneKind.Mourn,
            C("{arg}, you gave us a scare."),
            K("Don't do that again, {arg}. My nerves can't take it.")
        );
        Scene(SceneKind.Mourn,
            W("Welcome back to the living, {arg}."),
            C("Rest a moment. Then on, and carefully.")
        );
        Scene(SceneKind.Mourn,
            M("{arg} was gone a long while. The grey takes something out of you."),
            C("Give them room to breathe.")
        );
        Scene(SceneKind.Mourn,
            K("When I tell it, {arg}, you went down fighting ten of them. Nobody needs to know."),
            W("Tell it true. It was a fine death, as deaths go.")
        );
        Scene(SceneKind.Mourn,
            C("We nearly lost {arg} back there."),
            M("Nearly. We'll be more careful."),
            C("We will.")
        );
        Scene(SceneKind.Mourn,
            W("Next time stay behind me, {arg}."),
            M("Next time we all stay behind you.")
        );
        Scene(SceneKind.Mourn,
            M("Nobody tell {arg}'s mother about that."),
            C("Not a word. Just don't let it happen again.")
        );

        Scene(SceneKind.Retreated,
            W("We should've held!"),
            C("We'd have died holding. We'll be back."),
            M("Preferably with a better plan.")
        );
        Scene(SceneKind.Retreated,
            K("I'm not ashamed to say I ran the fastest."),
            W("You should be."),
            K("I'm not. I'm alive.")
        );
        Scene(SceneKind.Retreated,
            M("That was more than we could chew."),
            C("We'll chew it later. In smaller pieces.")
        );
        Scene(SceneKind.Retreated,
            C("Count heads."),
            W("All here."),
            C("Good. That's the only win that matters today.")
        );
        Scene(SceneKind.Retreated,
            W("I don't like running."),
            C("Nobody likes running. Living's the point."),
            K("I like living. Living's grand.")
        );

        Scene(SceneKind.Grumble,
            W("All that for a handful of coppers?"),
            C("We're not here for the gold."),
            W("You're not. I am.")
        );
        Scene(SceneKind.Grumble,
            M("Not a single reagent on it. What do these things eat?"),
            K("Adventurers, mostly.")
        );
        Scene(SceneKind.Grumble,
            K("Who's carrying the loot?"),
            W("What loot?"),
            K("...Exactly.")
        );
        Scene(SceneKind.Grumble,
            W("Do you think they ever carry anything useful?"),
            M("Once I found a book. It was a cookbook."),
            W("Any good?"),
            M("Mostly recipes for adventurer.")
        );
        Scene(SceneKind.Grumble,
            C("Anything worth keeping?"),
            K("A rusty spoon."),
            C("Keep it. We'll need it for the soup.")
        );
    }
}
