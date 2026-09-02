# Architecture

`TimetableGenerator.Core` holds domain types, workload calculation, and independent validation. `TimetableGenerator.Solver` depends only on Core and creates a CP-SAT model. `TimetableGenerator.App` is the Avalonia desktop UI and may call the solver but never owns scheduling rules. Tests exercise Core/Solver without starting a UI.

The next project should be `TimetableGenerator.Data`, using EF Core SQLite, to persist Core entities and project metadata in an application-data directory. It should not be referenced from the solver.
