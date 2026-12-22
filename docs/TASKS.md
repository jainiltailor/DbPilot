# DbPilot: Task List

Work through the tasks in order, as many per day as time allows. Each task is one GitHub issue, one branch and one pull request. Task numbers match issue numbers.

**Start:** 23 December 2026
**Latest finish:** 24 January 2027
**Total:** about 15 hours of JK's time

## v0.1.0: Find slow queries (4.5 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 1 | Project setup | 1 | Choose the command names | `dbpilot --version` runs, CI checks every pull request, and `docker compose up` starts a sample shop database with realistic data |
| 2 | Safe connection | 1 | Write the message shown when a permission is missing | Connects with a read-only login, checks its permissions and explains anything missing |
| 3 | Slowest queries | 1.5 | Choose the default ranking and test it | Lists the top queries by duration, CPU and reads from Query Store, and finds all 5 seeded slow queries |
| 4 | Reports | 1 | Design the Markdown layout | Results shown as a console table, JSON and Markdown |

## v0.2.0: Explain and fix (5 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 5 | Read execution plans | 1.5 | Read one operator property from the plan XML | Each slow query's plan is loaded and its costliest steps are listed |
| 6 | Cause rules | 1.5 | Write the implicit conversion rule and its test | Missing index, scan on a large table, key lookup and implicit conversion are each detected and explained |
| 7 | Fix suggestions | 1 | Decide the severity levels | Each finding has a suggested SQL fix and a plain explanation; nothing is applied |
| 8 | Before and after proof | 1 | Record the measured results | A suggestion is tested on a throwaway copy and the time and reads before and after are shown |

## v0.3.0: Safe database changes (2.5 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 9 | Migration checker | 1.5 | Write the "UPDATE or DELETE without WHERE" rule | Dropped columns or tables, NOT NULL without a default, renames, blocking index builds and unfiltered updates are flagged |
| 10 | CI mode | 1 | Choose which findings block a merge | Exit codes fail a build on high risk, with a ready-made GitHub Action step |

## v1.0.0: Release (3 hours)

| # | Task | Hours | JK's part | Done when |
|---|---|---|---|---|
| 11 | Publish the tool | 1 | Create the NuGet key and store it as a GitHub secret | A release tag publishes the tool to NuGet and it installs with one command |
| 12 | SupplyGrid case study | 1 | Write up the findings honestly | DbPilot's real findings on SupplyGrid are documented, and SupplyGrid's CI checks its migrations |
| 13 | README and demo | 1 | Write the "Why I built it" section | A recruiter understands it in two minutes |

## Start the next task only when

- The current pull request is merged and its tests pass
- JK can answer the two interview questions

## Release review (JK writes one for each release, kept private)

- **Planned:**
- **Delivered:**
- **What changed and why:**
- **Hardest decision:**
- **What I would do differently:**
