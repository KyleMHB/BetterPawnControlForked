using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HarmonyLib;
using RimWorld;
using RimWorldDevTests;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Replaces the runner's reload save, between the save and the load, with a save written by the published 2.9.2 build. The
// runner's identity value is carried over from the fresh save, so the runner still owns the loaded colony.
internal static class Real292Save
{
    private static string armedPath;
    private static bool installed;
    public static string Report;

    public static string Folder => Path.Combine(TestRunner.EvidenceRoot, "real292");

    public static void Arm(string file)
    {
        if (!installed)
        {
            new Harmony(Harness.Settings.HarmonyId + ".real292").Patch(AccessTools.Method(typeof(GameDataSaveLoader), nameof(GameDataSaveLoader.SaveGame), new[] { typeof(string) }),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(Real292Save), nameof(Postfix))));
            installed = true;
        }
        armedPath = Path.Combine(Folder, file);
        Report = null;
    }

    public static void Disarm() => armedPath = null;

    private static void Postfix(string fileName)
    {
        if (armedPath == null) return;
        string seed = armedPath;
        armedPath = null;
        string path = GenFilePaths.FilePathForSavedGame(fileName);
        var key = new Regex($"<{Harness.Settings.ScribeKey}>([^<]*)</{Harness.Settings.ScribeKey}>");
        var fresh = key.Match(File.ReadAllText(path));
        string xml = File.ReadAllText(seed);
        var old = key.Match(xml);
        if (!fresh.Success || !old.Success) { Report = $"identity not found (fresh {fresh.Success}, seed {old.Success}); save left unchanged"; return; }
        xml = xml.Substring(0, old.Groups[1].Index) + fresh.Groups[1].Value + xml.Substring(old.Groups[1].Index + old.Groups[1].Length);
        File.WriteAllText(path, xml);
        Report = $"loaded {Path.GetFileName(seed)} ({new FileInfo(seed).Length} bytes, tracksDefault entries {Regex.Matches(xml, "<tracksDefault").Count}); identity {old.Groups[1].Value} replaced";
    }
}

// Expected behaviour (CHANGELOG 2.10.0): a save from the published 2.9.2 loads with every preset, active selection, emergency
// level and clipboard intact; its presets keep their own values until the follow option is used on them.
// Setup: the saves were written by the 2.9.2 DLL published on the Workshop (worktree at 0310faf, batch bpc-seed292, which is not in
// this checkout) and copied to <evidence root>/real292 as emergency-off.rws and emergency-on.rws. The batch skips without them.
// Seed colony: two colonists; presets 'BPC real Old' in Assign, Schedule and Work; default O1, area 1, Hauling 1 / Cleaning 3;
// Old O2, area 2, Hauling 4 / Cleaning 1; Work's Old preset active and copied to the clipboard (not saved by either version); emergency level 1 uses Old for
// Work and Assign. emergency-on.rws is the same colony saved after emergency was turned on.
public class Real292Batch : Batch
{
    private const string OldLabel = "BPC real Old";

    public override string Id => "bpc-real292";
    public override int SegmentCount => 4;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } =
        new[] { "r292.loaded", "r292.values", "r292.follow", "r292.resave", "r292.emergency-save" }.Select(id => new PlannedCase(id, Levels.Mechanical)).ToArray();

    private static BpcTab assign, work, schedule;
    private static BpcTab Assign => assign ??= new BpcTab("AssignManager", typeof(AssignLink));
    private static BpcTab Work => work ??= new BpcTab("WorkManager", typeof(WorkLink));
    private static BpcTab Schedule => schedule ??= new BpcTab("ScheduleManager", typeof(ScheduleLink));
    private static BpcTab[] Tabs => new[] { Assign, Schedule, Work };
    private static WorkTypeDef Cleaning => DefDatabase<WorkTypeDef>.GetNamedSilentFail("Cleaning");

    private static List<Pawn> Colonists(BatchContext ctx) => ctx.Map.mapPawns.FreeColonistsSpawned.OrderBy(p => p.thingIDNumber).ToList();
    private static Policy Old(BpcTab tab) => tab.Policies.FirstOrDefault(p => p.label == OldLabel);
    private static string State(Pawn p) => $"{p.outfits.CurrentApparelPolicy?.label} / {p.playerSettings.AreaRestrictionInPawnCurrentMap?.Label ?? "unrestricted"} / H{p.workSettings.GetPriority(WorkTypeDefOf.Hauling)} C{p.workSettings.GetPriority(Cleaning)}";
    private static string Describe(List<Pawn> pawns) => string.Join("; ", pawns.Select(p => $"{p.LabelShort} {State(p)}"));
    private static bool All(List<Pawn> pawns, string expected) => pawns.Count > 0 && pawns.All(p => State(p) == expected);
    private static string Work_(List<Pawn> pawns) => string.Join("; ", pawns.Select(p => $"{p.LabelShort} H{p.workSettings.GetPriority(WorkTypeDefOf.Hauling)} C{p.workSettings.GetPriority(Cleaning)}"));
    private static bool WorkIs(List<Pawn> pawns, int h, int c) => pawns.Count > 0 && pawns.All(p => p.workSettings.GetPriority(WorkTypeDefOf.Hauling) == h && p.workSettings.GetPriority(Cleaning) == c);

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        switch (index)
        {
            case 0:
                var missing = new[] { "emergency-off.rws", "emergency-on.rws" }.Where(f => !File.Exists(Path.Combine(Real292Save.Folder, f))).ToList();
                if (missing.Count > 0)
                {
                    Kit.SkipRemaining(ctx, this, $"no 2.9.2 seed save ({string.Join(", ", missing)} missing from {Real292Save.Folder}); run bpc-seed292 from a worktree at 0310faf", CoverageReasons.SetupFailed);
                    yield break;
                }
                Real292Save.Arm("emergency-off.rws");
                yield return Wait.Reload();
                yield break;
            case 1: foreach (var w in Loaded(ctx)) yield return w; yield break;
            case 2: foreach (var w in Resaved(ctx)) yield return w; yield break;
            case 3: EmergencySave(ctx); yield break;
        }
    }

    private IEnumerable<Wait> Loaded(BatchContext ctx)
    {
        var pawns = Colonists(ctx);
        var olds = Tabs.Select(Old).ToArray();
        var c = ctx.Begin("r292.loaded").Subject(pawns.ToArray());
        c.Note(Real292Save.Report ?? "the save was not replaced");
        c.Step(Real292Save.Report?.StartsWith("loaded emergency-off.rws") == true && Real292Save.Report.Contains("tracksDefault entries 0"), "the 2.9.2 save, with no inheritance fields, was loaded");
        c.Step(pawns.Count == 2 && olds.All(o => o != null), $"both colonists and the three Old presets loaded ({pawns.Count} colonists; Old ids {string.Join(", ", olds.Select(BpcTab.Id))})");
        if (pawns.Count != 2 || olds.Any(o => o == null) || Cleaning == null) { c.Conclude(); Kit.SkipRemaining(ctx, this, "the 2.9.2 colony did not load as expected", CoverageReasons.SetupFailed); yield break; }
        c.Step(BpcTab.Id(Assign.Active) == 0 && BpcTab.Id(Schedule.Active) == 0 && Work.Active == olds[2],
            $"the active presets are as saved: Assign default, Schedule default, Work Old ({Assign.Active.label}, {Schedule.Active.label}, {Work.Active.label})");
        c.Step(All(pawns, "BPC real O1 / BPC real area 1 / H4 C1"), $"the colonists have O1, area 1 and Old's H4 C1 ({Describe(pawns)})");
        var oldLinks = Tabs.Select((t, i) => t.LinksIn(BpcTab.Id(olds[i]))).ToList();
        c.Step(oldLinks.All(ls => ls.Count == 2) && oldLinks.SelectMany(ls => ls).All(l => !BpcLink.Tracks(l)),
            $"Old's links loaded as links from an older save, which don't follow the default ({string.Join(", ", oldLinks.Select(ls => ls.Count + " links, " + ls.Count(BpcLink.Tracks) + " following"))})");
        c.Step(Tabs.All(t => t.LinksIn(0).Count == 2), $"the default's links loaded ({string.Join(", ", Tabs.Select(t => t.LinksIn(0).Count))})");
        c.Step(BpcEmergency.PolicyFor(1, "work") == olds[2] && BpcEmergency.PolicyFor(1, "assign") == olds[0],
            $"emergency level 1 still uses Old for Work and Assign ({BpcEmergency.PolicyFor(1, "work")?.label}, {BpcEmergency.PolicyFor(1, "assign")?.label})");
        c.Step(!BpcEmergency.OnAlert, "emergency is off, as saved");
        // Neither 2.9.2 nor 2.10.0 saves the clipboard (BpcState.clipboard is not scribed), so it starts empty after a load.
        c.Step(Work.Clipboard.Count == 0, $"Work's clipboard is empty after the load, as in 2.9.2, which never saved it ({Work.Clipboard.Count})");
        c.Conclude();

        // Each preset still gives its saved values when opened.
        c = ctx.Begin("r292.values").Subject(pawns.ToArray());
        Work.Select(pawns, Work.Find(0));
        c.Step(WorkIs(pawns, 1, 3), $"Work's default gives H1 C3 ({Work_(pawns)})");
        Assign.Select(pawns, olds[0]); Schedule.Select(pawns, olds[1]);
        c.Step(All(pawns, "BPC real O2 / BPC real area 2 / H1 C3"), $"Assign's and Schedule's Old give O2 and area 2 ({Describe(pawns)})");
        Assign.Select(pawns, Assign.Find(0)); Schedule.Select(pawns, Schedule.Find(0)); Work.Select(pawns, olds[2]);
        c.Step(All(pawns, "BPC real O1 / BPC real area 1 / H4 C1"), $"back on the defaults and Work's Old, the colonists have O1, area 1, H4 C1 ({Describe(pawns)})");
        c.Conclude();

        // The follow option puts Work's Old on the default's values; a later default change reaches it.
        c = ctx.Begin("r292.follow").Subject(pawns.ToArray());
        Work.FollowDefault(pawns);
        c.Step(WorkIs(pawns, 1, 3), $"the follow option put Old on the default's H1 C3 ({Work_(pawns)})");
        Work.Select(pawns, Work.Find(0));
        foreach (var p in pawns) p.workSettings.SetPriority(WorkTypeDefOf.Hauling, 2);
        Work.Select(pawns, olds[2]);
        c.Step(WorkIs(pawns, 2, 3), $"after the default's Hauling changed to 2, Old has H2 C3 ({Work_(pawns)})");
        c.Step(Work.LinksIn(BpcTab.Id(olds[2])).All(BpcLink.Tracks), "Old's Work links now follow the default");
        c.Step(Assign.LinksIn(BpcTab.Id(olds[0])).All(l => !BpcLink.Tracks(l)), "Assign's Old, never told to follow, still doesn't");
        c.Conclude();
        // Old stays active, so the next save holds a following, non-default active preset.
        yield return Wait.Reload();
    }

    private IEnumerable<Wait> Resaved(BatchContext ctx)
    {
        var pawns = Colonists(ctx);
        var old = Old(Work);
        var c = ctx.Begin("r292.resave").Subject(pawns.ToArray());
        c.Step(Work.Active == old && WorkIs(pawns, 2, 3), $"after a 2.10.0 save and reload, Work's Old is active with H2 C3 ({Work.Active?.label}; {Work_(pawns)})");
        c.Step(Work.LinksIn(BpcTab.Id(old)).Count == 2 && Work.LinksIn(BpcTab.Id(old)).All(BpcLink.Tracks), "Old's Work links still follow the default");
        c.Step(Assign.LinksIn(BpcTab.Id(Old(Assign))).All(l => !BpcLink.Tracks(l)), "Assign's Old still keeps its own values");
        c.Conclude();
        Real292Save.Arm("emergency-on.rws");
        yield return Wait.Reload();
    }

    private void EmergencySave(BatchContext ctx)
    {
        var pawns = Colonists(ctx);
        var c = ctx.Begin("r292.emergency-save").Subject(pawns.ToArray());
        c.Note(Real292Save.Report ?? "the save was not replaced");
        c.Step(Real292Save.Report?.StartsWith("loaded emergency-on.rws") == true, "the 2.9.2 save made with emergency on was loaded");
        c.Step(BpcEmergency.OnAlert, "emergency is still on");
        c.Step(Assign.Active == Old(Assign) && Work.Active == Old(Work), $"level 1's presets are active ({Assign.Active?.label}, {Work.Active?.label})");
        c.Step(All(pawns, "BPC real O2 / BPC real area 1 / H4 C1"), $"the colonists have O2, area 1, H4 C1 ({Describe(pawns)})");
        BpcEmergency.TurnOff();
        c.Step(!BpcEmergency.OnAlert, "turning emergency off works");
        c.Step(BpcTab.Id(Assign.Active) == 0 && All(pawns, "BPC real O1 / BPC real area 1 / H4 C1"),
            $"the presets from before emergency came back: Assign default with O1, Work Old with H4 C1 ({Assign.Active?.label}, {Work.Active?.label}; {Describe(pawns)})");
        c.Conclude();
    }
}
