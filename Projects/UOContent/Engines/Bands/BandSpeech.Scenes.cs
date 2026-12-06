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

        // A few tries is plenty: most scenes need two or three of the four.
        for (var attempt = 0; attempt < 6; attempt++)
        {
            var scene = scenes.RandomElement();

            if (Array.TrueForAll(scene, line => canSpeak(line.Seat)))
            {
                return scene;
            }
        }

        return null;
    }

    public static int SceneCount(SceneKind kind) => _scenes[(int)kind]?.Count ?? 0;

    public static IEnumerable<SceneLine[]> AllScenes(SceneKind kind) => _scenes[(int)kind] ?? [];

    private static SceneLine C(string text) => new(BandSeat.Captain, text);
    private static SceneLine W(string text) => new(BandSeat.Warrior, text);
    private static SceneLine B(string text) => new(BandSeat.Bard, text);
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
            B("{warrior}, you snore like a bear with a head cold."),
            W("At least I don't sing in my sleep."),
            B("That was a lullaby. For your benefit.")
        );
        Scene(k,
            M("If anyone touches my reagent pouch again, they'll be a toad by morning."),
            W("It was one bit of garlic! I was hungry!"),
            M("It was black pearl, {warrior}.")
        );
        Scene(k,
            W("How many have I got now? Twelve?"),
            B("Nine. And two of those were rats."),
            W("Rats count."),
            C("Nothing counts if you don't watch your flank.")
        );
        Scene(k,
            B("I've nearly finished the ballad of our band."),
            M("Am I in it?"),
            B("You're the verse where everything catches fire."),
            M("...That's fair.")
        );
        Scene(k,
            W("Why do these places always smell of wet dog?"),
            M("Because of you, mostly."),
            W("Charming.")
        );
        Scene(k,
            C("Who packed the bread?"),
            B("I did."),
            C("Then why is it all crusts?"),
            B("...I got hungry on the stairs.")
        );
        Scene(k,
            M("Did you know these halls were dug long before Britain was a city?"),
            W("Did you know nobody asked?"),
            M("Philistine.")
        );
        Scene(k,
            B("{captain}, can we stop somewhere with a fire tonight? A proper one?"),
            C("You'll have your fire when we're out of here."),
            B("Promises, promises.")
        );
        Scene(k,
            W("Swap you my boots for your cloak, {bard}."),
            B("Your boots smell like a tannery fell in a bog."),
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
            B("Not me."),
            M("*coughs*")
        );
        Scene(k,
            B("Did anyone else hear that dripping? It's in time with nothing."),
            M("It's water, {bard}. It doesn't keep time."),
            B("Everything keeps time if you listen properly.")
        );
        Scene(k,
            W("When this is done I'm buying a farm. Goats. Lots of goats."),
            C("You said that last year."),
            W("And I meant it last year, too.")
        );
        Scene(k,
            M("My spellbook's getting damp down here."),
            B("Mine's getting damp too."),
            M("You don't have a spellbook."),
            B("I meant my socks. Same principle.")
        );
        Scene(k,
            B("Which of you said they knew the way?"),
            W("{captain} did."),
            C("I said I knew A way.")
        );
        Scene(k,
            W("Wager you a gold piece I get the next kill."),
            M("Done."),
            B("I'll hold the bets. For a small fee.")
        );
        Scene(k,
            C("Everyone still got all their fingers?"),
            W("Last I counted."),
            B("I've got eleven. Is that bad?"),
            C("Count again, {bard}.")
        );
    }

    private static void StoryScenes()
    {
        const SceneKind k = SceneKind.Story;

        Scene(k,
            W("Did I ever tell you about the ettin at Vesper?"),
            B("Twice."),
            W("Well, it was three heads by the end of the second telling.")
        );
        Scene(k,
            C("First time I came down a dungeon, I lost my sword on the stairs."),
            M("How?"),
            C("Dropped it running from a bat. A single bat."),
            W("Ha! Our fearless leader.")
        );
        Scene(k,
            B("My mother sang at the court in Britain once. Lord British clapped."),
            M("Did he really?"),
            B("Well. He was clapping. Possibly at a fly.")
        );
        Scene(k,
            M("I studied at the Lycaeum for six years."),
            W("And now you're here, in a hole, with us."),
            M("Every day I ask myself the same question.")
        );
        Scene(k,
            W("I grew up in Minoc. Miners' town."),
            B("That explains the knuckles."),
            W("And the temper. Keep talking.")
        );
        Scene(k,
            C("I met {warrior} in a tavern brawl in Jhelom."),
            W("I was winning."),
            C("You were under a table."),
            W("Tactically.")
        );
        Scene(k,
            B("There's a song about a band that went into a dungeon and never came out."),
            M("Lovely. Very encouraging."),
            B("The last verse is cheerful! They became ghosts and haunted a brewery.")
        );
        Scene(k,
            M("I once saw a gate open onto nothing. Just grey, forever."),
            W("What did you do?"),
            M("Closed it. Very quickly.")
        );
        Scene(k,
            W("My father said a sword's only as good as the arm swinging it."),
            B("And your arm?"),
            W("Not as good as the sword, some days.")
        );
        Scene(k,
            C("We were five once, you know. Before you two joined."),
            B("What happened to the others?"),
            C("One married. One retired. Don't ask about the third.")
        );
        Scene(k,
            B("Have you been to Skara Brae? Pretty little island."),
            M("I've studied there. The mages there are... particular."),
            B("I played in the square once. Got paid in fish.")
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
            B("Are we lost?"),
            C("No."),
            B("Are we a little bit lost?"),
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
            B("With what?"),
            M("A little chalk. I'm not a barbarian.")
        );
        Scene(k,
            B("I think we've passed this rock before."),
            W("All the rocks look the same."),
            B("This one looks like a frog."),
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
            B("Hold still, I've nearly got it."),
            W("Ow. Ow! That's not still, that's stabbing."),
            B("It's called a needle, you great baby.")
        );
        Scene(k,
            M("Anyone else's ears still ringing?"),
            W("What?"),
            M("Exactly.")
        );
        Scene(k,
            C("Two minutes. Then we move."),
            B("Can it be three?"),
            C("It's two now that you've asked.")
        );
        Scene(k,
            W("Pass me a bandage."),
            B("That's my last clean one."),
            W("Then pass me a dirty one, I'm not proud.")
        );
        Scene(k,
            M("I need a moment to clear my head. All the words are tangled."),
            C("Take it. We'll need you sharp.")
        );
        Scene(k,
            B("Rest your feet. I'll play something soft."),
            W("Nothing about death, please."),
            B("All the good ones are about death.")
        );
    }

    private static void AfterFightScenes()
    {
        Scene(SceneKind.Won,
            W("That's how it's done!"),
            C("Don't get cocky. Check your kit.")
        );
        Scene(SceneKind.Won,
            B("Not a scratch on me."),
            W("Because you were hiding behind me."),
            B("Strategically positioned behind you.")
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
            B("Whole, and humming."),
            M("Whole, if a little singed.")
        );
        Scene(SceneKind.Won,
            B("That one's going in the song."),
            W("Make me taller in it.")
        );
        Scene(SceneKind.Won,
            M("Barely needed a spell for that one."),
            W("Barely needed you, then."),
            M("Say that again next time something breathes fire.")
        );

        Scene(SceneKind.HardWon,
            W("That... was closer than I'd like."),
            C("Closer than I'd like too. Bind up."),
            B("I'm on it.")
        );
        Scene(SceneKind.HardWon,
            B("I've used half my bandages on that."),
            C("Then it was worth half your bandages. Rest."),
            B("Easy for you to say.")
        );
        Scene(SceneKind.HardWon,
            M("I'm nearly out of mana. Give me a minute."),
            W("Take five. I'll stand watch."),
            C("We'll all take five.")
        );
        Scene(SceneKind.HardWon,
            W("I'll feel that one in the morning."),
            B("You'll feel it in an hour. Sit down, let me look.")
        );
        Scene(SceneKind.HardWon,
            C("Well fought. Everyone. That could have gone badly."),
            M("It nearly did."),
            C("Nearly is a fine word. It means we're still here.")
        );

        Scene(SceneKind.BigKill,
            W("A {arg}! We killed a {arg}!"),
            B("I'll need a bigger lute for this song."),
            C("Quiet. Its friends might be listening.")
        );
        Scene(SceneKind.BigKill,
            M("Do you know how rare a {arg} is? I'd love to study it."),
            W("Study it from over there. It might twitch."),
            M("It won't. I made sure.")
        );
        Scene(SceneKind.BigKill,
            C("A {arg}. That's a story for the tavern."),
            B("I'll tell it. You'll all be ten feet tall."),
            W("Eleven.")
        );
        Scene(SceneKind.BigKill,
            B("Did that really just happen? A {arg}?"),
            W("Pinch me."),
            M("Happily.")
        );

        // {arg} is the one who fell. They never speak in these: the scene is about them.
        Scene(SceneKind.Mourn,
            C("{arg}, you gave us a scare."),
            B("Don't do that again, {arg}. My nerves can't take it.")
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
            B("I'll leave that part out of the song, {arg}. Nobody needs to know."),
            W("Put it in. It was a fine death, as deaths go.")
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
            B("I'm not ashamed to say I ran the fastest."),
            W("You should be."),
            B("I'm not. I'm alive.")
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
            B("I like living. Living's grand.")
        );

        Scene(SceneKind.Grumble,
            W("All that for a handful of coppers?"),
            C("We're not here for the gold."),
            W("You're not. I am.")
        );
        Scene(SceneKind.Grumble,
            M("Not a single reagent on it. What do these things eat?"),
            B("Adventurers, mostly.")
        );
        Scene(SceneKind.Grumble,
            B("Who's carrying the loot?"),
            W("What loot?"),
            B("...Exactly.")
        );
        Scene(SceneKind.Grumble,
            W("Do you think they ever carry anything useful?"),
            M("Once I found a book. It was a cookbook."),
            W("Any good?"),
            M("Mostly recipes for adventurer.")
        );
        Scene(SceneKind.Grumble,
            C("Anything worth keeping?"),
            B("A rusty spoon."),
            C("Keep it. We'll need it for the soup.")
        );
    }
}
