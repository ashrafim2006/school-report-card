using System.IO;
using System.Text.Json;

namespace SchoolReportCard;

public sealed class ReportProject
{
    public int Version { get; set; } = 1;
    public string WorkbookName { get; set; } = "";
    public string? TemplateName { get; set; }
    public byte[]? TemplatePdf { get; set; }
    public List<GradeRow> Grades { get; set; } = [];
    public List<string> ImportNotes { get; set; } = [];

    public static ReportProject Open(string path)
    {
        using var input = File.OpenRead(path);
        var project = JsonSerializer.Deserialize<ReportProject>(input);
        return project is { Version: 1, Grades: not null, ImportNotes: not null }
            ? project
            : throw new InvalidDataException("ساختار پرونده یا نسخهٔ آن پشتیبانی نمی‌شود.");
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

public sealed class GradeRow
{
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
}
