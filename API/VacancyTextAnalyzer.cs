using System.Text.RegularExpressions;

static class VacancyTextAnalyzer
{
    // Детерминированный анализ: сохраняем только фрагменты исходного текста.
    public static VacancyReport Analyze(VacancyInput input)
    {
        var sections = new Dictionary<string, List<string>>
        {
            ["requirements"] = new(),
            ["responsibilities"] = new(),
            ["conditions"] = new(),
            ["other"] = new(),
        };
        string current = "other";
        foreach (var raw in input.Description!.Split('\n'))
        {
            var line = raw.Trim().TrimStart('•', '–', '—', '-', ' ').Trim();
            if (line.Length == 0)
                continue;
            var match = Regex.Match(
                line,
                @"^(?<head>требования|ожидания|что мы ожидаем|что нужно|мы ожидаем|обязанности|задачи|чем предстоит заниматься|что предстоит делать|условия|мы предлагаем|что мы предлагаем|requirements|responsibilities|benefits|conditions)\s*(?::\s*(?<rest>.*))?$",
                RegexOptions.IgnoreCase
            );
            if (match.Success)
            {
                var head = match.Groups["head"].Value.ToLowerInvariant();
                current =
                    Regex.IsMatch(head, "требования|ожида|ожидания|что нужно|requirements")
                        ? "requirements"
                    : Regex.IsMatch(head, "обязанности|задачи|предстоит|responsibilities")
                        ? "responsibilities"
                    : "conditions";
                line = match.Groups["rest"].Value.Trim();
                if (line.Length == 0)
                    continue;
            }
            if (!sections[current].Contains(line))
                sections[current].Add(line);
        }
        var url = string.IsNullOrWhiteSpace(input.Url)
            ? ""
            : new Uri(input.Url).GetLeftPart(UriPartial.Query);
        if (
            !string.IsNullOrEmpty(url)
            && Uri.TryCreate(url, UriKind.Absolute, out var sourceUri)
            && (
                sourceUri.Host == "hh.ru"
                || sourceUri.Host.EndsWith(".hh.ru", StringComparison.OrdinalIgnoreCase)
                || sourceUri.Host == "avito.ru"
                || sourceUri.Host.EndsWith(".avito.ru", StringComparison.OrdinalIgnoreCase)
            )
        )
            url = sourceUri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return new VacancyReport(
            Guid.NewGuid(),
            input.Title!.Trim(),
            input.Company?.Trim(),
            input.Salary?.Trim(),
            input.Experience?.Trim(),
            input.Location?.Trim(),
            url,
            input.Description,
            (input.Skills ?? Array.Empty<string>())
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => line.Trim())
                .Distinct()
                .Take(100)
                .ToArray(),
            sections["requirements"].ToArray(),
            sections["responsibilities"].ToArray(),
            sections["conditions"].ToArray(),
            sections["other"].ToArray(),
            DateTimeOffset.UtcNow,
            "source-extract",
            SourceSkills: (input.Skills ?? Array.Empty<string>())
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .Select(line => line.Trim())
                .Distinct()
                .Take(100)
                .ToArray()
        );
    }
}
