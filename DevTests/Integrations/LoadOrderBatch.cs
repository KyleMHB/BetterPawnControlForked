using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorldDevTests;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Expected behaviour (CHANGELOG 2.9.3): with Achtung!, Vehicle Map Framework and Progression: Education, sorting the mod list
// reports no cyclic dependency. 2.9.2 loaded after Progression: Education and before Achtung!; Achtung! loads before Vehicle Map
// Framework, which other mods chain ahead of Progression: Education, so sorters found a cycle (commit 2163cf7).
// Setup: the game's own sorter (ModsConfig.TrySortMods) runs on the loaded list, which shows a message box on a cycle. The chain
// "other mods" add is stood in for by a temporary loadBefore rule from Vehicle Map Framework to Progression: Education. The
// active-mod order and every rule changed here are put back afterwards; nothing is saved.
// Mod set "loadorder": Harmony, Core, the five DLCs, Vanilla Expanded Framework, Vehicle Framework, BPC, Achtung!, Vehicle Map
// Framework, Progression: Education. Run with --mods loadorder.
public class LoadOrderBatch : Batch
{
    private const string Bpc = "kylemhb.betterpawncontrolforked", Achtung = "brrainz.achtung", Vmf = "oels.vehiclemapframework", Education = "ferny.progressioneducation";
    private static readonly FieldInfo DataField = AccessTools.Field(typeof(ModsConfig), "data");
    private static readonly FieldInfo DirtyField = AccessTools.Field(typeof(ModsConfig), "activeModsInLoadOrderCachedDirty");

    public override string Id => "bpc-loadorder";
    public override int SegmentCount => 1;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } =
        new[] { "lo.sort-current", "lo.sort-reported-chain", "lo.sort-old-rule-control", "lo.education-integration" }.Select(id => new PlannedCase(id, Levels.Mechanical)).ToArray();

    private static List<string> ActiveMods
    {
        get => (List<string>)AccessTools.Field(DataField.FieldType, "activeMods").GetValue(DataField.GetValue(null));
        set { AccessTools.Field(DataField.FieldType, "activeMods").SetValue(DataField.GetValue(null), value); DirtyField.SetValue(null, true); }
    }

    private static ModMetaData Mod(string id) => ModsConfig.ActiveModsInLoadOrder.FirstOrDefault(m => m.SamePackageId(id, ignorePostfix: true));
    private static int IndexOf(string id) => ModsConfig.ActiveModsInLoadOrder.ToList().FindIndex(m => m.SamePackageId(id, ignorePostfix: true));
    private static List<Dialog_MessageBox> Boxes => Find.WindowStack.Windows.OfType<Dialog_MessageBox>().ToList();

    // Runs the game's sorter; returns the cycle message it showed, or null. The original order is restored.
    private static string Sort(out string order) => Sort(out order, out _);

    // bpcFirst: in the sorted order, before it is put back, BPC loads before Achtung!.
    private static string Sort(out string order, out bool bpcFirst)
    {
        var saved = new List<string>(ActiveMods);
        var before = Boxes;
        ModsConfig.TrySortMods();
        var shown = Boxes.Except(before).ToList();
        order = $"BPC {IndexOf(Bpc)}, Achtung {IndexOf(Achtung)}, VMF {IndexOf(Vmf)}, Education {IndexOf(Education)}";
        bpcFirst = IndexOf(Bpc) < IndexOf(Achtung);
        foreach (var box in shown) box.Close(doCloseSound: false);
        ActiveMods = saved;
        return shown.Count == 0 ? null : string.Join(" / ", shown.Select(b => b.text.ToString()));
    }

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        var bpc = Mod(Bpc); var vmf = Mod(Vmf);
        if (!Kit.Require(ctx, "lo.sort-current", (bpc != null && Mod(Achtung) != null && vmf != null && Mod(Education) != null,
                "BPC, Achtung!, Vehicle Map Framework and Progression: Education are active")))
        {
            Kit.SkipRemaining(ctx, this, "the load-order mods are not active", CoverageReasons.SetupFailed);
            yield break;
        }
        ctx.Setup("Active: " + string.Join(", ", ModsConfig.ActiveModsInLoadOrder.Select(m => m.PackageId)));

        var c = ctx.Begin("lo.sort-current");
        string cycle = Sort(out string order, out bool bpcFirst);
        c.Step(cycle == null, $"sorting the mod list reports no cycle ({cycle ?? "no message"})");
        c.Step(bpcFirst, $"in the sorted order, BPC loads before Achtung! ({order})");
        c.Conclude();

        // The chain other mods add, Vehicle Map Framework before Progression: Education.
        bool addedChain = !vmf.LoadBefore.Contains(Education);
        if (addedChain) vmf.LoadBefore.Add(Education);
        bool addedOld = false;
        try
        {
            c = ctx.Begin("lo.sort-reported-chain");
            c.Note("Added a rule that Vehicle Map Framework loads before Progression: Education, standing in for the mods that chain them");
            cycle = Sort(out order);
            c.Step(cycle == null, $"sorting still reports no cycle with BPC's current rules ({cycle ?? "no message"}; {order})");
            c.Conclude();

            // Positive control: 2.9.2's rule that BPC loads after Progression: Education closes the cycle.
            addedOld = !bpc.LoadAfter.Contains(Education);
            if (addedOld) bpc.LoadAfter.Add(Education);
            c = ctx.Begin("lo.sort-old-rule-control");
            c.Note("Also added 2.9.2's rule that BPC loads after Progression: Education");
            cycle = Sort(out order);
            c.Step(cycle != null, $"sorting reports a cyclic dependency, as players saw with 2.9.2 ({cycle ?? "no message"})");
            c.Conclude();
        }
        finally
        {
            if (addedChain) vmf.LoadBefore.Remove(Education);
            if (addedOld) bpc.LoadAfter.Remove(Education);
        }
        yield return Wait.Frames(2);

        // Progression: Education is loaded, so BPC's runtime patch on its class scheduling attaches.
        c = ctx.Begin("lo.education-integration");
        var compat = AccessTools.TypeByName("BetterPawnControlForked.Patches.ProgressionEducationCompatibility");
        bool available = (bool)AccessTools.Property(compat, "Available").GetValue(null);
        var target = (MethodBase)AccessTools.Method(compat, "SetPawnSchedulesMethod").Invoke(null, null);
        var owners = target == null ? new List<string>() : Harmony.GetPatchInfo(target)?.Owners.ToList() ?? new List<string>();
        c.Step(available, "BPC sees Progression: Education and has not disabled the integration");
        c.Step(target != null, $"BPC found Progression: Education's SetPawnSchedules ({target?.DeclaringType?.FullName}.{target?.Name})");
        c.Step(owners.Contains("KyleMHB.BetterPawnControlForked"), $"BPC's patch is attached to it (owners: {(owners.Count == 0 ? "none" : string.Join(", ", owners))})");
        c.Conclude();
    }
}
