using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using RimWorldDevTests;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Expected behaviour (CHANGELOG 2.9.3 to 2.10.0; TESTING.md "In-game developer tests"):
// - Pressing a tab's preset button saves the current state and opens a menu of presets; choosing one applies it.
// - The menu offers "Make <preset> follow <default> again" only while a non-default preset is open, and choosing it puts the
//   preset's settings back on the default's.
// - A drug policy changed from the Assign tab's dropdown is kept in the active preset and survives a preset round trip (2.9.4).
// - Manage Policies' delete button removes the preset, sets emergency levels that used it to Auto and clears a clipboard copied
//   from it (2.9.4).
// - The emergency toggle in the play settings applies the emergency presets and restores the previous ones when pressed again.
// Mechanical setup: tabs and the Manage Policies dialog are opened in code and drawn for real frames. UiClick makes one named
// button report a click during a real draw, so the code behind each button runs as it does for the mouse; float-menu options
// are chosen with FloatMenuOption.Chosen, then the menu closes, as a click on the option does.
public class UiBatch : Batch
{
    private const int DrawFrames = 8;
    private static readonly string[] SecondWorkCandidates = { "Cleaning", "PlantCutting", "Firefighter", "Crafting" };
    private static readonly FieldInfo AssignDrug = AccessTools.Field(typeof(AssignLink), "drugPolicy");
    private static readonly FieldInfo AssignColonist = AccessTools.Field(typeof(AssignLink), "colonist");

    public override string Id => "bpc-ui";
    public override int SegmentCount => 1;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } = new[]
    {
        "ui.assign-menu", "ui.follow-menu", "ui.schedule-menu", "ui.work-menu", "ui.drug-dropdown", "ui.delete-button", "ui.emergency-toggle",
    }.Select(id => new PlannedCase(id, Levels.PlayerWorkflow)).ToArray();

    private static BpcTab assign, work, schedule;
    private static BpcTab Assign => assign ??= new BpcTab("AssignManager", typeof(AssignLink));
    private static BpcTab Work => work ??= new BpcTab("WorkManager", typeof(WorkLink));
    private static BpcTab Schedule => schedule ??= new BpcTab("ScheduleManager", typeof(ScheduleLink));
    private static WorkTypeDef second;

    private static string Describe(IEnumerable<Pawn> pawns, Func<Pawn, string> read) => string.Join("; ", pawns.Select(p => $"{p.LabelShort} {read(p)}"));
    private static bool All(IEnumerable<Pawn> pawns, Func<Pawn, string> read, string expected) => pawns.All(p => read(p) == expected);
    private static string Outfit(Pawn p) => p.outfits.CurrentApparelPolicy?.label;
    private static string AreaOf(Pawn p) => p.playerSettings.AreaRestrictionInPawnCurrentMap?.Label ?? "unrestricted";
    private static string WorkOf(Pawn p) => $"H{p.workSettings.GetPriority(WorkTypeDefOf.Hauling)}/{second.defName[0]}{p.workSettings.GetPriority(second)}";

    // Presses the tab's preset button (labelled with the active preset), waits for the menu, and returns its option labels.
    private static IEnumerable<Wait> OpenPresetMenu(BpcTab tab, List<string> labels)
    {
        UiClick.CloseMenus();
        UiClick.Text(tab.Active.label);
        yield return Wait.Frames(DrawFrames);
        labels.Clear();
        if (UiClick.Menu != null) labels.AddRange(UiClick.Options(UiClick.Menu).Select(o => o.Label));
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
        second = SecondWorkCandidates.Select(n => DefDatabase<WorkTypeDef>.GetNamedSilentFail(n))
            .FirstOrDefault(d => d != null && pawns.All(p => !p.WorkTypeIsDisabled(d)));
        if (!Kit.Require(ctx, "ui.assign-menu", (second != null, "both colonists can do one of " + string.Join(", ", SecondWorkCandidates))))
        {
            Kit.SkipRemaining(ctx, this, "no shared second work type", CoverageReasons.SetupFailed);
            yield break;
        }
        Find.PlaySettings.useWorkPriorities = true;
        foreach (var label in new[] { "BPC ui O1", "BPC ui O2" }) Current.Game.outfitDatabase.MakeNewOutfit().label = label;
        foreach (var label in new[] { "BPC ui D1", "BPC ui D2", "BPC ui D3" }) Current.Game.drugPolicyDatabase.MakeNewDrugPolicy().label = label;
        foreach (var label in new[] { "BPC ui area 1", "BPC ui area 2" })
        {
            ctx.Map.areaManager.TryMakeNewAllowed(out Area_Allowed made);
            made.RenamableLabel = label;
            foreach (var cell in area) made[cell] = true;
        }
        Area AreaNamed(string label) => ctx.Map.areaManager.AllAreas.First(a => a.Label == label);
        // Unique preset labels, so the pressed button and the chosen option can't be confused with other UI text.
        foreach (var tab in new[] { Assign, Schedule, Work }) tab.Find(0).label = "BPC ui default";
        var a0 = Assign.Find(0); var aB = Assign.Add("BPC ui Battle");
        var s0 = Schedule.Find(0); var sB = Schedule.Add("BPC ui Battle");
        var w0 = Work.Find(0); var wB = Work.Add("BPC ui Battle");
        foreach (var p in pawns)
        {
            p.outfits.CurrentApparelPolicy = Current.Game.outfitDatabase.AllOutfits.First(o => o.label == "BPC ui O1");
            p.playerSettings.AreaRestrictionInPawnCurrentMap = AreaNamed("BPC ui area 1");
            p.workSettings.SetPriority(WorkTypeDefOf.Hauling, 1);
            p.workSettings.SetPriority(second, 3);
        }
        UiClick.Install();
        TabUi.HideTooltips = true;
        ctx.Setup($"Two colonists; preset 'BPC ui default' and 'BPC ui Battle' in Assign, Schedule and Work; apparel O1, area 1, {WorkOf(pawns[0])}");
        var labels = new List<string>();
        string followLabel(BpcTab tab) => "BPC.FollowDefaultPreset".Translate(tab.Active.label, tab.Find(0).label);

        // ---- Assign: press the preset button, choose Battle; change the outfit; press again, choose the default, then Battle.
        TabUi.Open("Assign");
        yield return Wait.Frames(DrawFrames);
        var c = ctx.Begin("ui.assign-menu").Subject(pawns.ToArray());
        foreach (var w in OpenPresetMenu(Assign, labels)) yield return w;
        c.Step(labels.Contains("BPC ui Battle"), $"pressing the preset button opened a menu with Battle ({string.Join(" | ", labels)})");
        bool followOffered = labels.Contains(followLabel(Assign));
        c.Step(UiClick.Choose("BPC ui Battle"), "chose 'BPC ui Battle'");
        c.Step(Assign.Active == aB, "Battle is the active Assign preset");
        foreach (var p in pawns) p.outfits.CurrentApparelPolicy = Current.Game.outfitDatabase.AllOutfits.First(o => o.label == "BPC ui O2");
        c.Note("Changed both colonists' apparel policy to O2 in Battle");
        foreach (var w in OpenPresetMenu(Assign, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui default"), "pressed the preset button and chose the default");
        c.Step(All(pawns, Outfit, "BPC ui O1"), $"the default restored O1 ({Describe(pawns, Outfit)})");
        foreach (var w in OpenPresetMenu(Assign, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui Battle"), "pressed the preset button and chose Battle again");
        c.Step(All(pawns, Outfit, "BPC ui O2"), $"Battle restored the O2 it saved when the button was pressed ({Describe(pawns, Outfit)})");
        c.Conclude();

        // ---- The follow option: absent while the default is open, offered for Battle, and puts Battle back on the default's values.
        c = ctx.Begin("ui.follow-menu").Subject(pawns.ToArray());
        c.Step(!followOffered, "while the default was active, its menu had no follow option");
        foreach (var w in OpenPresetMenu(Assign, labels)) yield return w;
        string follow = followLabel(Assign);
        c.Step(labels.Contains(follow), $"with Battle active the menu offers '{follow}'");
        c.Step(UiClick.Choose(follow), "chose the follow option");
        c.Step(Assign.Active == aB && All(pawns, Outfit, "BPC ui O1"), $"Battle stays active and now has the default's O1 ({Describe(pawns, Outfit)})");
        c.Conclude();
        TabUi.Close();
        yield return Wait.Frames(2);

        // ---- Schedule and Work: the same round trip through the preset button and menu.
        TabUi.Open("Schedule");
        yield return Wait.Frames(DrawFrames);
        c = ctx.Begin("ui.schedule-menu").Subject(pawns.ToArray());
        foreach (var w in OpenPresetMenu(Schedule, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui Battle"), $"pressed the Schedule preset button and chose Battle ({string.Join(" | ", labels)})");
        foreach (var p in pawns) p.playerSettings.AreaRestrictionInPawnCurrentMap = AreaNamed("BPC ui area 2");
        c.Note("Restricted both colonists to area 2 in Battle");
        foreach (var w in OpenPresetMenu(Schedule, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui default"), "pressed the button and chose the default");
        c.Step(All(pawns, AreaOf, "BPC ui area 1"), $"the default restored area 1 ({Describe(pawns, AreaOf)})");
        foreach (var w in OpenPresetMenu(Schedule, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui Battle"), "pressed the button and chose Battle");
        c.Step(All(pawns, AreaOf, "BPC ui area 2"), $"Battle restored area 2 ({Describe(pawns, AreaOf)})");
        c.Conclude();
        TabUi.Close();
        yield return Wait.Frames(2);

        TabUi.Open("Work");
        yield return Wait.Frames(DrawFrames);
        c = ctx.Begin("ui.work-menu").Subject(pawns.ToArray());
        string w0Text = WorkOf(pawns[0]);
        foreach (var w in OpenPresetMenu(Work, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui Battle"), $"pressed the Work preset button and chose Battle ({string.Join(" | ", labels)})");
        foreach (var p in pawns) p.workSettings.SetPriority(WorkTypeDefOf.Hauling, 4);
        string wBText = WorkOf(pawns[0]);
        c.Note($"Set Hauling 4 in Battle ({wBText})");
        foreach (var w in OpenPresetMenu(Work, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui default"), "pressed the button and chose the default");
        c.Step(All(pawns, WorkOf, w0Text), $"the default restored {w0Text} ({Describe(pawns, WorkOf)})");
        foreach (var w in OpenPresetMenu(Work, labels)) yield return w;
        c.Step(UiClick.Choose("BPC ui Battle"), "pressed the button and chose Battle");
        c.Step(All(pawns, WorkOf, wBText), $"Battle restored {wBText} ({Describe(pawns, WorkOf)})");
        foreach (var w in OpenPresetMenu(Work, labels)) yield return w;
        UiClick.Choose("BPC ui default");
        c.Conclude();
        TabUi.Close();
        yield return Wait.Frames(2);

        // ---- Assign's drug dropdown: the vanilla column's menu, then BPC's float-menu close hook saves the change.
        var drug1 = Current.Game.drugPolicyDatabase.AllPolicies.First(d => d.label == "BPC ui D1");
        var drug2 = Current.Game.drugPolicyDatabase.AllPolicies.First(d => d.label == "BPC ui D2");
        var drug3 = Current.Game.drugPolicyDatabase.AllPolicies.First(d => d.label == "BPC ui D3");
        Assign.Select(pawns, a0);
        pawns[0].drugs.CurrentPolicy = drug1;
        pawns[1].drugs.CurrentPolicy = drug3;
        Assign.Select(pawns, a0);
        TabUi.Open("Assign");
        yield return Wait.Frames(DrawFrames);
        c = ctx.Begin("ui.drug-dropdown").Subject(pawns[0]);
        c.Note($"{pawns[0].LabelShort} has drug policy D1 and {pawns[1].LabelShort} D3, saved in the default Assign preset");
        UiClick.Text("BPC ui D1");
        yield return Wait.Frames(DrawFrames);
        string menuLabels = UiClick.OptionLabels(UiClick.Menu);
        c.Step(UiClick.Menu != null, $"pressing {pawns[0].LabelShort}'s drug policy button opened the dropdown ({menuLabels})");
        c.Step(UiClick.Choose("BPC ui D2"), "chose D2 and the menu closed");
        yield return Wait.Frames(2);
        c.Step(pawns[0].drugs.CurrentPolicy == drug2, $"{pawns[0].LabelShort}'s drug policy is D2");
        var link = Assign.LinksIn(0).FirstOrDefault(l => AssignColonist.GetValue(l) == pawns[0]);
        c.Step(link != null && AssignDrug.GetValue(link) == drug2, $"the default preset's link holds D2 ({(link == null ? "no link" : ((DrugPolicy)AssignDrug.GetValue(link))?.label)})");
        foreach (var w in OpenPresetMenu(Assign, labels)) yield return w;
        UiClick.Choose("BPC ui Battle");
        foreach (var w in OpenPresetMenu(Assign, labels)) yield return w;
        UiClick.Choose("BPC ui default");
        c.Step(pawns[0].drugs.CurrentPolicy == drug2, $"after switching to Battle and back with the preset button, {pawns[0].LabelShort} has D2 ({pawns[0].drugs.CurrentPolicy?.label})");
        c.Conclude();
        TabUi.Close();
        yield return Wait.Frames(2);

        // ---- Manage Policies' delete button on a Work preset used by both emergency levels and copied to the clipboard.
        var doomed = Work.Add("BPC ui Doomed");
        int doomedId = BpcTab.Id(doomed);
        Work.Select(pawns, doomed);
        Work.Copy();
        Work.Select(pawns, w0);
        BpcEmergency.SetPolicy(1, "work", doomed);
        BpcEmergency.SetPolicy(0, "work", doomed);
        var dialogType = AccessTools.TypeByName("BetterPawnControlForked.Dialog_ManagePolicies");
        var dialog = (Window)Activator.CreateInstance(dialogType, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new object[] { ctx.Map }, null);
        Find.WindowStack.Add(dialog);
        yield return Wait.Frames(DrawFrames);
        c = ctx.Begin("ui.delete-button");
        c.Note($"Work preset 'BPC ui Doomed' (id {doomedId}) is copied to the clipboard and set for both emergency levels");
        UiClick.Icon(UiClick.BpcTexture("Delete"), doomed);
        yield return Wait.Frames(DrawFrames);
        c.Step(UiClick.LastPressed?.Contains("BPC ui Doomed") == true, $"pressed the delete button in Doomed's row ({UiClick.LastPressed})");
        c.Step(Work.Find(doomedId) == null, "Doomed is gone from the Work presets");
        c.Step(BpcTab.Id(BpcEmergency.PolicyFor(1, "work")) == 0 && BpcTab.Id(BpcEmergency.PolicyFor(0, "work")) == 0,
            $"both emergency levels now use Auto (ids {BpcTab.Id(BpcEmergency.PolicyFor(1, "work"))} and {BpcTab.Id(BpcEmergency.PolicyFor(0, "work"))})");
        c.Step(Work.Clipboard.Count == 0, $"the clipboard copied from Doomed is empty ({Work.Clipboard.Count} entries)");
        c.Step(Work.Find(BpcTab.Id(wB)) != null, "Battle, in the same column, is still there");
        c.Conclude();
        dialog.Close(doCloseSound: false);
        yield return Wait.Frames(2);

        // ---- The emergency toggle in the play settings, with level 1 using Battle for Work.
        BpcEmergency.SetPolicy(1, "work", wB);
        Work.Select(pawns, w0);
        string beforeEmergency = WorkOf(pawns[0]);
        c = ctx.Begin("ui.emergency-toggle").Subject(pawns.ToArray());
        c.Note($"Emergency level 1 uses Battle ({wBText}) for Work; the default ({beforeEmergency}) is active");
        UiClick.Icon(UiClick.BpcTexture("EmergencyOff"));
        yield return Wait.Frames(DrawFrames);
        c.Step(BpcEmergency.OnAlert, $"pressing the emergency button turned emergency mode on ({UiClick.LastPressed})");
        c.Step(Work.Active == wB && All(pawns, WorkOf, wBText), $"Battle is active with {wBText} ({Describe(pawns, WorkOf)})");
        UiClick.Icon(UiClick.BpcTexture("EmergencyOn"));
        yield return Wait.Frames(DrawFrames);
        c.Step(!BpcEmergency.OnAlert, "pressing it again turned emergency mode off");
        c.Step(BpcTab.Id(Work.Active) == 0 && All(pawns, WorkOf, beforeEmergency), $"the default is back with {beforeEmergency} ({Describe(pawns, WorkOf)})");
        c.Conclude();
        UiClick.Disarm();
    }
}
