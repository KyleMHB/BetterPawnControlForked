using System;
using System.Collections.Generic;
using System.Linq;
using Verse;
using Verse.AI;

namespace BetterPawnControlForked
{
    [StaticConstructorOnStartup]
    internal static class AlertManager
    {
        internal static List<AlertLevel> alertLevelsList { get => DataStorage.State.alertLevels; set => DataStorage.State.alertLevels = value; }
        internal static int _alertLevel { get => DataStorage.State.alertLevel; set => DataStorage.State.alertLevel = value; }

        //Only two levels supported for now (ON and OFF)
        internal static bool OnAlert
        {
            get
            {
                return _alertLevel > 0;
            }
            set
            {
                _alertLevel = value == true ? 1 : 0;
            }
        }

        /// <summary>
        /// Points both emergency levels away from a deleted preset and drops a clipboard copied from it.
        /// Compares by id: the deleted Policy is already gone from its list, so resolving and
        /// comparing references never matches.
        /// </summary>
        internal static void OnPolicyDeleted(Resources.Type type, int deletedId)
        {
            Policy fallback = AlertLevel.PoliciesFor(type).FirstOrDefault(p => p.id == 0);

            foreach (AlertLevel alertLevel in alertLevelsList ?? new List<AlertLevel>())
            {
                if (alertLevel == null)
                {
                    continue;
                }

                alertLevel.settings = alertLevel.settings ?? new Dictionary<Resources.Type, Policy>();
                alertLevel.policyIds = alertLevel.policyIds ?? new Dictionary<Resources.Type, int>();

                bool storedIdMatches = alertLevel.policyIds.TryGetValue(type, out int storedId) && storedId == deletedId;
                bool settingMatches = alertLevel.settings.TryGetValue(type, out Policy setting) && setting?.id == deletedId;
                if (storedIdMatches || settingMatches)
                {
                    alertLevel.settings[type] = fallback;
                    alertLevel.policyIds[type] = 0;
                }
            }

            switch (type)
            {
                case Resources.Type.assign: ClearClipboardFrom(DataStorage.GetFeature<AssignLink>(), deletedId); break;
                case Resources.Type.restrict: ClearClipboardFrom(DataStorage.GetFeature<ScheduleLink>(), deletedId); break;
                case Resources.Type.work: ClearClipboardFrom(DataStorage.GetFeature<WorkLink>(), deletedId); break;
                case Resources.Type.mech: ClearClipboardFrom(DataStorage.GetFeature<MechLink>(), deletedId); break;
                case Resources.Type.weapons: ClearClipboardFrom(DataStorage.GetFeature<WeaponsLink>(), deletedId); break;
            }
        }

        private static void ClearClipboardFrom<T>(FeatureState<T> feature, int deletedId) where T : Link
        {
            if (feature?.clipboard != null && feature.clipboard.Count > 0 && feature.clipboard[0].zone == deletedId)
            {
                feature.clipboard.Clear();
                feature.showPaste = false;
            }
        }

        internal static void ForceInit()
        {
            alertLevelsList = new List<AlertLevel>();
            Dictionary<Resources.Type, Policy> noAlert = new Dictionary<Resources.Type, Policy>
            {
                { Resources.Type.work, WorkManager.GetActivePolicy() },
                { Resources.Type.restrict, ScheduleManager.GetActivePolicy() },
                { Resources.Type.assign, AssignManager.GetActivePolicy() },
                { Resources.Type.animal, AnimalManager.GetActivePolicy() },
                { Resources.Type.mech, MechManager.GetActivePolicy() },
                { Resources.Type.weapons, WeaponsManager.GetActivePolicy() },
                { Resources.Type.robots, RobotManager.GetActivePolicy() },
            };

            Dictionary<Resources.Type, Policy> alertOn = new Dictionary<Resources.Type, Policy>(noAlert);
            alertLevelsList.Add(new AlertLevel(0, noAlert));
            alertLevelsList.Add(new AlertLevel(1, alertOn));
        }

        internal static void PawnsInterruptForced()
        {
            List<Pawn> PawnsList = PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap);
            foreach (Pawn pawn in PawnsList)
            {
                pawn.mindState.priorityWork.ClearPrioritizedWorkAndJobQueue();
                if (pawn.Spawned && !pawn.Downed && !pawn.InMentalState && !pawn.Drafted)
                {
                    pawn.Map.pawnDestinationReservationManager.ReleaseAllClaimedBy(pawn);
                }
                pawn.jobs.ClearQueuedJobs();
                if (pawn.jobs.curJob != null && pawn.jobs.IsCurrentJobPlayerInterruptible() && !pawn.Downed && !pawn.InMentalState && !pawn.Drafted)
                {
                    pawn.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
            }
        }

        internal static Policy GetAlertPolicy(int level, Resources.Type type)
        {
            if (alertLevelsList.NullOrEmpty())
            {
                ForceInit();
            }

            var selectedLevel = alertLevelsList.Find(x => x.level == level);
            selectedLevel?.ResolvePolicies();
            Policy alertPolicy = selectedLevel?.settings.TryGetValue(type);

            if (alertPolicy == null)
            {
                switch (type)
                {
                    //This means the alertLevelsList is missing a default policy
                    //This can be caused by loading a save from 1.3 on 1.4 (missing the new mech data or other)
                    case Resources.Type.mech:
                        if (ModsConfig.BiotechActive) 
                        { 
                            alertLevelsList[level].settings.Add(Resources.Type.mech, MechManager.GetActivePolicy());
                            alertPolicy = MechManager.GetActivePolicy();
                        }
                        break;

                    case Resources.Type.weapons:
                        if (Widget_ModsAvailable.WTBAvailable)
                        {
                            alertLevelsList[level].settings.Add(Resources.Type.weapons, WeaponsManager.GetActivePolicy());
                            alertPolicy = WeaponsManager.GetActivePolicy();
                        }
                        break;

                    case Resources.Type.robots:
                        if (Widget_ModsAvailable.MiscRobotsAvailable)
                        {
                            alertLevelsList[level].settings.Add(Resources.Type.robots, RobotManager.GetActivePolicy());
                            alertPolicy = RobotManager.GetActivePolicy();
                        }
                        break;

                    default:
                        Log.Error($"[BPC] Missing a default policy in {type} for the Emergency feature");
                        break;
                }
            }

            return alertPolicy;
        }

        internal static void SetAlertPolicy(int level, Resources.Type type, Policy policy)
        {
            var selectedLevel = alertLevelsList.Find(item => item.level == level);
            if (selectedLevel != null)
            {
                selectedLevel.settings[type] = policy;
                selectedLevel.RefreshPolicyIds();
            }
        }
        internal static void SaveState(int level, Resources.Type type, Policy policy)
        {
            var selectedLevel = alertLevelsList.Find(item => item.level == level);
            if (selectedLevel != null)
            {
                selectedLevel.settings.SetOrAdd(type, policy);
                selectedLevel.RefreshPolicyIds();
            }
        }

        internal static void SaveState(int level)
        {
            try
            {
                var alertLevel = alertLevelsList.FirstOrDefault(x => x.level == level);
                if (alertLevel != null)
                {
                    if (!Widget_ModsAvailable.DisableBPCOnWorkTab)
                    {
                        alertLevel.settings.SetOrAdd(Resources.Type.work, WorkManager.GetActivePolicy());
                    }

                    alertLevel.settings.SetOrAdd(Resources.Type.restrict, ScheduleManager.GetActivePolicy());
                    alertLevel.settings.SetOrAdd(Resources.Type.assign, AssignManager.GetActivePolicy());
                    alertLevel.settings.SetOrAdd(Resources.Type.animal, AnimalManager.GetActivePolicy());

                    if (ModsConfig.BiotechActive)
                    {
                        alertLevel.settings.SetOrAdd(Resources.Type.mech, MechManager.GetActivePolicy());
                    }

                    if (Widget_ModsAvailable.WTBAvailable)
                    {
                        alertLevel.settings.SetOrAdd(Resources.Type.weapons, WeaponsManager.GetActivePolicy());
                    }                    

                    if (Widget_ModsAvailable.MiscRobotsAvailable)
                    {
                        alertLevel.settings.SetOrAdd(Resources.Type.robots, RobotManager.GetActivePolicy());
                    }

                    // Keep the saved ids in step with the policies just stored, like the other SaveState overloads.
                    alertLevel.RefreshPolicyIds();
                }
            }
            catch (NullReferenceException)
            {
                //Only if player clicks the emergency button without opening the BPC dialog windows
            }
        }

        internal static void LoadState(int level)
        {
            List<AlertLevel> alertList = alertLevelsList.FindAll(x => x.level == level);
            foreach (AlertLevel alert in alertList)
            {
                foreach (KeyValuePair<Resources.Type, Policy> entry in alert.settings)
                {
                    switch (entry.Key)
                    {
                        case Resources.Type.work:
                            if (!Widget_ModsAvailable.DisableBPCOnWorkTab)
                            {
                                WorkManager.LoadState(entry.Value);
                            }
                            break;
                        case Resources.Type.restrict:
                            ScheduleManager.LoadState(entry.Value);
                            break;
                        case Resources.Type.assign:
                            AssignManager.LoadState(entry.Value);
                            break;
                        case Resources.Type.animal:
                            AnimalManager.LoadState(entry.Value);
                            break;
                        case Resources.Type.mech:
                            if (ModsConfig.BiotechActive)
                            {
                                MechManager.LoadState(entry.Value);
                            }                                
                            break;
                        case Resources.Type.weapons:
                            if (Widget_ModsAvailable.WTBAvailable)
                            {
                                WeaponsManager.LoadState(entry.Value);
                            }
                            break;
                        case Resources.Type.robots:
                            if (Widget_ModsAvailable.MiscRobotsAvailable)
                            {
                                RobotManager.LoadState(entry.Value);
                            }
                            break;
                    }
                }
            }
        }
    }
}


