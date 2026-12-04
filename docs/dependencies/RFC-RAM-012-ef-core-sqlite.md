# DEPENDENCY RFC — RAM-012 EF Core SQLite

**Status** —  Aproved for restoration

| Dependency | Exact version | Placement and purpose |
| --- | --- | --- |
| [Microsoft.EntityFrameworkCore.Sqlite](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Sqlite/10.0.15) | 10.0.15 | Infrastructure. Runtime provider for EF-backed SQLite persistence and migrations. |
| [Microsoft.EntityFrameworkCore.Design](https://www.nuget.org/packages/Microsoft.EntityFrameworkCore.Design/10.0.15) | 10.0.15 | UI startup project for EF CLI discovery. Mark private with standard design-time asset metadata. Keep it out of published runtime dependencies. |
| [dotnet-ef](https://packages.nuget.org/packages/dotnet-ef/10.0.15) | 10.0.15 | Repository-local tool manifest for reproducible migration scaffolding and checks. |

The packages share an EF Core 10 servicing version compatible with the solution's .NET 10 target. Keep C# 12. SQLite is embedded and needs no separate service. The EF provider satisfies the Code-First rubric, supports migration tracking and keeps queries in LINQ. A JSON file would miss the EF requirement and would require custom concurrency and crash recovery. Direct ADO.NET or Dapper would add manual schema and mapping work. A standalone database adds setup and operational cost.

The runtime cost is EF plus native SQLite, one scoped context per request, a bounded library and metadata-only list results. Design tooling adds development restore and build dependencies. No frontend dependency or bundle weight is added. Use official Microsoft releases, keep the three EF pins aligned, and repeat dependency verification on updates.

## Security verification

Pre-approval metadata review identified high-severity CVE-2025-6965 in SQLitePCLRaw native packages through 2.1.11. The proposed Microsoft SQLite stack at 10.0.15 lists SQLitePCLRaw 2.1.13 or later in the native bundle line. This addresses the identified affected version floor. A package-metadata check is separate from an advisory scan of the resolved solution graph. [NuGet dependency metadata](https://www.nuget.org/packages/Microsoft.Data.Sqlite/10.0.15), [GitHub advisory](https://github.com/advisories/GHSA-2m69-gcr7-jv3q), [EF Core servicing history](https://github.com/dotnet/efcore/issues/38803).

After approval and before implementation, restore only the approved graph with NuGet auditing enabled for direct and transitive packages. Run `dotnet package list --vulnerable --include-transitive --no-restore`. Verify the resolved native SQLite version and review advisory retrieval failures and all NU190x warnings. Check the pinned tool package and its shipped components against advisories separately from the project graph. Record the advisory sources, output and resolved versions. Stop for unavailable advisory coverage or a known affected package. Request approval for any version change or additional pin. Repeat the scan after final restore and verify the migration and publish output with the approved dependencies.
