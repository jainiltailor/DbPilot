# Checking migrations in CI

`dbpilot migrations` reads migration SQL and flags risky changes. It connects to no database, so it can run on every pull request.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Passed: no change blocks the merge |
| 1 | A change blocks the merge |
| 2 | Not checked: a file is not valid T-SQL, the path does not exist, or the command line has a mistake |

## What blocks a merge

By default, only **high-risk** changes block: dropped tables or columns, NOT NULL columns without a default, renames of columns or tables, and UPDATE or DELETE with no WHERE. Medium findings, such as an index built offline or a new column being filled, are shown as warnings and pass, because they are often right and the fix depends on the server.

`--fail-on` changes that: `high` (the default), `medium`, `low` or `none`.

## Allowing a change that is meant

Put a marker in the comment lines just above the statement. It must name the rule and give a reason:

```sql
-- dbpilot-allow: drop-column Nothing has read City since v2.3.
ALTER TABLE dbo.Customers DROP COLUMN City;
```

The change no longer blocks, and the report still shows it as allowed, with the reason, so a reviewer sees it. A marker with no reason, or with a rule name that does not exist, is ignored and reported. The rules are `drop-table`, `drop-column`, `not-null-without-default`, `rename`, `blocking-index-build` and `unfiltered-change`.

## The ready-made GitHub Actions step

Add this step to a workflow that runs on pull requests, after `actions/checkout`:

```yaml
- name: Check migrations
  uses: jainiltailor/DbPilot@v0.3.0
  with:
    path: migrations        # a .sql file, or a folder of them
    fail-on: high           # optional: high (the default), medium, low or none
```

It builds DbPilot from the action's own copy, so nothing needs to be installed. Each finding appears on its line of the pull request: blocking changes as errors, others as warnings, allowed ones as notices. The Markdown report is added to the run's summary page. The step's `exit-code` output gives the exit code above.

For EF Core, check the SQL your migrations produce. Script it first:

```yaml
- run: dotnet restore src/MyApp   # dotnet ef needs this on a fresh checkout
- run: dotnet tool install --global dotnet-ef
- run: dotnet ef migrations script --idempotent --project src/MyApp --output migrations/all.sql
- uses: jainiltailor/DbPilot@v0.3.0
  with:
    path: migrations/all.sql
```

DbPilot splits EF Core's script at each migration, so a table created by an earlier migration counts as having data.

## Other CI systems

Run the command and use its exit code. `--format json` gives every finding with `blocks` and `allowed`, and `--format markdown --output report.md` gives a report to attach to the build.

```powershell
dotnet run --project src\DbPilot -- migrations migrations --fail-on high
```
