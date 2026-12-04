using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

static class VacancyDocument
{
    static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public static byte[] Create(VacancyReport vacancy)
    {
        using var buffer = new MemoryStream();
        using (
            var document = WordprocessingDocument.Create(
                buffer,
                WordprocessingDocumentType.Document
            )
        )
        {
            var mainPart = document.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var stylesPart = mainPart.AddNewPart<StyleDefinitionsPart>();
            stylesPart.Styles = new Styles(
                DefineStyle("Normal", "Обычный", 24, 0, 120),
                DefineStyle("Title", "Заголовок", 36, 0, 240, bold: true, keepNext: true),
                DefineStyle("Heading1", "Раздел", 30, 240, 120, bold: true, keepNext: true)
            );
            var settingsPart = mainPart.AddNewPart<DocumentSettingsPart>();
            settingsPart.Settings = new Settings(
                new Compatibility(
                    new CompatibilitySetting
                    {
                        Name = CompatSettingNameValues.CompatibilityMode,
                        Uri = "http://schemas.microsoft.com/office/word",
                        Val = "15",
                    }
                )
            );

            var body = mainPart.Document.Body!;
            body.Append(Paragraph(vacancy.Title, "Title"));
            body.Append(Paragraph($"Отчёт HR AI — {ModelName(vacancy.AnalysisMode)}"));
            AddField(body, "Компания", vacancy.Company);
            AddField(body, "Зарплата", vacancy.Salary);
            AddField(body, "Опыт", vacancy.Experience);
            AddField(body, "Местоположение", vacancy.Location);
            AddField(
                body,
                "Дата импорта",
                vacancy.CreatedAt.UtcDateTime.ToString("dd.MM.yyyy HH:mm 'UTC'", Russian)
            );
            AddSection(body, "Навыки", vacancy.Skills);
            AddSection(body, "Требования", vacancy.Requirements);
            AddSection(body, "Будет плюсом", vacancy.Preferred);
            AddSection(body, "Основные задачи", vacancy.Responsibilities);
            AddSection(body, "Условия работы", vacancy.Conditions);
            AddSection(body, "Прочая информация", vacancy.Other);

            var missing = new List<string>();
            if (string.IsNullOrWhiteSpace(vacancy.Salary))
                missing.Add("Зарплата не указана");
            if (string.IsNullOrWhiteSpace(vacancy.Experience))
                missing.Add("Опыт не указан");
            if (string.IsNullOrWhiteSpace(vacancy.Location))
                missing.Add("Местоположение не указано");
            if (vacancy.Requirements.Length == 0)
                missing.Add("Требования не выделены");
            if (vacancy.Responsibilities.Length == 0)
                missing.Add("Задачи не выделены");
            if (vacancy.Conditions.Length == 0)
                missing.Add("Условия не выделены");
            AddSection(body, "Что уточнить", missing);

            AddField(body, "Источник", vacancy.Url.Length > 0 ? vacancy.Url : "Ручной ввод");
            AddSection(body, "Исходное описание", [vacancy.Description]);
            if (!string.IsNullOrWhiteSpace(vacancy.Notes))
                AddSection(body, "Заметки", [vacancy.Notes]);
            body.Append(
                new SectionProperties(
                    new PageSize { Width = 12240, Height = 15840 },
                    new PageMargin
                    {
                        Top = 1440,
                        Right = 1440,
                        Bottom = 1440,
                        Left = 1440,
                    }
                )
            );
            mainPart.Document.Save();
        }
        return buffer.ToArray();
    }

    static Style DefineStyle(
        string identifier,
        string name,
        int fontSize,
        int before,
        int after,
        bool bold = false,
        bool keepNext = false
    )
    {
        var style = new Style { Type = StyleValues.Paragraph, StyleId = identifier };
        if (identifier == "Normal")
            style.Default = true;
        style.Append(new StyleName { Val = name });
        if (identifier != "Normal")
            style.Append(new BasedOn { Val = "Normal" });
        var paragraphProperties = new StyleParagraphProperties(
            new SpacingBetweenLines { Before = before.ToString(), After = after.ToString() }
        );
        if (keepNext)
            paragraphProperties.Append(new KeepNext());
        style.Append(paragraphProperties);
        var runProperties = new StyleRunProperties(
            new RunFonts
            {
                Ascii = "Times New Roman",
                HighAnsi = "Times New Roman",
                EastAsia = "Times New Roman",
                ComplexScript = "Times New Roman",
            },
            new FontSize { Val = fontSize.ToString() }
        );
        if (bold)
            runProperties.Append(new Bold());
        style.Append(runProperties);
        return style;
    }

    static Paragraph Paragraph(string value, string style = "Normal") =>
        new(
            new ParagraphProperties(new ParagraphStyleId { Val = style }),
            new Run(new Text(Clean(value)) { Space = SpaceProcessingModeValues.Preserve })
        );

    static void AddField(Body body, string label, string? value)
    {
        var displayValue = string.IsNullOrWhiteSpace(value) ? "Не указано" : value.Trim();
        body.Append(Paragraph($"{label}: {displayValue}"));
    }

    static void AddSection(Body body, string heading, IEnumerable<string>? items)
    {
        var lines = items
            ?.Where(item => !string.IsNullOrWhiteSpace(item))
            .SelectMany(item => item.Replace("\r\n", "\n").Split('\n'))
            .Select(line => line.Trim())
            .Where(line => line.Length > 0)
            .ToArray();
        if (lines is not { Length: > 0 })
            return;
        body.Append(Paragraph(heading, "Heading1"));
        foreach (var line in lines)
            body.Append(Paragraph(line));
    }

    static string ModelName(string analysisMode) =>
        analysisMode switch
        {
            "hr-ai-lite" => "Lite",
            "hr-ai-full" => "Full",
            _ => "исходные данные",
        };

    static string Clean(string value) =>
        new(value.Where(character => !char.IsControl(character) || character is '\t').ToArray());
}
