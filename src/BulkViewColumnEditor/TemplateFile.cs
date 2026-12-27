using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace BulkViewColumnEditor
{
    // Portable template contains only the entity, column logical names, widths and mode.
    // It does not contain organization IDs, view IDs, credentials or FetchXML.
    public sealed class TemplateFile
    {
        public string EntityName { get; set; }
        public TemplateMode Mode { get; set; }
        public bool KeepExistingWidths { get; set; }
        public List<TemplateColumn> Columns { get; set; }

        public void Validate()
        {
            if (!ChangeBatch.ValidLogicalName(EntityName) || !Enum.IsDefined(typeof(TemplateMode), Mode) ||
                Columns == null || Columns.Count == 0 || Columns.Count > 500 ||
                Columns.Any(c => c == null || !ChangeBatch.ValidLogicalName(c.LogicalName) || c.Width < 20 || c.Width > 1000) ||
                Columns.Select(c => c.LogicalName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Columns.Count)
                throw new InvalidDataException("Invalid template. Choose unique logical fields and valid widths (20–1000 px).");
        }

        public void SaveNew(string path)
        {
            Validate();
            var document = new XDocument(new XElement("bulkViewColumnTemplate",
                new XAttribute("version", "1"), new XAttribute("entity", EntityName),
                new XAttribute("mode", Mode.ToString()), new XAttribute("keepExistingWidths", KeepExistingWidths),
                Columns.Select(c => new XElement("column", new XAttribute("name", c.LogicalName), new XAttribute("width", c.Width)))));
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = XmlWriter.Create(stream, new XmlWriterSettings
                { Encoding = new UTF8Encoding(false), Indent = true, CloseOutput = false }))
                    document.Save(writer);
                stream.Flush(true);
            }
        }

        public static TemplateFile Load(string path, string expectedEntity, IEnumerable<string> availableFields)
        {
            XDocument document;
            using (var stream = File.OpenRead(path))
            using (var reader = XmlReader.Create(stream, new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1000000 }))
                document = XDocument.Load(reader);
            var root = document.Root;
            if (root == null || root.Name != "bulkViewColumnTemplate" || (string)root.Attribute("version") != "1" ||
                root.Elements().Any(e => e.Name != "column") ||
                !Enum.TryParse((string)root.Attribute("mode"), false, out TemplateMode mode) ||
                !bool.TryParse((string)root.Attribute("keepExistingWidths"), out bool keep))
                throw new InvalidDataException("Unsupported template format.");
            var template = new TemplateFile
            {
                EntityName = (string)root.Attribute("entity"),
                Mode = mode, KeepExistingWidths = keep,
                Columns = root.Elements("column").Select(c => new TemplateColumn
                {
                    LogicalName = (string)c.Attribute("name"),
                    Width = int.Parse((string)c.Attribute("width"), CultureInfo.InvariantCulture)
                }).ToList()
            };
            template.Validate();
            if (!string.Equals(template.EntityName, expectedEntity, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("This template is for " + template.EntityName + ", not " + expectedEntity + ".");
            var available = new HashSet<string>(availableFields ?? Enumerable.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            var missing = template.Columns.Where(c => !available.Contains(c.LogicalName)).Select(c => c.LogicalName).ToList();
            if (missing.Count > 0) throw new InvalidDataException("Template fields missing from this environment: " + string.Join(", ", missing));
            return template;
        }
    }
}
