# Master Timetable Generator — Codex Build Planner

## 0. Mission

## 0A. Current Product Direction — Pre-Solver Implementation Priority

The immediate development priority is to complete the real college configuration, data-entry, and timetable-viewing features BEFORE changing or integrating the production solver.

Do not replace the current demo/sample solver input yet. The application must first have a complete, database-backed setup workflow so the solver can later consume real data without repeatedly changing the UI/data model.

The implementation order is:

1. Academic Year / Department / Program / Semester / Section / Lab Batch
2. Global Subject Master
3. Program + Semester → Subject curriculum/usage mapping
4. Faculty Master
5. Faculty ↔ Subject assignments
6. Buildings / Rooms / Labs
7. Time Periods / working days / breaks
8. Faculty availability and preferences
9. Course Offerings
10. Dashboard and setup-status information
11. Timetable viewer and all required filtered views
12. Only then integrate the real database data with the production solver

During this phase, do NOT redesign solver constraints or replace solver demo data unless explicitly requested.

### 0A.1 Subject Master vs Subject Usage

A Subject is a reusable global academic definition. It must NOT be duplicated simply because CE, IT, another department, or another section uses the same subject.

The application must provide a separate curriculum/usage mapping:

```text
Program / Branch
        +
Semester
        ↓
Subjects used for this curriculum
```

Example:

```text
Computer Engineering + Semester 5
    ├── Data Structures
    ├── Operating Systems
    └── Computer Networks

Information Technology + Semester 5
    ├── Data Structures
    ├── Operating Systems
    └── Web Technologies
```

The same Subject record may therefore be selected by multiple Program/Semester combinations.

Course Offering remains the actual teaching instance for a specific academic year, program/branch, semester, and section.

### 0A.2 Lab Batch Model

Class sections and lab batches are different concepts.

Example:

```text
CE-A  (~75–80 students)
    ├── A1 (~25–30)
    ├── A2 (~25–30)
    ├── A3 (~25–30)
    └── A4 (~25–30)

CE-B  (~75–80 students)
    ├── B1 (~25–30)
    ├── B2 (~25–30)
    ├── B3 (~25–30)
    └── B4 (~25–30)
```

A Lab Batch is NOT a permanent merged group.

A lab batch can attend different subjects with different faculty and different labs at different times.

Example:

```text
A1 → DBMS Lab → Faculty X → Lab 1 → 2 hours
A1 → Networks Lab → Faculty Y → Lab 2 → 2 hours
A1 → OS Lab → Faculty Z → Lab 1 → 2 hours
```

Faculty/resource shortage may cause a temporary shared session such as:

```text
A1 + B1 → same lab subject → same faculty → same lab → same 2-hour session
```

This is a session-level scheduling decision, not a permanent A1/B1 merge.

### 0A.3 Session Duration Rules

Unless explicitly overridden by configuration:

- Lecture/Theory = 1 hour / one timetable period
- Lab/Practical = 2 consecutive hours / two consecutive timetable periods
- Tutorial = configurable duration, defaulting to the subject configuration

A subject with:

```text
Lecture = 3 hours/week
Lab = 2 hours/week
```

requires:

```text
3 × 1-hour lecture sessions
+
1 × 2-hour consecutive lab session
```

Do not treat the 2-hour lab as two unrelated lab sessions.

### 0A.4 One Global Master Schedule, Multiple Readable Views

The system must generate and maintain ONE authoritative master timetable for the selected scheduling scope.

The UI must then provide filtered/readable views of that same timetable.

Required views:

1. Master Timetable — all departments/programs/semesters/sections/batches
2. Department-wise Timetable
3. Program/Branch-wise Timetable
4. Semester-wise Timetable
5. Section-wise Timetable
6. Faculty-wise Timetable
7. Room-wise Timetable
8. Lab-wise Timetable
9. Lab-Batch-wise Timetable

Examples of section views:

```text
Sem-5 CE-A
Sem-5 CE-B
Sem-5 IT-A
```

A user should be able to select:

```text
Program → Semester → Section
```

and receive a clean timetable for that group.

These are views/filters over the master result. Do NOT maintain separate independent timetable datasets for each view.

The master schedule must still be solved globally so shared faculty, rooms, and labs cannot conflict across departments, programs, semesters, sections, or lab batches.

### 0A.5 Timetable Viewer Hierarchy

The preferred navigation is:

```text
Timetable
├── Master
├── Department
├── Program / Branch
├── Semester
├── Section
├── Faculty
├── Room
├── Lab
└── Lab Batch
```

Useful filters include:

- Academic Year
- Department
- Program / Branch
- Semester
- Section
- Lab Batch
- Faculty
- Subject
- Room / Lab
- Day
- Session Type

Filtering must never modify the underlying timetable.

---


Build a production-quality cross-platform desktop application that automatically generates a college/university master timetable from faculty, subjects, sections, rooms, time slots, faculty availability, and faculty preferences.

The application must target:

- Windows
- macOS

Primary technology stack:

- C#
- .NET 8+ (use the latest stable LTS available in the development environment)
- Avalonia UI
- MVVM
- SQLite
- Entity Framework Core
- Google OR-Tools CP-SAT
- xUnit for tests

The application should work offline after installation.

Do not build a web-only application.
Do not use Python unless there is a compelling technical blocker.
Keep the core domain and solver independent from the UI.

---

# 1. Product Goal

The user should be able to:

1. Create an academic timetable configuration.
2. Add faculty and the subjects they teach.
3. Add faculty home/base locations.
4. Add sections/classes.
5. Add classrooms and laboratories.
6. Define working days and time periods.
7. Define lecture/lab requirements.
8. Define faculty unavailable and preferred periods.
9. Lock specific classes into fixed periods/rooms.
10. Generate a conflict-free master timetable automatically.
11. Validate the generated timetable.
12. Manually edit the timetable.
13. Lock edited entries and regenerate the remaining timetable.
14. View faculty, section, room, and master timetables.
15. View faculty workload.
16. Export timetables and reports to PDF/Excel/CSV where practical.
17. Save and reopen projects locally.

---

# 1B. Single Administrator / Timetable Coordinator Workflow — CORE REQUIREMENT

The application is intended to be operated by ONE authorized timetable administrator/coordinator.

This person is responsible for the complete timetable creation process for the selected academic year.

The system is NOT required to provide separate login/workflows where each faculty member creates or manages their own timetable.

The single administrator should be able to manage the complete dataset:

```text
One Timetable Administrator
        ↓
Academic Year
        ↓
Departments
        ↓
Branches / Programs
        ↓
Semesters
        ↓
Sections
        ↓
Subjects
        ↓
Faculty
        ↓
Faculty ↔ Subject assignments
        ↓
Rooms / Labs
        ↓
Faculty availability/preferences
        ↓
Generate Master Timetable
        ↓
Validate
        ↓
Edit / Lock
        ↓
Export / Publish
```

## 1B.1 Faculty data is entered by the administrator

When the requirement says faculty "add their respective subjects", implement this as the administrator recording which subjects each faculty member handles.

Example:

```text
Faculty
Prof. Sharma

Subjects handled:
☑ Data Structures
☑ Algorithms
☑ Operating Systems
```

Do NOT require individual faculty accounts for the MVP.

## 1B.2 Complete master timetable in one workflow

The administrator should be able to create the entire timetable from one application/project.

Example:

```text
Department: CE/IT
    ↓
Branch: Computer Engineering
    ↓
Semester 5
    ↓
CE-A, CE-B
    ↓
Subjects + Faculty

Department: CE/IT
    ↓
Branch: Information Technology
    ↓
Semester 5
    ↓
IT-A, IT-B
    ↓
Subjects + Faculty

                ↓
       GLOBAL MASTER SOLVER
                ↓
        MASTER TIMETABLE
```

The administrator should not need to generate a separate timetable and manually merge it for each semester or branch.

## 1B.3 Faculty removal is administrator-controlled

The same administrator can:

- Add faculty
- Edit faculty
- Deactivate faculty
- Reactivate faculty
- Remove faculty
- Replace faculty assignment
- Change subjects handled by a faculty member

All of these changes affect the single master timetable configuration.

## 1B.4 No multi-user collaboration required for MVP

Do not add:

- Faculty login
- Faculty self-service portal
- Faculty approval workflow
- Multi-user permissions
- Faculty-specific timetable editing accounts

unless explicitly requested in a future version.

The MVP should focus on making the single timetable coordinator's job extremely efficient.


# 1A. Faculty-to-Subject Assignment and Multi-Department Master Timetable — CORE REQUIREMENT

The application must support a college-wide timetable made from multiple departments, multiple branches/programs, multiple semesters, and multiple sections.

The master timetable is the result of scheduling all applicable course offerings across the configured academic structure.

## 1A.1 Administrator assigns each faculty member their respective subjects

The single timetable administrator must associate each faculty member with the subjects they are qualified/assigned to teach.

The preferred workflow is:

```text
Faculty
   ↓
Select/Add Subjects They Teach
   ↓
FacultySubject assignments
   ↓
Course Offerings
   ↓
Timetable Generator
```

Example:

```text
Faculty: Prof. Sharma

Subjects:
☑ Data Structures
☑ Algorithms
☑ Operating Systems
☐ Database Management Systems
```

Only subjects assigned to a faculty member through `FacultySubject` should normally be available when assigning that faculty member to a Course Offering.

The administrator must still be able to override this rule explicitly if institutional policy requires it, but the override must be visible and auditable.

## 1A.2 Faculty workload must be calculated across the complete master timetable

A faculty member's workload must be calculated across ALL departments, branches, semesters, and sections included in the active academic timetable.

Example:

```text
Prof. Sharma

Department A
  Semester 5
    CE-A Data Structures       3 hrs

Department A
  Semester 5
    CE-B Data Structures       3 hrs

Department B
  Semester 3
    IT-A Algorithms            4 hrs

Labs                         10 hrs
--------------------------------
Total                        20 hrs
```

Do not calculate workload separately per semester unless the user is viewing a filtered report.

The global faculty workload is the authoritative workload value.

## 1A.3 Multiple departments

The application must support:

```text
College
 ├── Department: CE/IT
 │    ├── Branch: Computer Engineering
 │    │    ├── Semester 3
 │    │    ├── Semester 5
 │    │    └── Semester 7
 │    │
 │    └── Branch: Information Technology
 │         ├── Semester 3
 │         ├── Semester 5
 │         └── Semester 7
 │
 ├── Department: Mechanical
 │    ├── Branch: Mechanical Engineering
 │    │    ├── Semester 3
 │    │    └── Semester 5
 │
 └── Department: Civil
      ├── Branch: Civil Engineering
      │    ├── Semester 3
      │    └── Semester 5
```

The exact department/branch names must be configurable.

## 1A.4 Multiple semesters

Every Course Offering must identify its semester.

Example:

```text
Data Structures
  Semester 3
  Computer Engineering
  CE-A

Data Structures
  Semester 3
  Information Technology
  IT-A
```

These are separate Course Offerings even if they use the same Subject definition.

## 1A.5 Multiple sections

Every semester/branch can have multiple sections.

Example:

```text
Computer Engineering
Semester 5

CE-A
CE-B
CE-C
CE-D
```

Each section is a separate student group for conflict detection.

## 1A.6 Common/interdisciplinary subjects

The system must support subjects shared across branches/departments.

Example:

```text
Subject: Software Engineering

Computer Engineering - Semester 5
Information Technology - Semester 5

        ↓

Same Subject
Different Course Offerings
```

If faculty shortage rules permit combining them, they may be combined ONLY when the explicit combining criteria are satisfied.

Do not automatically combine different branches merely because the subject name is the same.

The existing critical combining rule remains:

```text
Same Subject
+
Same Branch
+
Same Semester
+
Compatible session type
```

unless the administrator explicitly defines a cross-branch combined group.

## 1A.7 Master timetable generation

The generator should operate on the complete active academic dataset.

Conceptually:

```text
Department 1
    ↓
Branches
    ↓
Semesters
    ↓
Sections
    ↓
Course Offerings
    ↓
Faculty / Rooms / Periods
    ↓
          MASTER SOLVER
    ↓
Master Timetable
```

The master solver must consider cross-department resource conflicts.

For example, if the same faculty member teaches:

```text
Department CE
Semester 5
Data Structures

AND

Department IT
Semester 3
Algorithms
```

those sessions cannot overlap.

Likewise, a shared room cannot be assigned simultaneously to two departments.

## 1A.8 Global resource conflicts

The master timetable must globally enforce:

### Faculty

No faculty member can teach two simultaneous sessions, regardless of department or semester.

### Room

No room can host two simultaneous sessions, regardless of department.

### Section

No section can attend two simultaneous sessions.

### Laboratory

No laboratory can host two simultaneous lab sessions.

This means the solver must NOT generate one timetable independently per department and then simply merge the results.

It should either:

1. Solve the entire active academic dataset together, OR
2. Use a coordinated global scheduling process that guarantees the same constraints.

The preferred implementation is one global CP-SAT model for the selected timetable scope.

## 1A.9 Timetable generation scope

The user should be able to choose the generation scope:

```text
Generate:
[ Entire College ▼ ]

Options:
- Entire College
- Department
- Branch
- Semester
- Selected Sections
```

When generating a subset, the application must still consider locked/existing timetable entries and shared resources that could conflict with the selected scope.

## 1A.10 Master timetable views

The application must provide:

### College Master Timetable

All departments, branches, semesters, and sections.

### Department Timetable

All branches/semesters in one department.

### Branch Timetable

All semesters/sections in one branch.

### Semester Timetable

All sections for one semester/branch.

### Section Timetable

One student section.

### Faculty Timetable

All classes taught by a faculty member across the entire college.

### Room Timetable

All bookings for a room across the entire college.

## 1A.11 Filters

The master timetable must support filtering by:

- Academic Year
- Department
- Branch
- Semester
- Section
- Faculty
- Subject
- Room
- Day
- Session type

Filters must not alter the underlying timetable; they only change the view.

## 1A.12 Faculty entry workflow

Provide an easy workflow for entering faculty subject assignments.

Example:

```text
Add Faculty

Name:
[ Prof. Sharma ]

Department:
[ Computer Engineering ▼ ]

Subjects they teach:

[+ Add Subject]

☑ Data Structures
☑ Algorithms
☑ Operating Systems
☐ DBMS

[ Save Faculty ]
```

Alternatively, provide a dedicated:

`Faculty → Subjects`

management page.

The UI should make it easy to assign many subjects to one faculty member and one subject to many faculty members.

## 1A.13 Subject-to-faculty availability

When creating a Course Offering:

```text
Subject:
[ Data Structures ]

Branch:
[ Computer Engineering ]

Semester:
[ 5 ]

Section:
[ CE-A ]

Faculty:
[ ▼ ]
```

The faculty dropdown should preferentially show only faculty assigned to Data Structures.

If no qualified faculty is available, the application should clearly warn:

```text
No assigned faculty available for this subject.

Options:
- Assign a faculty member
- Add another faculty qualification
- Enable faculty shortage/combining workflow
- Leave offering unassigned for later
```

Do not silently assign arbitrary faculty.

## 1A.14 Global faculty shortage

Faculty shortage must be evaluated against the complete master timetable.

Example:

```text
Data Structures
CE-A
CE-B

Only one qualified faculty

        ↓

Potential combined group:
CE-A + CE-B
```

But if that same faculty is already required by another department at the same period, the solver must account for that global conflict.

Do not calculate faculty shortage independently inside each department.

## 1A.15 Global room shortage

Room shortage must also be evaluated globally.

Example:

```text
Department CE
  Computer Lab 1

Department IT
  Computer Lab 1

Same time period
```

The room can only be assigned to one session at that time.

The solver must coordinate room allocation across departments.

## 1A.16 Master timetable is the authoritative schedule

The generated master timetable is the source of truth.

All derived views must be generated from it:

```text
Master Timetable
       ↓
 ┌─────┼─────────┬─────────┐
 ↓     ↓         ↓         ↓
Faculty Section  Room   Department
View    View     View      View
```

Do not maintain separate independent timetables that can become inconsistent.

## 1A.17 Save generation metadata

Each generated master timetable should record:

- Generation timestamp
- Academic year
- Generation scope
- Solver status
- Solver objective score
- Number of hard constraints
- Number of soft constraints
- Number of combined sessions
- Number of faculty below minimum
- Number of warnings
- Solver settings/weights used

This allows the administrator to understand how a timetable was produced.


# 2. Core Scheduling Requirements

## 2.1 Faculty minimum load

Each faculty member can have:

- Minimum weekly teaching hours
- Target weekly teaching hours
- Maximum weekly teaching hours

Default example:

- Minimum = 20
- Target = 20
- Maximum = 24

The solver must try to satisfy minimum load.

If the minimum load makes the problem infeasible, the application must NOT silently create an invalid timetable.

Instead, report:

- Which faculty are below minimum
- Why the minimum cannot be satisfied if detectable
- Which subjects/hours are unassigned
- Suggested corrective actions

Important: distinguish teaching hours from number of timetable entries. A 2-hour lab counts as 2 teaching hours.

---

# 2A. Faculty Shortage and Automatic Section Combining — CRITICAL RULE

This is one of the most important requirements of the system.

The real timetable provided as a reference (`5CEIT.pdf`) demonstrates that sections can be combined when faculty resources are insufficient. For example, the timetable contains combined groups such as `A1/B1`, `A2/B2`, and entries where multiple section groups are handled together. See page 1 lines 33-34 and page 2 lines 77-80 for the explicit `A1/B1` and `A2/B2` pattern. fileciteturn0file0L33-L34 fileciteturn0file0L77-L80

The application MUST support automatic combining of sections as a scheduling fallback when there are not enough qualified faculty members.

## 2A.1 Exact combining scope

Sections may be combined ONLY when all of the following match:

- Same Academic Year
- Same Department
- Same Branch / Program
- Same Semester
- Same Subject
- Compatible session type (Lecture with Lecture, Lab with Lab, Tutorial with Tutorial)
- Compatible curriculum/course offering requirements

The most important identity for automatic combining is:

```text
Subject + Branch + Semester
```

Do NOT combine unrelated subjects, different branches, or different semesters merely because they occur at the same time.

Example:

```text
Semester 5
Branch: Computer Engineering

CE-A → Data Structures
CE-B → Data Structures

Faculty available:
Only 1 qualified faculty member

        ↓

Combine

CE-A + CE-B → Data Structures
             → 1 faculty
             → 1 common timetable session
```

## 2A.2 Faculty shortage trigger

Before generating separate sessions, the solver should determine whether there are enough qualified faculty members to independently teach the required groups.

If:

```text
Required faculty sessions > Available qualified faculty capacity
```

the scheduler may activate the combining mechanism.

However, combining is NOT a license to violate any hard constraint.

The resulting combined session must still satisfy:

- Faculty availability
- Room availability
- Room capacity
- Section availability
- Required room type
- Session duration
- Faculty workload rules
- Any locked timetable entries

## 2A.3 Priority rule

Use this priority order:

```text
1. Try normal separate scheduling.
2. If normal scheduling is infeasible because of faculty shortage,
   identify combinable sections.
3. Combine only matching:
      Subject + Branch + Semester
4. Re-run the solver.
5. Prefer the minimum amount of combining necessary.
6. Never combine sections unnecessarily when sufficient faculty exist.
```

The optimizer should therefore penalize unnecessary combining.

Example:

```text
CE-A + CE-B combined
```

should be preferred over:

```text
CE-A + CE-B + CE-C combined
```

when only two sections need to be combined.

## 2A.4 Lecture combining

For lectures, multiple sections may share one faculty/session when:

- Same subject
- Same branch
- Same semester
- Same academic year
- Same curriculum requirement
- Faculty is qualified for the subject

Example:

```text
CE-A Data Structures
CE-B Data Structures
CE-C Data Structures

Only one qualified faculty available

        ↓

Combined lecture

CE-A + CE-B + CE-C
Data Structures
Dr. Sharma
Room 201
Monday 10:00-11:00
```

The room must have sufficient capacity for all combined students.

## 2A.5 Lab combining

Labs require stricter validation.

A lab may be combined only if:

- Same subject
- Same branch
- Same semester
- Same academic year
- Same lab/session requirements
- Lab room has enough capacity OR the institution explicitly allows combined lab groups
- Required equipment is sufficient
- The faculty can safely supervise the combined group

Example:

```text
CE-A Data Structures Lab
CE-B Data Structures Lab

Faculty shortage

        ↓

Potential combined lab

CE-A + CE-B
Data Structures Lab
1 faculty
1 lab room
2-hour session
```

Do NOT automatically combine labs if doing so exceeds the configured safe lab capacity.

Add a per-room/per-lab setting:

```text
MaximumCombinedStudents
```

and optionally:

```text
AllowCombinedLab = true/false
```

## 2A.6 Combined Group entity

Do not represent a combined group by duplicating timetable entries manually.

Create a concept such as:

`CombinedCourseGroup`

Fields:

- Id
- AcademicYearId
- DepartmentId
- BranchId
- SemesterId
- SubjectId
- SessionType
- FacultyId
- CombinedCapacity
- IsAutomaticallyCombined
- IsLocked

Create a child relationship:

`CombinedCourseGroupSection`

Fields:

- CombinedCourseGroupId
- SectionId

Example:

```text
CombinedCourseGroup
    Subject: PDS
    Branch: Computer Engineering
    Semester: 5
    Faculty: NVN

    Sections:
        A1
        B1
```

The generated timetable should display this as:

```text
A1/B1
PDS
NVN
Room 8113
```

rather than creating two independent faculty assignments for the same teaching session.

## 2A.7 Partial combining

The system must support combining only selected sections.

Example:

```text
Semester 5
Computer Engineering

A → Data Structures
B → Data Structures
C → Data Structures
D → Data Structures

Faculty shortage requires only two groups.

Valid:
A + B → combined
C       → separate
D       → separate
```

Do not force all sections into one combined group.

## 2A.8 Combining must preserve workload accounting

A combined class is ONE teaching session for the faculty, not one session per section.

Example:

```text
A + B Data Structures
1 hour
Dr. Sharma
```

Faculty workload:

```text
+1 teaching hour
```

NOT:

```text
+2 teaching hours
```

However, both sections receive the corresponding instructional hour.

This distinction is critical.

## 2A.9 Combining and conflicts

A combined session occupies the same time period for every included section.

Therefore:

```text
A + B → Data Structures
Monday 10:00-11:00
```

must block Monday 10:00-11:00 for:

- Section A
- Section B
- Faculty
- Room

The validator must check all four.

## 2A.10 Combining and faculty preferences

A combined session must respect the selected faculty's hard availability constraints.

Soft preferences should still be optimized.

If several qualified faculty members can handle the combined session, choose the faculty assignment that produces the best overall timetable according to:

- Faculty load
- Faculty availability
- Faculty preference
- Location
- Movement
- Overall timetable score

## 2A.11 Combining and locked sessions

A locked combined session must remain combined and fixed during regeneration.

A locked separate session must not be silently merged with another section.

If combining a section would require changing a locked timetable entry, report the conflict and do not make the change automatically.

## 2A.12 UI controls

Provide an explicit setting:

```text
[✓] Allow automatic section combining when faculty is insufficient
```

Also provide:

```text
Maximum combined sections: [ 2 ]
Allow 3+ sections:         [ ✓ ]
Allow combined lectures:   [ ✓ ]
Allow combined labs:       [ ✓ ]
```

For each subject, allow an override:

```text
Data Structures
    Allow combining: YES
    Maximum combined sections: 2
```

For each lab room:

```text
Lab 8113
    Allow combined labs: YES
    Maximum combined students: 60
```

## 2A.13 Combining report

After generation, clearly report every automatic combination.

Example:

```text
AUTOMATIC COMBINING

Reason: Faculty shortage

Subject: PDS
Branch: Computer Engineering
Semester: 5
Sections: A1 + B1
Faculty: NVN
Duration: 1 hour

Reason: Faculty shortage

Subject: PDS
Branch: Computer Engineering
Semester: 5
Sections: A2 + B2
Faculty: NVN
Duration: 1 hour
```

The user must be able to see why the system combined sections.

## 2A.14 Combining should be an optimization fallback, not the default

The solver should first try to create a normal timetable.

Only use combining when:

- faculty shortage makes separate scheduling infeasible, OR
- the administrator explicitly enables/requests combining for a particular course offering.

The objective should minimize:

```text
Number of combined sessions
Number of sections per combined session
Combined lab sessions
```

while still satisfying all hard constraints.

## 2A.15 Important reference-timetable behavior

The uploaded reference timetable (`5CEIT.pdf`) shows the practical need for this feature.

On page 1, PDS is shown as `A1/B1` and `A2/B2`, indicating that two section groups can share the same subject/faculty scheduling arrangement. fileciteturn0file0L33-L34

The same pattern appears on page 2 for the other class timetable. fileciteturn0file0L77-L80

The application should therefore be designed to reproduce this style of combined grouping automatically when the faculty-resource constraints require it.


# 3. Hard Constraints

Hard constraints must never be violated in a valid generated solution.

## 3.1 Faculty conflict

A faculty member cannot teach two sessions at the same time.

## 3.2 Section conflict

A section cannot attend two sessions at the same time.

## 3.3 Room conflict

A room cannot host two sessions at the same time.

## 3.4 Room compatibility

A lab requiring a specific room type must be assigned to a compatible lab.

Examples:

- Computer Programming Lab -> Computer Lab
- Electronics Lab -> Electronics Lab

A normal lecture room should not be assigned to a lab that requires specialized equipment.

## 3.5 Faculty availability

A faculty member cannot be scheduled during explicitly unavailable periods.

## 3.6 Room availability

A room cannot be used during explicitly unavailable periods.

## 3.7 Section availability

A section cannot be scheduled during explicitly blocked periods.

## 3.8 Required weekly hours

Every subject/section offering must receive the required number of teaching hours unless the application explicitly reports that the problem is infeasible.

## 3.9 Session duration

A session must occupy the required number of consecutive periods when configured as a contiguous session.

Example:

A 2-hour lab can occupy:

- Monday 10:00-11:00
- Monday 11:00-12:00

and should not be split across unrelated periods if `RequiresConsecutivePeriods = true`.

## 3.10 Locked classes

Locked timetable entries are immutable during regeneration.

The solver must schedule all unlocked entries around them.

---

# 3A. Friday Scheduling Policy — IMPORTANT

Friday should be treated differently from the other working days.

The goal is to make Friday as light and front-loaded as possible.

## 3A.1 Minimum number of distinct subjects on Friday

The scheduler should minimize the number of distinct subjects scheduled on Friday.

This means the optimization should prefer:

```text
Friday

09:00  Data Structures
10:00  Data Structures
11:00  Operating Systems
12:00  Operating Systems
13:00  BREAK
14:00  FREE
15:00  FREE
16:00  FREE
```

over:

```text
Friday

09:00  Data Structures
10:00  Operating Systems
11:00  DBMS
12:00  Networks
13:00  AI
14:00  Computer Architecture
15:00  Data Mining
16:00  Operating Systems
```

The first timetable has fewer distinct subjects and is therefore preferable.

## 3A.2 Front-load Friday classes

When Friday classes are required, schedule them as early as possible.

Preferred order:

```text
Early periods > middle periods > late periods
```

For example:

```text
Preferred:

Period 1  Subject A
Period 2  Subject B
Period 3  Subject C
Period 4  FREE
Period 5  FREE
Period 6  FREE
```

Avoid:

```text
Period 1  FREE
Period 2  FREE
Period 3  FREE
Period 4  Subject A
Period 5  Subject B
Period 6  Subject C
```

This is a soft optimization objective unless the administrator explicitly configures Friday periods as unavailable.

## 3A.3 Friday subject clustering

If a subject has multiple Friday periods, prefer consecutive periods.

Example:

```text
Friday

Period 1  PDS
Period 2  PDS
Period 3  CN
Period 4  CN
```

is preferred over:

```text
Friday

Period 1  PDS
Period 2  CN
Period 3  FREE
Period 4  PDS
```

This reduces gaps and helps students/faculty finish earlier.

## 3A.4 Friday early-finish objective

The optimizer should minimize the latest occupied Friday period.

For example:

```text
Schedule A:
P1 P2 P3 occupied
P4-P6 free

Schedule B:
P1-P5 occupied
P6 free
```

Schedule A should receive a better score.

## 3A.5 Friday rules must apply per section

The Friday optimization should be evaluated independently for each student section.

Example:

```text
CE-A → minimize Friday subjects + finish early
CE-B → minimize Friday subjects + finish early
IT-A → minimize Friday subjects + finish early
IT-B → minimize Friday subjects + finish early
```

Do not optimize only the department-wide total because one section could otherwise get an unnecessarily heavy Friday.

## 3A.6 Faculty consideration

The Friday objective should also consider faculty preferences.

If a faculty member has explicitly marked Friday morning as unavailable, the solver must respect that hard constraint.

If Friday morning is preferred, give it a higher preference score.

Do not violate faculty availability merely to make Friday lighter.

## 3A.7 Configurable Friday policy

Add settings:

```text
Friday scheduling:
    [✓] Minimize distinct subjects
    [✓] Front-load Friday classes
    [✓] Prefer consecutive Friday sessions
    [✓] Minimize latest occupied period
    [✓] Minimize Friday gaps

Maximum distinct Friday subjects per section: [ 3 ]
Preferred latest Friday period:              [ 3 ]
```

The exact defaults should remain configurable.

If the user sets a maximum distinct-subject limit, treat it as a hard constraint when explicitly enabled.

Otherwise, treat the objective as a soft optimization preference.

## 3A.8 Friday priority

Recommended optimization priority:

```text
Hard constraints
        ↓
Faculty/section/room validity
        ↓
Required teaching hours
        ↓
Faculty minimum load
        ↓
Friday distinct-subject minimization
        ↓
Friday front-loading
        ↓
Friday gap minimization
        ↓
Other timetable quality objectives
```

Do not sacrifice hard constraints to satisfy the Friday preference.

## 3A.9 Combined sessions on Friday

Combined sections should also be considered when optimizing Friday.

If:

```text
CE-A + CE-B → PDS
```

is already a valid combined session, it should count as one scheduled subject for the affected sections.

However, the solver must still evaluate each section's Friday timetable independently.


# 3A. Friday Load Minimization and Front-Loading — IMPORTANT

Friday should be treated as a special scheduling day.

The goal is:

> Keep the number of subjects scheduled on Friday as low as reasonably possible, and when Friday classes are required, place them in the earliest available teaching periods rather than the last periods.

This is an optimization preference, not an absolute rule, unless the administrator explicitly changes it to a hard constraint.

## 3A.1 Friday subject minimization

For each Section, the solver should minimize the number of distinct subjects appearing on Friday.

Example:

```text
BAD

Friday:
09:00  Data Structures
10:00  Operating Systems
11:00  DBMS
12:00  Networks
14:00  AI

Distinct Friday subjects = 5
```

Prefer:

```text
BETTER

Friday:
09:00  Data Structures
10:00  Data Structures
11:00  Operating Systems
12:00  Operating Systems

Distinct Friday subjects = 2
```

Do not interpret this as reducing the required weekly teaching hours. All required hours must still be scheduled.

## 3A.2 Friday front-loading

If a section must have classes on Friday, prefer the earliest available periods.

Example:

```text
Preferred:

Friday
Period 1  Data Structures
Period 2  Operating Systems
Period 3  DBMS
Period 4  FREE
Period 5  FREE
Period 6  FREE
```

Avoid:

```text
Friday
Period 1  FREE
Period 2  FREE
Period 3  FREE
Period 4  FREE
Period 5  Data Structures
Period 6  Operating Systems
```

The solver should penalize later Friday periods.

## 3A.3 Friday compactness

When Friday classes are unavoidable, prefer a compact schedule.

Prefer:

```text
P1  Class
P2  Class
P3  Class
P4  FREE
P5  FREE
P6  FREE
```

over:

```text
P1  Class
P2  FREE
P3  Class
P4  FREE
P5  Class
P6  FREE
```

Therefore add a Friday-gap penalty.

## 3A.4 Friday objective priority

Within the soft-objective system, use approximately this priority:

```text
1. Minimize distinct Friday subjects.
2. Front-load Friday classes toward the earliest periods.
3. Minimize Friday gaps.
4. Keep Friday workload compact.
```

The exact weights must remain configurable.

Suggested initial weights:

```text
Friday distinct-subject penalty: 100
Friday late-period penalty:       50
Friday gap penalty:               30
```

These are starting values only and must be configurable from Settings.

## 3A.5 Do not violate hard constraints

Friday optimization must NEVER:

- Violate faculty availability.
- Create faculty conflicts.
- Create section conflicts.
- Create room conflicts.
- Violate required lab duration.
- Violate room compatibility.
- Violate locked entries.
- Break required weekly hours.
- Ignore a faculty hard-unavailable period.

If a late Friday class is unavoidable because of hard constraints, schedule it late and report that it was unavoidable.

## 3A.6 Interaction with faculty preferences

Faculty preferences remain important.

For example:

```text
Faculty:
Friday 09:00-12:00 preferred
Friday 15:00-17:00 unavailable
```

The solver should use the faculty's hard availability and soft preferences together with the Friday optimization.

Never move a class to an unavailable period merely to improve Friday compactness.

## 3A.7 Interaction with labs

Labs may need multiple consecutive periods.

Example:

```text
Friday:
P1-P2 → Programming Lab
P3    → Lecture
P4-P6 → FREE
```

This is preferable to pushing the lab to the last periods solely because it is a lab.

However, all lab-specific hard constraints remain higher priority than Friday optimization.

## 3A.8 Interaction with combined sections

If sections are combined because of faculty shortage:

```text
A + B → PDS
Friday P1
```

the combined session should be treated as occupying Friday P1 for both sections.

The solver should still minimize the total distinct Friday subjects for each affected section.

## 3A.9 Administrator setting

Add a timetable setting:

```text
Friday Scheduling

[✓] Minimize Friday subjects
[✓] Prefer early Friday periods
[✓] Minimize Friday gaps

Maximum preferred Friday periods: [ 3 ]

Friday optimization strength:
[ High ▼ ]
```

The user should be able to choose:

- Off
- Low
- Medium
- High

Do not make Friday rules hard-coded.

## 3A.10 Friday report

After generation, show:

```text
FRIDAY SUMMARY

Section CE-A
Distinct subjects: 2
Teaching periods: 4
First class: 09:00
Last class: 12:00
Gaps: 0

Section CE-B
Distinct subjects: 2
Teaching periods: 3
First class: 09:00
Last class: 11:00
Gaps: 0
```

If Friday could not be optimized because of hard constraints:

```text
Friday optimization warning:

CE-A has a class in Period 6 because:
- Faculty availability
- Lab room availability

This placement was required to maintain a valid timetable.
```


# 4. Soft Constraints / Optimization

The solver should optimize the timetable after satisfying hard constraints.

Use weighted penalties/rewards rather than making every preference hard.

Initial optimization objectives:

1. Satisfy faculty preferred periods.
2. Avoid faculty undesirable periods.
3. Keep faculty workload close to target.
4. Minimize faculty idle gaps between classes.
5. Minimize unnecessary movement between buildings/locations.
6. Minimize room changes for the same faculty when practical.
7. Minimize section gaps when practical.
8. Spread a subject's sessions through the week where configured.
9. Avoid excessive consecutive teaching periods where configured.
10. Prefer balanced daily workload.
11. Prefer faculty home/base building.
12. Prefer preferred rooms where configured.

Make all optimization weights configurable in a settings screen.

---

# 5. Faculty Preferences

Each faculty member must support:

## Hard unavailable

Example:

- Tuesday 09:00-11:00 unavailable.

## Preferred

Example:

- Monday 09:00-12:00 preferred.

## Avoid

Example:

- Friday 15:00-17:00 avoid.

## Preferred building

Example:

- Block A.

## Maximum daily hours

Example:

- Maximum 5 hours/day.

## Preferred start/end behavior

Optional future support:

- Prefer no first period.
- Prefer no last period.
- Prefer afternoon only.
- Prefer morning only.

Preferences should be stored as data, not hard-coded.

---

# 6. Location / Movement Optimization

Each faculty member may have a base/home location.

Rooms belong to buildings/locations.

The solver should calculate movement penalties.

Example:

Block A -> Block A -> Block A -> Block C

should be preferred over:

Block A -> Block C -> Block A -> Block D

Do not make location a hard constraint unless explicitly configured.

The movement penalty should be configurable.

---

# 7. Academic Structure and Course Hierarchy

The timetable system must understand the academic structure before scheduling anything.

Use this hierarchy:

```text
Academic Year
    ↓
Department
    ↓
Branch / Program
    ↓
Semester
    ↓
Section
    ↓
Course Offering
    ↓
Subject + Faculty + Required Hours
```

Example:

```text
2026-27
 └── Computer Science & Engineering Department
      ├── Computer Engineering
      │    └── Semester 5
      │         ├── CE-A
      │         └── CE-B
      │
      └── Information Technology
           └── Semester 5
                └── IT-A
```

## 7.1 Academic Year

Represents an academic session such as:

- 2026-27
- 2027-28

Only one academic year needs to be active at a time, but historical years must remain accessible.

## 7.2 Department

Examples:

- Computer Science & Engineering
- Mechanical Engineering
- Electronics & Communication
- Civil Engineering

A department can contain multiple branches/programs.

## 7.3 Branch / Program

Examples:

- Computer Engineering
- Information Technology
- Artificial Intelligence & Data Science

A branch belongs to a department.

## 7.4 Semester

Examples:

- Semester 1
- Semester 2
- Semester 3
- Semester 4
- Semester 5
- Semester 6
- Semester 7
- Semester 8

A semester belongs to a branch/program and academic year.

## 7.5 Section

A semester/branch can have multiple sections.

Example:

```text
Computer Engineering
Semester 5
    ├── CE-A
    ├── CE-B
    └── CE-C
```

Sections represent distinct student groups and MUST be treated independently for timetable conflict checking.

## 7.6 Subject

A subject is the reusable academic definition.

Example:

```text
Code: CS501
Name: Data Structures
```

Do not duplicate the Subject entity merely because it is taught to another section.

## 7.7 Course Offering

A Course Offering represents a subject actually being taught to a specific academic group during an academic year.

Example:

```text
Subject: Data Structures
Academic Year: 2026-27
Department: Computer Science & Engineering
Branch: Computer Engineering
Semester: 5
Section: CE-A
Faculty: Dr. Sharma
Lecture Hours: 3
Lab Hours: 2
```

The same Subject may have multiple Course Offerings:

```text
CS501 Data Structures

2026-27
 ├── Semester 5 / Computer Engineering / CE-A
 ├── Semester 5 / Computer Engineering / CE-B
 └── Semester 5 / Information Technology / IT-A
```

This is essential for correct workload and conflict calculation.

## 7.8 Faculty Subject Qualification

Faculty should be associated with subjects through `FacultySubject`.

Example:

```text
Dr. Sharma
 ├── Data Structures
 ├── Algorithms
 └── Operating Systems
```

A faculty member should normally only be assignable to Course Offerings for subjects they are qualified/assigned to teach.

## 7.9 Course Offering Groups

Support future grouping of sections when multiple sections attend the same session.

Example:

```text
CE-A + CE-B
      ↓
Combined Data Structures Lecture
```

This should be modeled explicitly rather than treating the sections as the same section.

A Course Offering normally belongs to one class section. Lab scheduling may additionally target the section's Lab Batches. Combined groups remain an explicit session-level concept and must not turn sections or lab batches into permanent merged entities.

---

# 8. Academic Data Model

Create the following entities.

## AcademicYear

Fields:

- Id
- Name
- IsActive

## Department

Fields:

- Id
- Name
- Code

## Branch / Program

Fields:

- Id
- Name
- Code
- DepartmentId
- IsActive

## Semester

Fields:

- Id
- Name
- Number
- BranchId
- AcademicYearId
- IsActive

## Section

Fields:

- Id
- Name
- SemesterId
- Capacity
- IsActive

## Faculty

Fields:

- Id
- EmployeeCode
- Name
- DepartmentId
- MinimumWeeklyHours
- TargetWeeklyHours
- MaximumWeeklyHours
- BaseLocationId
- IsActive

## Subject

Fields:

- Id
- Code
- Name
- DepartmentId
- LectureHoursPerWeek
- LabHoursPerWeek
- TutorialHoursPerWeek
- IsLab
- RequiredRoomType
- DefaultSessionDuration
- RequiresConsecutivePeriods

## FacultySubject

Many-to-many relationship:

- FacultyId
- SubjectId

Optional future fields:

- Priority
- IsPrimaryFaculty

## CourseOffering

Represents a subject being taught to a particular section.

Fields:

- Id
- SubjectId
- AcademicYearId
- DepartmentId
- BranchId
- SemesterId
- SectionId
- FacultyId
- LectureHours
- LabHours
- TutorialHours
- IsActive

Important relationships:

```text
AcademicYear 1 ─── * CourseOffering
Department   1 ─── * CourseOffering
Branch       1 ─── * CourseOffering
Semester     1 ─── * CourseOffering
Section      1 ─── * CourseOffering
Subject      1 ─── * CourseOffering
Faculty      1 ─── * CourseOffering
```

The database must enforce referential integrity.

# Room

Fields:

- Id
- Name
- BuildingId
- RoomType
- Capacity
- IsLab
- IsActive

## Building / Location

Fields:

- Id
- Name
- Code

Optional future field:

- DistanceGroup

## Day

Use an enum or configuration table.

Example:

- Monday
- Tuesday
- Wednesday
- Thursday
- Friday
- Saturday

## TimePeriod

Fields:

- Id
- Day
- PeriodNumber
- StartTime
- EndTime
- IsBreak

## FacultyAvailability

Fields:

- Id
- FacultyId
- TimePeriodId
- AvailabilityType

Values:

- Available
- Unavailable
- Preferred
- Avoid

## RoomAvailability

Fields:

- Id
- RoomId
- TimePeriodId
- IsAvailable

## SectionAvailability

Fields:

- Id
- SectionId
- TimePeriodId
- IsAvailable

## CourseOffering

Represents a subject being taught to a particular section.

Fields:

- Id
- SubjectId
- SectionId
- FacultyId
- LectureHours
- LabHours
- TutorialHours

A future version may support multiple faculty members per course.

## CombinedCourseGroup

Represents multiple compatible sections receiving the same teaching session because of faculty shortage or an explicit administrator rule.

Fields:

- Id
- AcademicYearId
- DepartmentId
- BranchId
- SemesterId
- SubjectId
- FacultyId
- SessionType
- CombinedCapacity
- IsAutomaticallyCombined
- IsLocked

## CombinedCourseGroupSection

Fields:

- Id
- CombinedCourseGroupId
- SectionId

Constraints:

- A section may belong to at most one active combined group for the same overlapping session.
- All sections in a group must have the same subject, branch, semester, academic year, and compatible session type.

## TimetableEntry

Fields:

- Id
- CourseOfferingId
- FacultyId
- SectionId
- RoomId
- StartPeriodId
- Duration
- SessionType
- IsLocked
- Source

SessionType:

- Lecture
- Lab
- Tutorial

Source:

- Generated
- Manual
- Imported

---

# 8. Database

Use SQLite with Entity Framework Core.

Requirements:

- Code-first migrations.
- Foreign keys.
- Useful indexes.
- Cascade behavior carefully configured.
- Seed a small demo dataset in Development mode.
- Do not hard-code real college data.

Create:

`AppDbContext`

Create repositories/services only where they add value; avoid unnecessary repository abstraction.

Database should be stored in an application-data directory, not beside the executable.

Provide:

- Create project
- Open project
- Save
- Backup database
- Restore database

---

# 9. Project Architecture

Use a clean modular architecture.

Suggested solution:

```text
TimetableGenerator.sln

src/
  TimetableGenerator.App/
      App.axaml
      App.axaml.cs
      Program.cs
      Views/
      ViewModels/
      Assets/
      Styles/

  TimetableGenerator.Core/
      Entities/
      Enums/
      DTOs/
      Interfaces/
      Validation/
      Services/

  TimetableGenerator.Data/
      AppDbContext.cs
      Configurations/
      Migrations/
      DataServices/

  TimetableGenerator.Solver/
      Models/
      Constraints/
      Objectives/
      TimetableSolver.cs
      SolverResult.cs
      SolutionValidator.cs

  TimetableGenerator.Reporting/
      Pdf/
      Excel/
      Csv/

tests/
  TimetableGenerator.Core.Tests/
  TimetableGenerator.Data.Tests/
  TimetableGenerator.Solver.Tests/
  TimetableGenerator.App.Tests/
```

Keep dependencies flowing in a controlled direction.

The solver must not depend on Avalonia UI.

---

# 10. UI Technology

Use:

- Avalonia
- MVVM
- CommunityToolkit.Mvvm if appropriate

Create a modern desktop UI.

Main navigation:

```text
Dashboard

Academic Setup
├── Academic Years
├── Departments
├── Programs / Branches
├── Semesters
├── Class Sections
└── Lab Batches

Curriculum
├── Subject Master
└── Program / Semester Subjects

People
├── Faculty
├── Faculty ↔ Subjects
└── Faculty Availability / Preferences

Resources
├── Buildings / Locations
├── Rooms
└── Labs

Scheduling Setup
├── Time Periods
└── Course Offerings

Timetable
├── Master
├── Department-wise
├── Program / Branch-wise
├── Semester-wise
├── Section-wise
├── Faculty-wise
├── Room-wise
├── Lab-wise
└── Lab-Batch-wise

Generate Timetable
Validate
Workload
Reports
Settings
```

---

# 11. Dashboard

The dashboard must read live data from the database and act as an overview of the complete timetable configuration.

Show:

- Active academic year
- Departments
- Programs / Branches
- Semesters
- Class sections
- Lab batches
- Master subjects
- Program/Semester subject mappings
- Faculty
- Faculty ↔ Subject assignments
- Buildings / Locations
- Rooms
- Labs
- Time periods
- Course offerings
- Total weekly teaching hours
- Current timetable status
- Last generation status
- Number of conflicts
- Number of unassigned sessions

Also show setup readiness indicators, for example:

```text
Academic Structure        ✓
Subjects                  ✓
Curriculum Mapping        ✓
Faculty                   ✓
Faculty ↔ Subjects        ⚠ 3 subjects have no qualified faculty
Rooms / Labs              ✓
Time Periods              ✓
Course Offerings          ⚠ 5 missing faculty assignments
Timetable                 Not Generated
```

Buttons:

- New Project
- Open Project
- Generate Timetable
- View Timetable
- Validate
- Export

The dashboard must not maintain duplicate copies of setup data. It is a read-only summary over the authoritative database.

# 12. Faculty Management UI

Provide a table with:

- Employee code
- Name
- Department
- Minimum hours
- Target hours
- Maximum hours
- Current assigned hours
- Base location
- Status

Faculty editor:

- Basic information
- Subjects taught
- Availability
- Preferences
- Workload limits
- Location preferences

Provide clear validation.

Example:

`MinimumWeeklyHours <= TargetWeeklyHours <= MaximumWeeklyHours`

---

# 13. Subject Management

Subject is a GLOBAL reusable master entity.

Do NOT create separate Subject records for CE and IT merely because both programs use the subject.

Fields:

- Code
- Name
- Department/category metadata if retained by the existing domain model
- Lecture hours per week
- Lab hours per week
- Tutorial hours per week
- IsLab
- Required room type
- Default session duration
- Requires consecutive periods

Example:

```text
Subject Master
--------------------------------
CS501 | Data Structures
CS502 | Operating Systems
CS503 | Computer Networks
```

### 13.1 Program / Semester Subject Mapping

Provide a separate UI for selecting which master subjects are used by each Program/Branch + Semester.

Workflow:

```text
Program / Branch: [ Computer Engineering ▼ ]
Semester:         [ 5 ▼ ]

Subjects used in this curriculum:
☑ Data Structures
☑ Operating Systems
☑ Computer Networks
☐ Artificial Intelligence

[ Save Curriculum ]
```

The same subject may be selected for multiple program/semester combinations.

Do not duplicate the Subject entity to achieve this.

This mapping is used when creating Course Offerings for the sections belonging to that Program/Semester.

### 13.2 Subject Hours

The subject definition may provide defaults, but Course Offering must retain the actual weekly hours used for the specific academic offering.

For example:

```text
Data Structures
Lecture: 3
Lab:     2
```

means:

```text
3 × 1-hour lecture sessions
+
1 × 2-hour consecutive lab session
```

# 14. Course Offering Management

Allow the administrator to create the actual teaching requirements for each academic group.

A Course Offering identifies:

- Academic Year
- Department
- Program / Branch
- Semester
- Section
- Subject
- Faculty
- Required weekly lecture hours
- Required weekly lab hours
- Required tutorial hours
- Active/inactive status

The Subject must normally be selected from the subjects mapped to the selected Program/Branch + Semester.

Faculty selection must normally be restricted to Faculty ↔ Subject assignments.

### 14.1 Course Offering UI Workflow

```text
Academic Year:  [ 2026-27 ▼ ]
Program:        [ Computer Engineering ▼ ]
Semester:       [ 5 ▼ ]
Section:        [ CE-A ▼ ]

Subject:        [ Data Structures ▼ ]
Faculty:        [ Prof. Sharma ▼ ]

Lecture Hours:  [ 3 ]
Lab Hours:      [ 2 ]
Tutorial Hours: [ 0 ]

[ Save Course Offering ]
```

### 14.2 Lab Course Offerings

For a lab/practical offering, the system must support the appropriate Lab Batch assignments.

Example:

```text
CE-A
  ├── A1 → DBMS Lab
  ├── A2 → DBMS Lab
  ├── A3 → DBMS Lab
  └── A4 → DBMS Lab
```

A batch may have different subjects, faculty, and labs at different times.

Do not permanently associate a Lab Batch with a single subject/faculty/lab.

### 14.3 Validation

The UI should warn when:

- The selected subject is not mapped to the Program/Semester.
- The selected faculty is not assigned to the subject.
- Required weekly hours are invalid.
- A lab offering lacks an appropriate lab/resource requirement.
- Section/batch relationships are inconsistent.

# 15. Room and Lab Management

Provide separate, clear management for general rooms and laboratories while allowing a common Room/resource model where the current schema already supports it.

Room/resource fields:

- Name
- Building / Location
- Type
- Capacity
- Lab/non-lab
- Availability
- IsActive

Room types must be extensible.

Examples:

- Classroom
- Computer Lab
- Electronics Lab
- Physics Lab
- Seminar Hall

### 15.1 Lab-specific settings

Where supported by the data model, laboratories should also support:

- Maximum safe capacity
- Whether combined lab sessions are allowed
- Maximum combined students
- Required equipment/type metadata as needed

A lab must be able to host different subjects and different batches at different times.

Example:

```text
Lab 1
09:00-11:00 → CE-A1 → DBMS Lab → Faculty X
11:00-13:00 → CE-B2 → Networks Lab → Faculty Y
```

A lab cannot host two simultaneous sessions.

### 15.2 Lab Batch Resource Usage

Lab batches are assigned to lab sessions through Course Offerings/timetable scheduling.

A Lab Batch is not permanently tied to one lab, subject, or faculty member.

# 16. Time Period Configuration

Allow the administrator to configure:

- Working days
- Number of periods
- Start/end time
- Breaks
- Period duration

Example:

```text
Monday
09:00-10:00
10:00-11:00
11:00-12:00
12:00-13:00
BREAK
14:00-15:00
15:00-16:00
```

Do not assume every college uses the same schedule.

---

# 17. Timetable Generator Workflow

Workflow:

1. Validate input data.
2. Detect obvious impossible conditions.
3. Build solver model.
4. Add hard constraints.
5. Add soft objectives.
6. Apply locked entries.
7. Solve.
8. Validate solver result independently.
9. Save generated timetable.
10. Display generation summary.

Generation summary:

```text
Status: FEASIBLE / OPTIMAL / INFEASIBLE

Faculty conflicts: 0
Section conflicts: 0
Room conflicts: 0
Unassigned sessions: 0

Faculty below minimum:
0

Optimization score:
XXXX

Generation time:
X.XX seconds
```

---

# 17A. Pre-Solver Completion Gate

Before replacing demo/sample solver input with database-driven production scheduling, the following features must exist and be usable in the application:

- Academic Year management
- Department management
- Program / Branch management
- Semester management
- Class Section management
- Lab Batch management
- Global Subject Master
- Program + Semester → Subject mapping
- Faculty management
- Faculty ↔ Subject assignment
- Building / Location management
- Room management
- Lab management
- Time Period management
- Faculty availability/preferences management
- Course Offering management
- Dashboard with live setup status
- Master timetable viewer foundation
- Department-wise timetable view
- Program/Branch-wise timetable view
- Semester-wise timetable view
- Section-wise timetable view
- Faculty-wise timetable view
- Room-wise timetable view
- Lab-wise timetable view
- Lab-Batch-wise timetable view

The solver may continue using its existing deterministic/demo input during this phase.

After this gate is complete, integrate a database-to-solver input adapter so the production solver consumes the authoritative Course Offering, Faculty, Room/Lab, Time Period, availability, and preference data.

Do not duplicate database data inside the solver. Build an explicit input DTO/model projection from the database.

# 18. Solver Design

Use OR-Tools CP-SAT.

Do not create one giant opaque method.

Create separate constraint methods such as:

```text
AddFacultyConflictConstraints()
AddSectionConflictConstraints()
AddRoomConflictConstraints()
AddFacultyAvailabilityConstraints()
AddRoomAvailabilityConstraints()
AddSectionAvailabilityConstraints()
AddRequiredHoursConstraints()
AddRoomCompatibilityConstraints()
AddLockedEntryConstraints()
AddFacultyShortageDetection()
AddCombinedCourseGroupConstraints()
AddCombinedSectionConflictConstraints()
AddCombinedRoomCapacityConstraints()
AddCombinedLabCapacityConstraints()
AddSessionDurationConstraints()
AddFacultyLoadConstraints()
```

Objectives:

```text
AddFacultyPreferenceObjective()
AddFacultyGapObjective()
AddMovementObjective()
AddWorkloadBalanceObjective()
AddSectionGapObjective()
AddFridayDistinctSubjectObjective()
AddFridayFrontLoadingObjective()
AddFridayGapObjective()
AddFridayEarlyFinishObjective()
AddDailyBalanceObjective()
```

Keep solver variable creation separate from objective construction.

---

# 19. Solver Modeling Strategy

Represent each schedulable session explicitly.

For every course offering:

- Generate required lecture sessions.
- Generate required lab sessions.
- Generate required tutorial sessions.

For each session, generate candidate placements:

```text
Day
+
Start period
+
Duration
+
Compatible room
```

Eliminate candidates that are impossible before sending them to the solver where practical.

Examples:

- Faculty unavailable
- Room unavailable
- Wrong room type
- Insufficient room capacity
- Section unavailable
- Session would cross a break
- Session would exceed working day

This preprocessing can substantially reduce the search space.

---

# 20. Conflict Constraints

The following must be mutually exclusive for overlapping periods:

### Faculty

Same faculty + overlapping period = conflict.

### Section

Same section + overlapping period = conflict.

### Room

Same room + overlapping period = conflict.

Implement overlap correctly for multi-period labs.

Example:

A 2-period lab starting at period 3 occupies:

- period 3
- period 4

A class in period 4 conflicts with it.

---

# 21. Workload Calculation

Create a service:

`WorkloadCalculator`

It should calculate:

- Weekly total hours
- Lecture hours
- Lab hours
- Tutorial hours
- Daily hours
- Free periods
- Number of teaching days

Example:

```text
Dr. Sharma

Lecture: 12
Lab:      8
Tutorial: 0
----------------
Total:   20
```

Use this service both before and after generation.

---

# 22. Independent Validator

Never trust only the solver model.

After solving, run:

`SolutionValidator`

It must independently verify:

- Faculty conflicts
- Section conflicts
- Room conflicts
- Required hours
- Faculty availability
- Room availability
- Section availability
- Room compatibility
- Locked entries
- Session duration
- Workload limits

Return structured validation errors.

Example:

```text
ValidationResult
    IsValid
    Errors[]
    Warnings[]
```

---

# 23. Manual Timetable Editing

The master timetable should support:

- Drag/drop
- Move
- Change room
- Change period
- Lock/unlock
- Delete
- Duplicate

When moving an entry:

1. Validate immediately.
2. Show conflicts before committing.
3. Allow commit only if hard constraints remain valid.

Example:

```text
Cannot move Data Structures to Tuesday 10:00.

Conflicts:
- Dr. Sharma already teaches Operating Systems.
- Room 204 is occupied.
```

---

# 24. Regenerate Around Locked Entries

Important workflow:

1. User generates timetable.
2. User manually fixes a few classes.
3. User locks those classes.
4. User clicks `Regenerate Remaining`.
5. Solver keeps all locked entries.
6. Solver regenerates only the remaining entries.

This is a core feature.

---

# 25. Timetable Views

The generated master timetable is the authoritative schedule.

Provide the following readable views over the same underlying result:

## 25.1 Master Timetable

Show the entire selected timetable scope.

Columns/cell information should include:

- Day
- Period
- Program / Branch
- Semester
- Section
- Lab Batch when applicable
- Subject
- Session Type
- Faculty
- Room / Lab
- Duration
- Combined group indicator when applicable

## 25.2 Department-wise Timetable

Select:

```text
Department
```

and show all programs, semesters, sections, and relevant batches in that department.

## 25.3 Program / Branch-wise Timetable

Select:

```text
Program / Branch
```

and show all semesters and sections in that program.

## 25.4 Semester-wise Timetable

Select:

```text
Program / Branch
Semester
```

Example:

```text
Computer Engineering
Semester 5
```

Show all sections belonging to that program/semester.

## 25.5 Section-wise Timetable

Select:

```text
Program / Branch
Semester
Section
```

Examples:

```text
Sem-5 CE-A
Sem-5 CE-B
Sem-5 IT-A
```

This view should be optimized for readability as a student/class timetable.

## 25.6 Faculty Timetable

Filter by faculty and show all sessions taught by that faculty across the complete master timetable.

## 25.7 Room Timetable

Filter by room and show all bookings across the complete master timetable.

## 25.8 Lab Timetable

Filter by laboratory and show all lab sessions using that lab.

## 25.9 Lab-Batch Timetable

Filter by:

```text
Program → Semester → Section → Lab Batch
```

Example:

```text
CE → Semester 5 → CE-A → A1
```

Show the batch's actual lab subject, faculty, lab, day, time, and duration.

## 25.10 Filters

Support:

- Academic Year
- Department
- Program / Branch
- Semester
- Section
- Lab Batch
- Faculty
- Subject
- Room
- Lab
- Day
- Session Type

Filters only change the displayed view. They must not modify the underlying timetable.

## 25.11 One Authoritative Timetable

Do NOT create separate independent timetable datasets for department, semester, section, faculty, room, or lab views.

Use:

```text
                 MASTER TIMETABLE
                        ↓
       ┌────────┬───────┼───────┬────────┐
       ↓        ↓       ↓       ↓        ↓
 Department  Program  Semester Section Faculty
       ↓
    Room / Lab / Lab Batch views
```

All views must remain consistent because they are projections/filters of the same master result.

Provide:

- Search
- Filter
- Print
- Export

# 26. Visual Conflict Indicators

Use clear UI states:

- Valid
- Warning
- Conflict
- Locked
- Preferred
- Manual

Do not rely only on color. Include icons/text for accessibility.

---

# 27. Reports

Implement:

### Faculty workload report

Columns:

- Faculty
- Minimum
- Target
- Maximum
- Assigned
- Difference
- Status

### Faculty timetable

### Section timetable

### Room utilization

### Unassigned sessions

### Conflict report

### Generation summary

---

# 28. Import / Export

Prioritize:

- CSV import
- CSV export
- Excel export
- PDF export

Allow importing faculty, subjects, rooms, sections, and course offerings from templates.

Validate imported data before saving.

Show row-level errors.

Example:

```text
Row 17:
Invalid Faculty Code: F-104

Row 22:
Lab hours must be >= 0
```

---

# 29. Project File / Backup

The user should be able to maintain separate projects.

Example:

```text
Engineering_2026_27
ComputerScience_2026_27
Semester5_2026_27
```

Support:

- New
- Open
- Save
- Save As
- Backup
- Restore

SQLite database can be packaged as a project file if practical, or use a project directory with metadata.

Keep the format documented.

---

# 30. Settings

Include:

### Solver settings

- Maximum solve time
- Number of workers
- Random seed
- Optimization weights

### Timetable settings

- Working days
- Default period length
- Default minimum faculty load

### Optimization weights

Example:

```text
Faculty preference:       100
Faculty avoid penalty:    100
Movement penalty:          20
Gap penalty:               15
Workload imbalance:        30
Section gap penalty:       10
```

Do not hard-code these values throughout the solver.

---

# 31. Infeasibility Handling

This is critical.

If no timetable exists, do not just display:

`No solution found.`

Display a useful diagnostic.

Potential reasons:

- Not enough rooms
- Not enough faculty hours
- Faculty unavailable too often
- Lab room shortage
- Too many required hours
- Locked entries create conflicts
- Minimum faculty loads impossible
- Required consecutive sessions impossible

Implement pre-solve checks for obvious problems.

Where possible, use CP-SAT infeasibility analysis/model relaxation techniques or diagnostic heuristics to identify likely causes.

---

# 32. Performance

The application should remain responsive during generation.

Run solver generation asynchronously/background.

Show:

- Generating...
- Elapsed time
- Current status
- Cancel button

Do not freeze the UI.

Support cancellation.

Do not update the database repeatedly from inside the solver loop.

Build the solution in memory and save it after successful validation.

---

# 33. Testing

Create comprehensive unit and integration tests.

Minimum solver tests:

1. Faculty cannot overlap.
2. Section cannot overlap.
3. Room cannot overlap.
4. Labs require compatible rooms.
5. Faculty unavailable periods are respected.
6. Room unavailable periods are respected.
7. Required weekly hours are met.
8. Faculty minimum load is enforced.
9. Locked classes remain fixed.
10. Multi-period labs occupy all required periods.
11. Faculty preference affects optimization.
12. Faculty movement penalty works.
13. Infeasible schedules are correctly reported.
14. Manual edits are validated.
15. Regeneration preserves locked entries.
16. Faculty shortage can trigger valid section combining.
17. Sections from different branches cannot be combined.
18. Sections from different semesters cannot be combined.
19. Different subjects cannot be combined.
20. Combined lecture uses one faculty teaching hour, not one hour per section.
21. Combined sessions block every included section at that time.
22. Combined lab is rejected when lab capacity is insufficient.
23. Partial combining works correctly.
24. Locked separate sessions are not silently merged.
25. Automatic combining is minimized when separate scheduling is feasible.
26. Friday distinct-subject count is minimized when feasible.
27. Friday classes are front-loaded toward early periods when feasible.
28. Friday gaps are minimized when feasible.
29. Friday optimization never violates hard constraints.
30. Friday optimization respects locked entries.
31. Friday optimization handles multi-period labs correctly.
32. Friday optimization handles combined sections correctly.
33. Faculty workload is calculated globally across departments.
34. Faculty cannot overlap across different departments.
35. Rooms cannot overlap across different departments.
36. Master timetable can contain multiple departments, branches, semesters, and sections.
37. Course Offerings correctly identify department, branch, semester, and section.
38. Faculty subject assignment limits normal faculty selection.
39. Generation of a subset respects global locked/shared-resource conflicts.
40. Master timetable is the authoritative source for all derived timetable views.
26. Friday minimizes distinct subjects when feasible.
27. Friday classes are front-loaded when feasible.
28. Friday multi-period sessions are clustered when feasible.
29. Friday latest occupied period is minimized when feasible.
30. Friday policy does not violate hard faculty/section/room constraints.
31. Friday policy can be configured or disabled.

Create small deterministic test datasets.

Also test:

- Database migrations
- Import/export
- Workload calculations
- Validator
- ViewModels

---

# 34. Demo Dataset

Include a Development-only seed dataset:

- 10 faculty
- 8 subjects
- 4 sections
- 8 rooms
- 2 labs
- 5 working days
- 7 periods/day

The dataset should be solvable.

Also include one intentionally infeasible dataset for testing diagnostics.

---

# 35. Security / Reliability

This is primarily an offline desktop app.

Still:

- Validate all input.
- Avoid arbitrary file execution.
- Restrict import file parsing.
- Handle corrupt project files gracefully.
- Create backups before destructive migrations where appropriate.
- Never silently discard timetable data.

---

# 36. Logging

Use structured logging.

Log:

- Application startup
- Database errors
- Generation start/end
- Solver status
- Generation duration
- Validation errors
- Import errors
- Export errors

Do not log sensitive personal information unnecessarily.

---

# 37. Packaging

Create release builds for:

## Windows

- x64
- Installer
- Self-contained if practical

## macOS

- Apple Silicon
- Intel if practical
- `.app`
- `.dmg`

Document signing/notarization as a release step, even if development builds are unsigned.

---

# 38. Development Order

Implement in this exact general order.

## Phase 1 — Solution setup

- Create .NET solution.
- Create projects.
- Configure nullable reference types.
- Configure analyzers/style.
- Add Avalonia.
- Add EF Core SQLite.
- Add OR-Tools.
- Add xUnit.
- Build empty application.

Acceptance:

Application launches on Windows development environment.

## Phase 2 — Domain model

Implement entities, enums, validation, and DTOs.

Acceptance:

Can create valid in-memory academic data.

## Phase 3 — Database

Implement EF Core DbContext, configurations, migrations, and seed data.

Acceptance:

Can create/open SQLite database and persist all core entities.

## Phase 4 — Solver prototype

Before building the complete UI, make a command/service-level solver that generates a timetable from the demo dataset.

Acceptance:

- No faculty conflicts.
- No section conflicts.
- No room conflicts.
- Required hours satisfied.
- Labs scheduled correctly.
- Minimum faculty load handled.
- Validator passes.

## Phase 5 — Solver optimization

Add:

- Preferences
- Gaps
- Movement
- Workload balancing
- Daily balance
- Configurable weights

Acceptance:

Solver still produces valid schedules and optimization metrics improve.

## Phase 6 — CRUD UI

Build screens for:

- Faculty
- Subjects
- Course offerings
- Sections
- Rooms
- Buildings
- Time periods
- Preferences

Acceptance:

All data can be entered and edited through the application.

## Phase 7 — Generator UI

Build generation workflow, progress, cancellation, validation, and diagnostics.

## Phase 8 — Timetable UI

Build master/faculty/section/room views.

## Phase 9 — Manual editing

Implement drag/drop, conflict checking, lock/unlock, and regenerate remaining.

## Phase 10 — Reports

Implement PDF/Excel/CSV export.

## Phase 11 — Backup/import/export

Implement project management and data import.

## Phase 12 — Polish

- Error handling
- Logging
- Accessibility
- Keyboard shortcuts
- Performance
- UI polish

## Phase 13 — Release

- Windows installer
- macOS package
- Versioning
- Release documentation
- User guide

---

# 39. Important Coding Rules for Codex

1. Do not implement the entire application in one giant file.
2. Do not put solver logic inside Avalonia Views.
3. Do not hard-code faculty, rooms, subjects, or periods.
4. Do not hard-code optimization weights.
5. Do not silently accept invalid data.
6. Do not silently produce an invalid timetable.
7. Keep the solver deterministic by default using a configurable seed.
8. Write tests for every hard constraint.
9. Keep domain logic testable without starting the UI.
10. Use async operations for database and long-running solver operations where appropriate.
11. Use cancellation tokens for generation.
12. Keep UI responsive.
13. Add XML documentation to important public APIs.
14. Prefer clear code over clever code.
15. Do not add unnecessary frameworks.
16. Do not introduce a web backend unless a future requirement explicitly needs it.
17. Preserve user-created timetable data during regeneration.
18. Locked entries must always be preserved.
19. Run tests after each major implementation phase.
20. Fix compilation and test errors before moving to the next phase.

---

# 40. Definition of Done — MVP

The MVP is complete only when a user can:

1. Open the application.
2. Create an academic project.
3. Add faculty.
4. Add subjects.
5. Assign subjects to faculty.
6. Add sections.
7. Add classrooms/labs.
8. Configure days and periods.
9. Configure faculty availability.
10. Configure faculty preferences.
11. Set minimum/target/maximum faculty loads.
12. Generate a timetable.
13. Receive a clear result.
14. Get zero hard conflicts in a valid timetable.
15. View the master timetable.
16. View faculty timetables.
17. View section timetables.
18. View room timetables.
19. View faculty workload.
20. Lock a timetable entry.
21. Regenerate remaining entries.
22. Export the timetable.
23. Save and reopen the project.

---

# 41. Recommended First Implementation Task

Do NOT start by implementing every screen.

Start with:

```text
Phase 1
    ↓
Project setup
    ↓
Domain model
    ↓
Database
    ↓
Small demo dataset
    ↓
Solver
    ↓
Independent validator
    ↓
Console/service-level test
    ↓
Only then build the full Avalonia UI
```

The solver is the heart of the application.

A beautiful UI is useless if the scheduling engine cannot reliably produce valid timetables.

---

# 42. Codex Working Instructions

When implementing this repository:

1. Inspect the existing repository before creating files.
2. If the repository is empty, initialize the solution using the architecture above.
3. Work incrementally.
4. After each phase:
   - build the solution
   - run tests
   - fix errors
   - summarize what changed
5. Never claim a feature is implemented unless it compiles and has appropriate tests.
6. Prefer small commits/changesets where possible.
7. Keep README.md updated.
8. Add setup instructions for Windows and macOS.
9. Record important architectural decisions in `docs/architecture.md`.
10. Maintain `docs/solver.md` describing the mathematical scheduling model.
11. Maintain `docs/data-model.md` describing entities and relationships.
12. Maintain `docs/user-guide.md` as the UI becomes usable.

---

# 43. Suggested Documentation Files

Create:

```text
docs/
    architecture.md
    data-model.md
    solver.md
    constraints.md
    optimization.md
    development.md
    user-guide.md
    release.md
```

---

# 44. Final Product Vision

The final application should feel like a professional college timetable management system.

The user provides:

```text
Faculty
Subjects
Faculty-subject assignments
Sections
Rooms
Labs
Working periods
Faculty availability
Faculty preferences
Workload requirements
```

The application produces:

```text
Master Timetable
Faculty Timetables
Section Timetables
Room Timetables
Workload Reports
Conflict Reports
```

The central guarantee is:

> A generated timetable must never violate a hard constraint.

The central optimization goal is:

> Among valid timetables, choose one that best satisfies faculty preferences, workload balance, room usage, location efficiency, and timetable quality.

Build the product incrementally, test every constraint, and keep the solver independent from the desktop UI.
