using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using TimetableGenerator.Data;

namespace TimetableGenerator.App;

public sealed class SubjectMasterViewModel : INotifyPropertyChanged
{
    private readonly string _databasePath;
    private string _code = string.Empty;
    private string _name = string.Empty;
    private string _shortForm = string.Empty;
    private string _officialSemesterNumber = string.Empty;
    private string _lectureHoursPerWeek = "0";
    private string _tutorialHoursPerWeek = "0";
    private string _labHoursPerWeek = "0";
    private string _message = string.Empty;
    private SubjectEntity? _selectedSubject;
    private bool _updatingShortForm;
    private bool _shortFormManuallyEdited;

    public ObservableCollection<SubjectEntity> Subjects { get; } = [];
    public ObservableCollection<SubjectEntity> SelectedSubjects { get; } = [];
    public ICommand SaveCommand { get; }
    public ICommand DeactivateSelectedCommand { get; }
    public ICommand ActivateSelectedCommand { get; }
    public ICommand DeleteCommand { get; }

    public string Code { get => _code; set => Set(ref _code, value); }
    public string Name
    {
        get => _name;
        set
        {
            Set(ref _name, value);
            if (!_shortFormManuallyEdited && !_updatingShortForm)
                SetSuggestedShortForm(value);
        }
    }
    public string ShortForm
    {
        get => _shortForm;
        set
        {
            Set(ref _shortForm, value);
            if (!_updatingShortForm)
                _shortFormManuallyEdited = true;
        }
    }
    public string OfficialSemesterNumber { get => _officialSemesterNumber; set => Set(ref _officialSemesterNumber, value); }
    public string LectureHoursPerWeek { get => _lectureHoursPerWeek; set => Set(ref _lectureHoursPerWeek, value); }
    public string TutorialHoursPerWeek { get => _tutorialHoursPerWeek; set => Set(ref _tutorialHoursPerWeek, value); }
    public string LabHoursPerWeek { get => _labHoursPerWeek; set => Set(ref _labHoursPerWeek, value); }
    public string Message { get => _message; set => Set(ref _message, value); }
    public SubjectEntity? SelectedSubject
    {
        get => _selectedSubject;
        set
        {
            Set(ref _selectedSubject, value);
            if (value != null)
            {
                _updatingShortForm = true;
                Code = value.Code;
                Name = value.Name;
                ShortForm = string.IsNullOrWhiteSpace(value.ShortForm) ? GenerateShortForm(value.Name) : value.ShortForm;
                _updatingShortForm = false;
                _shortFormManuallyEdited = !string.IsNullOrWhiteSpace(value.ShortForm);
                OfficialSemesterNumber = value.OfficialSemesterNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
                LectureHoursPerWeek = value.LectureHoursPerWeek.ToString(CultureInfo.InvariantCulture);
                TutorialHoursPerWeek = value.TutorialHoursPerWeek.ToString(CultureInfo.InvariantCulture);
                LabHoursPerWeek = value.LabHoursPerWeek.ToString(CultureInfo.InvariantCulture);
                Message = "Editing selected subject.";
            }
        }
    }

    public SubjectMasterViewModel(string? databasePath = null)
    {
        _databasePath = databasePath ?? ProjectDatabase.DefaultDatabasePath;
        SaveCommand = new DelegateCommand(Save);
        DeactivateSelectedCommand = new DelegateCommand(() => SetSelectedSubjectsActive(false));
        ActivateSelectedCommand = new DelegateCommand(() => SetSelectedSubjectsActive(true));
        DeleteCommand = new DelegateCommand(Delete);
        ProjectDatabase.InitializeAsync(_databasePath).GetAwaiter().GetResult();
        Refresh();
    }

    private void Refresh()
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var subjects = db.Subjects.OrderBy(x => x.Code).ToList();
        var updatedShortForms = false;
        foreach (var subject in subjects.Where(x => string.IsNullOrWhiteSpace(x.ShortForm)))
        {
            subject.ShortForm = GenerateShortForm(subject.Name);
            updatedShortForms = true;
        }
        if (updatedShortForms) db.SaveChanges();
        Subjects.Clear();
        foreach (var subject in subjects) Subjects.Add(subject);
    }

    private void Save()
    {
        if (string.IsNullOrWhiteSpace(Code) || string.IsNullOrWhiteSpace(Name))
        {
            Message = "Subject code and name are required.";
            return;
        }

        int? semester = null;
        if ((!string.IsNullOrWhiteSpace(OfficialSemesterNumber)
                && (!int.TryParse(OfficialSemesterNumber, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSemester) || parsedSemester is < 1 or > 12))
            || !int.TryParse(LectureHoursPerWeek, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lectureHours) || lectureHours < 0
            || !int.TryParse(TutorialHoursPerWeek, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tutorialHours) || tutorialHours < 0
            || !int.TryParse(LabHoursPerWeek, NumberStyles.Integer, CultureInfo.InvariantCulture, out var labHours) || labHours < 0)
        {
            Message = "Enter a semester from 1 to 12 and non-negative whole-number weekly L/T/P hours.";
            return;
        }
        if (int.TryParse(OfficialSemesterNumber, NumberStyles.Integer, CultureInfo.InvariantCulture, out var semesterValue)) semester = semesterValue;
        var shortForm = string.IsNullOrWhiteSpace(ShortForm) ? GenerateShortForm(Name) : ShortForm.Trim();

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var duplicate = db.Subjects.Any(x => x.Code == Code.Trim() && (SelectedSubject == null || x.Id != SelectedSubject.Id));
        if (duplicate) { Message = $"Subject code '{Code.Trim()}' already exists."; return; }

        if (SelectedSubject == null)
        {
            db.Subjects.Add(new SubjectEntity
            {
                Code = Code.Trim(), Name = Name.Trim(), ShortForm = shortForm, IsActive = true,
                OfficialSemesterNumber = semester,
                LectureHoursPerWeek = lectureHours,
                TutorialHoursPerWeek = tutorialHours,
                LabHoursPerWeek = labHours
            });
            Message = $"Added '{Name.Trim()}'.";
        }
        else
        {
            var subject = db.Subjects.First(x => x.Id == SelectedSubject.Id);
            subject.Code = Code.Trim();
            subject.Name = Name.Trim();
            subject.ShortForm = shortForm;
            subject.OfficialSemesterNumber = semester;
            subject.LectureHoursPerWeek = lectureHours;
            subject.TutorialHoursPerWeek = tutorialHours;
            subject.LabHoursPerWeek = labHours;
            Message = $"Updated '{Name.Trim()}'.";
        }
        db.SaveChanges();
        ClearForm();
        Refresh();
    }

    public void ImportSubjects(Stream input)
    {
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var count = MasterDataWorkbook.ImportSubjects(db, input);
        ClearForm();
        Refresh();
        Message = $"Imported {count} subject(s). Select a subject to edit its details.";
    }

    private void ClearForm()
    {
        SelectedSubject = null;
        _updatingShortForm = true;
        _shortFormManuallyEdited = false;
        Code = Name = ShortForm = OfficialSemesterNumber = string.Empty;
        _updatingShortForm = false;
        LectureHoursPerWeek = TutorialHoursPerWeek = LabHoursPerWeek = "0";
        SelectedSubjects.Clear();
    }

    public void SetSelectedSubjects(IEnumerable<SubjectEntity> subjects)
    {
        SelectedSubjects.Clear();
        foreach (var subject in subjects.DistinctBy(x => x.Id)) SelectedSubjects.Add(subject);
    }

    public IReadOnlyList<SubjectEntity> GetSubjectsUsedInCurriculum(IEnumerable<SubjectEntity> subjects)
    {
        var activeSubjects = subjects.Where(x => x.IsActive).DistinctBy(x => x.Id).ToArray();
        if (activeSubjects.Length == 0) return [];

        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var assignedIds = db.ProgramSemesterSubjects.AsNoTracking()
            .Select(x => x.SubjectId)
            .ToHashSet();
        return activeSubjects.Where(x => assignedIds.Contains(x.Id)).ToArray();
    }

    private void SetSuggestedShortForm(string name)
    {
        _updatingShortForm = true;
        ShortForm = GenerateShortForm(name);
        _updatingShortForm = false;
    }

    internal static string GenerateShortForm(string name)
    {
        var ignoredWords = new HashSet<string>(["AND", "FOR", "OF", "THE", "TO"], StringComparer.OrdinalIgnoreCase);
        var tokens = new List<string>();
        var token = new System.Text.StringBuilder();
        foreach (var character in name)
        {
            if (char.IsLetterOrDigit(character))
            {
                token.Append(character);
                continue;
            }

            if (token.Length > 0)
            {
                tokens.Add(token.ToString());
                token.Clear();
            }
        }
        if (token.Length > 0) tokens.Add(token.ToString());

        return string.Concat(tokens
            .Where(word => !ignoredWords.Contains(word))
            .Select(word => char.ToUpperInvariant(word[0])));
    }

    public void SetSubjectActive(SubjectEntity subjectRow, bool isActive)
    {
        try
        {
            using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
            var subject = db.Subjects.FirstOrDefault(x => x.Id == subjectRow.Id);
            if (subject == null)
            {
                Message = "This subject is no longer available.";
                return;
            }
            subject.IsActive = isActive;
            db.SaveChanges();

            subjectRow.IsActive = isActive;
            Message = $"{(isActive ? "Activated" : "Deactivated")} {subject.Code}.";
        }
        catch (Exception exception)
        {
            Message = $"Could not update subject status: {exception.GetBaseException().Message}";
        }
    }

    private void SetSelectedSubjectsActive(bool isActive)
    {
        var ids = SelectedSubjects.Select(x => x.Id).Distinct().ToArray();
        if (ids.Length == 0) { Message = "Select one or more subjects first."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var subjects = db.Subjects.Where(x => ids.Contains(x.Id)).ToList();
        foreach (var subject in subjects) subject.IsActive = isActive;
        db.SaveChanges();
        Message = subjects.Count == 1
            ? $"{(isActive ? "Activated" : "Deactivated")} {subjects[0].Code}."
            : $"{(isActive ? "Activated" : "Deactivated")} {subjects.Count} subject(s).";
        SelectedSubject = null;
        SelectedSubjects.Clear();
        Refresh();
    }

    private void Delete()
    {
        if (SelectedSubjects.Count > 1) { Message = "Select exactly one subject to delete."; return; }
        if (SelectedSubject == null) { Message = "Select a subject to delete."; return; }
        using var db = new AppDbContext(ProjectDatabase.CreateOptions(_databasePath));
        var subject = db.Subjects.FirstOrDefault(x => x.Id == SelectedSubject.Id);
        if (subject == null) return;
        if (db.CourseOfferings.Any(x => x.SubjectId == subject.Id))
        {
            Message = "Cannot delete a subject that is used by course offerings.";
            return;
        }
        db.Subjects.Remove(subject);
        db.SaveChanges();
        Message = "Deleted.";
        SelectedSubject = null;
        SelectedSubjects.Clear();
        Refresh();
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    private sealed class DelegateCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter)
        {
            return true;
        }


        public void Execute(object? parameter)
        {
            execute();
        }

    }
}
