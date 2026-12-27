using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BulkViewColumnEditor
{
    public sealed class ResultRow
    {
        public string ViewName { get; set; }
        public string ViewType { get; set; }
        public string EntityName { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
    }

    public static class ResultExport
    {
        public static void SaveNew(string path, IEnumerable<ResultRow> results)
        {
            if (results == null) throw new ArgumentNullException(nameof(results));
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
            {
                writer.WriteLine("View name,View type,Entity,Status,Result");
                foreach (var r in results)
                    writer.WriteLine(string.Join(",", Csv(r.ViewName), Csv(r.ViewType), Csv(r.EntityName), Csv(r.Status), Csv(r.Detail)));
            }
        }

        // Quote every value; protect formula-like strings when opening CSV in spreadsheets.
        public static string Csv(string value)
        {
            value = value ?? "";
            var trimmed = value.TrimStart();
            if (trimmed.Length > 0 && "=+-@".IndexOf(trimmed[0]) >= 0 ||
                value.Length > 0 && (value[0] == '\t' || value[0] == '\r' || value[0] == '\n'))
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
