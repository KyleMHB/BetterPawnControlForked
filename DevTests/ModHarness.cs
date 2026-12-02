using System;
using System.Collections.Generic;
using RimWorldDevTests;

namespace BetterPawnControlForked.DevTests;

public sealed class ModHarness : HarnessSettings
{
    public override string DisplayName => "Better Pawn Control Forked";
    public override string ArgPrefix => "bpc";
    public override string PackageId => "kylemhb.betterpawncontrolforked";
    public override Type ProductionType => typeof(global::BetterPawnControlForked.BetterPawnControlForkedMod);
    public override string EvidenceFolder => "BetterPawnControlForkedTests";
    public override string[] RuntimeFolders => new[] { "About", "Common", "v1.6" };
    public override string[] RuntimeFiles => new[] { "LoadFolders.xml" };
    public override IEnumerable<Batch> CreateBatches() => new Batch[] { new AssignBatch(), new WorkScheduleBatch(), new FixesBatch(), new InheritanceBatch(), new LfsBatch(), new WorkRolesBatch() };
    // The bpc-lfs and bpc-workroles batches need their own mod sets; run them with --mods lfs and --mods workroles.
    public override void OnBatchEnd()
    {
        LfsBatch.RestoreSettings();
        TabUi.HideTooltips = false;
    }
    public override IEnumerable<string> RunAll => new[] { "bpc-assign", "bpc-work-schedule", "bpc-fixes", "bpc-inheritance" };
}
