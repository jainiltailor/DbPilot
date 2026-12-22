# DbPilot: Project Brief

**Owner:** Jainil Tailor
**Dates:** 23 December 2026 to 24 January 2027 at the latest
**Status:** Draft for owner's edits

## Problem

Small teams running SQL Server rarely have a database specialist. Slow queries are found only when users complain, the fix is often guessed, and risky schema changes (a dropped column, a new NOT NULL column on a big table) reach production because nobody reviewed the SQL.

## Goal

A command-line tool that finds a database's slowest queries, explains why they are slow, suggests a fix with evidence, and checks database changes for risk before they are merged.

## Users

| User | Needs to |
|---|---|
| Backend developer | See the slowest queries and a suggested fix, without being a DBA |
| Team lead reviewing a pull request | Know whether a migration is safe to merge |
| CI pipeline | Fail a build when a migration is high risk |

## In scope

1. Connect to SQL Server or Azure SQL with a read-only login
2. Find the slowest queries from Query Store, with a fallback for servers without it
3. Read execution plans and explain the cause: missing index, scan, key lookup, implicit conversion
4. Suggest fixes as SQL scripts with an explanation, never applied automatically
5. Prove a suggestion on a throwaway copy of the data, with before and after numbers
6. Check migration SQL for risky changes, with exit codes for CI
7. Reports in the console, JSON and Markdown
8. Install with one command as a .NET tool

## Out of scope

- Applying fixes to a real database
- Databases other than SQL Server and Azure SQL
- A web interface
- Index tuning across a whole workload (one query at a time only)

## Design principles

- **Read-only by default.** DbPilot never changes the database it analyses. Only the before-and-after step writes, and only to a throwaway container it creates itself.
- **Explain, don't just flag.** Every finding says what is wrong, why it matters and what to try.
- **Evidence over opinion.** A suggestion is backed by plan details or measured numbers.

## Success measures

| Measure | Target |
|---|---|
| Detection | Finds all 5 deliberately slow queries in the sample database |
| Causes | Names the correct cause for each of the 5 |
| Proof | Each suggested index is measured before and after on a copy; real numbers published |
| Migration checks | Catches every risky pattern in its test suite |
| False alarms | Reports on SupplyGrid's own migrations are reviewed; any false alarm is fixed or documented |
| Safety | A test proves it works with a read-only login and writes nothing |
| Install | `dotnet tool install` works on a clean machine |

These are targets. Publish only results that have been measured.

## Milestones

| Release | Latest date | Outcome |
|---|---|---|
| v0.1.0 | 3 Jan | Finds and reports the slowest queries |
| v0.2.0 | 13 Jan | Explains causes and suggests proven fixes |
| v0.3.0 | 18 Jan | Checks migrations for risk, ready for CI |
| v1.0.0 | 24 Jan | Published tool, SupplyGrid case study, README and demo |

## Risks

| Risk | Likelihood | Impact | Response |
|---|---|---|---|
| Christmas and coursework reduce time | High | Medium | Do extra tasks on free days; cut scope in the order below |
| Execution plan XML is complex | Medium | High | Support the five chosen causes well; ignore the rest |
| Results on SupplyGrid are less dramatic than on the sample database | High | Low | Report honestly; the sample database shows the full range |
| Package name already taken on NuGet | Medium | Low | Check in Task 11 and use a prefixed name |

**Cut scope in this order:** fallback for servers without Query Store, GitHub Action wrapper, Markdown report. Never cut the read-only guarantee, tests or the before-and-after proof.

## Definition of done

- It works locally and its tests pass
- The owner has run it and reviewed the code
- The owner has written or changed one part
- The owner can answer two interview questions about it
- It is merged through a pull request

## How it was built

Designed and reviewed by Jainil Tailor, and built with AI assistance.
