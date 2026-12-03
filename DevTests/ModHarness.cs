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
    public override IEnumerable<Batch> CreateBatches() => new Batch[] { new AssignBatch(), new WorkScheduleBatch(), new FixesBatch(), new InheritanceBatch(), new UiBatch(), new UpgradeBatch(), new LifecycleBatch(), new LfsBatch(), new WorkRolesBatch(), new LoadOrderBatch(), new Real292Batch() };
    // The bpc-lfs, bpc-workroles and bpc-loadorder batches need their own mod sets; run them with --mods lfs, --mods workroles
    // and --mods loadorder.
    public override void OnBatchEnd()
    {
        LfsBatch.RestoreSettings();
        TabUi.HideTooltips = false;
        UiClick.Disarm();
        UiClick.CloseMenus();
        LegacySave.Armed = false;
        ForcedPatchFailure.Target = null;
        Real292Save.Disarm();
    }
    public override IEnumerable<string> RunAll => new[] { "bpc-assign", "bpc-work-schedule", "bpc-fixes", "bpc-inheritance", "bpc-ui", "bpc-upgrade", "bpc-lifecycle" };
}
