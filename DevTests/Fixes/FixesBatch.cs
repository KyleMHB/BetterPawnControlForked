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
// 2.9.4 (plan 2026-12-02, AUDIT-007, AUDIT-008 and AUDIT-009):
// - A tamed animal with an Animals preset link loses that link when it dies.
// - After a float-menu change on Assign, the active preset's link holds the colonist's new drug policy, and switching presets
//   away and back restores it.
// - Deleting a Work preset that both emergency levels use points both levels at Auto and clears a clipboard copied from it,
//   so a new preset that reuses the deleted id is not picked up by emergency mode.
// Mechanical setup: AssignManager.UpdateState is called as the float menu's close does, and the delete calls
// WorkManager.DeletePolicy then AlertManager.OnPolicyDeleted as the Manage Policies delete button does.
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
        "bpc.dead-animal-links", "bpc.assign-float-menu-drug", "bpc.delete-emergency-preset",
    }.Select(id => new PlannedCase(id, Levels.Mechanical)).ToArray();

    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly FieldInfo AnimalOf = AccessTools.Field(typeof(AnimalLink), "animal");
    private static readonly FieldInfo AssignColonist = AccessTools.Field(typeof(AssignLink), "colonist");
    private static readonly FieldInfo AssignDrug = AccessTools.Field(typeof(AssignLink), "drugPolicy");
    private static readonly MethodInfo AssignUpdate = AccessTools.TypeByName("BetterPawnControlForked.AssignManager")
        .GetMethod("UpdateState", AnyStatic, null, new[] { typeof(List<AssignLink>), typeof(List<Pawn>), typeof(Policy) }, null)
        ?? throw new InvalidOperationException("AssignManager.UpdateState not found");
    private static readonly MethodInfo WorkDelete = AccessTools.TypeByName("BetterPawnControlForked.WorkManager")
        .GetMethod("DeletePolicy", AnyStatic, null, new[] { typeof(Policy) }, null)
        ?? throw new InvalidOperationException("WorkManager.DeletePolicy not found");
    private static readonly Type ResourceType = AccessTools.TypeByName("BetterPawnControlForked.Resources+Type")
        ?? throw new InvalidOperationException("Resources.Type not found");
    private static readonly MethodInfo OnPolicyDeleted = AccessTools.TypeByName("BetterPawnControlForked.AlertManager")
        .GetMethod("OnPolicyDeleted", AnyStatic, null, new[] { ResourceType, typeof(int) }, null)
        ?? throw new InvalidOperationException("AlertManager.OnPolicyDeleted not found");

    private static BpcTab animals, assign;
    private static BpcTab Animals => animals ??= new BpcTab("AnimalManager", typeof(AnimalLink));
    private static BpcTab Assign => assign ??= new BpcTab("AssignManager", typeof(AssignLink));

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

        CheckDeleteEmergencyPreset(ctx, pawns);
        CheckAssignFloatMenu(ctx, pawns);
        CheckDeadAnimal(ctx, area.Min + new IntVec3(5, 0, 4));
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

    private static void CheckDeleteEmergencyPreset(BatchContext ctx, List<Pawn> pawns)
    {
        var work0 = Work.Find(0);
        var doomed = Work.Add("BPC test delete D");
        int doomedId = BpcTab.Id(doomed);
        Work.Select(pawns, doomed);
        Work.Copy();
        int clipboardBefore = Work.Clipboard.Count;
        BpcEmergency.SetPolicy(1, "work", doomed);
        BpcEmergency.SetPolicy(0, "work", doomed);
        Work.Select(pawns, work0);
        ctx.Setup($"Developer added Work preset 'BPC test delete D' (id {doomedId}), copied it ({clipboardBefore} links) and set it as " +
            "the Work preset for both emergency levels");

        // The Manage Policies delete button: the manager deletes, then the emergency levels and clipboard are repaired.
        WorkDelete.Invoke(null, new object[] { doomed });
        OnPolicyDeleted.Invoke(null, new[] { Enum.Parse(ResourceType, "work"), (object)doomedId });
        var reused = Work.Add("BPC test reused id");
        int reusedId = BpcTab.Id(reused);
        int level1 = BpcTab.Id(BpcEmergency.PolicyFor(1, "work")), level0 = BpcTab.Id(BpcEmergency.PolicyFor(0, "work"));

        var c = ctx.Begin("bpc.delete-emergency-preset").Subject(pawns.ToArray());
        c.Note($"The new preset took id {reusedId}; the deleted preset had id {doomedId}");
        c.Step(clipboardBefore > 0, "copying the preset filled the clipboard");
        c.Step(level1 == 0, $"emergency level 1 uses Auto after the delete (observed id {level1})");
        c.Step(level0 == 0, $"emergency level 0 uses Auto after the delete (observed id {level0})");
        c.Step(Work.Clipboard.Count == 0, $"the clipboard copied from the deleted preset is empty (observed {Work.Clipboard.Count} links)");
        c.Conclude();

        Work.Policies.Remove(reused);
    }

    private static void CheckAssignFloatMenu(BatchContext ctx, List<Pawn> pawns)
    {
        var pawn = pawns[0];
        var assign0 = Assign.Find(0);
        var other = Assign.Add("BPC test assign B");
        Assign.Select(pawns, assign0);
        var original = pawn.drugs.CurrentPolicy;
        var changed = Current.Game.drugPolicyDatabase.AllPolicies.FirstOrDefault(d => d != original);
        if (!Kit.Require(ctx, "bpc.assign-float-menu-drug", (changed != null, "a second drug policy exists")))
        {
            Assign.Policies.Remove(other);
            return;
        }

        // The float menu on the Assign tab sets the policy; its close refreshes the active preset's links.
        pawn.drugs.CurrentPolicy = changed;
        AssignUpdate.Invoke(null, new object[] { (List<AssignLink>)Assign.Links, pawns, Assign.Active });
        var link = Assign.Links.Cast<AssignLink>().FirstOrDefault(l => Zone(l) == 0 && MapOf(l) == ctx.Map.uniqueID && AssignColonist.GetValue(l) == pawn);
        var stored = link == null ? null : (DrugPolicy)AssignDrug.GetValue(link);

        Assign.Select(pawns, other);
        Assign.Select(pawns, assign0);
        var restored = pawn.drugs.CurrentPolicy;

        var c = ctx.Begin("bpc.assign-float-menu-drug").Subject(pawn);
        c.Note($"Developer changed {pawn.LabelShort}'s drug policy from '{original?.label}' to '{changed.label}' under Assign preset 0");
        c.Step(link != null, "the colonist has a preset-0 Assign link");
        c.Step(stored == changed, $"the float-menu refresh stored '{changed.label}' in the link (observed '{stored?.label}')");
        c.Step(restored == changed, $"switching to another preset and back restored '{changed.label}' (observed '{restored?.label}')");
        c.Conclude();

        pawn.drugs.CurrentPolicy = original;
        Assign.Select(pawns, assign0);
        Assign.Links.Cast<AssignLink>().Where(l => Zone(l) == BpcTab.Id(other)).ToList().ForEach(l => Assign.Links.Remove(l));
        Assign.Policies.Remove(other);
    }

    private static void CheckDeadAnimal(BatchContext ctx, IntVec3 cell)
    {
        var kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("Husky") ?? DefDatabase<PawnKindDef>.GetNamed("Muffalo");
        var animal = PawnGenerator.GeneratePawn(kind, Faction.OfPlayer);
        GenSpawn.Spawn(animal, cell, ctx.Map);
        Animals.Select(new List<Pawn> { animal }, Animals.Find(0));
        int LinksFor() => Animals.Links.Cast<object>().Count(l => AnimalOf.GetValue(l) == animal);
        int before = LinksFor();
        animal.Kill(null);
        int after = LinksFor();

        var c = ctx.Begin("bpc.dead-animal-links").Subject(animal);
        c.Note($"Developer spawned a tamed {kind.label} and saved it under Animals preset 0, then killed it");
        c.Step(before == 1, $"the living animal has one Animals link (observed {before})");
        c.Step(animal.Dead, "the animal is dead");
        c.Step(after == 0, $"the dead animal has no Animals links left (observed {after})");
        c.Conclude();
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
