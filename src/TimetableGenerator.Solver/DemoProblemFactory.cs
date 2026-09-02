using TimetableGenerator.Core;

namespace TimetableGenerator.Solver;

public static class DemoProblemFactory
{
    public static TimetableProblem Create()
    {
        var ada = new Faculty(Guid.NewGuid(), "F-101", "Dr. Ada Shah", 3, 5, 8);
        var ben = new Faculty(Guid.NewGuid(), "F-102", "Prof. Ben Rao", 2, 4, 8);
        var cyra = new Faculty(Guid.NewGuid(), "F-103", "Dr. Cyra Nair", 2, 4, 8);
        var csa = new Section(Guid.NewGuid(), "CSE-A", 35);
        var csb = new Section(Guid.NewGuid(), "CSE-B", 30);
        var classroom1 = new Room(Guid.NewGuid(), "A-101", RoomType.Classroom, 45, false);
        var classroom2 = new Room(Guid.NewGuid(), "A-102", RoomType.Classroom, 40, false);
        var computerLab = new Room(Guid.NewGuid(), "Lab-C1", RoomType.ComputerLab, 40, true);
        var electronicsLab = new Room(Guid.NewGuid(), "Lab-E1", RoomType.ElectronicsLab, 40, true);
        var structures = new Subject(Guid.NewGuid(), "CS301", "Data Structures", 2, true, RoomType.ComputerLab);
        var circuits = new Subject(Guid.NewGuid(), "EC201", "Digital Circuits", 2, true, RoomType.ElectronicsLab);
        var maths = new Subject(Guid.NewGuid(), "MA210", "Discrete Mathematics", 1, false);
        var periods = Days().SelectMany(day => Enumerable.Range(1, 6).Select(period => new TimePeriod(Guid.NewGuid(), day, period, new TimeOnly(8 + period, 0), new TimeOnly(9 + period, 0)))).ToList();
        var offerings = new[]
        {
            new CourseOffering(Guid.NewGuid(), structures, csa, ada, 3, 2, 0),
            new CourseOffering(Guid.NewGuid(), maths, csa, ben, 3, 0, 0),
            new CourseOffering(Guid.NewGuid(), circuits, csb, cyra, 3, 2, 0),
            new CourseOffering(Guid.NewGuid(), maths, csb, ben, 2, 0, 0)
        };
        var availability = new[]
        {
            new Availability(ada.Id, periods.Single(x => x.Day == "Monday" && x.PeriodNumber == 1).Id, AvailabilityType.Unavailable),
            new Availability(ben.Id, periods.Single(x => x.Day == "Friday" && x.PeriodNumber == 6).Id, AvailabilityType.Avoid),
            new Availability(cyra.Id, periods.Single(x => x.Day == "Tuesday" && x.PeriodNumber == 2).Id, AvailabilityType.Preferred)
        };
        return new TimetableProblem { Faculty = [ada, ben, cyra], Rooms = [classroom1, classroom2, computerLab, electronicsLab], Periods = periods, Offerings = offerings, FacultyAvailability = availability };
    }

    private static string[] Days() => ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday"];
}
