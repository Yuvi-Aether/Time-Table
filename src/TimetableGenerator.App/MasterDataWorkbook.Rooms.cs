using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Core;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public static partial class MasterDataWorkbook
{
    private static readonly string[] SpaceHeaders = ["Room/Space No.", "Type", "Preferred department code", "Allow combined lab", "Cabin capacity", "Active"];
    private static readonly string[] LectureMappingHeaders = ["Department code", "Academic year", "Branch code", "Semester", "Division", "Preferred classroom"];
    private static readonly string[] LabZoneHeaders = ["Department code", "Zone prefix"];

    public static byte[] CreateRoomsAndMappingsWorkbook(AppDbContext db)
    {
        using var workbook = new XLWorkbook();
        var spaces = db.Rooms.AsNoTracking().Include(x => x.PreferredDepartment).OrderBy(x => x.Name).ThenBy(x => x.SpaceType).ToList();
        var sheet = AddSheet(workbook, "Spaces", SpaceHeaders);
        var row = 2;
        foreach (var space in spaces)
            WriteRoomWorkbookRow(sheet, row++, [space.Name, space.SpaceType.ToString(), space.PreferredDepartment?.Code ?? "",
                space.AllowCombinedLab.ToString(), space.SpaceType == PhysicalSpaceType.Cabin ? space.CabinCapacity.ToString(CultureInfo.InvariantCulture) : "", space.IsActive.ToString()]);
        var mappings = db.SectionLectureRoomPreferences.AsNoTracking().Include(x => x.Department).Include(x => x.Room)
            .Include(x => x.Section).Include(x => x.Semester).ThenInclude(x => x.AcademicYear)
            .Include(x => x.Semester).ThenInclude(x => x.Branch).OrderBy(x => x.Department.Code).ThenBy(x => x.Semester.Number).ThenBy(x => x.Section.Name).ToList();
        sheet = AddSheet(workbook, "Classroom mappings", LectureMappingHeaders);
        row = 2;
        foreach (var mapping in mappings)
            WriteRoomWorkbookRow(sheet, row++, [mapping.Department.Code, mapping.Semester.AcademicYear.Name, mapping.Semester.Branch.Code,
                mapping.Semester.Number.ToString(CultureInfo.InvariantCulture), mapping.Section.Name, mapping.Room.Name]);
        sheet = AddSheet(workbook, "Lab zones", LabZoneHeaders);
        row = 2;
        foreach (var zone in db.DepartmentLabZonePreferences.AsNoTracking().Include(x => x.Department).OrderBy(x => x.Department.Code))
            WriteRoomWorkbookRow(sheet, row++, [zone.Department.Code, zone.ZonePrefix]);
        sheet = AddSheet(workbook, "Departments", ["Department code", "Department name"]);
        row = 2;
        foreach (var department in db.Departments.AsNoTracking().OrderBy(x => x.Code))
            WriteRoomWorkbookRow(sheet, row++, [department.Code, department.Name]);
        sheet = AddSheet(workbook, "Divisions", ["Department code", "Academic year", "Branch code", "Semester", "Division"]);
        row = 2;
        foreach (var division in db.Sections.AsNoTracking().Include(x => x.Semester).ThenInclude(x => x.AcademicYear)
            .Include(x => x.Semester).ThenInclude(x => x.Branch).ThenInclude(x => x.Department).OrderBy(x => x.Semester.Number).ThenBy(x => x.Name))
            WriteRoomWorkbookRow(sheet, row++, [division.Semester.Branch.Department?.Code ?? "", division.Semester.AcademicYear.Name,
                division.Semester.Branch.Code, division.Semester.Number.ToString(CultureInfo.InvariantCulture), division.Name]);
        sheet = AddSheet(workbook, "Instructions", ["Rooms, labs and mapping upload"]);
        string[] instructions = [
            "Edit Spaces, Classroom mappings and Lab zones, then upload this workbook through Rooms & Labs. Keep all three sheets and their headers.",
            "Spaces: Type is Classroom, Lab or Cabin. Matching space number + type updates; new combinations add spaces. Omitted rows are kept.",
            "Preferred department uses an existing code from Departments; blank clears the preference. Cabins cannot have a preferred department.",
            "Allow combined lab and Active accept True or False. Blank preserves existing settings; new spaces default to False and True respectively.",
            "Cabin capacity applies only to Cabin, must be positive and cannot be below the number of assigned faculty. Blank preserves existing capacity or uses 1 for a new cabin.",
            "Copy the department, academic year, branch, semester number and full division name from Divisions when adding classroom mappings.",
            "A classroom mapping must reference a Classroom. It can reference a classroom added in the same upload. Lab zones use existing department codes and a room-number prefix, such as 81.",
            "Departments and Divisions are reference sheets; this upload does not create academic structure. Empty editable sheets leave those records unchanged.",
            "All editable rows must be valid before anything is saved. Uploading does not change existing timetable entries."
        ];
        for (var index = 0; index < instructions.Length; index++) sheet.Cell(index + 2, 1).Value = instructions[index];
        foreach (var dataSheet in workbook.Worksheets) dataSheet.Columns().AdjustToContents();
        sheet.Column(1).Width = 100;
        sheet.Column(1).Style.Alignment.WrapText = true;
        return Save(workbook);
    }

    public static (int Spaces, int ClassroomMappings, int LabZones) ImportRoomsAndMappings(AppDbContext db, Stream input)
    {
        using var workbook = new XLWorkbook(input);
        foreach (var sheet in workbook.Worksheets.Where(x => x.Name is "Spaces" or "Classroom mappings" or "Lab zones"))
            if (sheet.CellsUsed(XLCellsUsedOptions.Contents).Any(x => x.HasFormula))
                throw new InvalidDataException($"'{sheet.Name}': use values, not formulas.");
        var spaceRows = ReadRows(workbook, "Spaces", SpaceHeaders);
        var mappingRows = ReadRows(workbook, "Classroom mappings", LectureMappingHeaders);
        var zoneRows = ReadRows(workbook, "Lab zones", LabZoneHeaders);
        if (spaceRows.Count + mappingRows.Count + zoneRows.Count == 0) throw new InvalidDataException("The workbook contains no rows to import.");

        using var transaction = db.Database.BeginTransaction();
        var departments = db.Departments.AsNoTracking().ToList();
        var spaces = db.Rooms.ToList();
        var bySpace = spaces.ToDictionary(x => (Number: x.Name.Trim().ToUpperInvariant(), x.SpaceType));
        var assignedCabins = db.Faculty.AsNoTracking().Where(x => x.CabinRoomId != null).GroupBy(x => x.CabinRoomId!.Value).ToDictionary(x => x.Key, x => x.Count());
        var seenSpaces = new HashSet<(string, PhysicalSpaceType)>();
        foreach (var (number, cells) in spaceRows)
        {
            var name = Required(cells[0], number, "Spaces: Room/Space No.");
            if (!Enum.TryParse<PhysicalSpaceType>(cells[1], true, out var type) || !Enum.GetNames<PhysicalSpaceType>().Any(x => SameRoomValue(x, cells[1])))
                throw new InvalidDataException($"Spaces row {number}: Type must be Classroom, Lab or Cabin.");
            var key = (name.ToUpperInvariant(), type);
            if (!seenSpaces.Add(key)) throw new InvalidDataException($"Spaces row {number}: duplicate {type} '{name}'.");
            bySpace.TryGetValue(key, out var space);
            var combined = RoomWorkbookBoolean(cells[3], number, "Allow combined lab", space?.AllowCombinedLab ?? false);
            var active = RoomWorkbookBoolean(cells[5], number, "Active", space?.IsActive ?? true);
            var capacity = space?.CabinCapacity ?? 1;
            if (type == PhysicalSpaceType.Cabin)
            {
                capacity = WholeNumber(cells[4], number, "Cabin capacity", capacity);
                if (capacity < 1 || capacity < assignedCabins.GetValueOrDefault(space?.Id ?? Guid.Empty))
                    throw new InvalidDataException($"Spaces row {number}: cabin capacity must be positive and cover all assigned faculty.");
                if (cells[2].Length > 0) throw new InvalidDataException($"Spaces row {number}: cabins cannot have a preferred department.");
            }
            else if (cells[4].Length > 0) throw new InvalidDataException($"Spaces row {number}: cabin capacity is only valid for Cabin.");
            if (combined && type != PhysicalSpaceType.Lab) throw new InvalidDataException($"Spaces row {number}: only Lab can allow combined labs.");
            var department = cells[2].Length == 0 ? null : RoomWorkbookDepartment(departments, cells[2], "Spaces", number);
            if (space == null)
            {
                var building = db.Buildings.OrderBy(x => x.Name).FirstOrDefault() ?? db.Buildings.Local.FirstOrDefault();
                if (building == null)
                {
                    building = new BuildingEntity { Code = "UNASSIGNED", Name = "Unassigned" };
                    db.Buildings.Add(building);
                }
                space = new RoomEntity { Name = name, Building = building, SpaceType = type,
                    IsLab = type == PhysicalSpaceType.Lab, Type = type == PhysicalSpaceType.Lab ? RoomType.ComputerLab : RoomType.Classroom };
                db.Rooms.Add(space);
                bySpace.Add(key, space);
            }
            space.PreferredDepartmentId = department?.Id;
            space.AllowCombinedLab = combined;
            space.CabinCapacity = capacity;
            space.IsActive = active;
        }

        var sections = db.Sections.AsNoTracking().Include(x => x.Semester).ThenInclude(x => x.AcademicYear)
            .Include(x => x.Semester).ThenInclude(x => x.Branch).ToList();
        var mappings = db.SectionLectureRoomPreferences.ToDictionary(x => (x.DepartmentId, x.SemesterId, x.SectionId));
        var seenMappings = new HashSet<(Guid, Guid, Guid)>();
        foreach (var (number, cells) in mappingRows)
        {
            var department = RoomWorkbookDepartment(departments, cells[0], "Classroom mappings", number);
            var semester = WholeNumber(cells[3], number, "Semester");
            var matches = sections.Where(x => x.Semester.Branch.DepartmentId == department.Id && SameRoomValue(x.Semester.AcademicYear.Name, cells[1])
                && SameRoomValue(x.Semester.Branch.Code, cells[2]) && x.Semester.Number == semester && SameRoomValue(x.Name, cells[4])).ToList();
            if (matches.Count != 1) throw new InvalidDataException($"Classroom mappings row {number}: copy one valid department/year/branch/semester/division combination from Divisions.");
            var section = matches[0];
            if (!bySpace.TryGetValue((cells[5].ToUpperInvariant(), PhysicalSpaceType.Classroom), out var classroom))
                throw new InvalidDataException($"Classroom mappings row {number}: preferred classroom must be an existing Classroom or one added in Spaces.");
            var key = (department.Id, section.SemesterId, section.Id);
            if (!seenMappings.Add(key)) throw new InvalidDataException($"Classroom mappings row {number}: duplicate mapping for this division.");
            if (!mappings.TryGetValue(key, out var mapping))
            {
                mapping = new SectionLectureRoomPreferenceEntity { DepartmentId = department.Id, SemesterId = section.SemesterId, SectionId = section.Id };
                db.SectionLectureRoomPreferences.Add(mapping);
            }
            mapping.RoomId = classroom.Id;
        }

        var zones = db.DepartmentLabZonePreferences.ToDictionary(x => x.DepartmentId);
        var seenZones = new HashSet<Guid>();
        foreach (var (number, cells) in zoneRows)
        {
            var department = RoomWorkbookDepartment(departments, cells[0], "Lab zones", number);
            var prefix = Required(cells[1], number, "Zone prefix");
            if (!seenZones.Add(department.Id)) throw new InvalidDataException($"Lab zones row {number}: duplicate department '{cells[0]}'.");
            if (!zones.TryGetValue(department.Id, out var zone))
            {
                zone = new DepartmentLabZonePreferenceEntity { DepartmentId = department.Id, ZonePrefix = prefix };
                db.DepartmentLabZonePreferences.Add(zone);
            }
            zone.ZonePrefix = prefix;
        }
        db.SaveChanges();
        transaction.Commit();
        return (spaceRows.Count, mappingRows.Count, zoneRows.Count);
    }

    private static bool SameRoomValue(string left, string right) => string.Equals(left.Trim(), right, StringComparison.OrdinalIgnoreCase);

    private static DepartmentEntity RoomWorkbookDepartment(List<DepartmentEntity> departments, string code, string sheet, int number) =>
        departments.SingleOrDefault(x => SameRoomValue(x.Code, code))
        ?? throw new InvalidDataException($"{sheet} row {number}: use an existing department code from Departments.");

    private static bool RoomWorkbookBoolean(string value, int number, string label, bool defaultValue) => value.Length == 0 ? defaultValue
        : bool.TryParse(value, out var parsed) ? parsed : throw new InvalidDataException($"Spaces row {number}: {label} must be True or False.");

    private static void WriteRoomWorkbookRow(IXLWorksheet sheet, int number, string[] values)
    {
        for (var column = 0; column < values.Length; column++) sheet.Cell(number, column + 1).Value = values[column];
    }
}
