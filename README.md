# Time Table

A desktop application for building and managing college timetables. The app uses Avalonia for its interface, Google OR-Tools CP-SAT for scheduling, and SQLite for local project data.

## Features

- **Academic setup:** Manage academic years, departments, branches, semesters, divisions, batches, subjects, curriculum mappings, course assignments, rooms, labs, and faculty.
- **Configurable schedules:** Set working days and teaching periods, then define subject, faculty, class, and no-teaching time-slot rules. Record availability for faculty, sections, and rooms.
- **Timetable generation:** Generate a division-oriented master timetable with room and faculty allocations. The solver accounts for section and room conflicts, room compatibility, session duration, lab blocks and batches, faculty qualifications and preferences, availability, workload limits, and locked placements.
- **Review and edit:** Inspect class, lab-room, and faculty timetables; review faculty workload by session type; edit a scheduled session's time and room; and assign or clear faculty in a timetable cell. Conflict highlighting helps identify overlapping assignments.
- **Regeneration controls:** Lock timetable entries to preserve their subject, section, room, and time placement during generation. Faculty assignments may be updated during a new solve.
- **Excel tools:** Export the master timetable, class and lab timetables, and faculty timetable or workload reports. Download a faculty-preference template and import ranked subject preferences from a workbook.
- **Local data:** Store academic setup and timetable entries in a SQLite database in the user's application-data folder. Existing databases are backed up before supported schema upgrades.
- **Validation:** Check generated schedules with an independent validator. The solution also includes xUnit tests for scheduling, persistence, and application workflows.

## Getting started

Install the .NET 10 SDK. From the repository folder, run:

```powershell
dotnet restore TimetableGenerator.sln
dotnet test TimetableGenerator.sln
dotnet run --project src/TimetableGenerator.App
```

On first launch, enter your institute name. Then use the setup tabs to add academic structure, faculty, subjects and curriculum, course assignments, rooms and labs, and working periods. Review availability and time-slot rules. In **Master timetable**, select an active academic year and choose **Generate master timetable**. Generation replaces only the selected year's timetable. Select an earlier year to view its saved schedule, including inactive years. Use **Timetable Views** and **Faculty Load** to review and export the selected year's schedules.

## Keyboard shortcuts

- `Ctrl+S` — save the selected item where saving is available
- `Delete` — delete the selected item where deletion is available
- `Ctrl+PageUp` / `Ctrl+PageDown` — switch tabs
- `Ctrl+Y` — edit a selected timetable session's time and room

## Project layout

- `src/TimetableGenerator.Core` — timetable domain and independent validation
- `src/TimetableGenerator.Solver` — CP-SAT scheduling model
- `src/TimetableGenerator.Data` — SQLite persistence and timetable data services
- `src/TimetableGenerator.App` — Avalonia desktop application and Excel workflows
- `tests/TimetableGenerator.Solver.Tests` — solver, data, and workflow tests
- `docs/architecture.md` and `docs/solver.md` — design notes and scheduling rules
