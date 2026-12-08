using System;
using System.Collections.Generic;
using ModernUO.CodeGeneratedEvents;
using Server.Collections;
using Server.Engines.Companions;
using Server.Mobiles;

namespace Server.Engines.Bands;

/// <summary>
/// One band's voice. Driven by the captain's AI, so it only runs while a player is near enough to
/// wake the band. Out of a fight the band chats, tells stories and argues over the route; in one
/// it shouts calls, insults and encouragement; after one it talks it over. It greets and warns
/// passing players, and the captain answers a few questions. Nothing here is saved: a restart
/// only forgets the tally.
/// </summary>
public sealed class BandVoice
{
    // Out of a fight: something said every so often while a player is listening.
    private const int IdleMinMs = 20000;
    private const int IdleMaxMs = 40000;
    private const double SceneChance = 0.55;
    private const int ListenRange = 18;

    // In a fight: a call, insult or cheer every few seconds.
    private const int FightCallMinMs = 5000;
    private const int FightCallMaxMs = 9000;

    // A fight is over once nobody in the band has fought for this long.
    private const int FightSettleMs = 3000;
    private const int HardFightMs = 60000;
    private const double HardFightHealth = 0.5;
    private const int BigKillFame = 10000;

    // Conversations: speakers must be this close to the captain; lines are paced by their length.
    private const int SceneReach = 12;
    private const int SceneStartDelayMs = 2500;
    private const int SceneLineBaseMs = 2200;
    private const int SceneMsPerChar = 45;

    // Leading: how often the captain repeats themselves.
    private const int MoveOnCooldownMs = 45000;
    private const int StragglerCooldownMs = 30000;
    private const int BlockedCooldownMs = 20000;
    private const int YieldCooldownMs = 30000;

    // Players: greeted once in a while, warned of the worst thing nearby, answered close up.
    private const int GreetRange = 10;
    private const int GreetMemoryMs = 600000;
    private const int GreetDelayMs = 1500;
    private const int WarnDelayMs = 3500;
    private const double WarnChance = 0.4;
    private const int ThreatRange = 20;
    private const int NotableFame = 2000;
    private const int HearRange = 4;
    private const int AnswerCooldownMs = 2500;
    private const int MaxHeardLength = 256;

    private readonly BandCaptain _captain;

    private long _nextIdle;
    private long _nextFightCall;
    private long _nextMoveOn;
    private long _nextStraggler;
    private long _nextBlocked;
    private long _nextYield;
    private long _nextAnswer;
    private bool _restCalled;

    // The conversation being played.
    private SceneLine[] _scene;
    private int _sceneAt;
    private long _nextSceneLine;
    private string _sceneArg;

    // The fight in progress.
    private bool _fighting;
    private long _fightStart;
    private long _quietSince;
    private int _fightKills;
    private string _bigKill;
    private int _bigKillFame;
    private bool _retreated;
    private BaseCompanion _mourn;

    // Since the band mustered.
    private string _worstFoe;
    private int _worstFoeFame;

    private readonly Dictionary<Mobile, long> _greeted = [];
    private Mobile _toGreet;
    private long _greetAt;
    private Mobile _toWarn;
    private long _warnAt;

    public BandVoice(BandCaptain captain)
    {
        _captain = captain;
        _nextIdle = Core.TickCount + Utility.RandomMinMax(IdleMinMs / 2, IdleMinMs);
    }

    /// <summary>Kills since the band mustered.</summary>
    public int Kills { get; private set; }

    public bool InScene => _scene != null;

    private CompanionParty Party => CompanionSystem.GetParty(_captain);

    // ---------- The beat ----------

    /// <summary>Called on every think of the captain's AI.</summary>
    public void Think()
    {
        if (_captain.Deleted || !_captain.Alive)
        {
            return;
        }

        var now = Core.TickCount;

        if (IsBandFighting())
        {
            if (!_fighting)
            {
                BeginFight(now);
            }

            _quietSince = 0;
            ThinkFight(now);
            return;
        }

        if (_fighting)
        {
            if (_quietSince == 0)
            {
                _quietSince = now;
                return;
            }

            if (now - _quietSince < FightSettleMs)
            {
                return;
            }

            EndFight(now);
        }

        if (_scene != null)
        {
            PlayScene(now);
            return;
        }

        if (ThinkMourning(now) || ThinkPlayers(now))
        {
            return;
        }

        ThinkIdle(now);
    }

    private bool IsBandFighting()
    {
        if (_captain.Combatant != null || Party is { IsRetreating: true })
        {
            return true;
        }

        if (Party is { } party)
        {
            foreach (var member in party.Members)
            {
                if (CompanionParty.IsFighting(member) && member.Combatant != null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    // ---------- Fights ----------

    private void BeginFight(long now)
    {
        StopScene();
        _fighting = true;
        _fightStart = now;
        _fightKills = 0;
        _bigKill = null;
        _bigKillFame = 0;
        _retreated = false;
        _restCalled = false;
        _nextFightCall = now + Utility.RandomMinMax(FightCallMinMs / 2, FightCallMinMs);
    }

    /// <summary>A call, insult or cheer from someone in the thick of it.</summary>
    private void ThinkFight(long now)
    {
        if (now - _nextFightCall < 0 || Party is not { } party)
        {
            return;
        }

        _nextFightCall = now + Utility.RandomMinMax(FightCallMinMs, FightCallMaxMs);

        var speaker = PickFighter(party);
        var roll = Utility.RandomDouble();

        if (speaker == null)
        {
            if (_captain.Combatant is { } foe && roll < 0.5)
            {
                CaptainSays(BandSpeech.Taunt(CompanionSpeech.KindOf(foe)));
            }

            return;
        }

        string line;

        if (roll < 0.45 && speaker.Combatant is { } target)
        {
            line = BandSpeech.Taunt(CompanionSpeech.KindOf(target));
        }
        else if (roll < 0.8)
        {
            line = BandSpeech.FightCall(speaker.Role);
        }
        else
        {
            line = BandSpeech.Format(BandSpeech.Line(BandLine.Encourage), _captain, BandmateOf(party, speaker));
        }

        speaker.SayForBand(BandSpeech.Format(line, _captain), true);
    }

    private static BaseCompanion PickFighter(CompanionParty party)
    {
        using var fighters = PooledRefList<BaseCompanion>.Create();

        foreach (var member in party.Members)
        {
            if (CompanionParty.IsFighting(member) && member.Combatant != null)
            {
                fighters.Add(member);
            }
        }

        return fighters.Count > 0 ? fighters[Utility.Random(fighters.Count)] : null;
    }

    /// <summary>Anyone else in the band who's up and about, the captain included.</summary>
    private string BandmateOf(CompanionParty party, BaseCompanion speaker)
    {
        using var names = PooledRefList<string>.Create();
        names.Add(_captain.Name);

        foreach (var member in party.Members)
        {
            if (member != speaker && CompanionParty.IsFighting(member))
            {
                names.Add(member.Name);
            }
        }

        return names[Utility.Random(names.Count)];
    }

    private void EndFight(long now)
    {
        _fighting = false;
        _quietSince = 0;
        _nextIdle = now + Utility.RandomMinMax(IdleMinMs, IdleMaxMs);

        // Someone came back from the dead during the fight: that's what the band talks about.
        if (_mourn != null)
        {
            return;
        }

        var kind = AfterFightScene(now);

        if (kind == SceneKind.Count)
        {
            return;
        }

        if (!StartScene(kind, kind == SceneKind.BigKill ? _bigKill : null, now + SceneStartDelayMs) &&
            kind == SceneKind.Retreated)
        {
            CaptainSays(BandSpeech.Line(BandLine.Regroup));
        }
    }

    private SceneKind AfterFightScene(long now)
    {
        if (_retreated)
        {
            return SceneKind.Retreated;
        }

        if (_fightKills == 0)
        {
            return SceneKind.Count;
        }

        if (_bigKill != null && Utility.RandomDouble() < 0.7)
        {
            return SceneKind.BigKill;
        }

        if (now - _fightStart >= HardFightMs || BandIsHurting())
        {
            return Utility.RandomDouble() < 0.7 ? SceneKind.HardWon : SceneKind.Count;
        }

        return Utility.RandomDouble() switch
        {
            < 0.35 => SceneKind.Won,
            < 0.55 => SceneKind.Grumble,
            _      => SceneKind.Count
        };
    }

    private bool BandIsHurting()
    {
        if (_captain.Hits < _captain.HitsMax * HardFightHealth)
        {
            return true;
        }

        if (Party is { } party)
        {
            foreach (var member in party.Members)
            {
                if (CompanionParty.IsInWorld(member) && (member.IsDeadPet || member.Hits < member.HitsMax * HardFightHealth))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public void OnKill(BaseCreature victim)
    {
        Kills++;
        _fightKills++;

        var name = CompanionSpeech.BareName(victim.Name);

        if (victim.Fame >= BigKillFame && victim.Fame > _bigKillFame)
        {
            _bigKill = name;
            _bigKillFame = victim.Fame;
        }

        if (victim.Fame > _worstFoeFame)
        {
            _worstFoe = name;
            _worstFoeFame = victim.Fame;
        }
    }

    // ---------- Members falling and rising ----------

    public void OnMemberRevived(BaseCompanion member) => _mourn = member;

    /// <summary>Once the fighting's over, the band makes something of a member coming back from the dead.</summary>
    private bool ThinkMourning(long now)
    {
        var member = _mourn;

        if (member == null)
        {
            return false;
        }

        _mourn = null;

        var seat = SeatOf(member.Role);
        return !member.Deleted && !member.IsDeadPet && StartScene(SceneKind.Mourn, member.Name, now + SceneStartDelayMs, seat);
    }

    // ---------- Leading ----------

    public void OnEngage(Mobile foe)
    {
        if (Utility.RandomDouble() < 0.6)
        {
            CaptainSays(BandSpeech.Line(BandLine.Engage), CompanionSpeech.BareName(foe.Name));
        }
    }

    public void OnRetreat()
    {
        _retreated = true;
        StopScene();
        CaptainSays(BandSpeech.Line(BandLine.Retreat));
    }

    /// <summary>The band is out through an exit, having fled.</summary>
    public void OnEscaped()
    {
        StopScene();
        CaptainSays(BandSpeech.Line(BandLine.Escaped));
    }

    /// <summary>Outside, the dead raised and the wounds bound.</summary>
    public void OnPatchedUp() => CaptainSays(BandSpeech.Line(BandLine.PatchedUp));

    /// <summary>Back in through the exit they fled by.</summary>
    public void OnBackIn()
    {
        _retreated = false;
        CaptainSays(BandSpeech.Line(BandLine.BackIn));
    }

    public void OnYield(Mobile foe)
    {
        var now = Core.TickCount;

        if (now - _nextYield >= 0)
        {
            _nextYield = now + YieldCooldownMs;
            CaptainSays(BandSpeech.Line(BandLine.Yield), CompanionSpeech.BareName(foe.Name));
        }
    }

    /// <summary>The band stops to heal. Said once per stop.</summary>
    public void OnResting()
    {
        if (_restCalled || _scene != null)
        {
            return;
        }

        _restCalled = true;

        if (Utility.RandomBool() || !StartScene(SceneKind.Rest, null, Core.TickCount + SceneStartDelayMs))
        {
            CaptainSays(BandSpeech.Line(BandLine.Rest));
        }
    }

    public void OnStraggler(BaseCompanion member)
    {
        var now = Core.TickCount;

        if (now - _nextStraggler >= 0 && _scene == null)
        {
            _nextStraggler = now + StragglerCooldownMs;
            CaptainSays(BandSpeech.Line(BandLine.Straggler), member.Name);
        }
    }

    /// <summary>The captain sets off for the next spawner.</summary>
    public void OnMoveOn()
    {
        _restCalled = false;

        var now = Core.TickCount;

        if (now - _nextMoveOn < 0 || _scene != null || !IsListened())
        {
            return;
        }

        _nextMoveOn = now + MoveOnCooldownMs;

        var roll = Utility.RandomDouble();

        if (roll < 0.25)
        {
            StartScene(SceneKind.Route, null, now);
        }
        else if (roll < 0.5)
        {
            CaptainSays(BandSpeech.Line(BandLine.MoveOn));
        }
    }

    /// <summary>A player is standing in the captain's way.</summary>
    public void OnBlocked(Mobile player)
    {
        var now = Core.TickCount;

        if (now - _nextBlocked >= 0)
        {
            _nextBlocked = now + BlockedCooldownMs;
            CaptainSays(BandSpeech.Line(BandLine.Blocked), player: player.Name);
        }
    }

    // ---------- Idle talk ----------

    private void ThinkIdle(long now)
    {
        if (now - _nextIdle < 0)
        {
            return;
        }

        _nextIdle = now + Utility.RandomMinMax(IdleMinMs, IdleMaxMs);

        // A companion has just spoken up on their own: let it breathe.
        if (!IsListened() || Party is not { } party || now - party.NextChatter < 0)
        {
            return;
        }

        if (Utility.RandomDouble() < SceneChance &&
            StartScene(Utility.RandomDouble() < 0.6 ? SceneKind.Banter : SceneKind.Story, null, now))
        {
            return;
        }

        if (Utility.RandomBool())
        {
            CaptainSays(BandSpeech.Line(BandLine.CaptainIdle));
        }
        else
        {
            PickNear(party)?.Speak(SpeechContext.IdleDungeon);
        }
    }

    private bool IsListened()
    {
        foreach (var m in _captain.Map.GetMobilesInRange<PlayerMobile>(_captain.Location, ListenRange))
        {
            if (IsAudience(m))
            {
                return true;
            }
        }

        return false;
    }

    // Staff walking about hidden aren't an audience.
    private static bool IsAudience(Mobile m) => !m.Deleted && (!m.Hidden || m.AccessLevel == AccessLevel.Player);

    private BaseCompanion PickNear(CompanionParty party)
    {
        using var near = PooledRefList<BaseCompanion>.Create();

        foreach (var member in party.Members)
        {
            if (CompanionParty.IsFighting(member) && member.InRange(_captain, SceneReach))
            {
                near.Add(member);
            }
        }

        return near.Count > 0 ? near[Utility.Random(near.Count)] : null;
    }

    // ---------- Conversations ----------

    /// <summary>
    /// Starts a conversation of <paramref name="kind"/> at <paramref name="at"/>. False when nobody
    /// fit to say it is near, or a conversation is already going.
    /// </summary>
    private bool StartScene(SceneKind kind, string arg, long at, BandSeat? exclude = null)
    {
        if (_scene != null)
        {
            return false;
        }

        var scene = BandSpeech.Scene(kind, seat => seat != exclude && CanSpeak(seat));

        if (scene == null)
        {
            return false;
        }

        _scene = scene;
        _sceneAt = 0;
        _sceneArg = arg;
        _nextSceneLine = at;

        // Hush the companions' own idle talk until it's over.
        if (Party is { } party)
        {
            party.NextChatter = Math.Max(party.NextChatter, at + 30000);
        }

        return true;
    }

    private void PlayScene(long now)
    {
        if (now - _nextSceneLine < 0)
        {
            return;
        }

        var line = _scene[_sceneAt];

        if (!CanSpeak(line.Seat))
        {
            StopScene();
            return;
        }

        var text = BandSpeech.Format(line.Text, _captain, _sceneArg);

        if (line.Seat == BandSeat.Captain)
        {
            _captain.Say(text);
        }
        else
        {
            MemberAt(line.Seat).SayForBand(text, false);
        }

        if (++_sceneAt >= _scene.Length)
        {
            StopScene();

            if (Party is { } party)
            {
                party.NextChatter = now + Utility.RandomMinMax(15000, 25000);
            }

            return;
        }

        _nextSceneLine = now + SceneLineBaseMs + text.Length * SceneMsPerChar;
    }

    private void StopScene()
    {
        _scene = null;
        _sceneArg = null;
    }

    private bool CanSpeak(BandSeat seat)
    {
        if (seat == BandSeat.Captain)
        {
            return _captain.Alive;
        }

        var member = MemberAt(seat);
        return CompanionParty.IsFighting(member) && member.InRange(_captain, SceneReach);
    }

    private BaseCompanion MemberAt(BandSeat seat) =>
        seat switch
        {
            BandSeat.Warrior => Party?[CompanionRole.Warrior],
            BandSeat.Cutthroat => Party?[CompanionRole.Bard],
            BandSeat.Mage    => Party?[CompanionRole.Mage],
            _                => null
        };

    private static BandSeat SeatOf(CompanionRole role) =>
        role switch
        {
            CompanionRole.Warrior => BandSeat.Warrior,
            CompanionRole.Bard    => BandSeat.Cutthroat,
            _                     => BandSeat.Mage
        };

    // ---------- Players ----------

    /// <summary>A player moved near the captain: one coming into view is greeted, now and then.</summary>
    public void OnPlayerMoved(Mobile player, Point3D oldLocation)
    {
        if (_toGreet != null || !IsAudience(player) || !_captain.InRange(player, GreetRange) ||
            Utility.InRange(oldLocation, _captain.Location, GreetRange))
        {
            return;
        }

        var now = Core.TickCount;

        if (_greeted.TryGetValue(player, out var at) && now - at < GreetMemoryMs)
        {
            return;
        }

        _toGreet = player;
        _greetAt = now + GreetDelayMs;
    }

    private bool ThinkPlayers(long now)
    {
        if (_toWarn != null && now - _warnAt >= 0)
        {
            var player = _toWarn;
            _toWarn = null;

            if (player.Alive && _captain.InRange(player, GreetRange + 4))
            {
                Warn(player, false);
                return true;
            }
        }

        if (_toGreet == null || now - _greetAt < 0)
        {
            return false;
        }

        var greeted = _toGreet;
        _toGreet = null;

        if (greeted.Deleted || greeted.Map != _captain.Map || !_captain.InRange(greeted, GreetRange + 4))
        {
            return false;
        }

        Remember(greeted, now);

        if (!greeted.Alive)
        {
            CaptainSays(BandSpeech.Line(BandLine.GreetGhost));
            return true;
        }

        var member = Utility.RandomDouble() < 0.4 && Party is { } party ? PickNear(party) : null;

        if (member != null)
        {
            member.SayForBand(BandSpeech.Format(BandSpeech.Line(BandLine.MemberGreet), _captain, player: greeted.Name), true);
        }
        else
        {
            CaptainSays(BandSpeech.Line(BandLine.Greet), player: greeted.Name);
        }

        if (Utility.RandomDouble() < WarnChance)
        {
            _toWarn = greeted;
            _warnAt = now + WarnDelayMs;
        }

        return true;
    }

    private void Remember(Mobile player, long now)
    {
        _greeted[player] = now;

        if (_greeted.Count < 32)
        {
            return;
        }

        using var stale = PooledRefList<Mobile>.Create();

        foreach (var (m, at) in _greeted)
        {
            if (m.Deleted || now - at >= GreetMemoryMs)
            {
                stale.Add(m);
            }
        }

        foreach (var m in stale)
        {
            _greeted.Remove(m);
        }
    }

    /// <summary>
    /// Warns <paramref name="player"/> of the worst thing near them. When nothing nearby is worth
    /// a warning, says so only if asked.
    /// </summary>
    private void Warn(Mobile player, bool asked)
    {
        var threat = FindThreat(player);

        if (threat != null)
        {
            CaptainSays(
                BandSpeech.Line(BandLine.Warn),
                CompanionSpeech.BareName(threat.Name),
                player.Name,
                BandSpeech.DirectionWord(player.GetDirectionTo(threat))
            );
        }
        else if (asked)
        {
            CaptainSays(BandSpeech.Line(BandLine.AllClear), player: player.Name);
        }
    }

    private BaseCreature FindThreat(Mobile player)
    {
        BaseCreature worst = null;

        foreach (var bc in player.Map.GetMobilesInRange<BaseCreature>(player.Location, ThreatRange))
        {
            if (bc.Alive && !bc.Controlled && !bc.Summoned && !bc.Blessed && bc.Fame >= NotableFame &&
                (worst == null || bc.Fame > worst.Fame) && !BandRules.IsBandMember(bc) && _captain.IsEnemy(bc))
            {
                worst = bc;
            }
        }

        return worst;
    }

    // ---------- Talking with players ----------

    private enum Topic
    {
        Hire,
        Who,
        Farewell,
        News,
        Danger,
        Thanks,
        Help,
        Trade,
        Hail
    }

    // Checked in order, as whole words or phrases: "who's for hire" is about hiring, not names,
    // and "safe travels" is a goodbye, not a question about danger.
    private static readonly (Topic Topic, string[] Phrases)[] _topics =
    [
        (Topic.Hire, ["hire", "hiring", "join", "recruit", "come with me", "follow me", "travel with", "work for me"]),
        (Topic.Who, ["who are you", "who're you", "your name", "who leads", "who is in charge", "whose band", "what band", "who are they"]),
        (Topic.Farewell, ["farewell", "bye", "goodbye", "good bye", "fare well", "safe travels", "see you"]),
        (Topic.News, ["news", "how goes", "how goes it", "how fares", "any luck", "how many", "kills", "tally", "how is the hunt"]),
        (Topic.Danger, ["danger", "dangerous", "beware", "ahead", "monsters", "safe", "what lurks", "anything nasty", "threat", "warn", "what's down", "whats down"]),
        (Topic.Thanks, ["thank", "thanks", "thank you", "cheers", "much obliged"]),
        (Topic.Help, ["help", "heal me", "aid", "assist", "rescue"]),
        (Topic.Trade, ["buy", "sell", "trade", "vendor", "wares", "reagents for sale"]),
        (Topic.Hail, ["hail", "hello", "greetings", "well met", "good day", "good morrow", "hi", "hey", "howdy", "evening", "morning"])
    ];

    /// <summary>
    /// A player spoke near the captain. Answered if they're close, or if they named the captain or
    /// the band, and it's about something the captain will talk about.
    /// </summary>
    public bool OnHeard(Mobile player, string speech)
    {
        if (!player.Alive || player.Map != _captain.Map || string.IsNullOrWhiteSpace(speech))
        {
            return false;
        }

        var text = Normalise(speech);
        var addressed = _captain.InRange(player, HearRange) ||
                        _captain.InRange(player, _captain.RangePerception) &&
                        (HasPhrase(text, "captain") || HasPhrase(text, "band") || HasPhrase(text, Normalise(_captain.Name).Trim()));

        if (!addressed || !TryGetTopic(text, out var topic))
        {
            return false;
        }

        var now = Core.TickCount;

        if (now - _nextAnswer < 0)
        {
            return true;
        }

        _nextAnswer = now + AnswerCooldownMs;
        Remember(player, now);

        if (_fighting)
        {
            CaptainSays(Utility.RandomBool() ? "Not now, friend! Bit busy!" : "Later! Can't you see we're fighting?");
            return true;
        }

        StopScene();
        Answer(player, topic);
        return true;
    }

    private void Answer(Mobile player, Topic topic)
    {
        var name = player.Name;

        switch (topic)
        {
            case Topic.Hire:
                {
                    CaptainSays(BandSpeech.Line(BandLine.AnswerHire), player: name);
                    break;
                }
            case Topic.Who:
                {
                    CaptainSays(BandSpeech.Line(BandLine.AnswerWho), player: name);
                    break;
                }
            case Topic.News:
                {
                    if (Kills == 0)
                    {
                        CaptainSays(BandSpeech.Line(BandLine.AnswerNewsQuiet), player: name);
                    }
                    else
                    {
                        CaptainSays(BandSpeech.Line(BandLine.AnswerNews), Kills.ToString(), name, foe: _worstFoe);
                    }

                    break;
                }
            case Topic.Danger:
                {
                    Warn(player, true);
                    break;
                }
            case Topic.Thanks:
                {
                    CaptainSays(BandSpeech.Line(BandLine.AnswerThanks), player: name);
                    break;
                }
            case Topic.Help:
                {
                    CaptainSays(BandSpeech.Line(BandLine.AnswerHelp), player: name);
                    break;
                }
            case Topic.Trade:
                {
                    CaptainSays(BandSpeech.Line(BandLine.AnswerTrade), player: name);
                    break;
                }
            case Topic.Farewell:
                {
                    CaptainSays(BandSpeech.Line(BandLine.Farewell), player: name);
                    break;
                }
            default:
                {
                    CaptainSays(BandSpeech.Line(BandLine.Greet), player: name);
                    break;
                }
        }
    }

    private static bool TryGetTopic(string text, out Topic topic)
    {
        foreach (var (t, phrases) in _topics)
        {
            foreach (var phrase in phrases)
            {
                if (HasPhrase(text, phrase))
                {
                    topic = t;
                    return true;
                }
            }
        }

        topic = default;
        return false;
    }

    /// <summary>Lower case, letters and apostrophes only, one space between words and one either end.</summary>
    internal static string Normalise(string speech)
    {
        if (speech.Length > MaxHeardLength)
        {
            speech = speech[..MaxHeardLength];
        }

        Span<char> buffer = stackalloc char[speech.Length + 2];
        var length = 0;
        buffer[length++] = ' ';

        foreach (var c in speech)
        {
            if (char.IsLetter(c) || c == '\'')
            {
                buffer[length++] = char.ToLowerInvariant(c);
            }
            else if (buffer[length - 1] != ' ')
            {
                buffer[length++] = ' ';
            }
        }

        if (buffer[length - 1] != ' ')
        {
            buffer[length++] = ' ';
        }

        return new string(buffer[..length]);
    }

    /// <summary>Whole words only: "hi" is in "hi there" but not in "this".</summary>
    internal static bool HasPhrase(string normalised, string phrase) =>
        phrase.Length > 0 && normalised.Contains($" {phrase} ", StringComparison.Ordinal);

    /// <summary>What a player's words are about, as the captain hears them, or null.</summary>
    public static string TopicOf(string speech) => TryGetTopic(Normalise(speech), out var topic) ? topic.ToString() : null;

    // ---------- Saying it ----------

    private void CaptainSays(string line, string arg = null, string player = null, string dir = null, string foe = null)
    {
        if (line != null && _captain.Alive)
        {
            _captain.Say(BandSpeech.Format(line, _captain, arg, player, dir, foe));
        }
    }

    public void Clear()
    {
        StopScene();
        _greeted.Clear();
        _toGreet = null;
        _toWarn = null;
        _mourn = null;
    }

    // ---------- Kills ----------

    /// <summary>Tells a band's voice about its kills, the captain's own and every member's.</summary>
    [OnEvent(nameof(BaseCreature.CreatureDeathEvent))]
    public static void OnCreatureDeath(BaseCreature dead)
    {
        if (BandRules.IsBandMember(dead) || dead.Controlled || dead.Summoned)
        {
            return;
        }

        if (BandRules.CaptainOf(dead.LastKiller) is { } captain)
        {
            captain.Voice.OnKill(dead);
            BandNews.OnKill(captain, dead);
        }
    }
}
