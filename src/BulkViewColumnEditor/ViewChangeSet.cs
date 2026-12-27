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
    public sealed class ViewChange
    {
        public Guid Id { get; set; }
        public string Type { get; set; }
        public string Name { get; set; }
        public string EntityName { get; set; }
        public string OriginalFetch { get; set; }
        public string OriginalLayout { get; set; }
        public string ProposedFetch { get; set; }
        public string ProposedLayout { get; set; }
    }

    public sealed class ChangeBatch
    {
        public Guid OrganizationId { get; set; }
        public string EntityName { get; set; }
        public List<ViewChange> Changes { get; set; }

        public static ChangeBatch FromPreview(Guid organizationId, string entityName, IEnumerable<EditResult> results)
        {
            var batch = new ChangeBatch
            {
                OrganizationId = organizationId,
                EntityName = entityName,
                Changes = results.Where(r => r.Changed).Select(r => new ViewChange
                {
                    Id = r.Original.Id, Type = r.Original.RecordType, Name = r.Original.Name, EntityName = entityName,
                    OriginalFetch = r.Original.FetchXml, OriginalLayout = r.Original.LayoutXml,
                    ProposedFetch = r.FetchXml, ProposedLayout = r.LayoutXml
                }).ToList()
            };
            batch.Validate();
            return batch;
        }

        public void Validate()
        {
            if (OrganizationId == Guid.Empty || !ValidLogicalName(EntityName) || Changes == null || Changes.Count == 0 || Changes.Count > 10000)
                throw new InvalidDataException("Invalid or empty change batch.");
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in Changes)
            {
                if (c == null || c.Id == Guid.Empty || (c.Type != "savedquery" && c.Type != "userquery") ||
                    !string.Equals(c.EntityName, EntityName, StringComparison.OrdinalIgnoreCase) ||
                    !keys.Add(c.Type + c.Id))
                    throw new InvalidDataException("Invalid or duplicate view in backup.");
                ValidateDefinition(c.OriginalFetch, c.OriginalLayout);
                ValidateDefinition(c.ProposedFetch, c.ProposedLayout);
                if (XmlMatch(c.OriginalFetch, c.ProposedFetch) && XmlMatch(c.OriginalLayout, c.ProposedLayout))
                    throw new InvalidDataException("Backup includes an unchanged view.");
            }
        }

        private void ValidateDefinition(string fetchXml, string layoutXml)
        {
            var fetch = Parse(fetchXml);
            var layout = Parse(layoutXml);
            if (fetch.Root == null || fetch.Root.Name != "fetch" || layout.Root == null || layout.Root.Name != "grid" ||
                fetch.Root.Elements("entity").Count() != 1 || layout.Root.Elements("row").Count() != 1 ||
                !string.Equals((string)fetch.Root.Element("entity").Attribute("name"), EntityName, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Backup contains an unsupported or mismatched view definition.");
        }

        internal static bool ValidLogicalName(string s) => !string.IsNullOrWhiteSpace(s) &&
            s.Length < 200 && s.All(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_');

        internal static XDocument Parse(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml)) throw new InvalidDataException("Missing view XML.");
            using (var input = new StringReader(xml))
            using (var reader = XmlReader.Create(input, new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 50000000 }))
                return XDocument.Load(reader);
        }

        // Structural XML equality ignores formatting and attribute order, not element order,
        // names, values, or meaningful text. CRM may normalize formatting after a save.
        public static bool XmlMatch(string left, string right)
        {
            if (string.Equals(left, right, StringComparison.Ordinal)) return true;
            try { return XNode.DeepEquals(Normalize(Parse(left).Root), Normalize(Parse(right).Root)); }
            catch (Exception ex) when (ex is XmlException || ex is InvalidDataException) { return false; }
        }

        private static XElement Normalize(XElement element)
        {
            return new XElement(element.Name,
                element.Attributes().OrderBy(a => a.Name.ToString(), StringComparer.Ordinal)
                    .Select(a => new XAttribute(a.Name, a.Value)),
                element.Nodes().Where(n => !(element.HasElements && n is XText whitespace && string.IsNullOrWhiteSpace(whitespace.Value)))
                    .Select(n => n is XElement x ? (XNode)Normalize(x) :
                    n is XText t ? new XText(t.Value) : n));
        }

        public void SaveNew(string path)
        {
            Validate();
            var document = new XDocument(new XElement("bulkViewColumnBackup",
                new XAttribute("version", "1"), new XAttribute("organizationId", OrganizationId),
                new XAttribute("entity", EntityName), new XAttribute("createdUtc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)),
                Changes.Select(c => new XElement("view", new XAttribute("id", c.Id), new XAttribute("type", c.Type),
                    new XAttribute("name", c.Name ?? ""),
                    new XElement("originalFetch", c.OriginalFetch), new XElement("originalLayout", c.OriginalLayout),
                    new XElement("proposedFetch", c.ProposedFetch), new XElement("proposedLayout", c.ProposedLayout)))));
            // Never overwrite an existing backup. Complete and flush before any CRM writes.
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, CloseOutput = false }))
                    document.Save(writer);
                stream.Flush(true);
            }
        }

        public static ChangeBatch Load(string path)
        {
            XDocument doc;
            using (var reader = XmlReader.Create(path, new XmlReaderSettings
            { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 50000000 }))
                doc = XDocument.Load(reader);
            var root = doc.Root;
            if (root == null || root.Name != "bulkViewColumnBackup" || (string)root.Attribute("version") != "1")
                throw new InvalidDataException("Unsupported backup format.");
            var batch = new ChangeBatch { OrganizationId = Guid.Parse((string)root.Attribute("organizationId")), EntityName = (string)root.Attribute("entity") };
            batch.Changes = root.Elements("view").Select(c => new ViewChange
            {
                Id = Guid.Parse((string)c.Attribute("id")), Type = (string)c.Attribute("type"), Name = (string)c.Attribute("name"),
                EntityName = batch.EntityName, OriginalFetch = (string)c.Element("originalFetch"),
                OriginalLayout = (string)c.Element("originalLayout"), ProposedFetch = (string)c.Element("proposedFetch"),
                ProposedLayout = (string)c.Element("proposedLayout")
            }).ToList();
            batch.Validate();
            return batch;
        }
    }

    public interface IViewStore
    {
        Guid GetOrganizationId();
        ViewDefinition GetLatest(ViewChange change);
        void UpdateDefinition(ViewDefinition current, string fetchXml, string layoutXml);
    }

    public sealed class WriteResult
    {
        public ViewChange Change { get; set; }
        public bool IsRestore { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
    }

    public static class ChangeBatchRunner
    {
        public static List<WriteResult> Apply(IViewStore store, ChangeBatch batch, string backupPath)
        {
            VerifyOrganization(store, batch);
            batch.SaveNew(backupPath);
            return Run(store, batch, false);
        }

        public static List<WriteResult> Restore(IViewStore store, ChangeBatch batch)
        {
            VerifyOrganization(store, batch);
            return Run(store, batch, true);
        }

        private static void VerifyOrganization(IViewStore store, ChangeBatch batch)
        {
            batch.Validate();
            if (store.GetOrganizationId() != batch.OrganizationId)
                throw new InvalidOperationException("The backup belongs to another CRM organization. No views were updated.");
        }

        private static List<WriteResult> Run(IViewStore store, ChangeBatch batch, bool restore)
        {
            var results = new List<WriteResult>();
            foreach (var change in batch.Changes)
            {
                var result = new WriteResult { Change = change, IsRestore = restore };
                results.Add(result);
                var expectedFetch = restore ? change.ProposedFetch : change.OriginalFetch;
                var expectedLayout = restore ? change.ProposedLayout : change.OriginalLayout;
                var targetFetch = restore ? change.OriginalFetch : change.ProposedFetch;
                var targetLayout = restore ? change.OriginalLayout : change.ProposedLayout;
                bool attempted = false;
                try
                {
                    var current = store.GetLatest(change);
                    if (current.Id != change.Id || current.RecordType != change.Type ||
                        !string.Equals(current.EntityName, change.EntityName, StringComparison.OrdinalIgnoreCase))
                    {
                        result.Status = "Skipped";
                        result.Detail = "View identity no longer matches.";
                        continue;
                    }
                    if (!current.Customizable)
                    {
                        result.Status = "Skipped";
                        result.Detail = "View is inactive, non-customizable or no longer eligible.";
                        continue;
                    }
                    if (Matches(current, targetFetch, targetLayout))
                    {
                        result.Status = "Unchanged";
                        result.Detail = restore ? "Already at original definition." : "Already at proposed definition.";
                        continue;
                    }
                    if (!Matches(current, expectedFetch, expectedLayout))
                    {
                        result.Status = "Conflict";
                        result.Detail = "The current definition differs from the expected version. No change made.";
                        continue;
                    }
                    // Best-effort stale-definition check; not an atomic lock on the server.
                    attempted = true;
                    store.UpdateDefinition(current, targetFetch, targetLayout);
                    var saved = store.GetLatest(change);
                    if (Matches(saved, targetFetch, targetLayout))
                    {
                        result.Status = restore ? "Restored" : "Applied";
                        result.Detail = current.RecordType == "savedquery"
                            ? "Verified. System view saved; publication remains separate."
                            : "Verified. Personal view saved.";
                    }
                    else
                    {
                        result.Status = "Verify";
                        result.Detail = "CRM returned a different definition after saving. Inspect manually.";
                    }
                }
                catch (Exception ex)
                {
                    result.Status = attempted ? "Verify" : "Failed";
                    result.Detail = attempted ? "Update may have been saved. Reload before retrying. " + ex.Message : ex.Message;
                }
            }
            return results;
        }

        private static bool Matches(ViewDefinition current, string fetch, string layout) =>
            ChangeBatch.XmlMatch(current.FetchXml, fetch) && ChangeBatch.XmlMatch(current.LayoutXml, layout);
    }
}
