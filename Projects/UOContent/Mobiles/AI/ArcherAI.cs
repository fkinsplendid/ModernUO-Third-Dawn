using System;
using Server.Items;

namespace Server.Mobiles;

public class ArcherAI : BaseAI
{
    // A swing comes round this soon: the bow is ready, and only waits on the archer standing still.
    private const int ShotReadyMs = 400;

    // The longest an archer holds his ground for one shot, on top of the standing still it needs.
    private const int HoldSlackMs = 1500;

    // When the archer, holding his ground with a foe too close, gives up and steps away; 0 when not holding.
    private long _holdUntil;

    public ArcherAI(BaseCreature m) : base(m)
    {
    }

    /// <summary>
    /// A bow fires only after its archer has stood still a moment (a full second before AOS). An
    /// archer that stepped away from every foe who came close never stood still, so never fired: a
    /// fighter chasing him had him running in circles. With a foe too close and the bow ready, he
    /// now holds his ground long enough to loose an arrow, then steps away, then shoots again.
    /// </summary>
    private bool HoldsGroundToShoot(Mobile combatant)
    {
        var now = Core.TickCount;

        var tooClose = (int)Mobile.GetDistanceToSqrt(combatant) < Mobile.RangeFight;
        var bowReady = Mobile.NextCombatTime - now < ShotReadyMs;

        if (!tooClose || !bowReady || !Mobile.InLOS(combatant))
        {
            _holdUntil = 0;
            return false;
        }

        if (_holdUntil == 0)
        {
            var stillMs = Core.SE ? 250 : Core.AOS ? 500 : 1000;
            _holdUntil = now + stillMs + HoldSlackMs;
        }

        return now - _holdUntil < 0;
    }

    public override bool DoActionWander()
    {
        DebugSay("I have no combatant");

        if (AcquireFocusMob(Mobile.RangePerception, Mobile.FightMode, false, false, true))
        {
            this.DebugSayFormatted($"I have detected {Mobile.FocusMob.Name} and I will attack");

            Mobile.Combatant = Mobile.FocusMob;
            Action = ActionType.Combat;
        }
        else
        {
            return base.DoActionWander();
        }

        return true;
    }

    public override bool DoActionCombat()
    {
        var combatant = Mobile.Combatant;

        if (combatant == null || combatant.Deleted || combatant.Map != Mobile.Map || !combatant.Alive ||
            combatant.IsDeadBondedPet)
        {
            DebugSay("My combatant is gone, so my guard is up");

            Action = ActionType.Guard;
            return true;
        }

        if (HoldsGroundToShoot(combatant))
        {
            this.DebugSayFormatted($"I stand my ground to shoot {combatant.Name}");
            Mobile.Direction = Mobile.GetDirectionTo(combatant);
        }
        else if (!WalkMobileRange(combatant, 1, false, Mobile.RangeFight, Mobile.Weapon.MaxRange))
        {
            this.DebugSayFormatted($"I am still not in range of {combatant.Name}");

            if ((int)Mobile.GetDistanceToSqrt(combatant) > Mobile.RangePerception + 1)
            {
                this.DebugSayFormatted($"I have lost {combatant.Name}");

                Mobile.Combatant = null;
                Action = ActionType.Guard;
                return true;
            }
        }
        else if (Core.TickCount - Mobile.LastMoveTime > 400)
        {
            Mobile.Direction = Mobile.GetDirectionTo(combatant);
        }

        if (Mobile.TriggerAbility(MonsterAbilityTrigger.CombatAction, combatant))
        {
            this.DebugSayFormatted($"I used my abilities on {combatant.Name}!");

            return true;
        }

        // When we have no ammo, we flee
        var pack = Mobile.Backpack;

        if (pack?.FindItemByType<Arrow>() == null)
        {
            Action = ActionType.Flee;
            return true;
        }

        // At 20% we should check if we must leave
        if (Mobile.Combatant != null && Mobile.Hits < Mobile.HitsMax * 20 / 100 && Mobile.CanFlee)
        {
            // 10% to flee + the diff of hits
            var fleeChance = 10 + Math.Max(0, Mobile.Combatant.Hits - Mobile.Hits);

            if (Utility.Random(0, 100) > fleeChance)
            {
                Action = ActionType.Flee;
            }
        }

        return true;
    }

    public override bool DoActionGuard()
    {
        if (AcquireFocusMob(Mobile.RangePerception, Mobile.FightMode, false, false, true))
        {
            this.DebugSayFormatted($"I have detected {Mobile.FocusMob.Name}, attacking");

            Mobile.Combatant = Mobile.FocusMob;
            Action = ActionType.Combat;
        }
        else
        {
            base.DoActionGuard();
        }

        return true;
    }
}
