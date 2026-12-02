using HarmonyLib;
using RimWorld;
using Verse;

namespace BetterPawnControlForked.Patches
{
    [HarmonyPatch(typeof(Pawn_HealthTracker), nameof(Pawn_HealthTracker.SetDead))]
    static class Pawn_HealthTracker_OnDead
    {
        static void Postfix(Pawn ___pawn)
        {
            // IsPlayerControlled misses tamed animals, robots and colonists who die
            // in a mental state or a caravan; the faction is still set during SetDead.
            Faction playerFaction = PawnCompatibility.PlayerFaction;
            if ((playerFaction != null && ___pawn.Faction == playerFaction) || ___pawn.IsPrisonerOfColony)
            {
                AssignManager.CleanDeadColonists(___pawn);
                ScheduleManager.CleanDeadColonists(___pawn);
                WorkManager.CleanDeadColonists(___pawn);
                AnimalManager.CleanDeadAnimals(___pawn);
                MechManager.CleanDeadMechs(___pawn);
                if (Widget_ModsAvailable.WTBAvailable)
                {
                    WeaponsManager.CleanDeadColonists(___pawn);
                }

                if (Widget_ModsAvailable.MiscRobotsAvailable)
                {
                    RobotManager.CleanDeadRobots(___pawn);
                }
            }
        }
    }
}


