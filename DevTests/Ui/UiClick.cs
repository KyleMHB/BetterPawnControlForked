using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Presses one button during a real draw, so the code behind it runs as it does for a mouse click. Text buttons and dropdowns go
// through Widgets.ButtonTextWorker; icon buttons in a WidgetRow (the emergency toggle, Manage Policies' delete) go through
// WidgetRow.ButtonIcon. The press is reported once, on a Repaint event, then disarmed.
internal static class UiClick
{
    private static string armedLabel;
    private static Texture2D armedIcon;
    private static Policy armedRow;
    private static bool installed;
    // The Manage Policies row being drawn, so a delete press reaches only the armed preset's row.
    private static Policy drawingRow;

    public static int Presses { get; private set; }
    public static string LastPressed { get; private set; }

    public static void Install()
    {
        if (installed) return;
        var harmony = new Harmony(RimWorldDevTests.Harness.Settings.HarmonyId + ".uiclick");
        harmony.Patch(AccessTools.Method(typeof(Widgets), "ButtonTextWorker"),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(UiClick), nameof(TextPostfix))));
        harmony.Patch(AccessTools.Method(typeof(WidgetRow), nameof(WidgetRow.ButtonIcon)),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(UiClick), nameof(IconPostfix))));
        var dialog = AccessTools.TypeByName("BetterPawnControlForked.Dialog_ManagePolicies") ?? throw new InvalidOperationException("Dialog_ManagePolicies not found");
        harmony.Patch(AccessTools.Method(dialog, "DoColumn"),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(UiClick), nameof(ColumnPrefix))),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(UiClick), nameof(ColumnPostfix))));
        installed = true;
    }

    // Arms a press on the next text button or dropdown drawn with this exact label.
    public static void Text(string label) { Disarm(); armedLabel = label; }

    // Arms a press on the next WidgetRow icon button drawn with this texture; with a row, only in that Manage Policies row.
    public static void Icon(Texture2D icon, Policy row = null) { Disarm(); armedIcon = icon; armedRow = row; }

    public static bool Armed => armedLabel != null || armedIcon != null;

    public static void Disarm() { armedLabel = null; armedIcon = null; armedRow = null; }

    private static void TextPostfix(string label, ref Widgets.DraggableResult __result)
    {
        if (armedLabel == null || label != armedLabel || Event.current?.type != EventType.Repaint) return;
        __result = Widgets.DraggableResult.Pressed;
        LastPressed = "text '" + label + "'";
        Presses++;
        Disarm();
    }

    private static void IconPostfix(Texture2D tex, ref bool __result)
    {
        if (armedIcon == null || tex != armedIcon || Event.current?.type != EventType.Repaint) return;
        if (armedRow != null && drawingRow != armedRow) return;
        __result = true;
        LastPressed = "icon " + tex.name + (armedRow != null ? " in row " + armedRow.label : "");
        Presses++;
        Disarm();
    }

    private static void ColumnPrefix(Policy policy) => drawingRow = policy;
    private static void ColumnPostfix() => drawingRow = null;

    // The open float menu, and choosing one of its options as a click does: the option runs, then the menu closes.
    public static FloatMenu Menu => Find.WindowStack.Windows.OfType<FloatMenu>().LastOrDefault();

    private static readonly FieldInfo MenuOptions = AccessTools.Field(typeof(FloatMenu), "options");
    public static List<FloatMenuOption> Options(FloatMenu menu) => menu == null ? new List<FloatMenuOption>() : (List<FloatMenuOption>)MenuOptions.GetValue(menu);
    public static string OptionLabels(FloatMenu menu) => string.Join(" | ", Options(menu).Select(o => o.Label));

    public static bool Choose(string label)
    {
        var menu = Menu;
        var option = Options(menu).FirstOrDefault(o => o.Label == label);
        if (option == null) return false;
        option.Chosen(colonistOrdering: false, menu);
        Find.WindowStack.TryRemove(menu, doCloseSound: false);
        return true;
    }

    public static void CloseMenus()
    {
        foreach (var menu in Find.WindowStack.Windows.OfType<FloatMenu>().ToList()) Find.WindowStack.TryRemove(menu, doCloseSound: false);
    }

    // BPC's textures, read by name from Resources.Textures.
    public static Texture2D BpcTexture(string name) =>
        (Texture2D)(AccessTools.Field(AccessTools.TypeByName("BetterPawnControlForked.Resources+Textures"), name)
            ?? throw new InvalidOperationException("Resources.Textures." + name + " not found")).GetValue(null);
}
