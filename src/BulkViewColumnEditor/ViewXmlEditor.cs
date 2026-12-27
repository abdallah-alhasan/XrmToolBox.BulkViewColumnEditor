using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace BulkViewColumnEditor
{
    public enum EditOperation { Add, Remove, Move, Resize }
    public enum TemplateMode { ReplaceExact, AppendMissing, RemoveSelected }

    public sealed class TemplateColumn
    {
        public string LogicalName { get; set; }
        public int Width { get; set; } = 150;
    }

    public sealed class ViewDefinition
    {
        public Guid Id { get; set; }
        public string RecordType { get; set; }
        public string Name { get; set; }
        public string EntityName { get; set; }
        public string FetchXml { get; set; }
        public string LayoutXml { get; set; }
        public bool Customizable { get; set; } = true;
    }

    public sealed class EditResult
    {
        public ViewDefinition Original { get; set; }
        public string FetchXml { get; set; }
        public string LayoutXml { get; set; }
        public string Status { get; set; }
        public string Detail { get; set; }
        public bool Changed { get { return Status == "Ready"; } }
    }

    // Pure XML transformation. No CRM connection, writes, or publishing.
    public static class ViewXmlEditor
    {
        public static EditResult Preview(ViewDefinition view, string attribute,
            EditOperation operation, int width, int position, string primaryId, string primaryName)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            if (string.IsNullOrWhiteSpace(attribute)) throw new ArgumentException("Choose an attribute.");
            if (width < 20 || width > 1000) throw new ArgumentOutOfRangeException(nameof(width));
            if (position < 0) throw new ArgumentOutOfRangeException(nameof(position));

            var result = new EditResult { Original = view, FetchXml = view.FetchXml, LayoutXml = view.LayoutXml };
            if (!view.Customizable) return Skip(result, "View is not customizable.");
            try
            {
                var fetch = ReadXml(view.FetchXml);
                var layout = ReadXml(view.LayoutXml);
                if (fetch.Root == null || fetch.Root.Name != "fetch" ||
                    layout.Root == null || layout.Root.Name != "grid")
                    return Skip(result, "Unsupported FetchXML or layout format.");
                // A new projected attribute can alter distinct/aggregate result semantics.
                if (IsTrue(fetch.Root.Attribute("distinct")) || IsTrue(fetch.Root.Attribute("aggregate")))
                    return Skip(result, "Distinct or aggregate views require individual review.");

                var entities = fetch.Root.Elements("entity").ToList();
                var rows = layout.Root.Elements("row").ToList();
                if (entities.Count != 1 || rows.Count != 1)
                    return Skip(result, "Expected one root entity and one grid row.");
                var entity = entities[0];
                var row = rows[0];
                if (!Same((string)entity.Attribute("name"), view.EntityName))
                    return Skip(result, "View's root entity does not match the selected entity.");

                var cells = row.Elements("cell").ToList();
                var matches = cells.Where(c => Same((string)c.Attribute("name"), attribute)).ToList();
                if (matches.Count > 1) return Skip(result, "Duplicate layout cells require individual review.");
                var cell = matches.SingleOrDefault();
                var fetchChanged = false;
                var layoutChanged = false;
                var actualPosition = cell == null ? 0 : cells.IndexOf(cell) + 1;

                switch (operation)
                {
                    case EditOperation.Add:
                        if (cell != null) return NoChange(result, "Column is already present.");
                        var rootAttributes = entity.Elements("attribute")
                            .Where(a => Same((string)a.Attribute("name"), attribute)).ToList();
                        if (rootAttributes.Any(a => a.Attribute("alias") != null))
                            return Skip(result, "The same attribute is already projected under an alias.");
                        if (!rootAttributes.Any() && !entity.Elements("all-attributes").Any())
                        {
                            var newAttribute = new XElement("attribute", new XAttribute("name", attribute));
                            var lastAttribute = entity.Elements("attribute").LastOrDefault();
                            if (lastAttribute != null) lastAttribute.AddAfterSelf(newAttribute);
                            else entity.AddFirst(newAttribute);
                            fetchChanged = true;
                        }
                        cell = new XElement("cell", new XAttribute("name", attribute),
                            new XAttribute("width", width.ToString(CultureInfo.InvariantCulture)));
                        InsertCell(row, cell, position);
                        layoutChanged = true;
                        break;
                    case EditOperation.Remove:
                        if (cell == null) return NoChange(result, "Column is not present.");
                        if (Same(attribute, primaryId) || Same(attribute, primaryName) ||
                            Same(attribute, (string)row.Attribute("id")) ||
                            Same(attribute, (string)layout.Root.Attribute("jump")))
                            return Skip(result, "This column is the grid identity or navigation field.");
                        if (cells.Count <= 1) return Skip(result, "Cannot remove the last visible column.");
                        // Retain the fetch projection. Removing a display column must not change
                        // sorting, filtering, dependencies, or the original query shape.
                        cell.Remove();
                        layoutChanged = true;
                        break;
                    case EditOperation.Move:
                        if (cell == null) return NoChange(result, "Column is not present.");
                        var destination = position == 0 ? cells.Count : Math.Min(position, cells.Count);
                        if (destination == actualPosition) return NoChange(result, "Column is already at that position.");
                        cell.Remove();
                        InsertCell(row, cell, destination);
                        layoutChanged = true;
                        break;
                    case EditOperation.Resize:
                        if (cell == null) return NoChange(result, "Column is not present.");
                        var newWidth = width.ToString(CultureInfo.InvariantCulture);
                        if ((string)cell.Attribute("width") == newWidth) return NoChange(result, "Column already has that width.");
                        cell.SetAttributeValue("width", newWidth);
                        layoutChanged = true;
                        break;
                    default:
                        return Skip(result, "Unsupported operation.");
                }
                result.FetchXml = fetchChanged ? fetch.ToString(SaveOptions.DisableFormatting) : view.FetchXml;
                result.LayoutXml = layoutChanged ? layout.ToString(SaveOptions.DisableFormatting) : view.LayoutXml;
                result.Status = "Ready";
                result.Detail = operation == EditOperation.Remove
                    ? "Display column removed; FetchXML retained."
                    : fetchChanged ? "Layout and projected attribute changed." : "Layout changed; FetchXML retained.";
                return result;
            }
            catch (XmlException)
            {
                return Skip(result, "Invalid or unsupported XML.");
            }
        }

        // Transform only the selected view's own projection and grid cells. This never
        // copies another view's filters, joins or sort order.
        public static EditResult PreviewTemplate(ViewDefinition view, IEnumerable<TemplateColumn> columns,
            TemplateMode mode, bool keepExistingWidths, string primaryId, string primaryName)
        {
            if (view == null) throw new ArgumentNullException(nameof(view));
            var result = new EditResult { Original = view, FetchXml = view.FetchXml, LayoutXml = view.LayoutXml };
            var template = (columns ?? Enumerable.Empty<TemplateColumn>()).ToList();
            if (template.Count == 0) return Skip(result, "Choose at least one template column. An empty layout is not allowed.");
            if (template.Any(c => c == null || !ChangeBatch.ValidLogicalName(c.LogicalName) || c.Width < 20 || c.Width > 1000) ||
                template.Select(c => c.LogicalName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != template.Count)
                return Skip(result, "Template contains invalid or duplicate columns.");
            if (!view.Customizable) return Skip(result, "View is not customizable.");
            if (!Enum.IsDefined(typeof(TemplateMode), mode)) return Skip(result, "Unsupported template mode.");
            try
            {
                var fetch = ReadXml(view.FetchXml);
                var layout = ReadXml(view.LayoutXml);
                if (fetch.Root == null || fetch.Root.Name != "fetch" || layout.Root == null || layout.Root.Name != "grid")
                    return Skip(result, "Unsupported FetchXML or layout format.");
                if (IsTrue(fetch.Root.Attribute("aggregate"))) return Skip(result, "Aggregate views require individual review.");
                if (fetch.Root.Elements("entity").Count() != 1 || layout.Root.Elements("row").Count() != 1)
                    return Skip(result, "Expected one root entity and one grid row.");
                var entity = fetch.Root.Element("entity");
                var row = layout.Root.Element("row");
                if (!Same((string)entity.Attribute("name"), view.EntityName))
                    return Skip(result, "View's root entity does not match the selected entity.");
                var oldCells = row.Elements("cell").ToList();
                var oldNames = oldCells.Select(cell => (string)cell.Attribute("name")).ToList();
                if (oldNames.Any(string.IsNullOrWhiteSpace) || oldNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != oldNames.Count)
                    return Skip(result, "Invalid or duplicate layout cells require individual review.");
                var wanted = new HashSet<string>(template.Select(t => t.LogicalName), StringComparer.OrdinalIgnoreCase);
                var existing = oldCells.ToDictionary(x => (string)x.Attribute("name"), StringComparer.OrdinalIgnoreCase);
                var removedCells = mode == TemplateMode.ReplaceExact
                    ? oldNames.Where(n => !wanted.Contains(n)).ToList()
                    : mode == TemplateMode.RemoveSelected ? oldNames.Where(wanted.Contains).ToList() : new List<string>();
                if (removedCells.Any(n => Same(n, primaryId) || Same(n, primaryName) ||
                    Same(n, (string)row.Attribute("id")) || Same(n, (string)layout.Root.Attribute("jump"))))
                    return Skip(result, "Template excludes an existing identity/navigation column. Include it in the template.");
                var next = new List<XElement>();
                var addedProjections = 0;

                if (mode == TemplateMode.RemoveSelected)
                    next.AddRange(oldCells.Where(cell => !wanted.Contains((string)cell.Attribute("name"))).Select(cell => new XElement(cell)));
                else
                {
                    if (mode == TemplateMode.AppendMissing) next.AddRange(oldCells.Select(cell => new XElement(cell)));
                    foreach (var column in template)
                    {
                        bool hasCell = existing.TryGetValue(column.LogicalName, out var old);
                        if (mode == TemplateMode.AppendMissing && hasCell) continue;
                        var direct = entity.Elements("attribute").Where(a => Same((string)a.Attribute("name"), column.LogicalName)).ToList();
                        var aliasCollision = fetch.Descendants("attribute").Any(a =>
                            Same((string)a.Attribute("alias"), column.LogicalName) &&
                            (a.Parent != entity || !Same((string)a.Attribute("name"), column.LogicalName)));
                        if (aliasCollision || direct.Any(a => a.Attribute("alias") != null))
                            return Skip(result, "Ambiguous attribute alias for " + column.LogicalName + ".");
                        if (direct.Count == 0 && !entity.Elements("all-attributes").Any())
                        {
                            // Distinct row sets may change if another attribute is projected.
                            // Layout-only replacements remain safe for distinct queries.
                            if (IsTrue(fetch.Root.Attribute("distinct")))
                                return Skip(result, "Distinct view needs a new projected attribute (" + column.LogicalName + "). Review separately.");
                            var attribute = new XElement("attribute", new XAttribute("name", column.LogicalName));
                            var last = entity.Elements("attribute").LastOrDefault();
                            if (last != null) last.AddAfterSelf(attribute); else entity.AddFirst(attribute);
                            addedProjections++;
                        }
                        var cell = hasCell ? new XElement(old) : new XElement("cell", new XAttribute("name", column.LogicalName));
                        if (!hasCell || !keepExistingWidths || cell.Attribute("width") == null)
                            cell.SetAttributeValue("width", column.Width.ToString(CultureInfo.InvariantCulture));
                        next.Add(cell);
                    }
                }
                if (next.Count == 0) return Skip(result, "An empty layout is not allowed.");
                var newNames = next.Select(cell => (string)cell.Attribute("name")).ToList();
                if (oldCells.Count == next.Count && oldCells.Zip(next, (a, b) => XNode.DeepEquals(a, b)).All(equal => equal) && addedProjections == 0)
                    return NoChange(result, "View already matches the requested template operation.");

                // Preserve grid/row attributes and every existing cell's optional presentation
                // metadata; replace only the cell sequence. Leave removed display attributes
                // projected in FetchXML to avoid changing sorting/filtering/relationship behavior.
                if (oldCells.Count > 0) oldCells[0].AddBeforeSelf(next);
                else row.Add(next);
                foreach (var cell in oldCells) cell.Remove();
                if (addedProjections > 0) result.FetchXml = fetch.ToString(SaveOptions.DisableFormatting);
                result.LayoutXml = layout.ToString(SaveOptions.DisableFormatting);
                result.Status = "Ready";
                var addedCells = newNames.Count(n => !existing.ContainsKey(n));
                result.Detail = next.Count + " columns; +" + addedCells + " added, -" + removedCells.Count +
                    " removed; " + addedProjections + " new FetchXML attributes. Existing filters and sorting retained.";
                return result;
            }
            catch (XmlException) { return Skip(result, "Invalid or unsupported XML."); }
        }

        private static XDocument ReadXml(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new XmlException("Empty view XML.");
            using (var input = new StringReader(text))
            using (var reader = XmlReader.Create(input, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null
            }))
                return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }

        private static void InsertCell(XElement row, XElement cell, int position)
        {
            var remaining = row.Elements("cell").ToList();
            if (position > 0 && position <= remaining.Count)
                remaining[position - 1].AddBeforeSelf(cell);
            else if (remaining.Count > 0)
                remaining[remaining.Count - 1].AddAfterSelf(cell);
            else row.Add(cell);
        }

        private static bool Same(string left, string right) =>
            string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
        private static bool IsTrue(XAttribute value) =>
            value != null && (value.Value == "1" || Same(value.Value, "true"));
        private static EditResult Skip(EditResult r, string message) { r.Status = "Skipped"; r.Detail = message; return r; }
        private static EditResult NoChange(EditResult r, string message) { r.Status = "Unchanged"; r.Detail = message; return r; }
    }
}
