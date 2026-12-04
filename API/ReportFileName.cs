using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

static class ReportFileName
{
    static readonly Regex ReservedName = new(
        @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\..*)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    public static string FromTitle(string title) => $"{CleanTitle(title)}.docx";

    public static string UniqueFromTitle(string title, ISet<string> usedNames)
    {
        var baseName = CleanTitle(title);
        var fileName = $"{baseName}.docx";
        for (var number = 2; !usedNames.Add(fileName); number++)
            fileName = $"{baseName} ({number}).docx";
        return fileName;
    }

    static string CleanTitle(string title)
    {
        const string invalidCharacters = "<>:\"/\\|?*";
        var builder = new StringBuilder(title.Length);
        foreach (var character in title)
            builder.Append(
                char.IsControl(character) || invalidCharacters.Contains(character) ? ' ' : character
            );
        var clean = Regex.Replace(builder.ToString(), @"\s+", " ").Trim(' ', '.');
        if (clean.Length == 0)
            return "Вакансия";
        var text = new StringInfo(clean);
        if (text.LengthInTextElements > 100)
            clean = text.SubstringByTextElements(0, 100).TrimEnd(' ', '.');
        return ReservedName.IsMatch(clean) ? $"Вакансия {clean}" : clean;
    }
}
