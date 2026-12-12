using System;
using System.Collections.Generic;
using ModernUO.Serialization;
using Server.Collections;
using Server.Engines.Companions;
using Server.Engines.Spawners;
using Server.Items;
using Server.Logging;
using Server.Mobiles;

namespace Server.Engines.Bands;

/// <summary>
/// Marks where an adventuring band works: placed by staff on a dungeon level, invisible to players.
/// It musters a captain with a warrior, a cut-throat and a mage, gives the captain a patrol through the
/// level's spawners, patches up band ghosts nobody raised, and when the captain falls, sends the
/// rest home and musters a fresh band later.
/// </summary>
[SerializationGenerator(1)]
public partial class AdventurerBand : Item
{
    private const int DefaultLevel = 10;
    private const int DefaultPatrolRange = 30;
    private const int MinLegLength = 5;
    private const int MaxLegLength = 24;
    private const int PathTries = 8;
    private const int LevelHeight = 20;

    // How far above and below the marker the level map reaches. A level on many heights, ramps down
    // into a pit, is covered by a marker halfway between.
    private const int MapHeight = LevelHeight + 5;

    // Tiles of the level explored per call, a captain's think: a few milliseconds at most.
    private const int ExploreBudget = 100;

    // How near a stop or a walker must stand to a mapped tile to be on the map.
    private const int TileReach = 3;

    // How near the captain must come to a patch's goal for the patch to count as swept: in sight of
    // a nook, not standing in it.
    private const int SweepSight = 5;

    // Within this of the marker, the captain is back at camp.
    private const int CampRange = 3;

    // A foe further than this, or gone, no longer counts as a fight.
    private const int FightRange = 16;

    private static readonly ILogger logger = LogFactory.GetLogger(typeof(AdventurerBand));
    private const int PlayerWatchRange = 18;
    private static readonly long WaypointRefreshMs = (long)TimeSpan.FromMinutes(10).TotalMilliseconds;

    [SerializableField(0, setter: "private")]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private BandCaptain _captain;

    // Companion level of every member; the captain is built to match.
    [SerializableField(1)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _level;

    [SerializableField(2)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private int _patrolRange;

    [SerializableField(3)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private DateTime _nextMuster;

    // How keen the band's blades are: the deepest dungeons call for better than plain steel.
    // Taken up when a band musters.
    [SerializableField(4)]
    [SerializedCommandProperty(AccessLevel.GameMaster)]
    private WeaponDamageLevel _weaponGrade;

    // Patrol points: the spawners on this level, where the monsters are. Found afresh after a restart.
    private readonly List<Point3D> _waypoints = [];
    private long _waypointsFoundAt;

    // The walkable tiles of this level, found afresh after a restart or a move.
    private BandLevelMap _levelMap;

    /// <summary>When a great kill by this band can next make news. Forgotten on a restart.</summary>
    internal DateTime NextKillNews { get; set; }

    // When each band ghost died, for those nobody has raised.
    private readonly Dictionary<BaseCompanion, long> _ghostsSince = [];

    // When the band was last seen fighting; 0 when not since the restart.
    private long _lastFightAt;

    [Constructible]
    public AdventurerBand() : base(0x1F1C)
    {
        Visible = false;
        Movable = false;
        _level = DefaultLevel;
        _patrolRange = DefaultPatrolRange;
        BandSystem.Register(this);
    }

    public override string DefaultName => "an adventuring band";

    public CompanionParty Members => CompanionSystem.GetParty(_captain);

    [AfterDeserialization]
    private void AfterDeserialization() => BandSystem.Register(this);

    // ---------- Upkeep ----------

    internal void OnTick()
    {
        if (Deleted || Parent != null || Map == null || Map == Map.Internal)
        {
            return;
        }

        if (_captain?.Deleted != false)
        {
            Captain = null;

            if (Core.Now >= _nextMuster && !IsWatched())
            {
                Muster();
            }

            return;
        }

        if (IsOutside)
        {
            TendOutside(Core.TickCount);
        }
        else if (_captain.Map != Map || !_captain.InRange(Location, _patrolRange + StrayRange))
        {
            // Off the level and not resting outside: a restart while the band was out, or worse.
            // Back to camp with them.
            MoveBand(Location, Map);
        }

        TendMembers();
    }

    /// <summary>Bands arrive out of sight, not in front of a player.</summary>
    private bool IsWatched()
    {
        foreach (var _ in Map.GetMobilesInRange<PlayerMobile>(Location, PlayerWatchRange))
        {
            return true;
        }

        return false;
    }

    /// <summary>Raises a fresh band at the marker.</summary>
    public void Muster()
    {
        Disband();

        var captain = new BandCaptain(this, _level);
        captain.MoveToWorld(Location, Map);
        Captain = captain;

        Recruit(captain, new CompanionWarrior());
        Recruit(captain, new CompanionCutthroat());
        Recruit(captain, new CompanionMage());

        BandRules.GradeWeapons(captain, _weaponGrade);

        if (Members is { } party)
        {
            foreach (var member in party.Members)
            {
                BandRules.GradeWeapons(member, _weaponGrade);
            }
        }

        BandNews.OnSetOut(captain);
    }

    private void Recruit(BandCaptain captain, BaseCompanion member)
    {
        member.Level = _level;

        if (!member.JoinBand(captain))
        {
            member.Delete();
        }
    }

    /// <summary>
    /// Tops up the band's reagents, bandages and potions once it has gone a while without a fight, so
    /// it never runs dry for good but can within a fight. A ghost the band's own healers couldn't raise
    /// is patched up once the fighting is over.
    /// </summary>
    private void TendMembers()
    {
        var party = Members;

        if (party == null)
        {
            return;
        }

        var now = Core.TickCount;
        var fighting = IsFighting(party);
        var patience = (long)BandSystem.GhostPatience.TotalMilliseconds;

        if (fighting)
        {
            _lastFightAt = now;
        }

        var calm = !fighting && (_lastFightAt == 0 || now - _lastFightAt >= (long)BandSystem.RestockCalm.TotalMilliseconds);

        foreach (var member in party.Members)
        {
            if (member == null)
            {
                continue;
            }

            if (!member.IsDeadPet)
            {
                _ghostsSince.Remove(member);

                if (calm)
                {
                    member.RestockForBand();
                }

                continue;
            }

            if (!_ghostsSince.TryGetValue(member, out var since))
            {
                _ghostsSince[member] = now;
            }
            // Back at the marker, the band's camp, the dead are raised as soon as the fighting is over.
            else if (!fighting && (now - since >= patience || _captain.InRange(Location, CampRange)))
            {
                _ghostsSince.Remove(member);
                member.PlaySound(0x214);
                member.FixedEffect(0x376A, 10, 16);
                member.ResurrectPet();
            }
        }
    }

    /// <summary>Anyone in the band, captain included, has a foe.</summary>
    private bool IsFighting(CompanionParty party)
    {
        if (HasLiveFoe(_captain))
        {
            return true;
        }

        foreach (var member in party.Members)
        {
            if (member is { IsDeadPet: false } && HasLiveFoe(member))
            {
                return true;
            }
        }

        return false;
    }

    // A combatant long dead or left behind lingers: only one alive and near is a fight.
    private static bool HasLiveFoe(Mobile m) =>
        m.Combatant is { Deleted: false, Alive: true } foe && foe.Map == m.Map && m.InRange(foe, FightRange);

    /// <summary>The captain is dead: the rest of the band makes for home, and a new one comes in time.</summary>
    internal void OnCaptainFell(BandCaptain captain)
    {
        if (captain != _captain)
        {
            return;
        }

        Captain = null;
        NextMuster = Core.Now + BandSystem.RespawnDelay;
        BandNews.OnLost(captain);

        if (CompanionSystem.GetParty(captain) is { } party)
        {
            using var queue = PooledRefQueue<BaseCompanion>.Create();

            foreach (var member in party.Members)
            {
                if (member != null)
                {
                    queue.Enqueue(member);
                }
            }

            while (queue.Count > 0)
            {
                var member = queue.Dequeue();

                if (!member.IsDeadPet)
                {
                    member.Say(BandSpeech.Format(BandSpeech.Line(BandLine.CaptainDown), captain));
                }

                Timer.StartTimer(TimeSpan.FromSeconds(Utility.RandomMinMax(2, 4)), () => MakeForHome(member));
            }
        }
    }

    private static void MakeForHome(BaseCompanion member)
    {
        if (member.Deleted)
        {
            return;
        }

        if (member.Map != null && member.Map != Map.Internal)
        {
            Effects.SendLocationParticles(
                EffectItem.Create(member.Location, member.Map, EffectItem.DefaultDuration),
                0x3728,
                10,
                10,
                2023
            );
            member.PlaySound(0x1FC);
        }

        member.Delete();
    }

    /// <summary>Sends the current band away for good. The marker stays and musters again later.</summary>
    public void Disband()
    {
        var captain = _captain;
        Captain = null;
        _ghostsSince.Clear();

        if (captain == null)
        {
            return;
        }

        if (CompanionSystem.GetParty(captain) is { } party)
        {
            using var queue = PooledRefQueue<BaseCompanion>.Create();

            foreach (var member in party.Members)
            {
                if (member != null)
                {
                    queue.Enqueue(member);
                }
            }

            while (queue.Count > 0)
            {
                queue.Dequeue().Delete();
            }
        }

        captain.Delete();
    }

    // ---------- Patrol ----------

    /// <summary>
    /// The next stop on the patrol. Once the level is mapped, the band sweeps it: the nearest patch of
    /// it not yet looked into, a spawner's or a nook's (see <see cref="BandLevelMap"/>). Before that,
    /// a spawner on this level a fair walk from <paramref name="walker"/>, not the one just visited
    /// nor one it gave up on, and one the pathfinder can find a way to if any of the few tried can be.
    /// The marker itself when there's nowhere to go.
    /// </summary>
    public Point3D NextWaypoint(Mobile walker, Point3D last, Predicate<Point3D> avoid)
    {
        var now = Core.TickCount;

        if (_waypoints.Count == 0 || now - _waypointsFoundAt >= WaypointRefreshMs)
        {
            FindWaypoints();
            _waypointsFoundAt = now;
        }

        var from = walker.Location;
        using var choices = PooledRefList<Point3D>.Create();

        // With the level mapped, the band sweeps it: on to the nearest corner it hasn't looked into.
        if (_levelMap?.IsUseful == true)
        {
            return _levelMap.TryNextSweepGoal(from, avoid, SweepSight, out var goal) ? goal : Location;
        }

        foreach (var point in _waypoints)
        {
            if (point != last && !avoid(point) && Utility.InRange(from, point, MaxLegLength) &&
                !Utility.InRange(from, point, MinLegLength - 1))
            {
                choices.Add(point);
            }
        }

        // Nothing at a good distance: any spawner but the last.
        if (choices.Count == 0)
        {
            foreach (var point in _waypoints)
            {
                if (point != last && !avoid(point))
                {
                    choices.Add(point);
                }
            }
        }

        if (choices.Count == 0)
        {
            return Location;
        }

        // Dungeon tunnels wind: a stop the pathfinder can't reach would be walked at in a straight
        // line, into the nearest dead end. Try a few at random for one with a known way.
        var first = Utility.Random(choices.Count);

        for (var i = 0; i < PathTries && i < choices.Count; i++)
        {
            var point = choices[(first + i) % choices.Count];

            if (new MovementPath(walker, point).Success)
            {
                return point;
            }
        }

        return choices[first];
    }

    /// <summary>A spawner stop, where the band lingers; the sweep's other goals are only looked into.</summary>
    public bool IsStop(Point3D point) => _waypoints.Contains(point);

    /// <summary>The captain is at <paramref name="p"/>: the nooks in sight of it are swept.</summary>
    internal void NoteCaptainAt(Point3D p)
    {
        if (_levelMap?.IsUseful == true)
        {
            _levelMap.MarkSwept(p, SweepSight);
        }
    }

    /// <summary>The captain couldn't get to <paramref name="goal"/>: it's left out of this sweep.</summary>
    internal void NoteGaveUp(Point3D goal) => _levelMap?.MarkGoalSwept(goal);

    private void FindWaypoints()
    {
        _waypoints.Clear();

        var mapped = _levelMap?.IsUseful == true;

        // Mapped, the map tells this level from the rest, and reaches as high and low as it goes.
        var height = mapped ? MapHeight : LevelHeight;

        foreach (var spawner in Map.GetItemsInRange<BaseSpawner>(Location, _patrolRange))
        {
            // A dungeon's levels lie over and beside each other: height tells this one from the rest.
            if (spawner.Parent != null || Math.Abs(spawner.Z - Z) > height)
            {
                continue;
            }

            // Mapped, a stop is the walkable tile beside the spawner, and one the band can't reach is dropped.
            if (!mapped)
            {
                _waypoints.Add(spawner.Location);
            }
            else if (_levelMap.TryFindTile(spawner.Location, TileReach, out var tile))
            {
                _waypoints.Add(tile);
            }
        }

        if (mapped)
        {
            _levelMap.SetStops(_waypoints);
            FindExits();
        }
    }

    // ---------- Escape ----------

    // How far past its patrol the captain may be before he's taken to be lost off the level.
    private const int StrayRange = 20;

    // Outside, the band catches its breath this long before the dead are raised and the wounds bound.
    private const int PatchUpMs = 20000;

    /// <summary>A way off the level: the teleporter's tile on the level, and where it leads.</summary>
    public readonly record struct BandExit(Point3D Inside, Point3D Outside, Map Map);

    // The ways off this level, found with the stops, and the stairs off it, found with the map.
    private readonly List<BandExit> _exits = [];
    private readonly List<BandExit> _stairExits = [];

    // Steps followed up (or down) a stair off the level, to somewhere out of the fight to rest.
    private const int StairClimb = 10;

    private const int MaxExitsLogged = 12;

    // The ways out are stairs, the level having no teleporter out.
    private bool _exitsAreStairs;
    private readonly List<Point3D> _exitRoute = [];

    // When the band stepped out to recover; 0 while it's inside. Forgotten on a restart.
    private long _outsideSince;
    private bool _outside;
    private BandExit _cameOutBy;
    private bool _patchedUp;

    /// <summary>Out through an exit, recovering before going back in.</summary>
    public bool IsOutside => _outside;

    private void FindExits()
    {
        _exits.Clear();

        foreach (var teleporter in Map.GetItemsInRange<Teleporter>(Location, _patrolRange))
        {
            // Plain teleporters only: the others ask for a word, a skill or a key.
            if (teleporter.GetType() != typeof(Teleporter) || !teleporter.Active || teleporter.PointDest == Point3D.Zero ||
                !_levelMap.TryFindTile(teleporter.Location, 1, out var inside))
            {
                continue;
            }

            var map = teleporter.MapDest ?? Map;

            // One that leads elsewhere on this level is no way out.
            if (map == Map && _levelMap.TryFindTile(teleporter.PointDest, 2, out _))
            {
                continue;
            }

            _exits.Add(new BandExit(inside, teleporter.PointDest, map));
        }

        // No way out: up (or down) the stairs instead, past where the level ends.
        _exitsAreStairs = _exits.Count == 0;

        if (_exitsAreStairs)
        {
            foreach (var stair in _stairExits)
            {
                _exits.Add(ThroughNearbyExit(stair));
            }
        }
    }

    // How near the head of a stair a teleporter out must be for a fleeing band to carry on through it.
    private const int StairToExitRange = 45;

    /// <summary>
    /// A stair that comes up near a teleporter out leads on through it: the band doesn't stop to rest
    /// where the monsters can still wander by.
    /// </summary>
    private BandExit ThroughNearbyExit(BandExit stair)
    {
        Teleporter nearest = null;
        var best = int.MaxValue;

        foreach (var teleporter in Map.GetItemsInRange<Teleporter>(stair.Outside, StairToExitRange))
        {
            if (teleporter.GetType() != typeof(Teleporter) || !teleporter.Active || teleporter.PointDest == Point3D.Zero ||
                Math.Abs(teleporter.Z - stair.Outside.Z) > 16)
            {
                continue;
            }

            var map = teleporter.MapDest ?? Map;

            // Back onto this level, or into the same stretch of floor, is no way out.
            if (map == Map && (_levelMap.TryFindTile(teleporter.PointDest, 2, out _) ||
                               Utility.InRange(teleporter.PointDest, stair.Outside, StairToExitRange * 2)))
            {
                continue;
            }

            var distance = (int)stair.Outside.GetDistanceToSqrt(teleporter.Location);

            if (distance < best)
            {
                best = distance;
                nearest = teleporter;
            }
        }

        return nearest == null ? stair : stair with { Outside = nearest.PointDest, Map = nearest.MapDest ?? Map };
    }

    /// <summary>
    /// Follows each stair off the level a few steps on, away from the level's height, to a place to
    /// rest that counts as out.
    /// </summary>
    private void FindStairExits(BandLevelMap.StepCheck canStep)
    {
        _stairExits.Clear();

        var stairs = new List<(Point3D From, Direction Direction)>();
        _levelMap.GetStairs(stairs);

        foreach (var (from, direction) in stairs)
        {
            if (!canStep(from, direction, out var z))
            {
                continue;
            }

            var at = Step(from, direction, z);

            for (var i = 0; i < StairClimb; i++)
            {
                var moved = false;

                // On in the same direction if it can, else a turn either way, never back towards the level.
                foreach (var turn in (ReadOnlySpan<int>)[0, 1, -1, 2, -2])
                {
                    var d = (Direction)(((int)direction + turn) & 0x7);

                    if (canStep(at, d, out z) && Math.Abs(z - Z) >= Math.Abs(at.Z - Z))
                    {
                        at = Step(at, d, z);
                        moved = true;
                        break;
                    }
                }

                if (!moved)
                {
                    break;
                }
            }

            _stairExits.Add(new BandExit(from, at, Map));
        }
    }

    private static Point3D Step(Point3D from, Direction d, int z)
    {
        int x = from.X, y = from.Y;
        Server.Movement.Movement.Offset(d, ref x, ref y);
        return new Point3D(x, y, z);
    }

    /// <summary>The way off the level nearest <paramref name="from"/> by the walk there. False if there's none.</summary>
    public bool TryFindExit(Point3D from, out BandExit exit)
    {
        exit = default;
        var best = int.MaxValue;

        foreach (var candidate in _exits)
        {
            if (TryRoute(from, candidate.Inside, _exitRoute) && _exitRoute.Count < best)
            {
                best = _exitRoute.Count;
                exit = candidate;
            }
        }

        return best != int.MaxValue;
    }

    /// <summary>
    /// The band has fled through <paramref name="exit"/>: all of it, ghosts too, steps out, to raise
    /// its dead, bind its wounds and go back in. Monsters don't follow through.
    /// </summary>
    internal void StepOut(BandExit exit)
    {
        _outsideSince = Core.TickCount;
        _outside = true;
        _cameOutBy = exit;
        _patchedUp = false;
        MoveBand(exit.Outside, exit.Map);
        _captain?.Voice.OnEscaped();
    }

    internal void TendOutside(long now)
    {
        var party = Members;

        if (party == null || IsFighting(party))
        {
            return;
        }

        if (!_patchedUp)
        {
            if (now - _outsideSince >= PatchUpMs)
            {
                _patchedUp = true;
                PatchUp(party);
                _captain.Voice.OnPatchedUp();
            }

            return;
        }

        if (now - _outsideSince >= (long)BandSystem.EscapeRest.TotalMilliseconds)
        {
            _outside = false;
            MoveBand(_cameOutBy.Inside, Map);
            _captain.Voice.OnBackIn();
        }
    }

    /// <summary>The dead raised, the wounds bound, the packs refilled.</summary>
    private void PatchUp(CompanionParty party)
    {
        foreach (var member in party.Members)
        {
            if (member == null)
            {
                continue;
            }

            if (member.IsDeadPet)
            {
                _ghostsSince.Remove(member);
                member.PlaySound(0x214);
                member.FixedEffect(0x376A, 10, 16);
                member.ResurrectPet();
            }

            Refresh(member);
            member.RestockForBand();
        }

        Refresh(_captain);
    }

    private static void Refresh(Mobile m)
    {
        m.Hits = m.HitsMax;
        m.Stam = m.StamMax;
        m.Mana = m.ManaMax;
        m.Poison = null;
    }

    /// <summary>The captain and every member, living or dead, to <paramref name="p"/>, out of their fights.</summary>
    private void MoveBand(Point3D p, Map map)
    {
        if (_captain == null)
        {
            return;
        }

        using var queue = PooledRefQueue<Mobile>.Create();
        queue.Enqueue(_captain);

        if (Members is { } party)
        {
            foreach (var member in party.Members)
            {
                if (member is { Deleted: false })
                {
                    queue.Enqueue(member);
                }
            }
        }

        while (queue.Count > 0)
        {
            var m = queue.Dequeue();
            m.Combatant = null;
            m.Warmode = false;
            m.MoveToWorld(p, map);
            m.PlaySound(0x1FE);
        }
    }

    // ---------- Level map ----------

    /// <summary>
    /// Explores a little more of the level, if it isn't all found yet. Called as the captain thinks,
    /// so the work is spread out and only done while a player is near enough to wake the band.
    /// </summary>
    internal void ExploreLevel(Mobile walker)
    {
        if (Map == null || Map == Map.Internal || walker.Map != Map)
        {
            return;
        }

        _levelMap ??= new BandLevelMap(Location, _patrolRange, MapHeight);

        if (_levelMap.Complete)
        {
            return;
        }

        var map = Map;
        var bc = walker as BaseCreature;

        bool CanStep(Point3D from, Direction d, out int newZ)
        {
            int x = from.X, y = from.Y;
            Server.Movement.Movement.Offset(d, ref x, ref y);

            // Doors open, and other creatures step aside: neither changes the lie of the land.
            // The movement check ignores creatures standing on its goal, so the goal is each step.
            Server.Movement.MovementImpl.AlwaysIgnoreDoors = bc?.CanOpenDoors != false;
            Server.Movement.MovementImpl.IgnoreMovableImpassables = bc?.CanMoveOverObstacles == true;
            Server.Movement.MovementImpl.Goal = new Point3D(x, y, from.Z);

            try
            {
                return Server.Movement.Movement.CheckMovement(walker, map, from, d, out newZ);
            }
            finally
            {
                Server.Movement.MovementImpl.AlwaysIgnoreDoors = false;
                Server.Movement.MovementImpl.IgnoreMovableImpassables = false;
                Server.Movement.MovementImpl.Goal = Point3D.Zero;
            }
        }

        if (!_levelMap.Explore(CanStep, ExploreBudget))
        {
            return;
        }

        // Found it all: the stairs off it are followed, and the stops are chosen again, now only
        // those the band can reach.
        FindStairExits(CanStep);
        _waypointsFoundAt = 0;
        _waypoints.Clear();
        FindWaypoints();
        _waypointsFoundAt = Core.TickCount;

        if (_levelMap.IsUseful)
        {
            logger.Information(
                "Adventuring band at {Location} mapped its level: {Tiles} tiles, {Stops} stops in reach, {Patches} patches to sweep, {Exits} ways out",
                Location,
                _levelMap.Tiles,
                _waypoints.Count,
                _levelMap.Patches,
                _exits.Count
            );

            if (_exits.Count > 0)
            {
                using var ways = PooledRefList<string>.Create();

                for (var i = 0; i < _exits.Count && i < MaxExitsLogged; i++)
                {
                    ways.Add($"{_exits[i].Inside} to {_exits[i].Outside}");
                }

                logger.Information(
                    "Adventuring band at {Location} ways out ({Kind}): {Ways}",
                    Location,
                    _exitsAreStairs ? "stairs" : "teleporters",
                    string.Join("; ", ways.ToArray())
                );
            }
        }
        else
        {
            logger.Warning(
                "Adventuring band at {Location} found only {Tiles} walkable tiles; is the marker on the floor?",
                Location,
                _levelMap.Tiles
            );
        }
    }

    /// <summary>
    /// The way from <paramref name="from"/> to <paramref name="to"/> across the mapped level, every
    /// tile of it. False until the level is mapped, or if either end is off the map.
    /// </summary>
    public bool TryRoute(Point3D from, Point3D to, List<Point3D> route)
    {
        route.Clear();

        return _levelMap?.IsUseful == true &&
               _levelMap.TryFindTile(from, TileReach, out var start) &&
               _levelMap.TryFindTile(to, TileReach, out var end) &&
               _levelMap.TryRoute(start, end, route);
    }

    public override void OnLocationChange(Point3D oldLocation)
    {
        base.OnLocationChange(oldLocation);
        _levelMap = null;
        _waypoints.Clear();
    }

    public override void OnMapChange()
    {
        base.OnMapChange();
        _levelMap = null;
        _waypoints.Clear();
    }

    // ---------- Lifetime ----------

    public override void OnDelete()
    {
        Disband();
        base.OnDelete();
    }

    public override void OnAfterDelete()
    {
        BandSystem.Unregister(this);
        _captain = null;
        _ghostsSince.Clear();
        base.OnAfterDelete();
    }
}
