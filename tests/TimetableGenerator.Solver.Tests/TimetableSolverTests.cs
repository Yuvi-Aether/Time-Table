using TimetableGenerator.Core;
using TimetableGenerator.Solver;
using Xunit;

namespace TimetableGenerator.Solver.Tests;

public sealed class TimetableSolverTests
{
    private static readonly string[] ThreeWeekdays = ["Monday", "Tuesday", "Wednesday"];
    private static readonly string[] TwoWeekdays = ["Monday", "Tuesday"];
    private static readonly string[] FiveWeekdays = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];

    [Fact]
    public void DemoProblemProducesAValidConflictFreeTimetable()
    {
        var problem = DemoProblemFactory.Create();
        var result = TimetableSolver.Solve(problem);

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible);
        Assert.True(result.Validation.IsValid, string.Join(Environment.NewLine, result.Validation.Issues));
        Assert.Equal(problem.Offerings.Sum(x => x.LectureHours + x.LabHours + x.TutorialHours), result.Entries.Sum(x => x.Duration));
    }

    [Fact]
    public void SolverLeavesUnusedConfiguredPeriodsUnscheduledAfterRequiredHoursAreMet()
    {
        var section = new Section(Guid.NewGuid(), "CE3A", 30, BranchCode: "CE", SemesterNumber: 3);
        var subject = new Subject(Guid.NewGuid(), "CE301", "Indian Constitution", 1, false);
        var offering = new CourseOffering(Guid.NewGuid(), subject, section, null, LectureHours: 1, LabHours: 0, TutorialHours: 0);
        var periods = new[]
        {
            new TimePeriod(Guid.NewGuid(), "Monday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0)),
            new TimePeriod(Guid.NewGuid(), "Monday", 2, new TimeOnly(10, 0), new TimeOnly(11, 0))
        };
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [new Room(Guid.NewGuid(), "Room 201", RoomType.Classroom, 30, false)],
            Periods = periods,
            Offerings = [offering]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        Assert.Single(result.Entries);
        Assert.Equal(1, result.Entries.Sum(x => x.Duration));
    }

    [Fact]
    public void ValidatorDetectsFacultyOverlap()
    {
        var problem = DemoProblemFactory.Create();
        var offering = problem.Offerings[0];
        var faculty = offering.Faculty!;
        var room = problem.Rooms.First(x => !x.IsLab);
        var start = problem.Periods[0];
        var duplicate = new[]
        {
            new TimetableEntry(Guid.NewGuid(), offering, room, start, 1, SessionType.Lecture, AssignedFaculty: faculty),
            new TimetableEntry(Guid.NewGuid(), offering, problem.Rooms.Last(x => !x.IsLab), start, 1, SessionType.Lecture, AssignedFaculty: faculty)
        };

        var validation = SolutionValidator.Validate(problem, duplicate);

        Assert.Contains(validation.Issues, x => x.Code == "faculty-conflict");
    }

    [Fact]
    public void ValidatorRejectsLabSessionWithMoreThanTwoBatches()
    {
        var section = new Section(Guid.NewGuid(), "CE3A", 60, BranchCode: "CE", SemesterNumber: 3);
        var subject = new Subject(Guid.NewGuid(), "CN", "Computer Networks", 2, true, RoomType.ComputerLab);
        var offering = new CourseOffering(Guid.NewGuid(), subject, section, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var batches = new[]
        {
            new LabBatch(Guid.NewGuid(), section.Id, "A1", 20),
            new LabBatch(Guid.NewGuid(), section.Id, "A2", 20),
            new LabBatch(Guid.NewGuid(), section.Id, "A3", 20)
        };
        var periods = new[]
        {
            new TimePeriod(Guid.NewGuid(), "Monday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0)),
            new TimePeriod(Guid.NewGuid(), "Monday", 2, new TimeOnly(10, 0), new TimeOnly(11, 0))
        };
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [new Room(Guid.NewGuid(), "Lab 1", RoomType.ComputerLab, 60, true)],
            Periods = periods,
            Offerings = [offering]
        };
        var entry = new TimetableEntry(Guid.NewGuid(), offering, problem.Rooms[0], periods[0], 2, SessionType.Lab,
            CombinedBatches: batches);

        var validation = SolutionValidator.Validate(problem, [entry]);

        Assert.Contains(validation.Issues, issue => issue.Code == "lab-batch-limit");
    }

    [Fact]
    public void SolverReportsMissingCompatibleLab()
    {
        var source = DemoProblemFactory.Create();
        var impossible = new TimetableProblem { Faculty = source.Faculty, Rooms = source.Rooms.Where(x => !x.IsLab).ToList(), Periods = source.Periods, Offerings = source.Offerings, FacultyAvailability = source.FacultyAvailability };

        var result = TimetableSolver.Solve(impossible);

        Assert.Equal(GenerationStatus.Infeasible, result.Status);
        Assert.NotEmpty(result.Diagnostics);
    }

    [Fact]
    public void SolverLeavesSessionsUnassignedWhenFacultyIsUnavailable()
    {
        var faculty = new Faculty(Guid.NewGuid(), "F-1", "Prof. One", 0, 8, 16);
        var period = new TimePeriod(Guid.NewGuid(), "Monday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0));
        var rooms = new[]
        {
            new Room(Guid.NewGuid(), "201", RoomType.Classroom, 40, false),
            new Room(Guid.NewGuid(), "202", RoomType.Classroom, 40, false)
        };
        var subjectOne = new Subject(Guid.NewGuid(), "DBMS", "Database Systems", 1, false);
        var subjectTwo = new Subject(Guid.NewGuid(), "OS", "Operating Systems", 1, false);
        var firstOffering = new CourseOffering(Guid.NewGuid(), subjectOne, new Section(Guid.NewGuid(), "CE1A", 30), faculty, 1, 0, 0);
        var secondOffering = new CourseOffering(Guid.NewGuid(), subjectTwo, new Section(Guid.NewGuid(), "CE1B", 30), faculty, 1, 0, 0);
        var problem = new TimetableProblem
        {
            Faculty = [faculty],
            Rooms = rooms,
            Periods = [period],
            Offerings = [firstOffering, secondOffering],
            FacultyAvailability = [new Availability(faculty.Id, period.Id, AvailabilityType.Unavailable)]
        };

        var result = TimetableSolver.Solve(problem);

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        Assert.Equal(2, result.Entries.Count);
        Assert.All(result.Entries, entry =>
        {
            Assert.Null(entry.Faculty);
            Assert.Equal(faculty.Id, entry.Offering.Faculty?.Id);
            Assert.Equal(period.Id, entry.StartPeriod.Id);
        });
        Assert.Equal(2, result.Entries.Select(x => x.Room.Id).Distinct().Count());
    }

    [Fact]
    public void SameSubjectCannotRepeatOnMultipleDaysInOneSection()
    {
        var section = new Section(Guid.NewGuid(), "CE3A", 40, BranchCode: "CE", SemesterNumber: 3);
        var subject = new Subject(Guid.NewGuid(), "CE301", "Database Systems", 1, false);
        var offering = new CourseOffering(Guid.NewGuid(), subject, section, null, LectureHours: 2, LabHours: 0, TutorialHours: 0);
        var periods = new[]
        {
            new TimePeriod(Guid.NewGuid(), "Monday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0)),
            new TimePeriod(Guid.NewGuid(), "Tuesday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0))
        };
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [new Room(Guid.NewGuid(), "Classroom 1", RoomType.Classroom, 40, false)],
            Periods = periods,
            Offerings = [offering]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var lectures = result.Entries.Where(x => x.SessionType == SessionType.Lecture).ToList();
        Assert.Equal(2, lectures.Count);
        Assert.Equal(2, lectures.Select(x => x.StartPeriod.Day).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void ParallelDivisionLecturesCoverSharedSubjectsInTheSameTimeSlots()
    {
        var cohort = Guid.NewGuid().ToString();
        var divisionA = new Section(Guid.NewGuid(), "CE3A", 30, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 3);
        var divisionB = new Section(Guid.NewGuid(), "CE3B", 30, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 3);
        var subject = new Subject(Guid.NewGuid(), "CE301", "Database Systems", 1, false);
        var offeringA = new CourseOffering(Guid.NewGuid(), subject, divisionA, null, LectureHours: 2, LabHours: 0, TutorialHours: 0);
        var offeringB = new CourseOffering(Guid.NewGuid(), subject, divisionB, null, LectureHours: 2, LabHours: 0, TutorialHours: 0);
        var periods = ThreeWeekdays
            .SelectMany(day => Enumerable.Range(1, 2).Select(number =>
                new TimePeriod(Guid.NewGuid(), day, number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0))))
            .ToArray();
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms =
            [
                new Room(Guid.NewGuid(), "Classroom 1", RoomType.Classroom, 30, false),
                new Room(Guid.NewGuid(), "Classroom 2", RoomType.Classroom, 30, false)
            ],
            Periods = periods,
            Offerings = [offeringA, offeringB]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var daysA = result.Entries.Where(x => x.Section.Id == divisionA.Id).Select(x => x.StartPeriod.Day).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var daysB = result.Entries.Where(x => x.Section.Id == divisionB.Id).Select(x => x.StartPeriod.Day).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var periodsA = result.Entries.Where(x => x.Section.Id == divisionA.Id).Select(x => x.StartPeriod.Id).ToHashSet();
        var periodsB = result.Entries.Where(x => x.Section.Id == divisionB.Id).Select(x => x.StartPeriod.Id).ToHashSet();
        Assert.Equal(2, daysA.Count);
        Assert.Equal(daysA, daysB);
        Assert.Equal(periodsA, periodsB);
    }

    [Fact]
    public void ParallelDivisionsMustHaveTheSameLectureSubjectInTheSameTimeSlot()
    {
        var cohort = Guid.NewGuid().ToString();
        var divisionA = new Section(Guid.NewGuid(), "CE3A", 30, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 3);
        var divisionB = new Section(Guid.NewGuid(), "CE3B", 30, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 3);
        var constitution = new Subject(Guid.NewGuid(), "CE301", "Indian Constitution", 1, false);
        var communication = new Subject(Guid.NewGuid(), "CE302", "Professional Communication", 1, false);
        var constitutionA = new CourseOffering(Guid.NewGuid(), constitution, divisionA, null, LectureHours: 1, LabHours: 0, TutorialHours: 0);
        var communicationA = new CourseOffering(Guid.NewGuid(), communication, divisionA, null, LectureHours: 1, LabHours: 0, TutorialHours: 0);
        var constitutionB = new CourseOffering(Guid.NewGuid(), constitution, divisionB, null, LectureHours: 1, LabHours: 0, TutorialHours: 0);
        var communicationB = new CourseOffering(Guid.NewGuid(), communication, divisionB, null, LectureHours: 1, LabHours: 0, TutorialHours: 0);
        var periods = new[]
        {
            new TimePeriod(Guid.NewGuid(), "Monday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0)),
            new TimePeriod(Guid.NewGuid(), "Monday", 2, new TimeOnly(10, 0), new TimeOnly(11, 0))
        };
        var roomA = new Room(Guid.NewGuid(), "Room A", RoomType.Classroom, 30, false);
        var roomB = new Room(Guid.NewGuid(), "Room B", RoomType.Classroom, 30, false);
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [roomA, roomB],
            Periods = periods,
            Offerings = [constitutionA, communicationA, constitutionB, communicationB],
            LockedEntries =
            [
                new TimetableEntry(Guid.NewGuid(), constitutionA, roomA, periods[0], 1, SessionType.Lecture, IsLocked: true),
                new TimetableEntry(Guid.NewGuid(), communicationB, roomB, periods[0], 1, SessionType.Lecture, IsLocked: true)
            ]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.Equal(GenerationStatus.Infeasible, result.Status);
    }

    [Fact]
    public void DifferentBatchesCanTakeDifferentLabSubjectsAtTheSameTime()
    {
        var section = new Section(Guid.NewGuid(), "CE3A", 40, BranchCode: "CE", SemesterNumber: 3);
        var batchA = new LabBatch(Guid.NewGuid(), section.Id, "A1", 20);
        var batchB = new LabBatch(Guid.NewGuid(), section.Id, "A2", 20);
        var dbms = new Subject(Guid.NewGuid(), "CE301L", "Database Systems Lab", 2, true, RoomType.ComputerLab);
        var os = new Subject(Guid.NewGuid(), "CE302L", "Operating Systems Lab", 2, true, RoomType.ComputerLab);
        var dbmsOffering = new CourseOffering(Guid.NewGuid(), dbms, section, null, LectureHours: 0, LabHours: 2, TutorialHours: 0);
        var osOffering = new CourseOffering(Guid.NewGuid(), os, section, null, LectureHours: 0, LabHours: 2, TutorialHours: 0);
        var periods = new[]
        {
            new TimePeriod(Guid.NewGuid(), "Monday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0)),
            new TimePeriod(Guid.NewGuid(), "Monday", 2, new TimeOnly(10, 0), new TimeOnly(11, 0))
        };
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms =
            [
                new Room(Guid.NewGuid(), "Lab 1", RoomType.ComputerLab, 20, true),
                new Room(Guid.NewGuid(), "Lab 2", RoomType.ComputerLab, 20, true)
            ],
            Periods = periods,
            Offerings = [dbmsOffering, osOffering],
            BatchLabOfferings =
            [
                new BatchLabOffering(dbmsOffering.Id, batchA, 2),
                new BatchLabOffering(osOffering.Id, batchB, 2)
            ]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var labs = result.Entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        Assert.Equal(2, labs.Count);
        Assert.Equal(new[] { batchA.Id, batchB.Id }.Order(), labs.SelectMany(x => x.AttendingBatches).Select(x => x.Id).Order());
        Assert.Equal(2, labs.Select(x => x.Subject.Id).Distinct().Count());
        Assert.Single(labs.Select(x => x.StartPeriod.Id).Distinct());
        Assert.Equal(2, labs.Select(x => x.Room.Id).Distinct().Count());
    }

    [Fact]
    public void CombinedLabSessionsNeverContainMoreThanTwoBatches()
    {
        var cohort = Guid.NewGuid().ToString();
        var divisionA = new Section(Guid.NewGuid(), "CE3A", 30, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 3);
        var divisionB = new Section(Guid.NewGuid(), "CE3B", 30, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 3);
        var divisionC = new Section(Guid.NewGuid(), "CE3C", 30, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 3);
        var batchA2 = new LabBatch(Guid.NewGuid(), divisionA.Id, "A2", 20);
        var batchB2 = new LabBatch(Guid.NewGuid(), divisionB.Id, "B2", 20);
        var batchC2 = new LabBatch(Guid.NewGuid(), divisionC.Id, "C2", 20);
        var subject = new Subject(Guid.NewGuid(), "CN", "Computer Networks", 2, true, RoomType.ComputerLab);
        var offeringA = new CourseOffering(Guid.NewGuid(), subject, divisionA, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var offeringB = new CourseOffering(Guid.NewGuid(), subject, divisionB, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var offeringC = new CourseOffering(Guid.NewGuid(), subject, divisionC, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var periods = new[]
        {
            new TimePeriod(Guid.NewGuid(), "Monday", 1, new TimeOnly(9, 0), new TimeOnly(10, 0)),
            new TimePeriod(Guid.NewGuid(), "Monday", 2, new TimeOnly(10, 0), new TimeOnly(11, 0))
        };
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms =
            [
                new Room(Guid.NewGuid(), "Lab 1", RoomType.ComputerLab, 40, true),
                new Room(Guid.NewGuid(), "Lab 2", RoomType.ComputerLab, 40, true)
            ],
            Periods = periods,
            Offerings = [offeringA, offeringB, offeringC],
            BatchLabOfferings =
            [
                new BatchLabOffering(offeringA.Id, batchA2, 2),
                new BatchLabOffering(offeringB.Id, batchB2, 2),
                new BatchLabOffering(offeringC.Id, batchC2, 2)
            ]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var labs = result.Entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        Assert.Equal(2, labs.Count);
        Assert.All(labs, lab => Assert.InRange(lab.AttendingBatches.Count, 1, SolutionValidator.MaximumBatchesPerLabSession));
        var pairedLab = Assert.Single(labs, x => x.AttendingBatches.Count == 2);
        Assert.Equal("A2,B2", string.Join(",", pairedLab.AttendingBatches.Select(x => x.Name).Order()));
        Assert.Equal("C2", Assert.Single(labs, x => x.AttendingBatches.Count == 1).AttendingBatches[0].Name);
    }

    [Fact]
    public void PairedBatchGroupsCanRepeatLabSubjectAtTheSameSynchronizedSlotWhenNeeded()
    {
        var cohort = Guid.NewGuid().ToString();
        var divisionA = new Section(Guid.NewGuid(), "CE5A", 20, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 5);
        var divisionB = new Section(Guid.NewGuid(), "CE5B", 20, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 5);
        var a1 = new LabBatch(Guid.NewGuid(), divisionA.Id, "A1", 10);
        var a2 = new LabBatch(Guid.NewGuid(), divisionA.Id, "A2", 10);
        var b1 = new LabBatch(Guid.NewGuid(), divisionB.Id, "B1", 10);
        var b2 = new LabBatch(Guid.NewGuid(), divisionB.Id, "B2", 10);
        var python = new Subject(Guid.NewGuid(), "BE05000231", "Python for Data Science", 2, true, RoomType.ComputerLab);
        var offeringA = new CourseOffering(Guid.NewGuid(), python, divisionA, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var offeringB = new CourseOffering(Guid.NewGuid(), python, divisionB, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var periods = Enumerable.Range(1, 4)
            .Select(number => new TimePeriod(Guid.NewGuid(), "Monday", number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0)))
            .ToArray();
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms =
            [
                new Room(Guid.NewGuid(), "Lab 8112", RoomType.ComputerLab, 20, true),
                new Room(Guid.NewGuid(), "Lab 8113", RoomType.ComputerLab, 20, true)
            ],
            Periods = periods,
            Offerings = [offeringA, offeringB],
            BatchLabOfferings =
            [
                new BatchLabOffering(offeringA.Id, a1, 2),
                new BatchLabOffering(offeringA.Id, a2, 2),
                new BatchLabOffering(offeringB.Id, b1, 2),
                new BatchLabOffering(offeringB.Id, b2, 2)
            ]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var labs = result.Entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        Assert.Equal(2, labs.Count);
        Assert.All(labs, lab => Assert.Equal(2, lab.AttendingBatches.Count));
        Assert.Single(labs.Select(lab => lab.StartPeriod.Id).Distinct());
    }

    [Fact]
    public void BatchPairsShareLabSlotsAndPreferDifferentSubjectsWhenPossible()
    {
        var cohort = Guid.NewGuid().ToString();
        var divisionA = new Section(Guid.NewGuid(), "CE5A", 20, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 5);
        var divisionB = new Section(Guid.NewGuid(), "CE5B", 20, CohortKey: cohort, BranchCode: "CE", SemesterNumber: 5);
        var a1 = new LabBatch(Guid.NewGuid(), divisionA.Id, "A1", 10);
        var a2 = new LabBatch(Guid.NewGuid(), divisionA.Id, "A2", 10);
        var b1 = new LabBatch(Guid.NewGuid(), divisionB.Id, "B1", 10);
        var b2 = new LabBatch(Guid.NewGuid(), divisionB.Id, "B2", 10);
        var python = new Subject(Guid.NewGuid(), "BE05000231", "Python for Data Science", 2, true, RoomType.ComputerLab);
        var ada = new Subject(Guid.NewGuid(), "BE05000241", "Algorithms and Data Analysis", 2, true, RoomType.ComputerLab);
        var offerings = new[]
        {
            new CourseOffering(Guid.NewGuid(), python, divisionA, null, LectureHours: 0, LabHours: 0, TutorialHours: 0),
            new CourseOffering(Guid.NewGuid(), python, divisionB, null, LectureHours: 0, LabHours: 0, TutorialHours: 0),
            new CourseOffering(Guid.NewGuid(), ada, divisionA, null, LectureHours: 0, LabHours: 0, TutorialHours: 0),
            new CourseOffering(Guid.NewGuid(), ada, divisionB, null, LectureHours: 0, LabHours: 0, TutorialHours: 0)
        };
        var periods = Enumerable.Range(1, 4)
            .Select(number => new TimePeriod(Guid.NewGuid(), "Monday", number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0)))
            .ToArray();
        var batches = new[] { a1, a2, b1, b2 };
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms =
            [
                new Room(Guid.NewGuid(), "Lab 8112", RoomType.ComputerLab, 20, true),
                new Room(Guid.NewGuid(), "Lab 8113", RoomType.ComputerLab, 20, true)
            ],
            Periods = periods,
            Offerings = offerings,
            BatchLabOfferings = offerings.SelectMany(offering => batches
                .Where(batch => batch.SectionId == offering.Section.Id)
                .Select(batch => new BatchLabOffering(offering.Id, batch, 2)))
                .ToArray()
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var labs = result.Entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        Assert.Equal(4, labs.Count);
        Assert.All(labs, lab => Assert.Equal(2, lab.AttendingBatches.Count));
        Assert.All(labs.GroupBy(lab => lab.StartPeriod.Id), slot => Assert.Equal(2, slot.Select(lab => lab.Subject.Id).Distinct().Count()));
        var slotsByPair = labs.GroupBy(lab => lab.AttendingBatches[0].Name[1..])
            .ToDictionary(group => group.Key, group => group.Select(lab => lab.StartPeriod.Id).Order().ToArray());
        Assert.Equal(slotsByPair["1"], slotsByPair["2"]);
    }

    [Fact]
    public void LockedLabsCanUseTwoSeparateBlocksOnTheSameDay()
    {
        var section = new Section(Guid.NewGuid(), "CE3A", 40, BranchCode: "CE", SemesterNumber: 3);
        var batchA1 = new LabBatch(Guid.NewGuid(), section.Id, "A1", 20);
        var batchA2 = new LabBatch(Guid.NewGuid(), section.Id, "A2", 20);
        var networks = new Subject(Guid.NewGuid(), "CN", "Computer Networks", 2, true, RoomType.ComputerLab);
        var database = new Subject(Guid.NewGuid(), "DBMSL", "Database Systems Lab", 2, true, RoomType.ComputerLab);
        var networksOffering = new CourseOffering(Guid.NewGuid(), networks, section, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var databaseOffering = new CourseOffering(Guid.NewGuid(), database, section, null, LectureHours: 0, LabHours: 0, TutorialHours: 0);
        var periods = Enumerable.Range(1, 4)
            .Select(number => new TimePeriod(Guid.NewGuid(), "Monday", number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0)))
            .ToArray();
        var roomOne = new Room(Guid.NewGuid(), "Lab 1", RoomType.ComputerLab, 20, true);
        var roomTwo = new Room(Guid.NewGuid(), "Lab 2", RoomType.ComputerLab, 20, true);
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [roomOne, roomTwo],
            Periods = periods,
            Offerings = [networksOffering, databaseOffering],
            BatchLabOfferings =
            [
                new BatchLabOffering(networksOffering.Id, batchA1, 2),
                new BatchLabOffering(databaseOffering.Id, batchA2, 2)
            ],
            LockedEntries =
            [
                new TimetableEntry(Guid.NewGuid(), networksOffering, roomOne, periods[0], 2, SessionType.Lab, IsLocked: true, Batch: batchA1),
                new TimetableEntry(Guid.NewGuid(), databaseOffering, roomTwo, periods[2], 2, SessionType.Lab, IsLocked: true, Batch: batchA2)
            ]
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var scheduledLabs = result.Entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        Assert.Equal(2, scheduledLabs.Count);
        Assert.Equal(2, scheduledLabs.Select(x => x.StartPeriod.Id).Distinct().Count());
    }

    [Fact]
    public void SolverPrefersSpreadingLabBlocksAcrossDaysWhenPossible()
    {
        var section = new Section(Guid.NewGuid(), "CE3A", 30, BranchCode: "CE", SemesterNumber: 3);
        var batch = new LabBatch(Guid.NewGuid(), section.Id, "A1", 15);
        var offerings = Enumerable.Range(1, 2)
            .Select(number => new CourseOffering(Guid.NewGuid(),
                new Subject(Guid.NewGuid(), $"LAB{number}", $"Lab {number}", 2, true, RoomType.ComputerLab),
                section, null, LectureHours: 0, LabHours: 0, TutorialHours: 0))
            .ToArray();
        var periods = TwoWeekdays
            .SelectMany(day => Enumerable.Range(1, 2).Select(number =>
                new TimePeriod(Guid.NewGuid(), day, number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0))))
            .ToArray();
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [new Room(Guid.NewGuid(), "Lab 1", RoomType.ComputerLab, 15, true)],
            Periods = periods,
            Offerings = offerings,
            BatchLabOfferings = offerings.Select(offering => new BatchLabOffering(offering.Id, batch, 2)).ToArray()
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.Equal(GenerationStatus.Optimal, result.Status);
        var labs = result.Entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        Assert.Equal(2, labs.Count);
        Assert.Equal(2, labs.Select(x => x.StartPeriod.Day).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void SolverExplainsWhenASectionsWeeklyHoursExceedConfiguredTeachingPeriods()
    {
        var section = new Section(Guid.NewGuid(), "Division A", 30, BranchCode: "16", SemesterNumber: 5);
        var offering = new CourseOffering(Guid.NewGuid(),
            new Subject(Guid.NewGuid(), "DBMS", "Database Systems", 1, false),
            section, null, LectureHours: 3, LabHours: 0, TutorialHours: 0);
        var periods = Enumerable.Range(1, 2)
            .Select(number => new TimePeriod(Guid.NewGuid(), "Monday", number, new TimeOnly(9 + number, 0), new TimeOnly(10 + number, 0)))
            .ToArray();
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [new Room(Guid.NewGuid(), "201", RoomType.Classroom, 40, false)],
            Periods = periods,
            Offerings = [offering]
        };

        var result = TimetableSolver.Solve(problem);

        Assert.Equal(GenerationStatus.Infeasible, result.Status);
        Assert.Contains(result.Diagnostics, message => message.Contains("16 S5 Division A requires 3 weekly class periods, but only 2", StringComparison.Ordinal));
    }

    [Fact]
    public void SoftDailyLabBlockRuleAllowsMultipleLabSessionsWhenRequired()
    {
        var section = new Section(Guid.NewGuid(), "CE3A", 40, BranchCode: "CE", SemesterNumber: 3);
        var batch = new LabBatch(Guid.NewGuid(), section.Id, "A1", 10);
        var offerings = Enumerable.Range(1, 3)
            .Select(number => new CourseOffering(Guid.NewGuid(),
                new Subject(Guid.NewGuid(), $"LAB{number}", $"Lab {number}", 2, true, RoomType.ComputerLab),
                section, null, LectureHours: 0, LabHours: 0, TutorialHours: 0))
            .ToArray();
        var periods = TwoWeekdays
            .SelectMany(day => Enumerable.Range(1, 4).Select(number =>
                new TimePeriod(Guid.NewGuid(), day, number, new TimeOnly(8 + number, 0), new TimeOnly(9 + number, 0))))
            .ToArray();
        var problem = new TimetableProblem
        {
            Faculty = [],
            Rooms = [new Room(Guid.NewGuid(), "Lab 1", RoomType.ComputerLab, 10, true)],
            Periods = periods,
            Offerings = offerings,
            BatchLabOfferings = offerings.Select(offering => new BatchLabOffering(offering.Id, batch, 2)).ToArray()
        };

        var result = TimetableSolver.Solve(problem, new SolverSettings(MaximumSolveSeconds: 10, Workers: 1));

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var labs = result.Entries.Where(x => x.SessionType == SessionType.Lab).ToList();
        Assert.Equal(3, labs.Count);
        Assert.Contains(labs.GroupBy(x => x.StartPeriod.Day), day => day.Select(x => x.StartPeriod.Id).Distinct().Count() > 1);
    }

    [Fact]
    public void LockedSlotRuleAssignsItsSpecifiedFaculty()
    {
        var source = DemoProblemFactory.Create();
        var offering = source.Offerings[0] with { LectureHours = 1, LabHours = 0, TutorialHours = 0 };
        var faculty = source.Faculty.First(x => x.Id != offering.Faculty!.Id);
        var period = source.Periods.First(x => !x.IsBreak);
        var problem = new TimetableProblem
        {
            Faculty = source.Faculty,
            Rooms = source.Rooms,
            Periods = source.Periods,
            Offerings = [offering],
            TimeSlotRules = [new TimeSlotRule(period.Id, offering.Subject.Id, offering.Section.Id, faculty.Id, true)]
        };

        var result = TimetableSolver.Solve(problem);

        Assert.True(result.Status is GenerationStatus.Optimal or GenerationStatus.Feasible, string.Join(Environment.NewLine, result.Diagnostics));
        var scheduled = Assert.Single(result.Entries);
        Assert.Equal(period.Id, scheduled.StartPeriod.Id);
        Assert.Equal(faculty.Id, scheduled.Faculty?.Id);
        Assert.Equal(offering.Faculty?.Id, scheduled.Offering.Faculty?.Id);
    }
}
