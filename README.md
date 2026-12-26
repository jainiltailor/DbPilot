# DbPilot

Finds slow SQL Server queries, explains why, proves fixes and checks migrations for risk. It only reads the database it analyses, and it should connect with a login that can only read. The one command that writes, `dbpilot prove`, writes only to a throwaway copy in Docker that it creates and removes.

DbPilot is being built in stages. It finds and reports the slowest queries, reads their execution plans, names the cause, suggests a fix as SQL to review, and measures that fix before and after on a throwaway copy, and checks migration SQL for risky changes, with exit codes and a ready-made GitHub Actions step for CI.

## Install

DbPilot is a .NET tool on NuGet, as `JainilTailor.DbPilot`. With the .NET 10 SDK:

```powershell
dotnet tool install --global JainilTailor.DbPilot --prerelease
dbpilot --version
```

Until 1.0.0 it is a preview, so `--prerelease` is needed. The command is `dbpilot`. [docs/RELEASING.md](docs/RELEASING.md) says how a release reaches NuGet.

## Try it on the sample database

You need the .NET 10 SDK and Docker Desktop. In the DbPilot folder:

```powershell
Copy-Item .env.example .env   # then set both passwords in .env
docker compose up -d
.\sample\Use-SampleConnection.ps1
dotnet run --project src\DbPilot -- connect
dotnet run --project src\DbPilot -- queries
```

The first `docker compose up` creates a sample shop database with about 1.45 million rows and five deliberately slow queries, which takes a few minutes. See [sample/README.md](sample/README.md).

## On a real project

[docs/CASE_STUDY_SUPPLYGRID.md](docs/CASE_STUDY_SUPPLYGRID.md) has DbPilot's findings on SupplyGrid, my first portfolio project, reported as they are.

## Commands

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
