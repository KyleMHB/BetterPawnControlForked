using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorldDevTests;
using UnityEngine;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Records each call to BPC's preset-row draw helpers during Repaint events. The helpers take the row's position and a y offset:
// the vanilla pawn-table postfix passes the table height + 15, the LFS and WorkRoles strips pass UIRethemedStrip.RowOffset (10).
internal static class DrawProbe
{
    internal record Call(int Frame, string Row, Vector2 Position, float YOffset);

    public const float StripOffset = 10f;
    private static readonly string[] Rows = { "DrawSheduleBPCButtons", "DrawWorkBPCButtons", "DrawAnimalBPCButtons", "DrawAssignBPCButtons" };
    public static readonly List<Call> Calls = new();
    private static bool installed;

    public static void Install()
    {
        if (installed) return;
        var type = AccessTools.TypeByName("BetterPawnControlForked.Patches.PawnTable_PawnTableOnGUI")
            ?? throw new InvalidOperationException("PawnTable_PawnTableOnGUI not found");
        var harmony = new Harmony(RimWorldDevTests.Harness.Settings.HarmonyId + ".drawprobe");
        var postfix = new HarmonyMethod(AccessTools.Method(typeof(DrawProbe), nameof(Postfix)));
        foreach (var name in Rows)
        {
            var method = AccessTools.Method(type, name) ?? throw new InvalidOperationException(name + " not found");
            harmony.Patch(method, postfix: postfix);
        }
        installed = true;
    }

    private static void Postfix(MethodBase __originalMethod, Vector2 __0, float __1)
    {
        if (Event.current?.type == EventType.Repaint)
            Calls.Add(new Call(Time.frameCount, __originalMethod.Name, __0, __1));
    }

    public static string Describe(IEnumerable<Call> calls) =>
        string.Join(", ", calls.GroupBy(c => (c.Row, c.YOffset)).Select(g => $"{g.Key.Row}@{g.Key.YOffset:0}x{g.Count()}"));
}

internal static class TabUi
{
    public static MainButtonDef Button(string defName) => DefDatabase<MainButtonDef>.GetNamed(defName);

    public static Window Open(string defName)
    {
        Find.MainTabsRoot.SetCurrentTab(Button(defName), playSound: false);
        return Find.MainTabsRoot.OpenTab?.TabWindow;
    }

    public static void Close()
    {
        Find.MainTabsRoot.EscapeCurrentTab(playSound: false);
    }

    // Saves a screenshot under the evidence folder. It is written at the end of the frame, so wait a few frames afterwards.
    // Tooltips stay hidden until HideTooltips is set back, so one from the real mouse position doesn't cover the BPC row.
    public static bool HideTooltips;
    private static bool tooltipPatch;

    public static string Screenshot(string name)
    {
        if (!tooltipPatch)
        {
            new Harmony(RimWorldDevTests.Harness.Settings.HarmonyId + ".tooltips").Patch(AccessTools.Method(typeof(TooltipHandler), "DoTooltipGUI"),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(TabUi), nameof(SkipTooltip))));
            tooltipPatch = true;
        }
        string dir = Path.Combine(TestRunner.EvidenceRoot, "screenshots");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{name}.png");
        ScreenCapture.CaptureScreenshot(path);
        return path;
    }

    private static bool SkipTooltip() => !HideTooltips;

    // Reads or writes a public field on another mod's static settings object, such as UIRethemedScheduleMod.Settings.scheduleTab.
    public static FieldInfo SettingsField(string modType, string field, out object settings)
    {
        var type = AccessTools.TypeByName(modType) ?? throw new InvalidOperationException(modType + " not found");
        settings = AccessTools.Field(type, "Settings")?.GetValue(null) ?? throw new InvalidOperationException(modType + ".Settings not found");
        return AccessTools.Field(settings.GetType(), field) ?? throw new InvalidOperationException(modType + ".Settings." + field + " not found");
    }

    public static bool GetSetting(string modType, string field) => (bool)SettingsField(modType, field, out var s).GetValue(s);
    public static void SetSetting(string modType, string field, bool value) => SettingsField(modType, field, out var s).SetValue(s, value);

    public static object StaticValue(string typeName, string member)
    {
        var type = AccessTools.TypeByName(typeName) ?? throw new InvalidOperationException(typeName + " not found");
        var property = AccessTools.Property(type, member);
        if (property != null) return property.GetValue(null);
        return (AccessTools.Field(type, member) ?? throw new InvalidOperationException(typeName + "." + member + " not found")).GetValue(null);
    }
}
