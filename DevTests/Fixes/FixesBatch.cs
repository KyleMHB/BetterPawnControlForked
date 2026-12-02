using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorldDevTests;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Expected behaviour (plan 2026-12-02, fixes AUDIT-001, AUDIT-002 and AUDIT-010 in 2.9.3):
// - Paste puts copies of the copied preset into the active preset. Pasting the same copy into a second preset leaves the first
//   pasted preset and the copy itself unchanged, and the colonists take the copied state each time.
// - Copy and paste touch only links on the current map; a link for another map is neither copied nor replaced.
// - A caravan arriving at a map parent that has no map does nothing and throws nothing; arriving at a home map still loads state.
// - The Weapons Tab Reborn default loadout starts unset (-1), and a 0 saved by 2.9.0-2.9.2 loads as unset.
// Mechanical setup: the Work tab's flow and the Copy/Paste buttons' methods are called directly, the caravan postfix is invoked
// with a map parent, and the saved default is set in BPC state before a save and reload. No UI is clicked and no caravan travels.
public class FixesBatch : Batch
{
    private const string PresetB = "BPC test paste B", PresetC = "BPC test paste C";
    private const int ForeignMapOffset = 1000;
    private static readonly string[] SecondWorkCandidates = { "Cleaning", "PlantCutting", "Firefighter", "Crafting" };

    public override string Id => "bpc-fixes";
    public override int SegmentCount => 2;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } = new[]
    {
        "bpc.paste-repeat", "bpc.paste-map-scope", "bpc.caravan-no-map", "bpc.wtb-default-unset",
    }.Select(id => new PlannedCase(id, Levels.Mechanical)).ToArray();

    private static BpcTab work;
    private static BpcTab Work => work ??= new BpcTab("WorkManager", typeof(WorkLink));

    private static readonly FieldInfo LinkZone = AccessTools.Field(typeof(Link), "zone");
    private static readonly FieldInfo LinkMap = AccessTools.Field(typeof(Link), "mapId");
    private static int Zone(object link) => (int)LinkZone.GetValue(link);
    private static int MapOf(object link) => (int)LinkMap.GetValue(link);

    private static readonly PropertyInfo StateProp = AccessTools.Property(AccessTools.TypeByName("BetterPawnControlForked.DataStorage"), "State")
        ?? throw new InvalidOperationException("DataStorage.State not found");
    private static readonly FieldInfo DefaultLoadout = AccessTools.Field(AccessTools.TypeByName("BetterPawnControlForked.BpcState"), "defaultLoadoutId")
        ?? throw new InvalidOperationException("BpcState.defaultLoadoutId not found");
    private static int SavedDefaultLoadout { get => (int)DefaultLoadout.GetValue(StateProp.GetValue(null)); set => DefaultLoadout.SetValue(StateProp.GetValue(null), value); }

    private static readonly MethodInfo CaravanPostfix = AccessTools.Method(AccessTools.TypeByName("BetterPawnControlForked.CaravanArrivalAction_Enter_Arrived"), "Postfix")
        ?? throw new InvalidOperationException("CaravanArrivalAction_Enter_Arrived.Postfix not found");

    private record WorkState(int Hauling, int Second) { public override string ToString() => $"Hauling {Hauling}/second {Second}"; }
    private static readonly WorkState StateA = new(1, 3), StateB = new(4, 1);
    private static WorkState Read(Pawn p, WorkTypeDef second) => new(p.workSettings.GetPriority(WorkTypeDefOf.Hauling), p.workSettings.GetPriority(second));
    private static void Apply(Pawn p, WorkTypeDef second, WorkState s)
    {
        p.workSettings.SetPriority(WorkTypeDefOf.Hauling, s.Hauling);
        p.workSettings.SetPriority(second, s.Second);
    }

    private static int Count(IList links, int zone, int map) => links.Cast<object>().Count(l => Zone(l) == zone && MapOf(l) == map);

    // A copy of an existing link, moved to another (nonexistent) map, as a second home map would hold.
    private static WorkLink ForeignLink(object source, int zone, int foreignMap)
    {
        var link = new WorkLink((WorkLink)source);
        LinkZone.SetValue(link, zone);
        LinkMap.SetValue(link, foreignMap);
        return link;
    }

    private static Exception InvokePostfix(MapParent parent)
    {
        try { CaravanPostfix.Invoke(null, new object[] { parent }); return null; }
        catch (TargetInvocationException e) { return e.InnerException ?? e; }
    }

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        if (index == 1)
        {
            Reloaded(ctx);
            yield break;
        }

        // Weapons Tab Reborn default: unset on a new colony; store 0 as 2.9.0-2.9.2 did, then check it after reload.
        int fresh = SavedDefaultLoadout;
        SavedDefaultLoadout = 0;
        ctx.Remember("freshDefault", fresh.ToString());
        ctx.Setup($"New colony default weapons loadout id was {fresh}; developer set it to 0 as a 2.9.0-2.9.2 save stores it");

        Kit.RemoveStartingColonists(ctx);
        var area = Kit.Area(ctx, 12, 6);
        var pawns = new List<Pawn>
        {
            Kit.Worker(ctx, area.Min + new IntVec3(2, 0, 2), WorkTypeDefOf.Hauling),
            Kit.Worker(ctx, area.Min + new IntVec3(8, 0, 2), WorkTypeDefOf.Hauling),
        };
        var second = SecondWorkCandidates.Select(n => DefDatabase<WorkTypeDef>.GetNamedSilentFail(n))
            .FirstOrDefault(d => d != null && pawns.All(p => !p.WorkTypeIsDisabled(d)));
        Find.PlaySettings.useWorkPriorities = true;
        bool ready = second != null;
        if (ready)
        {
            foreach (var p in pawns) Apply(p, second, StateA);
        }
        // Large mod lists can change priorities as they are set; that is not a BPC result.
        if (!Kit.Require(ctx, "bpc.paste-repeat",
                (second != null, "both colonists can do one of " + string.Join(", ", SecondWorkCandidates)),
                (ready && pawns.All(p => Read(p, second) == StateA), "priorities keep the values the test sets")))
        {
            ctx.Begin("bpc.paste-map-scope").Skip("work priorities could not be set up", CoverageReasons.SetupFailed);
        }
        else
        {
            CheckPaste(ctx, pawns, second);
        }

        CheckCaravan(ctx);
        yield return Wait.Reload();
    }

    private void CheckPaste(BatchContext ctx, List<Pawn> pawns, WorkTypeDef second)
    {
        int map = ctx.Map.uniqueID, foreignMap = map + ForeignMapOffset;
        var work0 = Work.Find(0);
        var presetB = Work.Add(PresetB);
        var presetC = Work.Add(PresetC);
        int idB = BpcTab.Id(presetB), idC = BpcTab.Id(presetC);

        Work.Select(pawns, work0);
        var foreignSource = ForeignLink(Work.Links.Cast<object>().First(l => Zone(l) == 0 && MapOf(l) == map), 0, foreignMap);
        Work.Links.Add(foreignSource);
        Work.Copy();
        int clipboardAfterCopy = Work.Clipboard.Count;
        ctx.Setup($"Developer set both colonists to {StateA} under preset 0, added a preset-0 link for map {foreignMap}, added presets " +
            $"'{PresetB}' (id {idB}) and '{PresetC}' (id {idC}), and copied preset 0");

        Work.Select(pawns, presetB);
        foreach (var p in pawns) Apply(p, second, StateB);
        Work.Paste();
        string afterPasteB = string.Join("; ", pawns.Select(p => $"{p.LabelShort} {Read(p, second)}"));

        var foreignTarget = ForeignLink(foreignSource, idC, foreignMap);
        Work.Links.Add(foreignTarget);
        Work.Select(pawns, presetC);
        foreach (var p in pawns) Apply(p, second, StateB);
        Work.Paste();
        bool pawnsA = pawns.All(p => Read(p, second) == StateA);
        string afterPasteC = string.Join("; ", pawns.Select(p => $"{p.LabelShort} {Read(p, second)}"));

        int linksB = Count(Work.Links, idB, map), linksC = Count(Work.Links, idC, map);
        string clipboardZones = string.Join(",", Work.Clipboard.Cast<object>().Select(Zone));
        bool clipboardIntact = Work.Clipboard.Count == pawns.Count && Work.Clipboard.Cast<object>().All(l => Zone(l) == 0);

        ctx.Begin("bpc.paste-repeat").Subject(pawns.ToArray())
            .Expect("linksB", pawns.Count).Expect("linksC", pawns.Count).Expect("clipboardZones", "0 for each colonist")
            .Expect("afterPasteB", $"{StateA} for both").Expect("afterPasteC", $"{StateA} for both")
            .Observe("linksB", linksB).Observe("linksC", linksC).Observe("clipboardZones", clipboardZones)
            .Observe("afterPasteB", afterPasteB).Observe("afterPasteC", afterPasteC)
            .Check(linksB == pawns.Count && linksC == pawns.Count && clipboardIntact && pawnsA,
                "pasting the copy into a second preset changed the first pasted preset or the copy, or did not apply the copied state");

        bool foreignSourceKept = Work.Links.Contains(foreignSource) && Zone(foreignSource) == 0 && MapOf(foreignSource) == foreignMap;
        bool foreignTargetKept = Work.Links.Contains(foreignTarget) && Zone(foreignTarget) == idC && MapOf(foreignTarget) == foreignMap;
        bool noForeignCopies = Work.Clipboard.Cast<object>().All(l => MapOf(l) == map) && Count(Work.Links, idB, foreignMap) == 0;
        ctx.Begin("bpc.paste-map-scope")
            .Expect("clipboardAfterCopy", pawns.Count).Expect("otherMapTargetLinkKept", true).Expect("otherMapSourceLinkKept", true)
            .Observe("clipboardAfterCopy", clipboardAfterCopy).Observe("otherMapTargetLinkKept", foreignTargetKept)
            .Observe("otherMapSourceLinkKept", foreignSourceKept).Observe("noOtherMapCopies", noForeignCopies)
            .Check(clipboardAfterCopy == pawns.Count && foreignTargetKept && foreignSourceKept && noForeignCopies,
                "copy or paste touched links that belong to another map");

        Work.Links.Remove(foreignSource);
        Work.Links.Remove(foreignTarget);
        Work.Select(pawns, work0);
    }

    private static void CheckCaravan(BatchContext ctx)
    {
        var noMap = (MapParent)WorldObjectMaker.MakeWorldObject(WorldObjectDefOf.Settlement);
        bool hasMap = noMap.Map != null;
        var noMapError = InvokePostfix(noMap);
        var homeError = InvokePostfix(ctx.Map.Parent);
        ctx.Begin("bpc.caravan-no-map")
            .Expect("parentWithoutMap", "no exception").Expect("homeMap", "no exception")
            .Observe("parentHasMap", hasMap)
            .Observe("parentWithoutMap", noMapError == null ? "no exception" : noMapError.GetType().Name + ": " + noMapError.Message)
            .Observe("homeMap", homeError == null ? "no exception" : homeError.GetType().Name + ": " + homeError.Message)
            .Check(!hasMap && noMapError == null && homeError == null, "the caravan arrival postfix threw for a map parent without a map or for the home map");
    }

    private static void Reloaded(BatchContext ctx)
    {
        int reloaded = SavedDefaultLoadout;
        string fresh = ctx.Recall("freshDefault");
        ctx.Begin("bpc.wtb-default-unset").Expect("newColony", -1).Expect("afterReloadOfSaved0", -1)
            .Observe("newColony", fresh).Observe("afterReloadOfSaved0", reloaded)
            .Check(fresh == "-1" && reloaded == -1, "the default weapons loadout was not unset on a new colony or after loading a saved 0");
    }
}
