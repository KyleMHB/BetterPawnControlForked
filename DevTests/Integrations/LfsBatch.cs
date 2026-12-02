using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorldDevTests;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Expected behaviour (CHANGELOG "Unreleased"; TESTING.md "Default-preset inheritance and tab integrations"):
// - With [LFS] UI Rethemed - Schedule, Work and Animals, BPC's preset row is drawn once, in a strip at the bottom of each
//   themed tab, and not by the vanilla pawn-table postfix.
// - Closing the themed Schedule tab saves the active preset, as closing the vanilla tab does.
// - With an LFS tab switched back to vanilla in its settings, the vanilla row returns and the strip is not drawn.
// Mechanical setup: the tabs are opened and closed through MainTabsRoot, as the bottom bar does, and drawn for real frames.
// A test-side Harmony postfix records each call to BPC's row-drawing helpers. No button in the row is clicked.
// Mod set "lfs": Harmony, Core, LFS Core, Schedule, Animals, Work, BPC. Run with --mods lfs.
public class LfsBatch : Batch
{
    private const int DrawFrames = 20;
    private const string BpcHarmony = "KyleMHB.BetterPawnControlForked";

    private static readonly (string Case, string Button, string Row, string LfsMod, string Setting, string TabType)[] Tabs =
    {
        ("lfs.schedule-strip", "Schedule", "DrawSheduleBPCButtons", "UIRethemed.Schedule.UIRethemedScheduleMod", "scheduleTab", "UIRethemed.Schedule.ScheduleTab"),
        ("lfs.work-strip", "Work", "DrawWorkBPCButtons", "UIRethemed.Work.UIRethemedWorkMod", "workTab", "UIRethemed.Work.WorkTab"),
        ("lfs.animals-strip", "Animals", "DrawAnimalBPCButtons", "UIRethemed.Animals.UIRethemedAnimalsMod", "animalsTab", "UIRethemed.Animals.AnimalsTab"),
    };

    public override string Id => "bpc-lfs";
    public override int SegmentCount => 1;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } =
        new[] { "lfs.ready" }.Concat(Tabs.Select(t => t.Case)).Concat(new[] { "lfs.schedule-close-saves", "lfs.strip-click", "lfs.vanilla-fallback" })
            .Select(id => new PlannedCase(id, Levels.Mechanical))
            .Concat(new[] { new PlannedCase("lfs.screenshots", Levels.Evidence) }).ToArray();

    private static readonly Dictionary<string, bool> savedSettings = new();

    public static void RestoreSettings()
    {
        foreach (var tab in Tabs)
            if (savedSettings.TryGetValue(tab.LfsMod, out bool value)) TabUi.SetSetting(tab.LfsMod, tab.Setting, value);
        savedSettings.Clear();
    }

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        Kit.RemoveStartingColonists(ctx);
        var area = Kit.Area(ctx, 12, 6);
        var pawns = new List<Pawn>
        {
            Kit.Worker(ctx, area.Min + new IntVec3(2, 0, 2), WorkTypeDefOf.Hauling),
            Kit.Worker(ctx, area.Min + new IntVec3(8, 0, 2), WorkTypeDefOf.Hauling),
        };
        var animal = PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamedSilentFail("Husky") ?? DefDatabase<PawnKindDef>.GetNamed("Muffalo"), Faction.OfPlayer);
        GenSpawn.Spawn(animal, area.Min + new IntVec3(5, 0, 4), ctx.Map);
        ctx.Setup($"Two colonists and a tamed {animal.def.label} on a 75x75 map");
        DrawProbe.Install();
        TabUi.HideTooltips = true;

        var counts = Kit.PatchCounts(BpcHarmony);
        int Count(string cls) => counts.Where(kv => kv.Key.StartsWith("BetterPawnControlForked.Patches." + cls + ".")).Sum(kv => kv.Value);
        var ready = Tabs.Select(t => (t.TabType, on: (bool)TabUi.StaticValue(t.TabType, "On"))).ToList();
        var patchClasses = new[] { "UIRethemedSchedule_Draw", "UIRethemedWork_Draw", "UIRethemedAnimals_Draw" };
        bool readyOk = ready.All(r => r.on) && patchClasses.All(c => Count(c) == 2);
        ctx.Begin("lfs.ready").Expect("themedTabsOn", "all true").Expect("bpcPatchesPerTab", "2 (prefix and postfix) each")
            .Observe("themedTabsOn", string.Join(", ", ready.Select(r => $"{r.TabType.Split('.').Last()}={r.on}")))
            .Observe("bpcPatchesPerTab", string.Join(", ", patchClasses.Select(c => $"{c}={Count(c)}")))
            .Check(readyOk, "an LFS tab is not themed, or a BPC strip patch is not attached");
        if (!readyOk)
        {
            Kit.SkipRemaining(ctx, this, "LFS tabs or BPC strip patches are not ready", CoverageReasons.SetupFailed);
            yield break;
        }

        var shots = new List<string>();
        foreach (var tab in Tabs)
        {
            DrawProbe.Calls.Clear();
            var window = TabUi.Open(tab.Button);
            yield return Wait.Frames(DrawFrames);
            shots.Add(TabUi.Screenshot("lfs-" + tab.Button.ToLowerInvariant()));
            yield return Wait.Frames(3);
            var rowCalls = DrawProbe.Calls.Where(c => c.Row == tab.Row).ToList();
            var strip = rowCalls.Where(c => c.YOffset == DrawProbe.StripOffset).ToList();
            int vanilla = rowCalls.Count - strip.Count;
            int frames = strip.Select(c => c.Frame).Distinct().Count();
            bool once = strip.GroupBy(c => c.Frame).All(g => g.Count() == 1);
            float height = window?.windowRect.height ?? 0;
            bool inside = strip.All(c => c.Position.y > 0 && c.Position.y + 46f <= height);
            string windowType = window?.GetType().Name ?? "none";
            ctx.Begin(tab.Case).Setup($"Opened {tab.Button} and drew {DrawFrames} frames")
                .Expect("window", tab.Button == "Animals" ? "MainTabWindow_Animals" : "MainTabWindow_" + tab.Button)
                .Expect("stripFrames", "> 0").Expect("vanillaRowCalls", 0).Expect("callsPerFrame", 1).Expect("stripInsideWindow", true)
                .Observe("window", windowType).Observe("stripFrames", frames).Observe("vanillaRowCalls", vanilla).Observe("callsPerFrame", once ? 1 : 2)
                .Observe("stripPosition", strip.Count > 0 ? strip[0].Position.ToString() : "none").Observe("windowHeight", height)
                .Observe("allRowCalls", DrawProbe.Describe(DrawProbe.Calls))
                .Check(frames > 0 && vanilla == 0 && once && inside, "the BPC row was not drawn once in the themed tab's bottom strip");

            if (tab.Button == "Schedule")
            {
                // Closing the themed tab saves the active Schedule preset.
                var newArea = MakeArea(ctx, area);
                foreach (var p in pawns) p.playerSettings.AreaRestrictionInPawnCurrentMap = newArea;
                TabUi.Close();
                yield return Wait.Frames(2);
                var schedule = new BpcTab("ScheduleManager", typeof(ScheduleLink));
                var areaField = HarmonyLib.AccessTools.Field(typeof(ScheduleLink), "area");
                var colonistField = HarmonyLib.AccessTools.Field(typeof(ScheduleLink), "colonist");
                var saved = schedule.LinksIn(0).Where(l => pawns.Contains((Pawn)colonistField.GetValue(l))).Select(l => ((Area)areaField.GetValue(l))?.Label ?? "none").ToList();
                ctx.Begin("lfs.schedule-close-saves").Setup($"With the themed Schedule tab open, both colonists were restricted to '{newArea.Label}', then the tab was closed")
                    .Expect("savedAreas", $"{newArea.Label} for both").Observe("savedAreas", string.Join(", ", saved))
                    .Check(saved.Count == pawns.Count && saved.All(s => s == newArea.Label), "closing the themed Schedule tab did not save the preset");
            }
            else TabUi.Close();
            yield return Wait.Frames(2);
        }

        // The strip's preset button on the themed Schedule tab: pressing it and choosing a preset applies that preset.
        var scheduleTab = new BpcTab("ScheduleManager", typeof(ScheduleLink));
        var battle = scheduleTab.Add("BPC lfs Battle");
        var start = scheduleTab.Active;
        UiClick.Install();
        TabUi.Open("Schedule");
        yield return Wait.Frames(8);
        var sc = ctx.Begin("lfs.strip-click").Subject(pawns.ToArray());
        UiClick.Text(start.label);
        yield return Wait.Frames(8);
        sc.Step(UiClick.Menu != null, $"pressing the strip's preset button opened the preset menu ({UiClick.OptionLabels(UiClick.Menu)})");
        sc.Step(UiClick.Choose("BPC lfs Battle"), "chose 'BPC lfs Battle'");
        sc.Step(scheduleTab.Active == battle, $"Battle is the active Schedule preset ({scheduleTab.Active.label})");
        UiClick.Text(battle.label);
        yield return Wait.Frames(8);
        sc.Step(UiClick.Choose(start.label), $"pressed the button again and chose '{start.label}'");
        sc.Step(scheduleTab.Active == start, $"'{start.label}' is active again");
        sc.Conclude();
        TabUi.Close();
        yield return Wait.Frames(2);

        // Each LFS tab switched back to vanilla: the vanilla row returns and the strip is not drawn.
        foreach (var tab in Tabs)
        {
            savedSettings[tab.LfsMod] = TabUi.GetSetting(tab.LfsMod, tab.Setting);
            TabUi.SetSetting(tab.LfsMod, tab.Setting, false);
        }
        var fallback = new List<string>();
        bool fallbackOk = true;
        foreach (var tab in Tabs)
        {
            DrawProbe.Calls.Clear();
            TabUi.Open(tab.Button);
            yield return Wait.Frames(DrawFrames);
            if (tab.Button == "Schedule") shots.Add(TabUi.Screenshot("vanilla-schedule"));
            yield return Wait.Frames(3);
            var rowCalls = DrawProbe.Calls.Where(c => c.Row == tab.Row).ToList();
            int strip = rowCalls.Count(c => c.YOffset == DrawProbe.StripOffset);
            int vanillaFrames = rowCalls.Where(c => c.YOffset != DrawProbe.StripOffset).Select(c => c.Frame).Distinct().Count();
            bool once = rowCalls.GroupBy(c => c.Frame).All(g => g.Count() == 1);
            fallback.Add($"{tab.Button}: vanilla frames {vanillaFrames}, strip calls {strip}, once per frame {once}");
            fallbackOk &= vanillaFrames > 0 && strip == 0 && once;
            TabUi.Close();
            yield return Wait.Frames(2);
        }
        RestoreSettings();
        ctx.Begin("lfs.vanilla-fallback").Setup("Each LFS tab was switched back to vanilla in its settings, then opened")
            .Expect("each tab", "vanilla frames > 0, strip calls 0, once per frame True")
            .Observe("tabs", string.Join("; ", fallback))
            .Check(fallbackOk, "with an LFS tab switched off, the vanilla BPC row did not return, or was drawn twice");

        ctx.Begin("lfs.screenshots").Evidence(string.Join("; ", shots)).Observe("files", shots.Count).Check(shots.Count == 4, "a screenshot was not requested");
    }

    private static Area MakeArea(BatchContext ctx, CellRect rect)
    {
        ctx.Map.areaManager.TryMakeNewAllowed(out Area_Allowed made);
        made.RenamableLabel = "BPC LFS close test";
        foreach (var cell in rect) made[cell] = true;
        return made;
    }
}
