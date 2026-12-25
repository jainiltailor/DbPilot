namespace DbPilot.Migrations;

// How much harm a change could do when it runs on a database with real data and users.
internal enum Risk { High, Medium, Low }

// One risky change found in a migration file.
// AllowedBecause is the reason given in a dbpilot-allow marker, when the change was marked as meant.
internal sealed record MigrationFinding(
    string Rule, Risk Risk, string File, int Line, string Object, string Message, string Advice, string? AllowedBecause = null);

// A file that could not be read as T-SQL, so it was not checked.
internal sealed record MigrationParseError(string File, int Line, string Message);
