using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorldDevTests;
using Verse;

namespace BetterPawnControlForked.DevTests;

// Expected behaviour (CHANGELOG "Unreleased"; TESTING.md "Default-preset inheritance and tab integrations"):
// - On the Assign, Schedule and Work tabs a pawn's setting in another preset follows the default preset (id 0) until it is
//   changed there. A changed setting keeps its value; the other settings of the same pawn in the same preset still follow.
// - Setting a value back to the default's makes it follow again.
// - "Make <preset> follow <default> again" puts every setting of the open preset back on the default.
// - Links from older saves (tracksDefault false) keep their values until that option is used.
// - Switching from the default preset to another, including turning emergency mode on, first saves the default's live values.
// - Copy/paste into another preset records which pasted values follow; pasting into the default leaves nothing following.
// - Which settings follow, and legacy links, survive a save and reload.
// Mechanical setup: the tabs' flow is called directly (the active-policy button saves the current state, the chosen menu option
// loads the preset), the follow option's method is invoked, and Copy/Paste call the Manage Policies buttons' methods.
// No tab, button or menu is clicked.
public class InheritanceBatch : Batch
{
    private static readonly string[] SecondWorkCandidates = { "Cleaning", "PlantCutting", "Firefighter", "Crafting" };

    public override string Id => "bpc-inheritance";
    public override int SegmentCount => 2;
    public override int MapSize => 75;
    public override IReadOnlyList<PlannedCase> Plan { get; } = new[]
    {
        "bpc.inherit-assign", "bpc.refollow-assign", "bpc.inherit-schedule", "bpc.inherit-work", "bpc.inherit-nondefault-path",
        "bpc.follow-default-option", "bpc.legacy-links", "bpc.paste-inherit", "bpc.emergency-saves-default",
        "bpc.inherit-reload", "bpc.legacy-reload", "bpc.paste-into-default",
    }.Select(id => new PlannedCase(id, Levels.Mechanical)).ToArray();

    private static BpcTab assign, work, schedule;
    private static BpcTab Assign => assign ??= new BpcTab("AssignManager", typeof(AssignLink));
    private static BpcTab Work => work ??= new BpcTab("WorkManager", typeof(WorkLink));
    private static BpcTab Schedule => schedule ??= new BpcTab("ScheduleManager", typeof(ScheduleLink));

    private static string Describe(IEnumerable<Pawn> pawns, Func<Pawn, string> read) => string.Join("; ", pawns.Select(p => $"{p.LabelShort} {read(p)}"));
    private static bool All(IEnumerable<Pawn> pawns, Func<Pawn, string> read, string expected) => pawns.All(p => read(p) == expected);

    // Assign: outfit and reading policy.
    private static ApparelPolicy Outfit(string label) => Current.Game.outfitDatabase.AllOutfits.First(o => o.label == label);
    private static ReadingPolicy Reading(string label) => Current.Game.readingPolicyDatabase.AllReadingPolicies.First(o => o.label == label);
    private static void SetAssign(IEnumerable<Pawn> pawns, string outfit, string reading)
    {
        foreach (var p in pawns)
        {
            if (outfit != null) p.outfits.CurrentApparelPolicy = Outfit(outfit);
            if (reading != null) p.reading.CurrentPolicy = Reading(reading);
        }
    }
    private static string ReadAssign(Pawn p) => $"{p.outfits.CurrentApparelPolicy?.label}/{p.reading.CurrentPolicy?.label}";

    // Work: Hauling and a second work type.
    private static WorkTypeDef second;
    private static void SetWork(IEnumerable<Pawn> pawns, int? hauling, int? other)
    {
        foreach (var p in pawns)
        {
            if (hauling.HasValue) p.workSettings.SetPriority(WorkTypeDefOf.Hauling, hauling.Value);
            if (other.HasValue) p.workSettings.SetPriority(second, other.Value);
        }
    }
    private static string ReadWork(Pawn p) => $"H{p.workSettings.GetPriority(WorkTypeDefOf.Hauling)}/{second.defName[0]}{p.workSettings.GetPriority(second)}";
    private static string WorkText(int hauling, int other) => $"H{hauling}/{second.defName[0]}{other}";

    // Schedule: allowed area and the timetable (first letter of each hour's assignment).
    private static Area AreaNamed(Map map, string label) => map.areaManager.AllAreas.First(a => a.Label == label);
    private static string Day(bool sleepy) => string.Join("", Enumerable.Range(0, 24).Select(h => (sleepy && h < 8 ? TimeAssignmentDefOf.Sleep : TimeAssignmentDefOf.Anything).defName[0]));
    private static void SetSchedule(IEnumerable<Pawn> pawns, Area area, bool? sleepy)
    {
        foreach (var p in pawns)
        {
            if (area != null) p.playerSettings.AreaRestrictionInPawnCurrentMap = area;
            if (sleepy.HasValue)
                for (int h = 0; h < 24; h++) p.timetable.SetAssignment(h, sleepy.Value && h < 8 ? TimeAssignmentDefOf.Sleep : TimeAssignmentDefOf.Anything);
        }
    }
    private static string ReadSchedule(Pawn p) =>
        $"{p.playerSettings.AreaRestrictionInPawnCurrentMap?.Label ?? "unrestricted"}/{string.Join("", p.timetable.times.Select(t => t.defName[0]))}";

    public override IEnumerable<Wait> Segment(int index, BatchContext ctx)
    {
        if (index == 1)
        {
            foreach (var w in Reloaded(ctx)) yield return w;
            yield break;
        }

        Kit.RemoveStartingColonists(ctx);
        var area = Kit.Area(ctx, 12, 6);
        var pawns = new List<Pawn>
        {
            Kit.Worker(ctx, area.Min + new IntVec3(2, 0, 2), WorkTypeDefOf.Hauling),
            Kit.Worker(ctx, area.Min + new IntVec3(8, 0, 2), WorkTypeDefOf.Hauling),
        };
        second = SecondWorkCandidates.Select(n => DefDatabase<WorkTypeDef>.GetNamedSilentFail(n))
            .FirstOrDefault(d => d != null && pawns.All(p => !p.WorkTypeIsDisabled(d)));
        if (!Kit.Require(ctx, "bpc.inherit-assign", (second != null, "both colonists can do one of " + string.Join(", ", SecondWorkCandidates))))
        {
            Kit.SkipRemaining(ctx, this, "no shared second work type", CoverageReasons.SetupFailed);
            yield break;
        }
        Find.PlaySettings.useWorkPriorities = true;
        foreach (var label in new[] { "BPC O1", "BPC O2" }) Current.Game.outfitDatabase.MakeNewOutfit().label = label;
        foreach (var label in new[] { "BPC R1", "BPC R2", "BPC R3" }) Current.Game.readingPolicyDatabase.MakeNewReadingPolicy().label = label;
        foreach (var label in new[] { "BPC area 1", "BPC area 2", "BPC area 3" })
        {
            ctx.Map.areaManager.TryMakeNewAllowed(out Area_Allowed made);
            made.RenamableLabel = label;
            foreach (var cell in area) made[cell] = true;
        }
        ctx.Setup($"Two colonists; manual work priorities on; second work type {second.defName}; apparel policies BPC O1/O2, " +
            "reading policies BPC R1/R2/R3, allowed areas BPC area 1/2/3");

        // ---- Assign: B overrides reading only; the default then changes outfit and reading.
        var a0 = Assign.Find(0);
        var aB = Assign.Add("BPC test Battle");
        SetAssign(pawns, "BPC O1", "BPC R1");
        Assign.Select(pawns, aB);
        SetAssign(pawns, null, "BPC R2");
        Assign.Select(pawns, a0);
        SetAssign(pawns, "BPC O2", "BPC R3");
        Assign.Select(pawns, aB);
        ctx.Begin("bpc.inherit-assign").Setup("Battle took R2 for reading; the default then changed outfit O1 to O2 and reading R1 to R3")
            .Expect("inBattle", "BPC O2/BPC R2 for both").Subject(pawns.ToArray())
            .Observe("inBattle", Describe(pawns, ReadAssign))
            .Observe("battleInherited", string.Join(" | ", Assign.LinksIn(BpcTab.Id(aB)).Select(BpcLink.InheritedText)))
            .Check(All(pawns, ReadAssign, "BPC O2/BPC R2"), "Battle did not take the default's new outfit, or lost its own reading policy");

        // Setting reading back to the default's value makes it follow again.
        SetAssign(pawns, null, "BPC R3");
        Assign.Select(pawns, a0);
        SetAssign(pawns, null, "BPC R1");
        Assign.Select(pawns, aB);
        ctx.Begin("bpc.refollow-assign").Setup("Battle set reading back to R3, the default's value; the default then changed reading to R1")
            .Expect("inBattle", "BPC O2/BPC R1 for both").Subject(pawns.ToArray())
            .Observe("inBattle", Describe(pawns, ReadAssign))
            .Check(All(pawns, ReadAssign, "BPC O2/BPC R1"), "a reading policy set back to the default's value did not follow the default again");

        // ---- Schedule: B overrides the area only; the default then changes area and timetable.
        var s0 = Schedule.Find(0);
        var sB = Schedule.Add("BPC test Battle");
        SetSchedule(pawns, AreaNamed(ctx.Map, "BPC area 1"), false);
        Schedule.Select(pawns, sB);
        SetSchedule(pawns, AreaNamed(ctx.Map, "BPC area 2"), null);
        Schedule.Select(pawns, s0);
        SetSchedule(pawns, AreaNamed(ctx.Map, "BPC area 3"), true);
        Schedule.Select(pawns, sB);
        string expectSchedule = "BPC area 2/" + Day(true);
        ctx.Begin("bpc.inherit-schedule").Setup("Battle took area 2; the default then changed area 1 to area 3 and the timetable to 8 sleep hours")
            .Expect("inBattle", expectSchedule + " for both").Subject(pawns.ToArray())
            .Observe("inBattle", Describe(pawns, ReadSchedule))
            .Check(All(pawns, ReadSchedule, expectSchedule), "Battle did not take the default's new timetable, or lost its own area");

        // ---- Work: B overrides Hauling only; the default then changes both.
        var w0 = Work.Find(0);
        var wB = Work.Add("BPC test Battle");
        SetWork(pawns, 1, 3);
        bool workHeld = Kit.Require(ctx, "bpc.inherit-work", (All(pawns, ReadWork, WorkText(1, 3)),
            $"priorities keep the values set ({Describe(pawns, ReadWork)}); another mod may change them"));
        if (!workHeld)
        {
            Kit.SkipRemaining(ctx, this, "work priorities do not keep the values the test sets", CoverageReasons.SetupFailed);
            yield break;
        }
        Work.Select(pawns, wB);
        SetWork(pawns, 4, null);
        Work.Select(pawns, w0);
        SetWork(pawns, 2, 1);
        Work.Select(pawns, wB);
        ctx.Begin("bpc.inherit-work").Setup($"Battle took Hauling 4; the default then changed to {WorkText(2, 1)}")
            .Expect("inBattle", WorkText(4, 1) + " for both").Subject(pawns.ToArray())
            .Observe("inBattle", Describe(pawns, ReadWork))
            .Observe("battleInherited", string.Join(" | ", Work.LinksIn(BpcTab.Id(wB)).Select(l => BpcLink.InheritedText(l).Split(',').Length + " keys")))
            .Check(All(pawns, ReadWork, WorkText(4, 1)), "Battle did not take the default's new priority, or lost its own Hauling priority");

        // A non-default preset reached from another non-default preset also takes the default's current values.
        var wC = Work.Add("BPC test Camp");
        Work.Select(pawns, w0);
        SetWork(pawns, null, 2);
        Work.Select(pawns, wC);
        string inCamp = Describe(pawns, ReadWork);
        Work.Select(pawns, wB);
        ctx.Begin("bpc.inherit-nondefault-path").Setup($"The default changed the second work type to 2, then Camp (new) was opened, then Battle straight from Camp")
            .Expect("inCamp", WorkText(2, 2) + " for both").Expect("inBattle", WorkText(4, 2) + " for both").Subject(pawns.ToArray())
            .Observe("inCamp", inCamp).Observe("inBattle", Describe(pawns, ReadWork))
            .Check(inCamp == Describe(pawns, _ => WorkText(2, 2)) && All(pawns, ReadWork, WorkText(4, 2)),
                "opening Battle from Camp did not apply the default's current value to the settings Battle follows");

        // The follow option replaces every override in the open preset.
        Assign.Select(pawns, aB);
        SetAssign(pawns, "BPC O1", "BPC R2");
        Assign.FollowDefault(pawns);
        Schedule.FollowDefault(pawns);
        Work.FollowDefault(pawns);
        string expectAssign0 = "BPC O2/BPC R1", expectSchedule0 = "BPC area 3/" + Day(true), expectWork0 = WorkText(2, 2);
        string afterFollow = Describe(pawns, p => $"{ReadAssign(p)} {ReadSchedule(p)} {ReadWork(p)}");
        bool followOk = All(pawns, ReadAssign, expectAssign0) && All(pawns, ReadSchedule, expectSchedule0) && All(pawns, ReadWork, expectWork0)
            && BpcTab.Id(Assign.Active) == BpcTab.Id(aB) && BpcTab.Id(Schedule.Active) == BpcTab.Id(sB) && BpcTab.Id(Work.Active) == BpcTab.Id(wB);
        // After following, a later default change reaches Battle.
        Work.Select(pawns, w0);
        SetWork(pawns, 3, null);
        Work.Select(pawns, wB);
        string laterWork = Describe(pawns, ReadWork);
        ctx.Begin("bpc.follow-default-option")
            .Setup("Battle active in all three tabs, with Assign set to O1/R2 unsaved; the follow option was used in each tab; then the default's Hauling changed to 3")
            .Expect("afterFollow", $"{expectAssign0} {expectSchedule0} {expectWork0} for both").Expect("afterDefaultChange", WorkText(3, 2) + " for both")
            .Subject(pawns.ToArray())
            .Observe("afterFollow", afterFollow).Observe("afterDefaultChange", laterWork)
            .Check(followOk && All(pawns, ReadWork, WorkText(3, 2)),
                "the follow option did not put every setting back on the default, or Battle stopped following afterwards");

        // Legacy links keep their values until the follow option is used.
        var wL = Work.Add("BPC test Legacy");
        Work.Select(pawns, wL);
        SetWork(pawns, 1, null);
        Work.Select(pawns, w0);
        foreach (var link in Work.LinksIn(BpcTab.Id(wL))) BpcLink.SetTracks(link, false);
        SetWork(pawns, null, 4);
        Work.Select(pawns, wL);
        string legacyBefore = Describe(pawns, ReadWork);
        Work.FollowDefault(pawns);
        string legacyAfter = Describe(pawns, ReadWork);
        bool tracksAfter = Work.LinksIn(BpcTab.Id(wL)).All(BpcLink.Tracks);
        ctx.Begin("bpc.legacy-links").Setup("Legacy took Hauling 1, its links were marked as from an older save, then the default changed the second work type to 4")
            .Expect("inLegacy", WorkText(1, 2) + " for both").Expect("afterFollow", WorkText(3, 4) + " for both").Expect("tracksAfterFollow", true)
            .Subject(pawns.ToArray())
            .Observe("inLegacy", legacyBefore).Observe("afterFollow", legacyAfter).Observe("tracksAfterFollow", tracksAfter)
            .Check(legacyBefore == Describe(pawns, _ => WorkText(1, 2)) && legacyAfter == Describe(pawns, _ => WorkText(3, 4)) && tracksAfter,
                "a legacy preset followed the default before the follow option, or did not follow it afterwards");

        // Make Legacy a legacy preset again with its own values, for the reload checks.
        SetWork(pawns, 1, 1);
        Work.Select(pawns, w0);
        foreach (var link in Work.LinksIn(BpcTab.Id(wL))) BpcLink.SetTracks(link, false);

        // Paste Battle into a third preset: Battle's override comes along, the rest follows the default.
        Work.Select(pawns, wB);
        SetWork(pawns, 4, null);
        Work.Copy();
        var wP = Work.Add("BPC test Pasted");
        Work.Select(pawns, wP);
        Work.Paste();
        string afterPaste = Describe(pawns, ReadWork);
        Work.Select(pawns, w0);
        SetWork(pawns, null, 1);
        Work.Select(pawns, wP);
        ctx.Begin("bpc.paste-inherit").Setup("Battle (Hauling 4 overridden) was copied and pasted into a new preset; the default then changed the second work type to 1")
            .Expect("afterPaste", WorkText(4, 4) + " for both").Expect("afterDefaultChange", WorkText(4, 1) + " for both").Subject(pawns.ToArray())
            .Observe("afterPaste", afterPaste).Observe("afterDefaultChange", Describe(pawns, ReadWork))
            .Check(afterPaste == Describe(pawns, _ => WorkText(4, 4)) && All(pawns, ReadWork, WorkText(4, 1)),
                "the pasted preset did not keep the copied override, or did not follow the default for the rest");

        // Emergency mode switched on from the default saves the default's live values first.
        Work.Select(pawns, w0);
        BpcEmergency.PolicyFor(1, "work");
        BpcEmergency.SetPolicy(1, "work", wB);
        SetWork(pawns, 2, 3); // an edit outside the tab, never saved by a tab
        BpcEmergency.TurnOn();
        string inEmergency = Describe(pawns, ReadWork);
        BpcEmergency.TurnOff();
        ctx.Begin("bpc.emergency-saves-default").Setup($"Emergency level 1 uses Battle for Work; with the default active, priorities were set to {WorkText(2, 3)} without saving")
            .Expect("inEmergency", WorkText(4, 3) + " for both").Expect("afterEmergency", WorkText(2, 3) + " for both").Subject(pawns.ToArray())
            .Observe("inEmergency", inEmergency).Observe("afterEmergency", Describe(pawns, ReadWork)).Observe("activeWork", Work.Active.label)
            .Check(inEmergency == Describe(pawns, _ => WorkText(4, 3)) && All(pawns, ReadWork, WorkText(2, 3)) && BpcTab.Id(Work.Active) == 0,
                "turning emergency mode off did not restore the edits made before it was turned on");

        // State to carry across the reload: default 2/3, Battle overrides Hauling 4, Legacy keeps 1/1 untracked.
        ctx.Remember("pawns", string.Join(",", pawns.Select(p => p.ThingID)));
        ctx.Remember("second", second.defName);
        ctx.Remember("battle", BpcTab.Id(wB).ToString());
        ctx.Remember("legacy", BpcTab.Id(wL).ToString());
        ctx.Remember("battleInherited", string.Join(" | ", Work.LinksIn(BpcTab.Id(wB)).Select(BpcLink.InheritedText)));
        yield return Wait.Reload();
    }

    private IEnumerable<Wait> Reloaded(BatchContext ctx)
    {
        if (ctx.Recall("pawns") == null) yield break;
        var ids = ctx.Recall("pawns").Split(',');
        var pawns = ctx.Map.mapPawns.AllPawnsSpawned.Where(p => ids.Contains(p.ThingID)).ToList();
        second = DefDatabase<WorkTypeDef>.GetNamed(ctx.Recall("second"));
        var w0 = Work.Find(0);
        var wB = Work.Find(int.Parse(ctx.Recall("battle")));
        var wL = Work.Find(int.Parse(ctx.Recall("legacy")));
        if (!Kit.Require(ctx, "bpc.inherit-reload", (pawns.Count == ids.Length, "both colonists are found after reload"),
                (wB != null && wL != null, "Battle and Legacy exist after reload"), (BpcTab.Id(Work.Active) == 0, "the default is active")))
        {
            Kit.SkipRemaining(ctx, this, "the reloaded state is missing", CoverageReasons.SetupFailed);
            yield break;
        }

        string battleInherited = string.Join(" | ", Work.LinksIn(BpcTab.Id(wB)).Select(BpcLink.InheritedText));
        bool battleTracks = Work.LinksIn(BpcTab.Id(wB)).All(BpcLink.Tracks);
        bool legacyTracks = Work.LinksIn(BpcTab.Id(wL)).Any(BpcLink.Tracks);

        SetWork(pawns, null, 4);
        Work.Select(pawns, wB);
        string inBattle = Describe(pawns, ReadWork);
        ctx.Begin("bpc.inherit-reload").Setup("After reload the default changed the second work type to 4, then Battle was opened")
            .Expect("battleTracks", true).Expect("battleInherited", ctx.Recall("battleInherited")).Expect("inBattle", WorkText(4, 4) + " for both")
            .Subject(pawns.ToArray())
            .Observe("battleTracks", battleTracks).Observe("battleInherited", battleInherited).Observe("inBattle", inBattle)
            .Check(battleTracks && battleInherited == ctx.Recall("battleInherited") && All(pawns, ReadWork, WorkText(4, 4)),
                "which settings follow the default was lost across save and reload");

        Work.Select(pawns, wL);
        ctx.Begin("bpc.legacy-reload").Setup("Legacy (links from an older save, values 1/1) opened straight from Battle after reload")
            .Expect("legacyTracks", false).Expect("inLegacy", WorkText(1, 1) + " for both").Subject(pawns.ToArray())
            .Observe("legacyTracks", legacyTracks).Observe("inLegacy", Describe(pawns, ReadWork))
            .Check(!legacyTracks && All(pawns, ReadWork, WorkText(1, 1)), "a legacy preset started following the default after reload");

        // Pasting into the default: nothing in the default follows anything.
        Work.Select(pawns, wB);
        Work.Copy();
        Work.Select(pawns, w0);
        Work.Paste();
        var defaultLinks = Work.LinksIn(0);
        ctx.Begin("bpc.paste-into-default").Setup("Battle was copied and pasted into the default")
            .Expect("inDefault", WorkText(4, 4) + " for both").Expect("defaultInherited", "null for every link").Subject(pawns.ToArray())
            .Observe("inDefault", Describe(pawns, ReadWork)).Observe("defaultInherited", string.Join(" | ", defaultLinks.Select(BpcLink.InheritedText)))
            .Check(All(pawns, ReadWork, WorkText(4, 4)) && defaultLinks.Count == pawns.Count && defaultLinks.All(l => BpcLink.Inherited(l) == null),
                "pasting into the default did not apply the copy, or left default links marked as following");
    }
}
