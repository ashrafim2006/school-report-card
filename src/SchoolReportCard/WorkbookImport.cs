using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using ClosedXML.Excel;

namespace SchoolReportCard;

internal static partial class WorkbookImport
{
    private static readonly string[] SubjectLists = ["لیست دروس", "فهرست دروس", "نام درس"];
    private static readonly string[] Coefficients = ["ضریب دروس", "ضزیب دروس", "ضریب درس", "ضریب"];

    public static ReportProject Read(string path) => ReadSheet(path, null);

    internal static ReportProject ReadSheet(string path, string? selected)
    {
        using var workbook = new XLWorkbook(path);
        var project = new ReportProject { WorkbookName = Path.GetFileName(path) };

        foreach (var sheet in workbook.Worksheets)
        {
            if (selected is not null && sheet.Name != selected) continue;
            var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 0;
            var lastColumn = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
            for (var row = 1; row <= Math.Min(lastRow, 20); row++)
            {
                var headers = Enumerable.Range(1, lastColumn)
                    .Select(column => (Column: column, Text: Header(sheet.Cell(row, column))))
                    .ToLookup(header => header.Text, header => header.Column);
                var first = Find(headers, "نام");
                var family = Find(headers, "نام خانوادگی");
                var full = Find(headers, "نام و نام خانوادگی", "نام کامل", "نام دانش آموز");
                var subjects = Find(headers, SubjectLists);
                if ((full == 0 && (first == 0 || family == 0)) || subjects == 0)
                    continue;

                ImportSheet(project, sheet, row, lastRow, headers, first, family, full, subjects);
                break;
            }

            if (!project.Grades.Any(grade => grade.Sheet == sheet.Name))
                project.ImportNotes.Add($"در برگهٔ «{sheet.Name}» اطلاعات دانش‌آموز و درس شناسایی نشد.");
        }

        if (project.Grades.Count == 0)
            throw new InvalidDataException(string.Join(Environment.NewLine, project.ImportNotes));

        return project;
    }

    private static void ImportSheet(ReportProject project, IXLWorksheet sheet, int headerRow, int lastRow,
        ILookup<string, int> headers, int first, int family, int full, int subjectColumn)
    {
        var classColumn = Find(headers, "کلاس", "نام کلاس");
        var coefficientColumn = Find(headers, Coefficients);
        var conduct = Find(headers, "نمره انضباط");
        var conductCoefficient = Find(headers, "ضریب انضباط");
        var overallAverage = Find(headers, "معدل دانش آموز");
        var overallLevel = Find(headers, "سطح دانش آموز");
        var cohortAverage = Find(headers, "میانگین پایه");
        // Both sample workbooks have thirteen blocks of ten columns and a separate conduct block.
        var firstLessonColumn = (subjectColumn, conduct) switch
        {
            (168, 137) when sheet.Cell(headerRow, 6).HasFormula => 6,
            (157, 138) when sheet.Cell(headerRow, 8).HasFormula => 8,
            _ => 0
        };
        const int lessonColumns = 13 * 10;
        var subjects = new List<SubjectMapping>();

        var emptyFinals = 0;
        for (var row = headerRow + 1; row <= lastRow; row++)
        {
            var subject = ReadCell(sheet, row, subjectColumn);
            if (subject.Length == 0)
                continue;

            var mapping = new SubjectMapping(subject, ReadCell(sheet, row, coefficientColumn),
                Find(headers, $"مستمر {subject}", $"نمره مستمر {subject}"),
                Find(headers, $"برگه {subject}", $"پایانی {subject}", $"نمره پایانی {subject}"),
                Find(headers, $"نهایی {subject}", $"نمره کلی {subject}"),
                Find(headers, $"میانگین نهایی {subject}", $"میانگین پایه {subject}"),
                Find(headers, $"سطح {subject}"), Normalize(subject) == "انضباط");

            var slot = row - headerRow - 1;
            if (firstLessonColumn != 0 && slot is >= 0 and < 13)
            {
                var start = firstLessonColumn + slot * 10;
                mapping = mapping with { Continuous = start, Exam = start + 1, Final = start + 2,
                    Level = start + 5, GradeAverage = start + 9 };
            }

            if (mapping.Continuous == 0 && mapping.Exam == 0 && mapping.Final == 0)
                project.ImportNotes.Add($"«{sheet.Name}» — ستون نمرهٔ «{subject}» پیدا نشد یا تکراری است.");
            if (mapping.Coefficient.Length == 0)
                project.ImportNotes.Add($"«{sheet.Name}» — ضریب «{subject}» پیدا نشد.");
            subjects.Add(mapping);
        }
        if (conduct != 0)
            subjects.Insert(0, new SubjectMapping("انضباط", "", 0, 0, conduct,
                Find(headers, "میانگین انضباط", "میانگین انصباط"), 0, true, true));

        var metricColumns = new Dictionary<SubjectMapping, Dictionary<string, int>>();
        var used = new HashSet<int> { first, family, full, classColumn, subjectColumn, coefficientColumn };
        foreach (var subject in subjects)
        {
            var columns = new Dictionary<string, int>();
            foreach (var name in ReportTables.Metrics)
            {
                var column = Find(headers, $"{name} {subject.Name}");
                if (firstLessonColumn != 0 && !subject.UsesConductColumn && subject.Continuous >= firstLessonColumn &&
                    subject.Continuous < firstLessonColumn + lessonColumns && (subject.Continuous - firstLessonColumn) % 10 == 0)
                    column = subject.Continuous + Array.IndexOf(ReportTables.Metrics, name);
                if (column > 0) columns[name] = column;
            }
            foreach (var h in headers.Where(h => h.Key.EndsWith(" " + subject.Name) && h.Count() == 1))
            {
                var key = h.Key[..^(subject.Name.Length + 1)].Trim();
                if (key.Length > 0) columns.TryAdd(key, h.First());
            }
            metricColumns[subject] = columns;
            used.UnionWith(columns.Values);
            used.UnionWith(new[] { subject.Final, subject.Exam, subject.Continuous, subject.Level, subject.GradeAverage });
        }
        var details = headers.Where(h => h.Key.Length > 0).SelectMany(h => h
            .Where(c => !used.Contains(c) && !(firstLessonColumn != 0 && c >= firstLessonColumn && c < firstLessonColumn + lessonColumns))
            .Select(c => (Name: h.Count() == 1 ? h.Key : $"{h.Key} ({c})", Column: c))).ToArray();

        for (var row = headerRow + 1; row <= lastRow; row++)
        {
            var student = ReadCell(sheet, row, full);
            if (student.Length == 0)
                student = $"{ReadCell(sheet, row, first)} {ReadCell(sheet, row, family)}".Trim();
            if (student.Length == 0)
                continue;

            GradeRow? conductGrade = null;
            var firstIndex = project.Grades.Count;
            foreach (var subject in subjects)
            {
                var grade = new GradeRow
                {
                    Sheet = sheet.Name, SourceRow = row, Student = student,
                    ClassName = ReadCell(sheet, row, classColumn), Subject = subject.Name,
                    Coefficient = subject.UsesConductColumn ? ReadCell(sheet, row, conductCoefficient) : subject.Coefficient,
                    Continuous = ReadCell(sheet, row, subject.Continuous),
                    Exam = ReadCell(sheet, row, subject.Exam), Final = ReadCell(sheet, row, subject.Final),
                    GradeAverage = ReadCell(sheet, row, subject.GradeAverage), Level = ReadCell(sheet, row, subject.Level),
                    IsConduct = subject.IsConduct, OverallAverage = ReadCell(sheet, row, overallAverage),
                    OverallLevel = ReadCell(sheet, row, overallLevel), CohortAverage = ReadCell(sheet, row, cohortAverage)
                };
                grade.Metrics = metricColumns[subject].ToDictionary(pair => pair.Key, pair => ReadCell(sheet, row, pair.Value));
                if (grade.IsConductGrade)
                {
                    if (grade.ConductScore.Length != 0)
                        conductGrade ??= grade;
                    continue;
                }
                if (subject.Final != 0 && grade.Final.Length == 0 && (grade.Continuous.Length != 0 || grade.Exam.Length != 0))
                    emptyFinals++;
                project.Grades.Add(grade);
            }
            if (conductGrade is not null)
                project.Grades.Add(conductGrade);
            if (project.Grades.Count > firstIndex)
                project.Grades[firstIndex].Details = details.ToDictionary(d => d.Name, d => ReadCell(sheet, row, d.Column));
        }

        if (emptyFinals != 0)
            project.ImportNotes.Add($"«{sheet.Name}» — برای {emptyFinals} ردیف با نمرهٔ مستمر یا پایانی، مقدار نهایی در فایل موجود نیست.");
    }

    private static int Find(ILookup<string, int> headers, params string[] aliases)
    {
        var matches = aliases.SelectMany(alias => headers[Normalize(alias)]).Distinct().Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : 0;
    }

    private static string Header(IXLCell cell)
    {
        var text = ReadValue(cell);
        if (text.Length != 0 || !cell.HasFormula)
            return Normalize(text);

        var match = LabelFormula().Match(cell.FormulaA1);
        return match.Success
            ? Normalize($"{match.Groups[1].Value} {ReadValue(cell.Worksheet.Cell(match.Groups[2].Value.Replace("$", "")))}")
            : "";
    }

    private static string ReadCell(IXLWorksheet sheet, int row, int column) =>
        column == 0 ? "" : ReadValue(sheet.Cell(row, column));

    private static string ReadValue(IXLCell cell)
    {
        var value = cell.CachedValue;
        return value.IsError ? "" : value.ToString(CultureInfo.InvariantCulture).Trim();
    }

    private static string Normalize(string value) => Whitespace().Replace(
        value.Replace('ي', 'ی').Replace('ك', 'ک').Replace('\u200c', ' '), " ").Trim();

    [GeneratedRegex("^\\s*=?\\s*\"([^\"]*)\"\\s*&\\s*(\\$?[A-Za-z]{1,3}\\$?\\d+)\\s*$")]
    private static partial Regex LabelFormula();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    private sealed record SubjectMapping(string Name, string Coefficient, int Continuous,
        int Exam, int Final, int GradeAverage, int Level, bool IsConduct = false, bool UsesConductColumn = false);
}
