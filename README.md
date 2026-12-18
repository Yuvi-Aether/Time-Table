# Time Table

A desktop application for building and managing college timetables. The app uses Avalonia for its interface, Google OR-Tools CP-SAT for scheduling, and SQLite for local project data.

## Features

- **Academic setup:** Manage academic years, departments, branches, semesters, divisions, batches, subjects, curriculum mappings, course assignments, rooms, labs, and faculty.
- **Configurable schedules:** Set working days and teaching periods, then define subject, faculty, class, and no-teaching time-slot rules. Record availability for faculty, sections, and rooms.
- **Timetable generation:** Generate a division-oriented master timetable with room and faculty allocations. The solver accounts for section and room conflicts, room compatibility, session duration, lab blocks and batches, faculty qualifications and preferences, availability, workload limits, and locked placements.
- **Review and edit:** Inspect class, lab-room, and faculty timetables; review faculty workload by session type; edit a scheduled session's time and room; and assign or clear faculty in a timetable cell. Conflict highlighting helps identify overlapping assignments.
- **Regeneration controls:** Lock timetable entries to preserve their subject, section, room, and time placement during generation. Faculty assignments may be updated during a new solve.
- **Excel tools:** Export the master timetable, class and lab timetables, and faculty timetable or workload reports. Download templates and upload global subjects or faculty details. Faculty preferences use a separate template and upload.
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

## Upload subjects and faculty

In **Subjects** or **Faculty details**, download the Excel template, fill in its rows, then upload the completed `.xlsx` file. Keep the sheet names and column headers unchanged. Matching subject codes or faculty IDs update those records; new codes add records. Records omitted from the file and existing active/inactive statuses stay unchanged. You can edit imported records in the forms.

Subject short forms are generated when blank; semester is optional (1–12), and blank L/T/P hours use 0. Faculty cabins are optional for Excel uploads: blank leaves a new member without a cabin and preserves an existing member's assignment. To assign a cabin, copy its name from the template's **Cabins** reference sheet; it must be active and within capacity. The manual form still requires a cabin. Blank faculty hours use 0 minimum, 18 target, and 24 maximum. A blank short name clears it. All rows must pass validation before any changes are saved. Faculty details uploads never change ranked preferences; use **Upload preferences** separately.

## Upload rooms, labs and mappings

In **Rooms & Labs**, use **Download rooms + mappings** to export current spaces and Map preferences in one Excel workbook. Edit **Spaces**, **Classroom mappings** and **Lab zones**, then use **Upload rooms + mappings** in the same tab. Keep all three sheets and their column headers; any sheet can have no data rows. **Departments** and **Divisions** provide existing codes and academic year/branch/semester/division combinations to copy.

Matching space number and type update a space; new combinations add one. Type is `Classroom`, `Lab` or `Cabin`. Preferred department uses a department code; blank clears it. Blank Active, Allow combined lab and Cabin capacity preserve existing values; new spaces default to active, no combined labs and capacity 1. Cabins cannot have department preferences, combined labs apply only to labs, and cabin capacity cannot be below existing faculty assignments. Existing buildings and lab subtypes are preserved.

Classroom mappings update by department, academic year, branch, semester number and full division name. They can reference classrooms added in the same workbook. Lab zones update by department code and keep room-number prefixes such as `08` as text. Omitted records are kept. All sheets are validated and saved together; invalid rows or database failures save nothing. The **Map** tab refreshes when opened to show the imported preferences. This upload does not create academic structure or change saved timetable entries.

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
