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

// Rewrites the runner's reload save between the save and the load, into the shape 2.9.2 wrote: no inheritance fields on links, no
// WorkRoles field, and the Weapons Tab Reborn default saved as 0 (git diff 0310faf..2.10.0 -- Source shows these are the only
// save-format changes since 2.9.2).
internal static class LegacySave
{
    public static bool Armed;
    public static string Report;
    private static bool installed;

    public static void Install()
    {
        if (installed) return;
        new Harmony(RimWorldDevTests.Harness.Settings.HarmonyId + ".legacysave").Patch(AccessTools.Method(typeof(GameDataSaveLoader), nameof(GameDataSaveLoader.SaveGame), new[] { typeof(string) }),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(LegacySave), nameof(Postfix))));
        installed = true;
    }

    private static readonly (string Name, Regex Pattern)[] Removals =
    {
        ("tracksDefault", new Regex(@"\s*<tracksDefault>[^<]*</tracksDefault>")),
        ("inheritedFromDefault", new Regex(@"\s*<inheritedFromDefault(?:\s[^>]*)?/>|\s*<inheritedFromDefault>.*?</inheritedFromDefault>", RegexOptions.Singleline)),
        ("workRoles", new Regex(@"\s*<workRoles(?:\s[^>]*)?/>|\s*<workRoles>[^<]*</workRoles>")),
    };

    private static void Postfix(string fileName)
    {
        if (!Armed) return;
        Armed = false;
        string path = GenFilePaths.FilePathForSavedGame(fileName);
        string xml = File.ReadAllText(path);
        var counts = new List<string>();
        foreach (var (name, pattern) in Removals)
        {
            int n = pattern.Matches(xml).Count;
            xml = pattern.Replace(xml, "");
            counts.Add($"{name} {n} removed");
        }
        var weapons = new Regex(@"<DefaultWeaponsLoadout>-1</DefaultWeaponsLoadout>");
        counts.Add($"DefaultWeaponsLoadout -1 to 0: {weapons.Matches(xml).Count}");
        xml = weapons.Replace(xml, "<DefaultWeaponsLoadout>0</DefaultWeaponsLoadout>");
        File.WriteAllText(path, xml);
        Report = string.Join("; ", counts) + $"; left: tracksDefault {Regex.Matches(xml, "<tracksDefault").Count}, inheritedFromDefault {Regex.Matches(xml, "<inheritedFromDefault").Count}";
    }
}

// Expected behaviour (CHANGELOG 2.10.0 "Changed"): presets from older saves keep all their values until the follow option is used
// on them; using it makes them follow the default, which then survives another save and reload.
// Setup: the colony is built and saved by 2.10.0. Between the runner's save and load, LegacySave strips everything 2.10.0 adds to
// the save, so the load reads the same XML a 2.9.2 save of this colony would hold. It is not a save written by the 2.9.2 binary.
public class UpgradeBatch : Batch
{
    private static readonly string[] SecondWorkCandidates = { "Cleaning", "PlantCutting", "Firefighter", "Crafting" };

    public override string Id => "bpc-upgrade";
    public override int SegmentCount => 3;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } =
        new[] { "up.legacy-loaded", "up.keeps-values", "up.follow-after-upgrade", "up.resave" }.Select(id => new PlannedCase(id, Levels.Mechanical)).ToArray();

    private static BpcTab assign, work, schedule;
    private static BpcTab Assign => assign ??= new BpcTab("AssignManager", typeof(AssignLink));
    private static BpcTab Work => work ??= new BpcTab("WorkManager", typeof(WorkLink));
    private static BpcTab Schedule => schedule ??= new BpcTab("ScheduleManager", typeof(ScheduleLink));
    private static WorkTypeDef second;

    private static string Describe(IEnumerable<Pawn> pawns, Func<Pawn, string> read) => string.Join("; ", pawns.Select(p => $"{p.LabelShort} {read(p)}"));
    private static bool All(IEnumerable<Pawn> pawns, Func<Pawn, string> read, string expected) => pawns.All(p => read(p) == expected);
    private static string OutfitOf(Pawn p) => p.outfits.CurrentApparelPolicy?.label;
    private static string AreaOf(Pawn p) => p.playerSettings.AreaRestrictionInPawnCurrentMap?.Label ?? "unrestricted";
    private static string WorkOf(Pawn p) => $"H{p.workSettings.GetPriority(WorkTypeDefOf.Hauling)}/{second.defName[0]}{p.workSettings.GetPriority(second)}";
    private static ApparelPolicy Outfit(string label) => Current.Game.outfitDatabase.AllOutfits.First(o => o.label == label);
    private static Area AreaNamed(Map map, string label) => map.areaManager.AllAreas.First(a => a.Label == label);

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        if (index == 1) { foreach (var w in Upgraded(ctx)) yield return w; yield break; }
        if (index == 2) { foreach (var w in Resaved(ctx)) yield return w; yield break; }

        Kit.RemoveStartingColonists(ctx);
        var area = Kit.Area(ctx, 12, 6);
        var pawns = new List<Pawn>
        {
            Kit.Worker(ctx, area.Min + new IntVec3(2, 0, 2), WorkTypeDefOf.Hauling),
            Kit.Worker(ctx, area.Min + new IntVec3(8, 0, 2), WorkTypeDefOf.Hauling),
        };
        second = SecondWorkCandidates.Select(n => DefDatabase<WorkTypeDef>.GetNamedSilentFail(n))
            .FirstOrDefault(d => d != null && pawns.All(p => !p.WorkTypeIsDisabled(d)));
        if (!Kit.Require(ctx, "up.legacy-loaded", (second != null, "both colonists can do one of " + string.Join(", ", SecondWorkCandidates))))
        {
            Kit.SkipRemaining(ctx, this, "no shared second work type", CoverageReasons.SetupFailed);
            yield break;
        }
        Find.PlaySettings.useWorkPriorities = true;
        foreach (var label in new[] { "BPC up O1", "BPC up O2", "BPC up O3" }) Current.Game.outfitDatabase.MakeNewOutfit().label = label;
        foreach (var label in new[] { "BPC up area 1", "BPC up area 2", "BPC up area 3" })
        {
            ctx.Map.areaManager.TryMakeNewAllowed(out Area_Allowed made);
            made.RenamableLabel = label;
            foreach (var cell in area) made[cell] = true;
        }

        // Default: O1, area 1, H1/3. Old: O2, area 2, H4/1 (Old's values equal to the default's would follow under 2.10.0).
        var a0 = Assign.Find(0); var aOld = Assign.Add("BPC up Old");
        var s0 = Schedule.Find(0); var sOld = Schedule.Add("BPC up Old");
        var w0 = Work.Find(0); var wOld = Work.Add("BPC up Old");
        foreach (var p in pawns) { p.outfits.CurrentApparelPolicy = Outfit("BPC up O1"); p.playerSettings.AreaRestrictionInPawnCurrentMap = AreaNamed(ctx.Map, "BPC up area 1"); p.workSettings.SetPriority(WorkTypeDefOf.Hauling, 1); p.workSettings.SetPriority(second, 3); }
        Assign.Select(pawns, aOld); Schedule.Select(pawns, sOld); Work.Select(pawns, wOld);
        foreach (var p in pawns) { p.outfits.CurrentApparelPolicy = Outfit("BPC up O2"); p.playerSettings.AreaRestrictionInPawnCurrentMap = AreaNamed(ctx.Map, "BPC up area 2"); p.workSettings.SetPriority(WorkTypeDefOf.Hauling, 4); p.workSettings.SetPriority(second, 1); }
        Assign.Select(pawns, a0); Schedule.Select(pawns, s0); Work.Select(pawns, w0);
        BpcEmergency.SetPolicy(1, "work", wOld);
        ctx.Setup($"Two colonists. Default preset: O1, area 1, {WorkText(1, 3)}. Preset 'BPC up Old' in Assign, Schedule and Work: O2, area 2, {WorkText(4, 1)}. " +
            "Emergency level 1 uses Old for Work. The default is active");

        ctx.Remember("pawns", string.Join(",", pawns.Select(p => p.ThingID)));
        ctx.Remember("second", second.defName);
        ctx.Remember("old", $"{BpcTab.Id(aOld)},{BpcTab.Id(sOld)},{BpcTab.Id(wOld)}");
        LegacySave.Install();
        LegacySave.Report = null;
        LegacySave.Armed = true;
        yield return Wait.Reload();
    }

    private static string WorkText(int hauling, int other) => $"H{hauling}/{second.defName[0]}{other}";

    private IEnumerable<Wait> Upgraded(BatchContext ctx)
    {
        LegacySave.Armed = false;
        if (ctx.Recall("pawns") == null) yield break;
        var ids = ctx.Recall("pawns").Split(',');
        var pawns = ids.Select(id => ctx.Map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.ThingID == id)).Where(p => p != null).ToList();
        second = DefDatabase<WorkTypeDef>.GetNamed(ctx.Recall("second"));
        var old = ctx.Recall("old").Split(',').Select(int.Parse).ToArray();
        var tabs = new[] { Assign, Schedule, Work };
        var olds = tabs.Select((t, i) => t.Find(old[i])).ToArray();

        var oldLinks = tabs.Select((t, i) => t.LinksIn(old[i])).ToList();
        var c = ctx.Begin("up.legacy-loaded").Subject(pawns.ToArray());
        c.Note("Save rewritten to 2.9.2's format: " + (LegacySave.Report ?? "the rewrite did not run"));
        c.Step(LegacySave.Report != null && Regex.IsMatch(LegacySave.Report, @"tracksDefault [1-9]"), "the save held tracksDefault entries before the rewrite, so stripping them changed it");
        c.Step(LegacySave.Report?.Contains("left: tracksDefault 0, inheritedFromDefault 0") == true, "no inheritance field is left in the loaded save");
        c.Step(pawns.Count == 2 && olds.All(p => p != null), "both colonists and the three Old presets loaded");
        c.Step(tabs.All(t => BpcTab.Id(t.Active) == 0), "the default is active in each tab");
        c.Step(oldLinks.All(ls => ls.Count == 2) && oldLinks.SelectMany(ls => ls).All(l => !BpcLink.Tracks(l)),
            $"Old's links loaded as links from an older save, which don't follow the default ({string.Join(", ", oldLinks.Select(ls => ls.Count + " links, " + ls.Count(BpcLink.Tracks) + " following"))})");
        c.Step(BpcTab.Id(BpcEmergency.PolicyFor(1, "work")) == old[2], $"emergency level 1 still uses Old for Work (id {BpcTab.Id(BpcEmergency.PolicyFor(1, "work"))})");
        c.Conclude();

        // The default changes; Old keeps its own values because it is from an older save.
        foreach (var p in pawns) { p.outfits.CurrentApparelPolicy = Outfit("BPC up O3"); p.playerSettings.AreaRestrictionInPawnCurrentMap = AreaNamed(ctx.Map, "BPC up area 3"); p.workSettings.SetPriority(second, 2); }
        for (int i = 0; i < tabs.Length; i++) tabs[i].Select(pawns, olds[i]);
        string expect = $"BPC up O2 BPC up area 2 {WorkText(4, 1)}";
        string state(Pawn p) => $"{OutfitOf(p)} {AreaOf(p)} {WorkOf(p)}";
        c = ctx.Begin("up.keeps-values").Subject(pawns.ToArray());
        c.Note($"The default changed to O3, area 3 and second work type 2, then Old was opened in each tab");
        c.Step(All(pawns, state, expect), $"Old keeps O2, area 2 and {WorkText(4, 1)} ({Describe(pawns, state)})");
        c.Conclude();

        // The follow option makes Old follow the default; a later default change then reaches it.
        foreach (var t in tabs) t.FollowDefault(pawns);
        string followed = Describe(pawns, state);
        for (int i = 0; i < tabs.Length; i++) tabs[i].Select(pawns, tabs[i].Find(0));
        foreach (var p in pawns) p.workSettings.SetPriority(WorkTypeDefOf.Hauling, 2);
        Work.Select(pawns, olds[2]);
        c = ctx.Begin("up.follow-after-upgrade").Subject(pawns.ToArray());
        c.Step(followed == Describe(pawns, _ => $"BPC up O3 BPC up area 3 {WorkText(1, 2)}"), $"the follow option put Old on the default's O3, area 3, {WorkText(1, 2)} ({followed})");
        c.Step(All(pawns, WorkOf, WorkText(2, 2)), $"after the default's Hauling changed to 2, Old has {WorkText(2, 2)} ({Describe(pawns, WorkOf)})");
        c.Step(Work.LinksIn(old[2]).All(BpcLink.Tracks), "Old's links now follow the default");
        c.Conclude();
        Work.Select(pawns, Work.Find(0));
        yield return Wait.Reload();
    }

    private IEnumerable<Wait> Resaved(BatchContext ctx)
    {
        var ids = ctx.Recall("pawns").Split(',');
        var pawns = ids.Select(id => ctx.Map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.ThingID == id)).Where(p => p != null).ToList();
        second = DefDatabase<WorkTypeDef>.GetNamed(ctx.Recall("second"));
        int oldWork = int.Parse(ctx.Recall("old").Split(',')[2]);
        var c = ctx.Begin("up.resave").Subject(pawns.ToArray());
        c.Step(Work.LinksIn(oldWork).Count == 2 && Work.LinksIn(oldWork).All(BpcLink.Tracks), "after a normal save and reload, Old's Work links still follow the default");
        foreach (var p in pawns) p.workSettings.SetPriority(second, 4);
        Work.Select(pawns, Work.Find(oldWork));
        c.Step(All(pawns, WorkOf, WorkText(2, 4)), $"a default change made after the reload reaches Old ({Describe(pawns, WorkOf)})");
        c.Conclude();
        yield break;
    }
}
