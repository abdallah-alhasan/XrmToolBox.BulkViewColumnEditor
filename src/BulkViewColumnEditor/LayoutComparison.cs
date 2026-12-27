using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace BulkViewColumnEditor
{
    public sealed class LayoutColumn
    {
        public string Name { get; set; }
        public int Position { get; set; }
        public string Width { get; set; }
        public string Change { get; set; }
    }

    public sealed class LayoutComparison
    {
        public List<LayoutColumn> Before { get; set; }
        public List<LayoutColumn> After { get; set; }

        public static LayoutComparison Create(string oldLayout, string newLayout)
        {
            var before = Read(oldLayout);
            var after = Read(newLayout);
            var prior = before.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
            var next = after.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var c in before)
                c.Change = !next.TryGetValue(c.Name, out var other) ? "Removed" : Describe(c, other);
            foreach (var c in after)
                c.Change = !prior.TryGetValue(c.Name, out var other) ? "Added" : Describe(other, c);
            return new LayoutComparison { Before = before, After = after };
        }

        private static string Describe(LayoutColumn before, LayoutColumn after)
        {
            bool moved = before.Position != after.Position;
            bool resized = before.Width != after.Width;
            return moved && resized ? "Moved + resized" : moved ? "Moved" : resized ? "Resized" : "Unchanged";
        }

        private static List<LayoutColumn> Read(string layout)
        {
            var root = ChangeBatch.Parse(layout).Root;
            if (root == null || root.Name != "grid" || root.Elements("row").Count() != 1)
                throw new InvalidOperationException("Unsupported grid layout.");
            var cells = root.Element("row").Elements("cell").Select((c, i) => new LayoutColumn
            { Name = (string)c.Attribute("name"), Position = i + 1, Width = (string)c.Attribute("width") ?? "" }).ToList();
            if (cells.Any(c => string.IsNullOrWhiteSpace(c.Name)) ||
                cells.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != cells.Count)
                throw new InvalidOperationException("Invalid or duplicate grid columns.");
            return cells;
        }
    }
}
