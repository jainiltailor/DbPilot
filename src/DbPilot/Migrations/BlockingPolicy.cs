namespace DbPilot.Migrations;

// The lowest risk that fails a build: --fail-on high, medium, low or none.
internal enum FailOn { High, Medium, Low, None }

// JK's choice: by default only high-risk changes block a merge. They are the ones that lose data or break
// running code at once: dropped tables and columns, NOT NULL without a default, renames, and UPDATE or
// DELETE with no WHERE. Medium findings, such as offline index builds and backfills, are shown as warnings,
// because they are often right and the fix depends on the server's edition and size; SupplyGrid's own
// migrations have three and should not fail. A change marked with dbpilot-allow and a reason never blocks.
internal static class BlockingPolicy
{
    public const FailOn Default = FailOn.High;

    public static bool Blocks(MigrationFinding finding, FailOn failOn) =>
        finding.AllowedBecause is null && failOn switch
        {
            FailOn.High => finding.Risk == Risk.High,
            FailOn.Medium => finding.Risk is Risk.High or Risk.Medium,
            FailOn.Low => true,
            _ => false,
        };
}
