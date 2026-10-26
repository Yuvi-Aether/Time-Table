# Solver model

The CP-SAT solver allocates subjects to active class sections, days, configured teaching periods, and compatible rooms. Candidate placements respect room and section availability, capacity, room type, session duration, section overlap, shared lab batches, locked timetable placements, and room preferences.

Faculty is not an input to solver constraints or its objective. Generated `TimetableEntry` records have no assigned faculty. Faculty qualification, ranked subject preferences, assignments, and faculty-overlap checks run in the post-solver assignment layer.

Repeated weekly sessions share one candidate set and the solver chooses the required number of distinct placements. Locked entries preserve their subject, section, room, and time placement during regeneration; their faculty assignment is cleared when the new timetable is saved. The independent validator checks room and section conflicts, capacity, room compatibility, session duration, required hours, and locked placements.

Lectures and tutorials are scheduled once for the whole section. A section does not repeat the same subject on the same day; each lab batch also takes a subject at most once per day. Parallel A/B divisions in the same cohort cover each shared lecture/tutorial subject on the same days. Different lab batches can take different subjects at the same time when rooms and section availability allow it; matching batch names across paired divisions may share a lab block when their lab subject and weekly hours match.

The solver strongly prefers at most one distinct lab start per division per day. This is a soft objective, so extra lab blocks are allowed when needed to complete the required lab hours. Multiple batch labs running in parallel at the same start count as one block.

Matching A/B batch pairs are synchronized to use the same lab time slots. At a shared lab start, the solver prefers different subjects across batch pairs when possible, but this is a soft preference and the same subject may be assigned to multiple pairs when required.
