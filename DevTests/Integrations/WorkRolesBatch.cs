using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorldDevTests;
using Verse;

namespace BetterPawnControlForked.DevTests;

// EPrime's WorkRoles, reached through its own public API so the cases don't read roles back through BPC's code.
internal static class WorkRolesApi
{
    private static readonly Type StoreType = AccessTools.TypeByName("WorkRoles.RoleStore");
    private static readonly Type AssignmentType = AccessTools.TypeByName("WorkRoles.RoleAssignment");
    private static readonly MethodInfo Paste = AccessTools.Method(AccessTools.TypeByName("WorkRoles.RoleCommands"), "PasteRoleSet");

    public static object Store => StoreType == null ? null : AccessTools.Property(StoreType, "Current").GetValue(null);
    public static bool Seeded => Store != null && (bool)AccessTools.Field(StoreType, "seeded").GetValue(Store);

    public static List<int> RoleIds => ((IEnumerable)AccessTools.Field(StoreType, "roles").GetValue(Store)).Cast<object>()
        .Where(r => (bool)AccessTools.Field(r.GetType(), "enabled").GetValue(r))
        .Select(r => (int)AccessTools.Field(r.GetType(), "id").GetValue(r)).ToList();

    public static bool IsManaged(Pawn pawn) => (bool)AccessTools.Method(StoreType, "IsManaged").Invoke(Store, new object[] { pawn });

    public static string Roles(Pawn pawn)
    {
        if (!IsManaged(pawn)) return "none";
        var sets = (IDictionary)AccessTools.Field(StoreType, "pawnSets").GetValue(Store);
        var assignments = (IEnumerable)AccessTools.Field(sets[pawn].GetType(), "assignments").GetValue(sets[pawn]);
        return string.Join(",", assignments.Cast<object>().Select(a => AccessTools.Field(AssignmentType, "roleId").GetValue(a)));
    }

    public static void SetRoles(Pawn pawn, params int[] roleIds)
    {
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(AssignmentType));
        foreach (int id in roleIds)
        {
            var assignment = Activator.CreateInstance(AssignmentType);
            AccessTools.Field(AssignmentType, "roleId").SetValue(assignment, id);
            list.Add(assignment);
        }
        Paste.Invoke(null, new object[] { pawn, list });
    }
}

// Counts SetPriority calls on role-managed pawns whose stack passes through BPC's production DLL. WorkRoles blocks those writes
// and names the calling mod in a notice; the dev test DLL loads inside BPC's mod too, so the notice alone can't tell them apart.
internal static class ManagedWriteProbe
{
    public static readonly List<string> ProductionWrites = new();
    public static int ManagedWrites, FixtureWrites;
    private static bool installed;

    public static void Install()
    {
        if (installed) return;
        new Harmony(RimWorldDevTests.Harness.Settings.HarmonyId + ".writeprobe").Patch(AccessTools.Method(typeof(Pawn_WorkSettings), "SetPriority"),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(ManagedWriteProbe), nameof(Prefix))) { priority = 10000 }); // above WorkRoles' blocking prefix (800), which skips later prefixes
        installed = true;
    }

    private static void Prefix(Pawn ___pawn, WorkTypeDef w)
    {
        if (___pawn == null || WorkRolesApi.Store == null || !WorkRolesApi.IsManaged(___pawn)) return;
        ManagedWrites++;
        var production = typeof(WorkLink).Assembly;
        var methods = new System.Diagnostics.StackTrace().GetFrames()?.Select(f => f.GetMethod()).ToList() ?? new List<MethodBase>();
        if (methods.Any(m => m?.DeclaringType?.Assembly == typeof(Kit).Assembly)) FixtureWrites++;
        var frame = methods.FirstOrDefault(m => m?.DeclaringType?.Assembly == production);
        if (frame != null) ProductionWrites.Add($"{___pawn.LabelShort} {w?.defName} from {frame.DeclaringType.Name}.{frame.Name}");
    }
}

// Expected behaviour (CHANGELOG "Unreleased"; TESTING.md "Default-preset inheritance and tab integrations"):
// - BPC never writes a priority for a pawn WorkRoles manages.
// - With EPrime's WorkRoles, BPC's preset row appears once at the bottom of WorkRoles' Work tab.
// - Each Work preset saves and restores every pawn's roles. A preset where a pawn has no roles hands the pawn back to the
//   game's priorities and restores the preset's saved priorities, also after a save and reload.
// - Closing WorkRoles' Work tab saves the active Work preset.
// Mechanical setup: roles are set with WorkRoles' RoleCommands.PasteRoleSet (its copy/paste command), the tab is opened through
// MainTabsRoot and drawn for real frames, and the Work tab's preset flow is called directly. No WorkRoles UI is clicked.
// Mod set "workroles": Harmony, Core, LFS Core, Schedule, Animals, Work, WorkRoles, BPC (the player's own combination).
public class WorkRolesBatch : Batch
{
    private const string BpcHarmony = "KyleMHB.BetterPawnControlForked";
    private static readonly string[] SecondWorkCandidates = { "Cleaning", "PlantCutting", "Firefighter", "Crafting" };
    private static readonly FieldInfo LinkRoles = AccessTools.Field(typeof(WorkLink), "workRoles");
    private static readonly FieldInfo LinkColonist = AccessTools.Field(typeof(WorkLink), "colonist");

    public override string Id => "bpc-workroles";
    public override int SegmentCount => 2;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } =
        new[] { "wr.ready", "wr.roles-per-preset", "wr.work-tab-strip", "wr.close-saves", "wr.no-roles-reload", "wr.roles-reload", "wr.no-managed-writes" }
            .Select(id => new PlannedCase(id, Levels.Mechanical))
            .Concat(new[] { new PlannedCase("wr.screenshot", Levels.Evidence) }).ToArray();

    private static BpcTab work;
    private static BpcTab Work => work ??= new BpcTab("WorkManager", typeof(WorkLink));
    private static WorkTypeDef second;

    private static string ReadWork(Pawn p) => $"H{p.workSettings.GetPriority(WorkTypeDefOf.Hauling)}/{second.defName[0]}{p.workSettings.GetPriority(second)}";
    private static string State(Pawn p) => $"roles {WorkRolesApi.Roles(p)} {ReadWork(p)}";
    private static string Describe(IEnumerable<Pawn> pawns, Func<Pawn, string> read) => string.Join("; ", pawns.Select(p => $"{p.LabelShort} {read(p)}"));
    private static string SavedRoles(int zone, IEnumerable<Pawn> pawns) => string.Join(" | ", pawns.Select(p =>
        Work.LinksIn(zone).FirstOrDefault(l => LinkColonist.GetValue(l) == p) is Link l ? (string)LinkRoles.GetValue(l) ?? "null" : "no link"));

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        if (index == 1)
        {
            foreach (var w in Reloaded(ctx)) yield return w;
            yield break;
        }

        Kit.RemoveStartingColonists(ctx);
        ManagedWriteProbe.ProductionWrites.Clear();
        ManagedWriteProbe.ManagedWrites = ManagedWriteProbe.FixtureWrites = 0;
        ManagedWriteProbe.Install();
        var area = Kit.Area(ctx, 12, 6);
        var pawns = new List<Pawn>
        {
            Kit.Worker(ctx, area.Min + new IntVec3(2, 0, 2), WorkTypeDefOf.Hauling),
            Kit.Worker(ctx, area.Min + new IntVec3(8, 0, 2), WorkTypeDefOf.Hauling),
        };
        second = SecondWorkCandidates.Select(n => DefDatabase<WorkTypeDef>.GetNamedSilentFail(n))
            .FirstOrDefault(d => d != null && pawns.All(p => !p.WorkTypeIsDisabled(d)));
        Find.PlaySettings.useWorkPriorities = true;
        string afterSpawn = $"managed {string.Join(",", pawns.Select(p => WorkRolesApi.IsManaged(p)))}, managed writes {ManagedWriteProbe.ManagedWrites}, fixture {ManagedWriteProbe.FixtureWrites}";
        DrawProbe.Install();
        TabUi.HideTooltips = true;
        yield return Wait.Ticks(60);

        var counts = Kit.PatchCounts(BpcHarmony);
        int stripPatches = counts.Where(kv => kv.Key.StartsWith("BetterPawnControlForked.Patches.WorkRoles_DrawTabContents.")).Sum(kv => kv.Value);
        bool available = (bool)TabUi.StaticValue("BetterPawnControlForked.Widget_WorkRoles", "Available");
        var roles = WorkRolesApi.Store == null ? new List<int>() : WorkRolesApi.RoleIds;
        bool readyOk = WorkRolesApi.Seeded && roles.Count >= 2 && available && stripPatches == 2 && second != null;
        ctx.Begin("wr.ready").Expect("seeded", true).Expect("roles", ">= 2").Expect("bpcSeesWorkRoles", true).Expect("stripPatches", 2)
            .Observe("seeded", WorkRolesApi.Seeded).Observe("roles", roles.Count).Observe("bpcSeesWorkRoles", available)
            .Observe("stripPatches", stripPatches).Observe("secondWorkType", second?.defName ?? "none")
            .Observe("startState", Describe(pawns, p => "roles " + WorkRolesApi.Roles(p))).Observe("afterSpawn", afterSpawn)
            .Check(readyOk, "WorkRoles is not seeded, BPC does not see it, or the strip patch is not attached");
        if (!readyOk)
        {
            Kit.SkipRemaining(ctx, this, "WorkRoles or BPC's integration is not ready", CoverageReasons.SetupFailed);
            yield break;
        }
        int r1 = roles[0], r2 = roles[1];

        // Default: role r1. Battle: no roles, Hauling 4 / second 1.
        var w0 = Work.Find(0);
        var wB = Work.Add("BPC test no roles");
        foreach (var p in pawns) WorkRolesApi.SetRoles(p, r1);
        yield return Wait.Ticks(60);
        Work.Select(pawns, wB);
        foreach (var p in pawns) WorkRolesApi.SetRoles(p, Array.Empty<int>());
        yield return Wait.Ticks(30);
        foreach (var p in pawns) { p.workSettings.SetPriority(WorkTypeDefOf.Hauling, 4); p.workSettings.SetPriority(second, 1); }
        string unmanagedState = Describe(pawns, State);
        Work.Select(pawns, w0);
        yield return Wait.Ticks(60);
        string inDefault = Describe(pawns, State);
        bool defaultOk = pawns.All(p => WorkRolesApi.Roles(p) == r1.ToString());
        Work.Select(pawns, wB);
        yield return Wait.Ticks(250);
        string inBattle = Describe(pawns, State);
        string expectBattle = Describe(pawns, _ => $"roles none H4/{second.defName[0]}1");
        ctx.Begin("wr.roles-per-preset").Setup($"Default gave both colonists role {r1}; preset 'no roles' cleared their roles and set {expectBattle}")
            .Expect("inDefault", $"roles {r1} for both").Expect("inNoRoles", expectBattle).Subject(pawns.ToArray())
            .Observe("beforeSwitching", unmanagedState).Observe("inDefault", inDefault).Observe("inNoRoles", inBattle)
            .Observe("savedRolesDefault", SavedRoles(0, pawns)).Observe("savedRolesNoRoles", SavedRoles(BpcTab.Id(wB), pawns))
            .Check(defaultOk && inBattle == expectBattle,
                "switching Work presets did not restore each preset's roles, or the no-roles preset's priorities");

        // WorkRoles' Work tab: BPC's row draws once in the bottom strip, and closing the tab saves the active preset.
        Work.Select(pawns, w0);
        DrawProbe.Calls.Clear();
        var window = TabUi.Open("Work");
        yield return Wait.Frames(20);
        window = Find.WindowStack.Windows.FirstOrDefault(w => w.GetType().Name == "MainTabWindow_WorkRoles") ?? window;
        string shot = TabUi.Screenshot("workroles-work-tab");
        yield return Wait.Frames(3);
        var rowCalls = DrawProbe.Calls.Where(c => c.Row == "DrawWorkBPCButtons").ToList();
        int stripFrames = rowCalls.Where(c => c.YOffset == DrawProbe.StripOffset).Select(c => c.Frame).Distinct().Count();
        bool once = rowCalls.GroupBy(c => c.Frame).All(g => g.Count() == 1);
        ctx.Begin("wr.work-tab-strip").Setup("Opened the Work tab and drew 20 frames")
            .Expect("window", "MainTabWindow_WorkRoles").Expect("stripFrames", "> 0").Expect("onceperFrame", true)
            .Observe("window", window?.GetType().Name ?? "none").Observe("stripFrames", stripFrames).Observe("onceperFrame", once)
            .Observe("allRowCalls", DrawProbe.Describe(DrawProbe.Calls)).Observe("windowHeight", window?.windowRect.height ?? 0)
            .Observe("stripPosition", rowCalls.Count > 0 ? rowCalls[0].Position.ToString() : "none")
            .Check(window?.GetType().Name == "MainTabWindow_WorkRoles" && stripFrames > 0 && once && rowCalls.All(c => c.YOffset == DrawProbe.StripOffset),
                "BPC's row was not drawn once in the strip at the bottom of WorkRoles' Work tab");

        WorkRolesApi.SetRoles(pawns[0], r2);
        yield return Wait.Ticks(30);
        TabUi.Close();
        yield return Wait.Frames(2);
        string savedAfterClose = SavedRoles(0, pawns);
        ctx.Begin("wr.close-saves").Setup($"With WorkRoles' Work tab open, {pawns[0].LabelShort} was given role {r2} instead of {r1}, then the tab was closed")
            .Expect("savedRolesDefault", $"{r2}:0:0 | {r1}:0:0").Observe("savedRolesDefault", savedAfterClose)
            .Check(savedAfterClose == $"{r2}:0:0 | {r1}:0:0", "closing WorkRoles' Work tab did not save the pawns' roles into the active preset");
        ctx.Begin("wr.screenshot").Evidence(shot).Observe("file", shot).Check(true, "");

        ctx.Remember("pawns", string.Join(",", pawns.Select(p => p.ThingID)));
        ctx.Remember("second", second.defName);
        ctx.Remember("battle", BpcTab.Id(wB).ToString());
        ctx.Remember("r1", r1.ToString());
        ctx.Remember("r2", r2.ToString());
        yield return Wait.Reload();
    }

    private IEnumerable<Wait> Reloaded(BatchContext ctx)
    {
        if (ctx.Recall("pawns") == null) yield break;
        var ids = ctx.Recall("pawns").Split(',');
        var pawns = ids.Select(id => ctx.Map.mapPawns.AllPawnsSpawned.FirstOrDefault(p => p.ThingID == id)).Where(p => p != null).ToList();
        second = DefDatabase<WorkTypeDef>.GetNamed(ctx.Recall("second"));
        var w0 = Work.Find(0);
        var wB = Work.Find(int.Parse(ctx.Recall("battle")));
        string r1 = ctx.Recall("r1"), r2 = ctx.Recall("r2");
        if (!Kit.Require(ctx, "wr.no-roles-reload", (pawns.Count == ids.Length, "both colonists are found after reload"), (wB != null, "the no-roles preset exists")))
        {
            Kit.SkipRemaining(ctx, this, "the reloaded state is missing", CoverageReasons.SetupFailed);
            yield break;
        }
        string savedNoRoles = SavedRoles(BpcTab.Id(wB), pawns);
        string beforeSwitch = Describe(pawns, State);
        Work.Select(pawns, wB);
        yield return Wait.Ticks(250);
        string expectBattle = Describe(pawns, _ => $"roles none H4/{second.defName[0]}1");
        ctx.Begin("wr.no-roles-reload").Setup("After reload, with the default active, the no-roles preset was selected")
            .Expect("savedRolesNoRoles", "(empty) | (empty)").Expect("inNoRoles", expectBattle).Subject(pawns.ToArray())
            .Observe("savedRolesNoRoles", savedNoRoles).Observe("beforeSwitch", beforeSwitch).Observe("inNoRoles", Describe(pawns, State))
            .Check(savedNoRoles == " | " && Describe(pawns, State) == expectBattle,
                "after reload, the no-roles preset did not hand the pawns back to plain priorities with its saved values");

        Work.Select(pawns, w0);
        yield return Wait.Ticks(60);
        string roles = Describe(pawns, p => WorkRolesApi.Roles(p));
        string expectRoles = $"{pawns[0].LabelShort} {r2}; {pawns[1].LabelShort} {r1}";
        ctx.Begin("wr.roles-reload").Setup("Then the default preset was selected again")
            .Expect("roles", expectRoles).Observe("roles", roles).Subject(pawns.ToArray())
            .Check(roles == expectRoles, "after reload, the default preset did not restore each pawn's roles");

        // Over the whole batch, BPC wrote no priority for a role-managed pawn. The fixture's own writes to the new colonists, which
        // WorkRoles already manages when Kit.Worker sets their priorities, show that the probe sees blocked writes at all.
        ctx.Begin("wr.no-managed-writes").Setup("A Harmony prefix on Pawn_WorkSettings.SetPriority watched the batch from before the colonists spawned")
            .Expect("writesFromBpc", 0).Expect("writesFromFixture", "> 0")
            .Observe("writesFromBpc", ManagedWriteProbe.ProductionWrites.Count).Observe("writesFromFixture", ManagedWriteProbe.FixtureWrites)
            .Observe("allManagedWrites", ManagedWriteProbe.ManagedWrites)
            .Observe("first", string.Join("; ", ManagedWriteProbe.ProductionWrites.Take(5)))
            .Check(ManagedWriteProbe.ProductionWrites.Count == 0 && ManagedWriteProbe.FixtureWrites > 0,
                ManagedWriteProbe.FixtureWrites == 0 ? "the probe saw no write to a managed pawn, so it proves nothing" : "BPC wrote work priorities for pawns that WorkRoles manages");
    }
}
