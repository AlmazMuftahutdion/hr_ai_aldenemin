using System.IO.Compression;
using System.Text.Json;

sealed partial class MySqlStorage
{
    public byte[] Export()
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            void Write<T>(string name, T records)
            {
                using var entry = zip.CreateEntry(name).Open();
                JsonSerializer.Serialize(entry, records, _jsonOptions);
            }
            var vacancies = ReadVacancies();
            Write("vacancies.json", vacancies);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var vacancy in vacancies)
            {
                var name = ReportFileName.UniqueFromTitle(vacancy.Title, usedNames);
                using var entry = zip.CreateEntry($"reports/{name}").Open();
                entry.Write(VacancyDocument.Create(vacancy));
            }
        }
        return buffer.ToArray();
    }
}
