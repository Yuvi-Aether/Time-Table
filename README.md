# Master Timetable Generator

An offline cross-platform desktop MVP for building conflict-free college timetables. It uses Avalonia for the desktop shell and Google OR-Tools CP-SAT for scheduling.

## What works now

- A runnable Windows/macOS Avalonia desktop app.
- Deterministic demo timetable generation.
- Hard constraints for faculty, section, and room conflicts; room capacity/type; availability; session duration; and maximum faculty workload.
- Lab sessions use compatible labs and consecutive periods.
- Soft preference/avoid period scoring.
- Independent post-solve validator and xUnit tests.
- SQLite/Entity Framework Core project-data layer with academic hierarchy, rooms, periods, course offerings, availability, and database integrity rules.

## Run it

Install the .NET 10 SDK, then from this folder:

```powershell
dotnet restore TimetableGenerator.sln
dotnet test TimetableGenerator.sln
dotnet run --project src/TimetableGenerator.App
```

Click **Generate demo timetable**. The source is intentionally organized so a SQLite project layer and CRUD screens can be added without coupling the solver to Avalonia.

## Next implementation milestones

1. Replace the demo factory with CRUD-backed academic data screens.
2. Add a first EF Core migration and migrate existing projects safely.
3. Add locked-candidate restrictions and regenerate-remaining workflow.
4. Add CSV import/export, reports, and project backup/restore.

See [architecture](docs/architecture.md) and [solver model](docs/solver.md) for the current design.
