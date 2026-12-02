using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace BetterPawnControlForked.Patches
{

    [HarmonyPatch(typeof(PawnTable), nameof(PawnTable.PawnTableOnGUI))]
    static class PawnTable_PawnTableOnGUI
    {
        private const string NUMBERS_DEFNAME = "Numbers_Animals";
        private const string WEAPONSTAB_DEFNAME = "WeaponsTab";
        private const string MISCROBOTS_AIROBOTS_DEFNAME = "AIRobots";

        static void Postfix(PawnTable __instance, Vector2 position, PawnTableDef ___def)
        {

            if (___def == PawnTableDefOf.Assign)
            {
                DrawAssignBPCButtons(position, __instance.Size.y + 15f, PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap).Where(PawnCompatibility.SupportsAssign).ToList());
            }

            if (___def == PawnTableDefOf.Restrict)
            {
                DrawSheduleBPCButtons(position, __instance.Size.y + 15f, PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap).Where(PawnCompatibility.SupportsSchedule).ToList());
            }

            if (___def == PawnTableDefOf.Work && !Widget_ModsAvailable.DisableBPCOnWorkTab)
            {
                DrawWorkBPCButtons(position, __instance.Size.y + 15f, PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap).Where(PawnCompatibility.SupportsWork).ToList());
            }

            if (___def == PawnTableDefOf.Animals || ___def.defName == NUMBERS_DEFNAME)
            {
                DrawAnimalBPCButtons(position, __instance.Size.y + 15f);
            }

            if (___def == PawnTableDefOf.Mechs)
            {
                DrawMechBPCButtons(__instance, position);
            }

            if (___def.defName == WEAPONSTAB_DEFNAME && Widget_ModsAvailable.WTBAvailable)
            {
                DrawWeaponsBPCButtons(__instance, position, PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap).Where(PawnCompatibility.SupportsWeapons).ToList());
            }

            if (___def.defName == MISCROBOTS_AIROBOTS_DEFNAME && Widget_ModsAvailable.MiscRobotsAvailable)
            {
                DrawMiscRobotsBPCButtons(__instance, position);
            }
        }

        internal static void DrawWorkBPCButtons(Vector2 position, float yOffset, List<Pawn> colonists)
        {
            if (WorkManager.DirtyPolicy)
            {
                WorkManager.LoadState(WorkManager.links, colonists, WorkManager.GetActivePolicy());
                WorkManager.DirtyPolicy = false;
            }

            DrawBPCButtons_WorkTab(position, 5f, yOffset, colonists);
        }

        internal static void DrawAnimalBPCButtons(Vector2 position, float yOffset)
        {
            var animals = AnimalManager.Animals().ToList();
            if (AnimalManager.DirtyPolicy)
            {
                AnimalManager.LoadState(AnimalManager.links, animals, AnimalManager.GetActivePolicy());
                AnimalManager.DirtyPolicy = false;
            }

            if (Widget_ModsAvailable.AnimalTabAvailable)
            {
                position.x += 40f;
                position.y += 7f;
            }

            DrawBPCButtons_AnimalTab(position, 5f, yOffset);
        }

        internal static void DrawSheduleBPCButtons(Vector2 position, float yOffset, List<Pawn> colonists)
        {

            if (ScheduleManager.DirtyPolicy)
            {
                ScheduleManager.LoadState(ScheduleManager.links, colonists, ScheduleManager.GetActivePolicy());
                ScheduleManager.DirtyPolicy = false;
            }

            if (Widget_ModsAvailable.CSLAvailable)
            {
                position.x += 87f;
            }

            DrawBPCButtons_ScheduleTab(position, 5f, yOffset, colonists);
        }

        internal static void DrawAssignBPCButtons(Vector2 position, float yOffset, List<Pawn> colonists)
        {
            if (AssignManager.DirtyPolicy)
            {
                AssignManager.LoadState(AssignManager.links, colonists, AssignManager.GetActivePolicy());
                AssignManager.DirtyPolicy = false;
            }

            DrawBPCButtons_AssignTab(position, 5f, yOffset, colonists);
        }

        private static void DrawMechBPCButtons(PawnTable __instance, Vector2 position)
        {
            var mechs = MechManager.Mechs().ToList();
            if (MechManager.DirtyPolicy)
            {
                MechManager.LoadState(MechManager.links, mechs, MechManager.GetActivePolicy());
                MechManager.DirtyPolicy = false;
            }

            DrawBPCButtons_MechTab(position, 5f, __instance.Size.y + 15f);
        }

        private static void DrawWeaponsBPCButtons(PawnTable __instance, Vector2 position, List<Pawn> colonists)
        {
            if (WeaponsManager.DirtyPolicy)
            {
                WeaponsManager.LoadState(WeaponsManager.links, colonists, WeaponsManager.GetActivePolicy());
                WeaponsManager.DirtyPolicy = false;
            }

            DrawBPCButtons_WeaponsTab(position, 5f, __instance.Size.y + 15f, colonists);
        }

        private static void DrawMiscRobotsBPCButtons(PawnTable __instance, Vector2 position)
        {
            var robots = RobotManager.Robots().ToList();
            if (RobotManager.DirtyPolicy)
            {
                RobotManager.LoadState(RobotManager.links, robots, RobotManager.GetActivePolicy());
                RobotManager.DirtyPolicy = false;
            }

            DrawBPCButtons_RobotsTab(position, 5f, __instance.Size.y + 15f, robots);
        }

        private static void DrawBPCButtons_AssignTab(Vector2 position, float X_ExtraSpace, float Y_ExtraSpace, List<Pawn> colonists)
        {
            Rect pos = new Rect(position.x + X_ExtraSpace, position.y + Y_ExtraSpace, 600f, 65f);
            float offSetX = 0f;
            float offSetY = -8f;

            if (Verse.Prefs.DisableTinyText)
            {
                offSetY = -6f;
            }

            GUI.BeginGroup(pos);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerCenter;
            Rect rect1 = new Rect(offSetX, offSetY, 165f, Mathf.Round(pos.height / 3f));
            Widgets.Label(rect1, "BPC.CurrentAssignPolicy".Translate());

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Rect rect2 = new Rect(offSetX, Mathf.Round(pos.height / 4f) - 4f, rect1.width, Mathf.Round(pos.height / 4f) + 4f);

            if (Widgets.ButtonText(rect2, AssignManager.GetActivePolicy().label, true, false, true))
            {
                AssignManager.SaveCurrentState(colonists);
                OpenAssignPolicySelectMenu(AssignManager.links, colonists);
            }

            offSetX += rect1.width;
            Rect rect3 = new Rect(offSetX, 0f, 20f, Mathf.Round(pos.height / 2f));
            if (Widgets.ButtonText(rect3, "", true, false, true))
            {
                Find.WindowStack.Add(new Dialog_ManagePolicies(Find.CurrentMap));
            }
            Rect rect4 = new Rect(offSetX + 4f, rect3.height / 4f, 14f, 14f);
            GUI.DrawTexture(rect4, Resources.Textures.Settings);
            TooltipHandler.TipRegion(rect4, "BPC.Settings".Translate());

            offSetX += rect3.width;
            Rect rect5 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
            if (Widgets.ButtonImage(rect5, Resources.Textures.Copy))
            {
                AssignManager.CopyToClipboard();
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                AssignManager.showPaste = true;
            }
            TooltipHandler.TipRegion(rect5, "BPC.Copy".Translate());

            if (AssignManager.showPaste)
            {
                offSetX += rect3.width;
                Rect rect6 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
                if (Widgets.ButtonImage(rect6, Resources.Textures.Paste))
                {
                    AssignManager.PasteToActivePolicy();
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                }
                TooltipHandler.TipRegion(rect6, "BPC.Paste".Translate());
            }

            GUI.EndGroup();
        }

        private static void OpenAssignPolicySelectMenu(List<AssignLink> links, List<Pawn> pawns)
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();

            foreach (Policy assignPolicy in AssignManager.policies)
            {
                list.Add(
                    new FloatMenuOption(assignPolicy.label,
                        delegate
                        {
                            AssignManager.LoadState(links, pawns, assignPolicy);
                        },
                        MenuOptionPriority.Default, null, null, 0f, null));
            }
            AddFollowDefaultOption(list, AssignManager.GetActivePolicy(), AssignManager.DefaultPreset,
                () => AssignManager.ResetActivePresetToDefault(pawns));
            Find.WindowStack.Add(new FloatMenu(list));
        }

        /// <summary>Offers to make every setting of the active non-default preset follow the default preset again.</summary>
        private static void AddFollowDefaultOption(List<FloatMenuOption> list, Policy active, Policy defaultPreset, System.Action reset)
        {
            if (active == null || defaultPreset == null || active.id == defaultPreset.id)
            {
                return;
            }

            list.Add(new FloatMenuOption("BPC.FollowDefaultPreset".Translate(active.label, defaultPreset.label), () => reset()));
        }

        private static void DrawBPCButtons_ScheduleTab(Vector2 position, float X_ExtraSpace, float Y_ExtraSpace, List<Pawn> colonists)
        {

            Rect pos = new Rect(position.x + X_ExtraSpace, position.y + Y_ExtraSpace, 600f, 65f);
            float offSetX = 0f;
            float offSetY = -8f;

            if (Verse.Prefs.DisableTinyText)
            {
                offSetY = -6f;
            }

            GUI.BeginGroup(pos);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerCenter;
            Rect rect1 = new Rect(offSetX, offSetY, 165f, Mathf.Round(pos.height / 3f));
            Widgets.Label(rect1, "BPC.CurrentRestrictPolicy".Translate());

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Rect rect2 = new Rect(offSetX, Mathf.Round(pos.height / 4f) - 4f, rect1.width, Mathf.Round(pos.height / 4f) + 4f);

            if (Widgets.ButtonText(rect2, ScheduleManager.GetActivePolicy().label, true, false, true))
            {
                ScheduleManager.SaveCurrentState(colonists);
                OpenSchedulePolicySelectMenu(ScheduleManager.links, colonists);
            }
            offSetX += rect1.width;
            Rect rect3 = new Rect(offSetX, 0f, 20f, Mathf.Round(pos.height / 2f));
            if (Widgets.ButtonText(rect3, "", true, false, true))
            {
                Find.WindowStack.Add(new Dialog_ManagePolicies(Find.CurrentMap));
            }
            Rect rect4 = new Rect(offSetX + 4f, rect3.height / 4f, 14f, 14f);
            GUI.DrawTexture(rect4, Resources.Textures.Settings);
            TooltipHandler.TipRegion(rect4, "BPC.Settings".Translate());

            offSetX += rect3.width;
            Rect rect5 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
            if (Widgets.ButtonImage(rect5, Resources.Textures.Copy))
            {
                ScheduleManager.CopyToClipboard();
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                ScheduleManager.showPaste = true;
            }
            TooltipHandler.TipRegion(rect5, "BPC.CopySchedule".Translate());

            if (ScheduleManager.showPaste)
            {
                offSetX += rect3.width;
                Rect rect6 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
                if (Widgets.ButtonImage(rect6, Resources.Textures.Paste))
                {
                    ScheduleManager.PasteToActivePolicy();
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                }
                TooltipHandler.TipRegion(rect6, "BPC.PasteSchedule".Translate());
            }
            GUI.EndGroup();
        }

        private static void OpenSchedulePolicySelectMenu(List<ScheduleLink> links, List<Pawn> pawns)
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();

            foreach (Policy restrictPolicy in ScheduleManager.policies)
            {
                list.Add(
                    new FloatMenuOption(restrictPolicy.label,
                        delegate
                        {
                            ScheduleManager.LoadState(links, pawns, restrictPolicy);
                        },
                        MenuOptionPriority.Default, null, null, 0f, null));
            }
            AddFollowDefaultOption(list, ScheduleManager.GetActivePolicy(), ScheduleManager.DefaultPreset,
                () => ScheduleManager.ResetActivePresetToDefault(pawns));
            Find.WindowStack.Add(new FloatMenu(list));
        }

        private static void DrawBPCButtons_WorkTab(Vector2 position, float X_ExtraSpace, float Y_ExtraSpace, List<Pawn> colonists)
        {
            Rect pos = new Rect(position.x + X_ExtraSpace, position.y + Y_ExtraSpace, 600f, 65f);
            float offSetX = 0f;
            float offSetY = -8f;

            if (Verse.Prefs.DisableTinyText)
            {
                offSetY = -6f;
            }

            GUI.BeginGroup(pos);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerCenter;
            Rect rect1 = new Rect(offSetX, offSetY, 165f, Mathf.Round(pos.height / 3f));
            Widgets.Label(rect1, "BPC.CurrentWorkPolicy".Translate());

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Rect rect2 = new Rect(offSetX, Mathf.Round(pos.height / 4f) - 4f,
                rect1.width, Mathf.Round(pos.height / 4f) + 4f);

            if (Widgets.ButtonText(rect2, WorkManager.GetActivePolicy().label, true, false, true))
            {
                WorkManager.SaveCurrentState(colonists);
                OpenWorkPolicySelectMenu(WorkManager.links, colonists);
            }
            offSetX += rect1.width;
            Rect rect3 = new Rect(offSetX, 0f, 20f, Mathf.Round(pos.height / 2f));
            if (Widgets.ButtonText(rect3, "", true, false, true))
            {
                Find.WindowStack.Add(new Dialog_ManagePolicies(Find.CurrentMap));
            }
            Rect rect4 = new Rect(offSetX + 4f, rect3.height / 4f, 14f, 14f);
            GUI.DrawTexture(rect4, Resources.Textures.Settings);
            TooltipHandler.TipRegion(rect4, "BPC.Settings".Translate());

            offSetX += rect3.width;
            Rect rect5 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
            if (Widgets.ButtonImage(rect5, Resources.Textures.Copy))
            {
                WorkManager.CopyToClipboard();
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                WorkManager.showPaste = true;
            }
            TooltipHandler.TipRegion(rect5, "BPC.Copy".Translate());

            if (WorkManager.showPaste)
            {
                offSetX += rect3.width;
                Rect rect6 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
                if (Widgets.ButtonImage(rect6, Resources.Textures.Paste))
                {
                    WorkManager.PasteToActivePolicy();
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                }
                TooltipHandler.TipRegion(rect6, "BPC.Paste".Translate());
            }
            GUI.EndGroup();
        }

        internal static void OpenWorkPolicySelectMenu(
            List<WorkLink> links, List<Pawn> pawns)
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();

            foreach (Policy workPolicy in WorkManager.policies)
            {
                list.Add(
                    new FloatMenuOption(workPolicy.label,
                        delegate
                        {
                            WorkManager.LoadState(links, pawns, workPolicy);
                        },
                        MenuOptionPriority.Default, null, null, 0f, null));
            }
            AddFollowDefaultOption(list, WorkManager.GetActivePolicy(), WorkManager.DefaultPreset,
                () => WorkManager.ResetActivePresetToDefault(pawns));
            Find.WindowStack.Add(new FloatMenu(list));
        }

        private static void DrawBPCButtons_AnimalTab(Vector2 position, float X_ExtraSpace, float Y_ExtraSpace)
        {
            Rect pos = new Rect(position.x + X_ExtraSpace, position.y + Y_ExtraSpace, 600f, 65f);
            float offSetX = 0f;
            float offSetY = -8f;

            if (Verse.Prefs.DisableTinyText)
            {
                offSetY = -6f;
            }

            GUI.BeginGroup(pos);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerCenter;
            Rect rect1 = new Rect(offSetX, offSetY, 165f, Mathf.Round(pos.height / 3f));
            Widgets.Label(rect1, "BPC.CurrentAnimalPolicy".Translate());

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Rect rect2 = new Rect(offSetX, Mathf.Round(pos.height / 4f) - 4f, rect1.width, Mathf.Round(pos.height / 4f) + 4f);

            if (Widgets.ButtonText(rect2, AnimalManager.GetActivePolicy().label, true, false, true))
            {
                AnimalManager.SaveCurrentState(AnimalManager.Animals().ToList());
                OpenAnimalPolicySelectMenu(AnimalManager.links, AnimalManager.Animals().ToList());
            }
            offSetX += rect1.width;
            Rect rect3 = new Rect(offSetX, 0f, 20f, Mathf.Round(pos.height / 2f));

            if (Widgets.ButtonText(rect3, "", true, false, true))
            {
                Find.WindowStack.Add(new Dialog_ManagePolicies(Find.CurrentMap));
            }
            Rect rect4 = new Rect(offSetX + 4f, rect3.height / 4f, 14f, 14f);
            GUI.DrawTexture(rect4, Resources.Textures.Settings);
            TooltipHandler.TipRegion(rect4, "BPC.Settings".Translate());

            GUI.EndGroup();
        }

        private static void OpenAnimalPolicySelectMenu(List<AnimalLink> links, List<Pawn> pawns)
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();

            foreach (Policy animalPolicy in AnimalManager.policies)
            {
                list.Add(
                    new FloatMenuOption(animalPolicy.label,
                        delegate
                        {
                            AnimalManager.LoadState(links, pawns, animalPolicy);
                        },
                        MenuOptionPriority.Default, null, null, 0f, null));
            }
            Find.WindowStack.Add(new FloatMenu(list));
        }

        private static void DrawBPCButtons_MechTab(Vector2 position, float X_ExtraSpace, float Y_ExtraSpace)
        {
            Rect pos = new Rect(position.x + X_ExtraSpace, position.y + Y_ExtraSpace, 600f, 65f);
            float offSetX = 0f;
            float offSetY = -8f;

            if (Verse.Prefs.DisableTinyText)
            {
                offSetY = -6f;
            }

            GUI.BeginGroup(pos);
            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerCenter;
            Rect rect1 = new Rect(offSetX, offSetY, 165f, Mathf.Round(pos.height / 3f));
            Widgets.Label(rect1, "BPC.CurrentMechPolicy".Translate());

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Rect rect2 = new Rect(offSetX, Mathf.Round(pos.height / 4f) - 4f, rect1.width, Mathf.Round(pos.height / 4f) + 4f);

            if (Widgets.ButtonText(rect2, MechManager.GetActivePolicy().label, true, false, true))
            {
                MechManager.SaveCurrentState(MechManager.Mechs().ToList()); ;
                OpenMechPolicySelectMenu(MechManager.links, MechManager.Mechs().ToList());
            }
            offSetX += rect1.width;
            Rect rect3 = new Rect(offSetX, 0f, 20f, Mathf.Round(pos.height / 2f));

            if (Widgets.ButtonText(rect3, "", true, false, true))
            {
                Find.WindowStack.Add(new Dialog_ManagePolicies(Find.CurrentMap));
            }
            Rect rect4 = new Rect(offSetX + 4f, rect3.height / 4f, 14f, 14f);
            GUI.DrawTexture(rect4, Resources.Textures.Settings);
            TooltipHandler.TipRegion(rect4, "BPC.Settings".Translate());

            offSetX += rect3.width;
            Rect rect5 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
            if (Widgets.ButtonImage(rect5, Resources.Textures.Copy))
            {
                MechManager.CopyToClipboard();
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                MechManager.showPaste = true;
            }
            TooltipHandler.TipRegion(rect5, "BPC.Copy".Translate());

            if (MechManager.showPaste)
            {
                offSetX += rect3.width;
                Rect rect6 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
                if (Widgets.ButtonImage(rect6, Resources.Textures.Paste))
                {
                    MechManager.PasteToActivePolicy();
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                }
                TooltipHandler.TipRegion(rect6, "BPC.Paste".Translate());
            }

            GUI.EndGroup();
        }

        private static void OpenMechPolicySelectMenu(List<MechLink> links, List<Pawn> pawns)
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();

            foreach (Policy mechPolicy in MechManager.policies)
            {
                list.Add(
                    new FloatMenuOption(mechPolicy.label,
                        delegate
                        {
                            MechManager.LoadState(links, pawns, mechPolicy);
                        },
                        MenuOptionPriority.Default, null, null, 0f, null));
            }
            Find.WindowStack.Add(new FloatMenu(list));
        }

        private static void DrawBPCButtons_WeaponsTab(Vector2 position, float X_ExtraSpace, float Y_ExtraSpace, List<Pawn> colonists)
        {
            Rect pos = new Rect(position.x + X_ExtraSpace, position.y + Y_ExtraSpace, 600f, 65f);
            float offSetX = 0f;
            float offSetY = -8f;

            if (Verse.Prefs.DisableTinyText)
            {
                offSetY = -6f;
            }

            GUI.BeginGroup(pos);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerCenter;
            Rect rect1 = new Rect(offSetX, offSetY, 165f, Mathf.Round(pos.height / 3f));
            Widgets.Label(rect1, "BPC.CurrentWeaponsPolicy".Translate());

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Rect rect2 = new Rect(offSetX, Mathf.Round(pos.height / 4f) - 4f, rect1.width, Mathf.Round(pos.height / 4f) + 4f);

            if (Widgets.ButtonText(rect2, WeaponsManager.GetActivePolicy().label, true, false, true))
            {
                WeaponsManager.SaveCurrentState(colonists);
                OpenWeaponsPolicySelectMenu(WeaponsManager.links, colonists);
            }
            offSetX += rect1.width;
            Rect rect3 = new Rect(offSetX, 0f, 20f, Mathf.Round(pos.height / 2f));
            if (Widgets.ButtonText(rect3, "", true, false, true))
            {
                Find.WindowStack.Add(new Dialog_ManagePolicies(Find.CurrentMap));
            }
            Rect rect4 = new Rect(offSetX + 4f, rect3.height / 4f, 14f, 14f);
            GUI.DrawTexture(rect4, Resources.Textures.Settings);
            TooltipHandler.TipRegion(rect4, "BPC.Settings".Translate());

            offSetX += rect3.width;
            Rect rect5 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
            if (Widgets.ButtonImage(rect5, Resources.Textures.Copy))
            {
                WeaponsManager.CopyToClipboard();
                SoundDefOf.Tick_High.PlayOneShotOnCamera(null);
                WeaponsManager.showPaste = true;
            }
            TooltipHandler.TipRegion(rect5, "BPC.Copy".Translate());

            if (WeaponsManager.showPaste)
            {
                offSetX += rect3.width;
                Rect rect6 = new Rect(offSetX + 3f, rect3.height / 4f - 6f, 21f, 28f);
                if (Widgets.ButtonImage(rect6, Resources.Textures.Paste))
                {
                    WeaponsManager.PasteToActivePolicy();
                    SoundDefOf.Tick_Low.PlayOneShotOnCamera(null);
                }
                TooltipHandler.TipRegion(rect6, "BPC.Paste".Translate());
            }

            GUI.EndGroup();
        }

        private static void DrawBPCButtons_RobotsTab(Vector2 position, float X_ExtraSpace, float Y_ExtraSpace, List<Pawn> pawns)
        {
            Rect pos = new Rect(position.x + X_ExtraSpace, position.y + Y_ExtraSpace, 600f, 65f);
            float offSetX = 0f;
            float offSetY = -8f;

            if (Verse.Prefs.DisableTinyText)
            {
                offSetY = -6f;
            }

            GUI.BeginGroup(pos);

            Text.Font = GameFont.Tiny;
            Text.Anchor = TextAnchor.LowerCenter;
            Rect rect1 = new Rect(offSetX, offSetY, 165f, Mathf.Round(pos.height / 3f));
            Widgets.Label(rect1, "BPC.CurrentRobotsPolicy".Translate());

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Rect rect2 = new Rect(offSetX, Mathf.Round(pos.height / 4f) - 4f, rect1.width, Mathf.Round(pos.height / 4f) + 4f);

            if (Widgets.ButtonText(rect2, RobotManager.GetActivePolicy().label, true, false, true))
            {
                RobotManager.SaveCurrentState(pawns);
                OpenRobotsPolicySelectMenu(RobotManager.links, pawns);
            }
            offSetX += rect1.width;
            Rect rect3 = new Rect(offSetX, 0f, 20f, Mathf.Round(pos.height / 2f));
            if (Widgets.ButtonText(rect3, "", true, false, true))
            {
                Find.WindowStack.Add(new Dialog_ManagePolicies(Find.CurrentMap));
            }
            Rect rect4 = new Rect(offSetX + 4f, rect3.height / 4f, 14f, 14f);
            GUI.DrawTexture(rect4, Resources.Textures.Settings);
            TooltipHandler.TipRegion(rect4, "BPC.Settings".Translate());

            GUI.EndGroup();
        }

        private static void OpenWeaponsPolicySelectMenu(List<WeaponsLink> links, List<Pawn> pawns)
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();

            foreach (Policy weaponsPolicy in WeaponsManager.policies)
            {
                list.Add(
                    new FloatMenuOption(weaponsPolicy.label,
                        delegate
                        {
                            WeaponsManager.LoadState(links, pawns, weaponsPolicy);
                        },
                        MenuOptionPriority.Default, null, null, 0f, null));
            }
            Find.WindowStack.Add(new FloatMenu(list));
        }

        private static void OpenRobotsPolicySelectMenu(List<RobotLink> links, List<Pawn> pawns)
        {
            List<FloatMenuOption> list = new List<FloatMenuOption>();

            foreach (Policy miscRobotPolicy in RobotManager.policies)
            {
                list.Add(
                    new FloatMenuOption(miscRobotPolicy.label,
                        delegate
                        {
                            RobotManager.LoadState(links, pawns, miscRobotPolicy);
                        },
                        MenuOptionPriority.Default, null, null, 0f, null));
            }
            Find.WindowStack.Add(new FloatMenu(list));
        }
    }
}


