using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace BetterPawnControlForked.Patches
{
    /// <summary>
    /// [LFS] UI Rethemed replaces the Work, Schedule and Animals tab contents with its own tables,
    /// so the vanilla PawnTable postfix that draws BPC's preset row never runs there. These patches
    /// reserve a strip at the bottom of the themed tab and draw the same BPC row in it.
    /// </summary>
    internal static class UIRethemedStrip
    {
        internal const float Height = 46f;

        /// <summary>Distance from the strip's top to the BPC row's group, which draws its label above that line.</summary>
        internal const float RowOffset = 10f;

        internal static MethodBase DrawMethod(string typeName)
        {
            var type = AccessTools.TypeByName(typeName);
            return type == null ? null : AccessTools.Method(type, "Draw");
        }

        internal static Rect Reserve(ref Rect inRect)
        {
            var strip = new Rect(inRect.x, inRect.yMax - Height, inRect.width, Height);
            inRect.height -= Height;
            return strip;
        }

        internal static void DrawBackground(Rect strip)
        {
            Widgets.DrawWindowBackground(strip);
        }
    }

    [HarmonyPatch]
    internal static class UIRethemedSchedule_Draw
    {
        private const string TabType = "UIRethemed.Schedule.ScheduleTab";
        private static Rect strip;

        static bool Prepare() => UIRethemedStrip.DrawMethod(TabType) != null;

        static MethodBase TargetMethod() => UIRethemedStrip.DrawMethod(TabType);

        static void Prefix(ref Rect __1)
        {
            strip = UIRethemedStrip.Reserve(ref __1);
        }

        static void Postfix(bool __result)
        {
            if (!__result || Find.CurrentMap == null)
            {
                return;
            }

            UIRethemedStrip.DrawBackground(strip);
            PawnTable_PawnTableOnGUI.DrawSheduleBPCButtons(strip.position, UIRethemedStrip.RowOffset,
                PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap).Where(PawnCompatibility.SupportsSchedule).ToList());
        }
    }

    [HarmonyPatch]
    internal static class UIRethemedWork_Draw
    {
        private const string TabType = "UIRethemed.Work.WorkTab";
        private static Rect strip;

        static bool Prepare() => UIRethemedStrip.DrawMethod(TabType) != null;

        static MethodBase TargetMethod() => UIRethemedStrip.DrawMethod(TabType);

        static void Prefix(ref Rect __1)
        {
            strip = Widget_ModsAvailable.DisableBPCOnWorkTab ? Rect.zero : UIRethemedStrip.Reserve(ref __1);
        }

        static void Postfix(bool __result)
        {
            if (!__result || Find.CurrentMap == null || strip.height <= 0f)
            {
                return;
            }

            UIRethemedStrip.DrawBackground(strip);
            PawnTable_PawnTableOnGUI.DrawWorkBPCButtons(strip.position, UIRethemedStrip.RowOffset,
                PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap).Where(PawnCompatibility.SupportsWork).ToList());
        }
    }

    [HarmonyPatch]
    internal static class UIRethemedAnimals_Draw
    {
        private const string TabType = "UIRethemed.Animals.AnimalsTab";
        private static Rect strip;

        static bool Prepare() => UIRethemedStrip.DrawMethod(TabType) != null;

        static MethodBase TargetMethod() => UIRethemedStrip.DrawMethod(TabType);

        static void Prefix(ref Rect __1)
        {
            strip = UIRethemedStrip.Reserve(ref __1);
        }

        // When the themed draw fails, LFS falls back to the vanilla table, whose own BPC postfix draws the row.
        static void Postfix(bool __result)
        {
            if (!__result || Find.CurrentMap == null)
            {
                return;
            }

            UIRethemedStrip.DrawBackground(strip);
            PawnTable_PawnTableOnGUI.DrawAnimalBPCButtons(strip.position, UIRethemedStrip.RowOffset);
        }
    }
}

namespace BetterPawnControlForked.Patches
{
    /// <summary>EPrime's WorkRoles replaces the Work tab with its own window; BPC's work row goes in a strip at its bottom.</summary>
    [HarmonyPatch]
    internal static class WorkRoles_DrawTabContents
    {
        private static Rect strip;

        private static MethodBase Target()
        {
            var type = AccessTools.TypeByName(Widget_WorkRoles.MainTabType);
            return type == null ? null : AccessTools.Method(type, "DrawTabContents");
        }

        static bool Prepare() => Target() != null;

        static MethodBase TargetMethod() => Target();

        static void Prefix(ref Rect __0)
        {
            strip = Widget_ModsAvailable.DisableBPCOnWorkTab ? Rect.zero : UIRethemedStrip.Reserve(ref __0);
        }

        static void Postfix()
        {
            if (Find.CurrentMap == null || strip.height <= 0f)
            {
                return;
            }

            PawnTable_PawnTableOnGUI.DrawWorkBPCButtons(strip.position, UIRethemedStrip.RowOffset,
                PawnCompatibility.HumanlikePolicyPawns(Find.CurrentMap).Where(PawnCompatibility.SupportsWork).ToList());
        }
    }
}
