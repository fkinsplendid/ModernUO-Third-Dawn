using System;
using System.Collections.Generic;
using Server.Engines.Companions;
using Server.Mobiles;

namespace Server.Engines.Bands;

/// <summary>
/// The captain's brain: ordinary melee fighting, plus leading. Out of a fight the captain sweeps the
/// level, every spawner, side room and dead end, nearest first, lingering at spawners and glancing
/// into nooks, but waits for stragglers and lets the band rest and heal first.
/// A fight is picked only when the band is ready, and joined whenever anyone in the band is
/// attacked. A foe a player is fighting is given up at once. When the companions read the fight
/// as lost and the band is hurting, the captain calls the retreat and runs, and the band, seeing
/// its employer flee, runs too. Once the level is mapped, long walks follow the map in short hops.
/// A captain left standing alone falls back to the band's marker, where the band raises its dead.
/// </summary>
public sealed class BandCaptainAI : MeleeAI
{
    private const int DwellMinMs = 4000;
    private const int DwellMaxMs = 12000;

    // A sweep goal that isn't a spawner is only looked into: a glance round, and on.
    private const int GlanceMinMs = 500;
    private const int GlanceMaxMs = 1500;
    private const int ArrivalRange = 2;
    private const int StragglerRange = 8;
    private const int StuckTicks = 12;

    // Tiles along the mapped route between the hops handed to the pathfinder: well within its reach.
    private const int HopLength = 8;

    // Walking without getting any closer for this long, the goal is given up, and not tried again
    // for a while. Shuffling along a wall in a dead end moves the captain but gets him nowhere.
    private const int NoProgressMs = 12000;
    private const int AvoidMs = 5 * 60 * 1000;
    private const double RestHealth = 0.7;

    // Outmatched, read by a companion this recently, still counts.
    private const int OutmatchedMemoryMs = 3000;
    private const double RetreatHealth = 0.5;
    private const double LastStandHealth = 0.25;

    // The band's hit points together, fallen counted as none, under this: the fight is lost.
    private const double LosingBandHealth = 0.4;
    private const double PoisonedHealthWeight = 0.5;
    private const int RetreatMs = 8000;
    private const int RegroupMs = 20000;
    private const int YieldPauseMs = 5000;

    private PathFollower _leg;
    private Point3D _legGoal;
    private Point3D _goal;
    private Point3D _lastGoal;
    private bool _hasGoal;
    private long _dwellUntil;
    private Point3D _lastLocation;
    private int _stuck;
    private int _bestDistance;
    private long _progressAt;
    private readonly Dictionary<Point3D, long> _unreachable = [];
    private readonly List<Point3D> _route = [];
    private int _hopIndex;
    private bool _fallingBack;

    private long _retreatUntil;
    private long _regroupUntil;

    // Fleeing for a way off the level, rather than just away.
    private bool _escaping;
    private AdventurerBand.BandExit _escapeExit;

    public BandCaptainAI(BandCaptain captain) : base(captain) => Captain = captain;

    public BandCaptain Captain { get; }

    private CompanionParty Party => CompanionSystem.GetParty(Captain);

    private bool Retreating => Core.TickCount - _retreatUntil < 0;

    private BandVoice Voice => Captain.Voice;

    // A player in the way after this many ticks without moving gets a word.
    private const int BlockedTicks = 3;

    public override bool Think()
    {
        if (Captain.Band is { } band)
        {
            band.ExploreLevel(Mobile);
            band.NoteCaptainAt(Mobile.Location);
        }

        Voice.Think();
        return base.Think();
    }

    // ---------- Out of a fight ----------

    public override bool DoActionWander()
    {
        if (TryJoinBandFight())
        {
            return true;
        }

        // Out through an exit: the band only rests, and the marker brings it back in.
        if (Captain.Band?.IsOutside == true)
        {
            Mobile.Warmode = false;
            _hasGoal = false;
            _leg = null;
            return true;
        }

        if (IsAlone())
        {
            Mobile.Warmode = false;
            FallBack();
            return true;
        }

        if (IsReady() && TryPickFight())
        {
            return true;
        }

        Mobile.Warmode = false;
        Patrol();
        return true;
    }

    /// <summary>Every member of the band has fallen: only the captain is left standing.</summary>
    private bool IsAlone()
    {
        if (Party is not { } party)
        {
            return false;
        }

        var fallen = false;

        foreach (var member in party.Members)
        {
            if (!CompanionParty.IsInWorld(member))
            {
                continue;
            }

            if (!member.IsDeadPet)
            {
                return false;
            }

            fallen = true;
        }

        return fallen;
    }

    /// <summary>
    /// Alone, the captain picks no fights and makes for the band's marker, where the band raises
    /// its dead. He still defends himself on the way.
    /// </summary>
    private void FallBack()
    {
        var band = Captain.Band;

        if (band == null)
        {
            WalkRandomInHome(3, 2, 1);
            return;
        }

        var now = Core.TickCount;

        if (Mobile.InRange(band.Location, ArrivalRange + 1))
        {
            _hasGoal = false;
            _leg = null;
            _progressAt = now;
            Voice.OnResting();
            return;
        }

        if (!_fallingBack || !_hasGoal || _goal != band.Location)
        {
            _fallingBack = true;
            SetGoal(band.Location);
        }

        // Even a dead end doesn't stop him: the way home is planned afresh.
        if (WalkLeg(now) == LegResult.Stuck)
        {
            PlanRoute();
            _leg = null;
            _stuck = 0;
            _progressAt = now;
        }
    }

    public override bool DoActionGuard() => DoActionWander();

    /// <summary>Rested, regrouped and all together: the band can take on something new.</summary>
    private bool IsReady() => Core.TickCount - _regroupUntil >= 0 && !NeedsRest() && FindStraggler() == null;

    private bool TryPickFight()
    {
        if (!AcquireFocusMob(Mobile.RangePerception, Mobile.FightMode, false, false, true))
        {
            return false;
        }

        Engage(Mobile.FocusMob);
        Voice.OnEngage(Mobile.FocusMob);
        return true;
    }

    /// <summary>Anyone in the band attacked, or already fighting: the captain wades in, ready or not.</summary>
    private bool TryJoinBandFight()
    {
        if (Retreating)
        {
            return false;
        }

        var foe = BandFoe(Mobile);

        if (foe == null && Party is { } party)
        {
            foreach (var member in party.Members)
            {
                if (CompanionParty.IsFighting(member) && (foe = BandFoe(member)) != null)
                {
                    break;
                }
            }
        }

        if (foe == null)
        {
            return false;
        }

        Engage(foe);
        return true;
    }

    private Mobile BandFoe(Mobile member)
    {
        var foe = member.Combatant;

        if (IsFairFoe(foe))
        {
            return foe;
        }

        foreach (var info in member.Aggressors)
        {
            if (IsFairFoe(info.Attacker))
            {
                return info.Attacker;
            }
        }

        return null;
    }

    private bool IsFairFoe(Mobile m) =>
        m is { Deleted: false, Alive: true } && m.Map == Mobile.Map && Mobile.InRange(m, Mobile.RangePerception) &&
        Captain.IsEnemy(m) && Mobile.CanBeHarmful(m, false);

    private void Engage(Mobile foe)
    {
        Mobile.Combatant = foe;
        Mobile.FocusMob = foe;
        Action = ActionType.Combat;
        _hasGoal = false;
        _leg = null;
    }

    /// <summary>Anyone in the band, the captain included, below <see cref="RestHealth"/>.</summary>
    private bool NeedsRest()
    {
        if (Mobile.Hits < Mobile.HitsMax * RestHealth)
        {
            return true;
        }

        if (Party is not { } party)
        {
            return false;
        }

        foreach (var member in party.Members)
        {
            if (CompanionParty.IsInWorld(member) && (member.IsDeadPet || member.Hits < member.HitsMax * RestHealth))
            {
                return true;
            }
        }

        return false;
    }

    private BaseCompanion FindStraggler()
    {
        if (Party is not { } party)
        {
            return null;
        }

        foreach (var member in party.Members)
        {
            if (CompanionParty.IsFighting(member) && (member.Map != Mobile.Map || !Mobile.InRange(member, StragglerRange)))
            {
                return member;
            }
        }

        return null;
    }

    // ---------- Patrol ----------

    private void Patrol()
    {
        var now = Core.TickCount;

        if (NeedsRest())
        {
            _progressAt = now;
            Voice.OnResting();
            return;
        }

        if (FindStraggler() is { } straggler)
        {
            _progressAt = now;
            Voice.OnStraggler(straggler);
            return;
        }

        var band = Captain.Band;

        if (band == null)
        {
            WalkRandomInHome(3, 2, 1);
            return;
        }

        // Back on his feet with the band: the patrol starts afresh.
        if (_fallingBack)
        {
            _fallingBack = false;
            _hasGoal = false;
            _leg = null;
        }

        if (!_hasGoal)
        {
            if (now - _dwellUntil < 0)
            {
                return;
            }

            SetGoal(band.NextWaypoint(Mobile, _lastGoal, IsUnreachable));
            Voice.OnMoveOn();
        }

        switch (WalkLeg(now))
        {
            case LegResult.Arrived:
                {
                    Arrive(now);
                    break;
                }
            // Can't get there (a ledge, a locked door, a dead end the pathfinder can't see past):
            // pick somewhere else, and leave this one be for a while.
            case LegResult.Stuck:
                {
                    GiveUpOn(_goal, now);
                    break;
                }
        }
    }

    private enum LegResult
    {
        Walking,
        Arrived,
        Stuck
    }

    private void SetGoal(Point3D goal)
    {
        _goal = goal;
        _hasGoal = true;
        _leg = null;
        PlanRoute();
    }

    /// <summary>The mapped way to the goal, if the level is mapped; otherwise the goal is walked at directly.</summary>
    private void PlanRoute()
    {
        if (Captain.Band?.TryRoute(Mobile.Location, _goal, _route) != true)
        {
            _route.Clear();
        }

        _hopIndex = Math.Min(HopLength, _route.Count - 1);
    }

    private Point3D CurrentHop() => _route.Count > 0 ? _route[_hopIndex] : _goal;

    private bool OnLastHop => _route.Count == 0 || _hopIndex >= _route.Count - 1;

    private void NextHop(long now)
    {
        _hopIndex = Math.Min(_hopIndex + HopLength, _route.Count - 1);
        _bestDistance = int.MaxValue;
        _progressAt = now;
        _stuck = 0;
    }

    /// <summary>A step along the leg to the goal, hop by hop.</summary>
    private LegResult WalkLeg(long now)
    {
        if (Mobile.InRange(_goal, ArrivalRange))
        {
            return LegResult.Arrived;
        }

        var hop = CurrentHop();

        while (!OnLastHop && Mobile.InRange(hop, ArrivalRange))
        {
            NextHop(now);
            hop = CurrentHop();
        }

        if (_leg == null || _legGoal != hop)
        {
            _leg = new PathFollower(Mobile, hop) { Mover = DoMoveImpl };
            _legGoal = hop;
            _stuck = 0;
            _bestDistance = int.MaxValue;
            _progressAt = now;
        }

        if (_leg.Follow(_escaping, ArrivalRange))
        {
            if (OnLastHop)
            {
                return LegResult.Arrived;
            }

            NextHop(now);
            return LegResult.Walking;
        }

        var distance = (int)Mobile.GetDistanceToSqrt(hop);

        if (distance < _bestDistance)
        {
            _bestDistance = distance;
            _progressAt = now;
        }

        if (Mobile.Location == _lastLocation)
        {
            if (++_stuck == BlockedTicks && FindPlayerInTheWay() is { } player)
            {
                Voice.OnBlocked(player);
            }
        }
        else
        {
            _stuck = 0;
        }

        _lastLocation = Mobile.Location;

        return _stuck >= StuckTicks || now - _progressAt >= NoProgressMs ? LegResult.Stuck : LegResult.Walking;
    }

    private void GiveUpOn(Point3D goal, long now)
    {
        _unreachable[goal] = now + AvoidMs;
        Captain.Band?.NoteGaveUp(goal);

        // Straight on to another stop: no dwelling in a dead end.
        Arrive(now);
        _dwellUntil = now;
    }

    private bool IsUnreachable(Point3D point)
    {
        if (!_unreachable.TryGetValue(point, out var until))
        {
            return false;
        }

        if (Core.TickCount - until < 0)
        {
            return true;
        }

        _unreachable.Remove(point);
        return false;
    }

    /// <summary>A player standing right in front of the captain.</summary>
    private Mobile FindPlayerInTheWay()
    {
        var ahead = Mobile.Location;
        int x = ahead.X, y = ahead.Y;
        Movement.Movement.Offset(Mobile.Direction, ref x, ref y);

        foreach (var m in Mobile.Map.GetMobilesAt<PlayerMobile>(new Point2D(x, y)))
        {
            if (m.Alive && !m.Hidden)
            {
                return m;
            }
        }

        return null;
    }

    private void Arrive(long now)
    {
        _lastGoal = _goal;
        _hasGoal = false;
        _leg = null;
        _stuck = 0;
        _dwellUntil = Captain.Band?.IsStop(_goal) != false
            ? now + Utility.RandomMinMax(DwellMinMs, DwellMaxMs)
            : now + Utility.RandomMinMax(GlanceMinMs, GlanceMaxMs);
    }

    /// <summary>A step on the run for the exit; through it on arrival. Cut off, he runs blind.</summary>
    private void Escape()
    {
        var now = Core.TickCount;

        switch (WalkLeg(now))
        {
            case LegResult.Arrived:
                {
                    EndEscape();
                    _retreatUntil = 0;
                    Mobile.Combatant = null;
                    Mobile.FocusMob = null;
                    Action = ActionType.Wander;
                    Captain.Band?.StepOut(_escapeExit);
                    break;
                }
            case LegResult.Stuck:
                {
                    EndEscape();
                    _retreatUntil = now + RetreatMs;
                    break;
                }
        }
    }

    private void EndEscape()
    {
        _escaping = false;
        _hasGoal = false;
        _leg = null;
    }

    // ---------- In a fight ----------

    public override bool DoActionCombat()
    {
        // Running for the exit: no turning back to fight.
        if (_escaping)
        {
            Action = ActionType.Flee;
            return true;
        }

        var foe = Mobile.Combatant;

        // Never a bandmate: a band from before bandmates were protected can still carry one in the save.
        if (BandRules.AreBandmates(Mobile, foe))
        {
            Mobile.Combatant = null;
            Mobile.FocusMob = null;
            Mobile.Warmode = false;
            Action = ActionType.Wander;
            return true;
        }

        if (foe != null && BandRules.IsClaimedByPlayer(foe))
        {
            YieldTo(foe);
            return true;
        }

        if (ShouldRetreat())
        {
            CallRetreat();
            return true;
        }

        return base.DoActionCombat();
    }

    /// <summary>A player took this one on: leave it to them.</summary>
    private void YieldTo(Mobile foe)
    {
        var now = Core.TickCount;

        Mobile.Combatant = null;
        Mobile.FocusMob = null;
        Mobile.Warmode = false;
        Action = ActionType.Wander;
        _regroupUntil = Math.Max(_regroupUntil, now + YieldPauseMs);

        Voice.OnYield(foe);
    }

    /// <summary>
    /// The companions read the fight as lost and the band is hurting, or the captain is close to
    /// falling. Captains don't run from fights they're winning.
    /// </summary>
    private bool ShouldRetreat()
    {
        if (Retreating)
        {
            return false;
        }

        var health = Mobile.Hits / (double)Mobile.HitsMax;

        if (health < LastStandHealth)
        {
            return true;
        }

        var party = Party;

        if (party == null)
        {
            return false;
        }

        // The captain's own count of the losses. The companions' read weighs hit points and blows,
        // not poison, and the fallen read nothing: a pack of poison elementals can kill a band one
        // by one without ever reading as too strong.
        if (IsLosing(party))
        {
            return true;
        }

        return party.LastOutmatched != 0 &&
               Core.TickCount - party.LastOutmatched < OutmatchedMemoryMs &&
               (health < RetreatHealth || HasFallen(party));
    }

    /// <summary>
    /// Half the band down, or the band as a whole badly hurt, a poisoned member counting as worse
    /// off than his hit points say.
    /// </summary>
    internal bool IsLosing(CompanionParty party)
    {
        var members = 0;
        var fallen = 0;
        var hits = Mobile.Poisoned ? Mobile.Hits * PoisonedHealthWeight : Mobile.Hits;
        double max = Mobile.HitsMax;

        foreach (var member in party.Members)
        {
            if (!CompanionParty.IsInWorld(member))
            {
                continue;
            }

            members++;
            max += member.HitsMax;

            if (member.IsDeadPet)
            {
                fallen++;
            }
            else
            {
                hits += member.Poisoned ? member.Hits * PoisonedHealthWeight : member.Hits;
            }
        }

        return (members > 0 && fallen * 2 >= members) || (max > 0 && hits / max < LosingBandHealth);
    }

    private static bool HasFallen(CompanionParty party)
    {
        foreach (var member in party.Members)
        {
            if (CompanionParty.IsInWorld(member) && member.IsDeadPet)
            {
                return true;
            }
        }

        return false;
    }

    private void CallRetreat()
    {
        var now = Core.TickCount;

        _retreatUntil = now + RetreatMs;
        _regroupUntil = now + RegroupMs;
        _hasGoal = false;
        _leg = null;

        Voice.OnRetreat();

        // Make for the nearest way out, as a party in real trouble would, to recover outside.
        if (Captain.Band?.TryFindExit(Mobile.Location, out var exit) == true)
        {
            _escaping = true;
            _escapeExit = exit;
            SetGoal(exit.Inside);
        }

        // One word is enough: the retreat is the whole party's.
        if (Party is { } party)
        {
            foreach (var member in party.Members)
            {
                if (CompanionParty.IsFighting(member) && member.AIObject is CompanionAI ai)
                {
                    ai.OrderRetreat();
                    break;
                }
            }
        }

        Mobile.FocusMob = Mobile.Combatant;
        Action = ActionType.Flee;
    }

    /// <summary>
    /// Runs for the way out, if there is one, and through it; else runs from whatever is nearest
    /// until the retreat is over, then regroups.
    /// </summary>
    public override bool DoActionFlee()
    {
        if (_escaping)
        {
            Escape();
            return true;
        }

        if (!Retreating)
        {
            if (_retreatUntil == 0)
            {
                return base.DoActionFlee();
            }

            _retreatUntil = 0;
            Mobile.Combatant = null;
            Mobile.FocusMob = null;
            Mobile.Warmode = false;
            Action = ActionType.Wander;
            return true;
        }

        var foe = Mobile.FocusMob ?? Mobile.Combatant;

        if (foe is { Deleted: false } && foe.Map == Mobile.Map)
        {
            var away = foe.GetDirectionTo(Mobile);

            if (!DoMove(away | Direction.Running, true))
            {
                DoMove((Direction)(((int)away + 1) & 7) | Direction.Running, true);
            }
        }

        return true;
    }
}
