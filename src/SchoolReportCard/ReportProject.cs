using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SchoolReportCard;

public sealed class ReportProject
{
    public int Version { get; set; } = 1;
    public string WorkbookName { get; set; } = "";
    public string TemplateId { get; set; } = "template-1";
    public int FontPoints { get; set; } = 12;
    public DecimalDisplay DecimalDisplay { get; set; } = DecimalDisplay.Point;
    internal ReportProject CopySettings() => (ReportProject)MemberwiseClone();
    public List<string>? LessonFields { get; set; }
    // Older projects saved a separate selection for every lesson.
    [JsonPropertyName("SubjectFields")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, List<string>>? LegacySubjectFields { get; set; }
    public List<string>? DetailFields { get; set; }
    public string ReportFontFamily { get; set; } = "B Nazanin";
    public bool BoldFinalGrades { get; set; } = true;
    public bool BoldStudentResults { get; set; } = true;
    public Dictionary<string, FieldOffset> FieldOffsets { get; set; } = new();
    public List<GradeRow> Grades { get; set; } = [];
    public List<string> ImportNotes { get; set; } = [];

    public static ReportProject Open(string path)
    {
        using var input = File.OpenRead(path);
        var project = JsonSerializer.Deserialize<ReportProject>(input);
        if (project is not { Version: 1, Grades: not null, ImportNotes: not null })
            throw new InvalidDataException("ساختار پرونده یا نسخهٔ آن پشتیبانی نمی‌شود.");
        project.Grades.RemoveAll(row => row.IsConductGrade && row.ConductScore.Length == 0);
        project.FieldOffsets ??= new();
        if (project.LessonFields is null && project.LegacySubjectFields is { Count: > 0 } previous
            && project.Grades.All(row => previous.ContainsKey(row.Subject)))
        {
            var oldSelection = previous.Values.SelectMany(fields => fields).ToHashSet();
            project.LessonFields = ReportTables.Metrics.Where(oldSelection.Contains).ToList();
        }
        project.LegacySubjectFields = null;
        return project;
    }

    public void Save(string path)
    {
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var output = File.Create(temporaryPath))
                JsonSerializer.Serialize(output, this);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }
}

public enum DecimalDisplay { Point, Slash }

public sealed record FieldOffset(double X, double Y);

public sealed class GradeRow
{
    public Dictionary<string, string> Metrics { get; set; } = new();
    public Dictionary<string, string> Details { get; set; } = new();
    public string Sheet { get; set; } = "";
    public int SourceRow { get; set; }
    public string Student { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Coefficient { get; set; } = "";
    public string Continuous { get; set; } = "";
    public string Exam { get; set; } = "";
    public string Final { get; set; } = "";
    public string GradeAverage { get; set; } = "";
    public string Level { get; set; } = "";
    public bool IsConduct { get; set; }
    public string OverallAverage { get; set; } = "";
    public string OverallLevel { get; set; } = "";
    public string CohortAverage { get; set; } = "";

    internal bool IsConductGrade => IsConduct || Subject.Trim() == "انضباط";

    internal string ConductScore => !string.IsNullOrWhiteSpace(Final) ? Final
        : !string.IsNullOrWhiteSpace(Exam) ? Exam
        : Continuous.Trim();
}
