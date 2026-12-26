# DbPilot

[![CI](https://github.com/jainiltailor/DbPilot/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/jainiltailor/DbPilot/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/JainilTailor.DbPilot)](https://www.nuget.org/packages/JainilTailor.DbPilot)

A command-line tool that finds a SQL Server database's slowest queries, explains why they are slow, proves the fix on a throwaway copy, and stops risky migrations in CI. It only ever reads the database it analyses.

.NET 10 · SQL Server · Query Store · execution plans · ScriptDom · xUnit and Testcontainers · Docker · GitHub Actions · NuGet

## In two minutes

**The problem:** when an app gets slow, the database is often the cause, but finding which query, reading its execution plan and proving a fix takes an expert. Risky migrations, such as a dropped column or an UPDATE without a WHERE, reach production because nobody reads the SQL they produce.

**What DbPilot does,** in five commands:

| Command | What it does |
|---|---|
| `dbpilot connect` | Checks the login can read Query Store and cannot change anything |
| `dbpilot queries` | Lists the slowest queries, by total time, CPU or reads |
| `dbpilot explain <id>` | Reads the execution plan, names the cause, rates it, and suggests a SQL fix that it never runs |
| `dbpilot prove <id>` | Applies the fix to a throwaway copy in Docker and measures before and after |
| `dbpilot migrations <path>` | Checks migration SQL for risky changes, and fails CI on high risk |

**What is proved,** by tests that run on every pull request, or by measurement:

| Claim | Result | Checked by |
|---|---|---|
| Never changes the database | Explaining every slow query leaves the database unchanged; a login that can write is warned | [ExplainCommandTests](tests/DbPilot.Tests/Plans/ExplainCommandTests.cs), [ConnectCommandTests](tests/DbPilot.Tests/Connect/ConnectCommandTests.cs) |
| Finds the slow queries | The sample's five deliberately slow queries are the top five | [QueriesCommandTests](tests/DbPilot.Tests/Queries/QueriesCommandTests.cs) |
| Names the right cause | Each of the five has the right cause first: missing index, function on a column, key lookup, implicit conversion, leading wildcard | [ExplainCommandTests](tests/DbPilot.Tests/Plans/ExplainCommandTests.cs) |
| Proves the fix | Missing index: 6,831 to 15 logical reads per run. Key lookup: 1,272 to 7. Implicit conversion: 269 to 5 | [Measured results](docs/MEASURED_RESULTS.md) |
| Catches risky migrations | The sample migration fails with 6 high-risk changes; SupplyGrid's 12 migrations pass with 3 warnings | [MigrationsCommandTests](tests/DbPilot.Tests/Migrations/MigrationsCommandTests.cs), [case study](docs/CASE_STUDY_SUPPLYGRID.md) |
| Works on a real project | Run on SupplyGrid, my first portfolio project, and reported as it is: nothing slow at its size | [Case study](docs/CASE_STUDY_SUPPLYGRID.md) |

225 automated tests, most of them against a real SQL Server in Docker.

## Why I built it

My first portfolio project, SupplyGrid, runs on SQL Server, and I wanted to know where its time goes in the database and whether my migrations were safe. The tools I found show the raw data, such as Query Store reports and execution plans, and leave the reading to you. I wanted a tool that says in plain words what is wrong and why, never touches the database it looks at, and proves its suggestion with numbers instead of asking to be trusted. Building it was also the best way I know to learn execution plans properly.

I planned it like a real project: a brief with measurable targets, 13 tasks, a GitHub issue and pull request for each, and four releases. I designed it, reviewed every change, and made every commit, merge and release myself. The code was written with AI assistance, and every task ended with two interview questions I had to answer, so I can explain each part. DbPilot is the second of six portfolio projects.

## Try it in two minutes

You need the .NET 10 SDK and Docker Desktop. In the DbPilot folder:

```powershell
Copy-Item .env.example .env   # then set both passwords in .env
.\demo\run-demo.ps1 -Prove
```

It starts a sample shop database with about 1.45 million rows and five deliberately slow queries, then runs each command as a read-only login. The first run builds the database, which takes a few minutes. [docs/DEMO.md](docs/DEMO.md) shows a real run's output.

## Install

DbPilot is a .NET tool on NuGet, as `JainilTailor.DbPilot`:

```powershell
dotnet tool install --global JainilTailor.DbPilot
dbpilot --version
```

Point it at a database with a read-only login, as in [docs/READ_ONLY_LOGIN.md](docs/READ_ONLY_LOGIN.md), then run `dbpilot connect`.

## How it works

```mermaid
flowchart LR
    qs[(Query Store<br/>read-only login)] --> queries[queries<br/>rank by time, CPU, reads]
    queries --> explain[explain<br/>plan XML: cause, severity, fix]
    explain --> prove[prove<br/>throwaway copy in Docker:<br/>before and after]
    sql[Migration .sql files] --> migrations[migrations<br/>ScriptDom parser:<br/>risky changes, exit code]
    migrations --> ci[CI fails on high risk]
```

- **Read-only by design:** DbPilot reads Query Store and the plans SQL Server already saved. `dbpilot prove` is the only command that writes, and only to a SQL Server container it creates and removes.
- **Plans, not guesses:** causes come from the execution plan XML, such as SQL Server's own missing index suggestion or its conversion warnings, not from pattern-matching the query text.
- **Migrations:** parsed with Microsoft's own T-SQL parser, so a comment or a string that looks like `DROP TABLE` is never flagged. It connects to nothing.

## How it was built

- **Plan:** [project brief](docs/PROJECT_BRIEF.md) with goals and targets, and [13 tasks](docs/TASKS.md) across four releases, v0.1.0 to v1.0.0.
- **Process:** one GitHub issue and pull request per task. CI builds with warnings as errors, runs every test, installs the tool from its package, and runs the GitHub Action before anything merges. Publishing a release publishes to NuGet: see [docs/RELEASING.md](docs/RELEASING.md).
- **Credit:** designed and reviewed by Jainil Tailor, and built with AI assistance.

## Details

### Commands

| Command | What it does |
|---|---|
| `dbpilot connect` | Connects, checks the login's permissions, and explains anything missing with the statement that fixes it |
| `dbpilot queries` | Lists the slowest queries from Query Store, by total duration, CPU or reads |
| `dbpilot explain <query id>` | Loads the query's execution plan from Query Store, lists the steps that cost the most, and names the cause: an implicit conversion, a scan of a large table (and why an index cannot help), a key lookup or a missing index. Each cause gets a severity (High, Medium or Low, by its share of the query's cost) and a suggested SQL fix, which DbPilot never runs |
| `dbpilot prove <query id> --script FILE` or `--backup FILE` | Builds a throwaway copy of the database in Docker from a script or a backup, measures the query, applies the main cause's fix to the copy only, measures again, and removes the copy. Index fixes and parameter type fixes can be measured; fixes that rewrite the query cannot. [docs/MEASURED_RESULTS.md](docs/MEASURED_RESULTS.md) has the results on the sample |
| `dbpilot migrations <path>` | Reads a migration `.sql` file, or a folder of them, with Microsoft's T-SQL parser and flags risky changes: dropped tables or columns, NOT NULL columns without a default, renames, index builds that block the table, and UPDATE or DELETE without a WHERE. It connects to nothing and runs nothing. High risk fails the check (exit code 1) unless `--fail-on` says otherwise or a `-- dbpilot-allow:` comment gives a reason; [docs/CI.md](docs/CI.md) has the GitHub Actions step. Try it on `sample/migrations` |

`dbpilot queries` options (`explain` takes `--hours`, `--format` and `--output` too, and `--steps N`, default 5):

| Option | Default | |
|---|---|---|
| `--by duration\|cpu\|reads` | `duration` | Each is the total over every run |
| `--top N` | 10 | 1 to 100 |
| `--hours N` | 24 | How far back to look, 1 to 720 |
| `--format table\|json\|markdown` | `table` | JSON for scripts, Markdown for pull requests and tickets |
| `--output FILE` | | Write the report to a file instead of the console |

DbPilot reads the connection string from `DBPILOT_CONNECTION`, which keeps the password out of your command history, or from `--connection`. [docs/READ_ONLY_LOGIN.md](docs/READ_ONLY_LOGIN.md) shows how to create a read-only login for it.
