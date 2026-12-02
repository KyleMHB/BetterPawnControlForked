using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using RimWorldDevTests;
using Verse;
using Verse.AI;

namespace BetterPawnControlForked.DevTests;

// Makes one BPC patch class fail inside Harmony's class processor, so BPC's own per-class patch loop sees a real exception.
internal static class ForcedPatchFailure
{
    public const string Message = "BPC DevTests: forced patch failure";
    private static readonly FieldInfo ContainerType = AccessTools.Field(typeof(PatchClassProcessor), "containerType");
    public static string Target;
    private static bool installed;

    public static void Install()
    {
        if (installed) return;
        new Harmony(RimWorldDevTests.Harness.Settings.HarmonyId + ".forcedfailure").Patch(AccessTools.Method(typeof(PatchClassProcessor), nameof(PatchClassProcessor.Patch)),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(ForcedPatchFailure), nameof(Prefix))));
        installed = true;
    }

    private static void Prefix(PatchClassProcessor __instance)
    {
        if (Target != null && ((Type)ContainerType.GetValue(__instance))?.FullName == Target) throw new InvalidOperationException(Message);
    }
}

// Expected behaviour (CHANGELOG 2.9.4):
// - A colonist who dies during a mental break, or while travelling in a caravan, is removed from every preset.
// - If one of BPC's patches can't be applied, only that feature stops working: the error names the patch class, and every
//   other patch class is still applied.
// Mechanical setup: the colonist is killed with Pawn.Kill, during a psychotic wander or after CaravanMaker formed a caravan.
// For the patch case, BPC's patches are removed and BPC's static patch loop (Widget_ModsAvailable's static constructor) is run
// again while a test prefix makes Harmony's class processor throw for one class. The game build's reflection does not re-run a
// static constructor through TypeInitializer.Invoke, so a Harmony reverse patch copies the constructor's body into RunPatchLoop.
public class LifecycleBatch : Batch
{
    private const string BpcHarmony = "KyleMHB.BetterPawnControlForked";
    private const string BrokenClass = "BetterPawnControlForked.TrainingCardUtility_DrawTrainingCard";
    private static bool loopCopied;

    private static void RunPatchLoop() => throw new NotImplementedException("replaced by a reverse patch of Widget_ModsAvailable's static constructor");

    private static void CopyPatchLoop()
    {
        if (loopCopied) return;
        Harmony.ReversePatch(typeof(Widget_ModsAvailable).TypeInitializer, new HarmonyMethod(AccessTools.Method(typeof(LifecycleBatch), nameof(RunPatchLoop))));
        loopCopied = true;
    }
    private static readonly FieldInfo AssignColonist = AccessTools.Field(typeof(AssignLink), "colonist");
    private static readonly FieldInfo ScheduleColonist = AccessTools.Field(typeof(ScheduleLink), "colonist");
    private static readonly FieldInfo WorkColonist = AccessTools.Field(typeof(WorkLink), "colonist");

    public override string Id => "bpc-lifecycle";
    public override int SegmentCount => 1;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } =
        new[] { "life.mental-break-death", "life.caravan-death", "life.patch-isolation" }.Select(id => new PlannedCase(id, Levels.Mechanical)).ToArray();

    private static BpcTab assign, work, schedule;
    private static BpcTab Assign => assign ??= new BpcTab("AssignManager", typeof(AssignLink));
    private static BpcTab Work => work ??= new BpcTab("WorkManager", typeof(WorkLink));
    private static BpcTab Schedule => schedule ??= new BpcTab("ScheduleManager", typeof(ScheduleLink));

    // Links for this pawn across every preset of Assign, Schedule and Work.
    private static int Links(Pawn pawn) =>
        Assign.Links.Cast<object>().Count(l => l != null && AssignColonist.GetValue(l) == pawn)
        + Schedule.Links.Cast<object>().Count(l => l != null && ScheduleColonist.GetValue(l) == pawn)
        + Work.Links.Cast<object>().Count(l => l != null && WorkColonist.GetValue(l) == pawn);

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        Kit.RemoveStartingColonists(ctx);
        var area = Kit.Area(ctx, 14, 6);
        var pawns = Enumerable.Range(0, 4).Select(i => Kit.Worker(ctx, area.Min + new IntVec3(2 + 3 * i, 0, 2), WorkTypeDefOf.Hauling)).ToList();
        Pawn breaker = pawns[0], traveller = pawns[1], survivor = pawns[2], lastOne = pawns[3];
        // Two presets per tab, each saved with every colonist, so each colonist has 6 links.
        foreach (var tab in new[] { Assign, Schedule, Work })
        {
            var battle = tab.Add("BPC life Battle");
            tab.Select(pawns, battle);
            tab.Select(pawns, tab.Find(0));
        }
        ctx.Setup("Four colonists, each saved in the default and a Battle preset in Assign, Schedule and Work");

        // ---- Death during a mental break.
        var c = ctx.Begin("life.mental-break-death").Subject(breaker, survivor);
        int before = Links(breaker);
        c.Step(before == 6, $"{breaker.LabelShort} has 6 links before the break ({before})");
        bool broke = breaker.mindState.mentalStateHandler.TryStartMentalState(MentalStateDefOf.Wander_Psychotic, forced: true);
        c.Step(broke && breaker.InMentalState, $"{breaker.LabelShort} is in a psychotic wander ({breaker.MentalStateDef?.defName ?? "none"})");
        c.Note($"While broken, {breaker.LabelShort} counts as player-controlled: {breaker.IsPlayerControlled}");
        breaker.Kill(null);
        yield return Wait.Ticks(2);
        c.Step(breaker.Dead, $"{breaker.LabelShort} died");
        c.Step(Links(breaker) == 0, $"{breaker.LabelShort} has no links left ({Links(breaker)})");
        c.Step(Links(survivor) == 6, $"{survivor.LabelShort}, still alive, keeps 6 links ({Links(survivor)})");
        c.Conclude();

        // ---- Death in a caravan.
        c = ctx.Begin("life.caravan-death").Subject(traveller);
        var caravan = CaravanMaker.MakeCaravan(new[] { traveller }, Faction.OfPlayer, ctx.Map.Tile, addToWorldPawnsIfNotAlready: true);
        yield return Wait.Ticks(2);
        c.Step(caravan != null && !traveller.Spawned && traveller.GetCaravan() == caravan, $"{traveller.LabelShort} left the map in a caravan");
        c.Step(Links(traveller) == 6, $"{traveller.LabelShort} still has 6 links while travelling ({Links(traveller)})");
        traveller.Kill(null);
        yield return Wait.Ticks(2);
        c.Step(traveller.Dead, $"{traveller.LabelShort} died in the caravan");
        c.Step(Links(traveller) == 0, $"{traveller.LabelShort} has no links left ({Links(traveller)})");
        c.Conclude();

        // ---- One patch class fails; the rest are applied and still work.
        c = ctx.Begin("life.patch-isolation").Subject(lastOne);
        
        Dictionary<string, int> ByClass(Dictionary<string, int> counts) => counts
            .GroupBy(kv => kv.Key.Substring(0, kv.Key.LastIndexOf('.')))
            .ToDictionary(g => g.Key, g => g.Sum(kv => kv.Value));
        var classesBefore = ByClass(Kit.PatchCounts(BpcHarmony));
        c.Step(classesBefore.ContainsKey(BrokenClass), $"{BrokenClass} is patched before the test ({classesBefore.Count} patch classes in all)");
        ForcedPatchFailure.Install();
        CopyPatchLoop();
        int errorsBefore = PatchErrors();
        new Harmony(BpcHarmony).UnpatchAll(BpcHarmony);
        c.Note($"Removed every BPC patch ({Kit.PatchCounts(BpcHarmony).Values.Sum()} left), then ran BPC's patch loop with {BrokenClass.Split('.').Last()} set to fail");
        ForcedPatchFailure.Target = BrokenClass;
        try { RunPatchLoop(); }
        finally { ForcedPatchFailure.Target = null; }
        var classesAfter = ByClass(Kit.PatchCounts(BpcHarmony));
        var missing = classesBefore.Keys.Where(k => k != BrokenClass && classesAfter.GetValueOrDefault(k) != classesBefore[k]).ToList();
        c.Step(!classesAfter.ContainsKey(BrokenClass), $"{BrokenClass.Split('.').Last()} is not patched");
        c.Step(missing.Count == 0, $"every other patch class has its patches back ({classesAfter.Count} classes; differing: {(missing.Count == 0 ? "none" : string.Join(", ", missing))})");
        c.Step(PatchErrors() - errorsBefore == 1, $"BPC logged one error naming {BrokenClass.Split('.').Last()} ({PatchErrors() - errorsBefore})");
        // A feature whose patch was re-applied still works: the dead-colonist cleanup on Pawn_HealthTracker.SetDead.
        int lastLinks = Links(lastOne);
        lastOne.Kill(null);
        yield return Wait.Ticks(2);
        c.Step(lastLinks == 6 && Links(lastOne) == 0, $"afterwards, a colonist's death still removes their links ({lastLinks} before, {Links(lastOne)} after)");
        // Put the full mod back for later batches in this process: remove everything and run the loop with no failure.
        new Harmony(BpcHarmony).UnpatchAll(BpcHarmony);
        RunPatchLoop();
        var restored = ByClass(Kit.PatchCounts(BpcHarmony));
        c.Step(classesBefore.All(kv => restored.GetValueOrDefault(kv.Key) == kv.Value) && restored.Count == classesBefore.Count,
            $"every patch class was re-applied for the batches that follow ({restored.Count} of {classesBefore.Count} classes)");
        c.Conclude();
    }

    // BPC's "Failed to apply patch <class>" errors in the game's log so far.
    private static int PatchErrors() => Log.Messages.Count(m => m.text.Contains("[BPC] Failed to apply patch " + BrokenClass) && m.text.Contains(ForcedPatchFailure.Message));
}
