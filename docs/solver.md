# Solver model

Each required lecture, lab, or tutorial session is represented as an explicit session. Candidate placements are generated only when a start period is consecutive and usable, the faculty/section/room are available, capacity is sufficient, and the room type is compatible.

For each session exactly one candidate Boolean is selected. For every faculty-period, section-period, and room-period combination the sum of occupying candidate Booleans is at most one. Per-faculty maximum workload is also constrained. Preference periods lower the objective and avoid periods raise it. The validator then recomputes conflicts and required hours without relying on CP-SAT internals.
