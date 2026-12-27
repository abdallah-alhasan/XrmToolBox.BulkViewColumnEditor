using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Xml.Linq;
using BulkViewColumnEditor;

internal static class Program
{
    private const string Fetch = "<fetch><entity name='contact'><attribute name='fullname'/><attribute name='emailaddress1'/><order attribute='fullname'/><filter><condition attribute='statecode' operator='eq' value='0'/></filter><link-entity name='account' from='accountid' to='parentcustomerid' alias='parent'><attribute name='name'/></link-entity></entity></fetch>";
    private const string Layout = "<grid name='resultset' jump='fullname'><row name='result' id='contactid'><cell name='fullname' width='200'/><cell name='emailaddress1' width='100'/><cell name='parent.name' width='120'/></row></grid>";
    private static int count;
    private static ViewDefinition Sample(string fetch = Fetch, string layout = Layout) => new ViewDefinition { EntityName = "contact", FetchXml = fetch, LayoutXml = layout };
    private static EditResult Edit(EditOperation op, string column, int width = 150, int position = 0, ViewDefinition view = null) =>
        ViewXmlEditor.Preview(view ?? Sample(), column, op, width, position, "contactid", "fullname");
    private static string[] Cells(EditResult result) => XDocument.Parse(result.LayoutXml).Descendants("cell").Select(c => (string)c.Attribute("name")).ToArray();
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("FAIL: " + message);
        count++;
        Console.WriteLine("PASS: " + message);
    }

    private static void Main()
    {
        var added = Edit(EditOperation.Add, "telephone1", 180, 2);
        Check(added.Changed && Cells(added).SequenceEqual(new[] { "fullname", "telephone1", "emailaddress1", "parent.name" }), "insert at chosen position");
        var before = XElement.Parse(Fetch).Element("entity");
        var after = XElement.Parse(added.FetchXml).Element("entity");
        Check(after.Elements("attribute").Any(a => (string)a.Attribute("name") == "telephone1"), "add direct projected attribute");
        Check(XNode.DeepEquals(before.Element("order"), after.Element("order")) && XNode.DeepEquals(before.Element("filter"), after.Element("filter")) && XNode.DeepEquals(before.Element("link-entity"), after.Element("link-entity")), "preserve filters, sorting, relationships");
        Check(Edit(EditOperation.Add, "emailaddress1").Status == "Unchanged", "skip duplicate column");
        var hidden = Edit(EditOperation.Add, "emailaddress1", view: Sample(layout: Layout.Replace("<cell name='emailaddress1' width='100'/>", "")));
        Check(hidden.Changed && hidden.FetchXml == Fetch, "reuse hidden projected attribute without changing FetchXML");
        var removed = Edit(EditOperation.Remove, "emailaddress1");
        Check(removed.Changed && removed.FetchXml == Fetch && !Cells(removed).Contains("emailaddress1"), "remove display column only");
        Check(Edit(EditOperation.Remove, "fullname").Status == "Skipped", "protect primary name");
        Check(Edit(EditOperation.Remove, "contactid").Status == "Unchanged", "skip missing column");
        var moved = Edit(EditOperation.Move, "emailaddress1", position: 0);
        Check(moved.Changed && Cells(moved).Last() == "emailaddress1" && moved.FetchXml == Fetch, "move to last preserving FetchXML");
        var resized = Edit(EditOperation.Resize, "emailaddress1", 333);
        Check(resized.Changed && (string)XElement.Parse(resized.LayoutXml).Descendants("cell").Single(c => (string)c.Attribute("name") == "emailaddress1").Attribute("width") == "333", "resize selected column");
        Check(Cells(resized).SequenceEqual(Cells(Edit(EditOperation.Add, "fullname"))), "resize preserves column order");
        Check(Edit(EditOperation.Add, "telephone1", view: Sample(fetch: Fetch.Replace("<fetch>", "<fetch distinct='true'>"))).Status == "Skipped", "reject distinct query");
        Check(Edit(EditOperation.Add, "telephone1", view: Sample(fetch: Fetch.Replace("<fetch>", "<fetch aggregate='true'>"))).Status == "Skipped", "reject aggregate query");
        Check(Edit(EditOperation.Add, "telephone1", view: Sample(layout: "<grid>")).Status == "Skipped", "reject malformed layout");
        Check(Edit(EditOperation.Add, "telephone1", view: Sample(fetch: "<!DOCTYPE fetch [<!ENTITY e SYSTEM 'file:///C:/secret'>]><fetch>&e;</fetch>")).Status == "Skipped", "reject external entities");
        var locked = Sample(); locked.Customizable = false;
        Check(Edit(EditOperation.Add, "telephone1", view: locked).Status == "Skipped", "reject non-customizable view");
        Check(Edit(EditOperation.Move, "emailaddress1", position: 100).Changed && Cells(Edit(EditOperation.Move, "emailaddress1", position: 100)).Last() == "emailaddress1", "clamp move to last");
        TestWriteBatch();
        TestTemplate();
        TestReleaseFeatures();
        Console.WriteLine(count + " tests passed.");
    }

    private static void TestReleaseFeatures()
    {
        var template = new TemplateFile { EntityName = "contact", Mode = TemplateMode.ReplaceExact, KeepExistingWidths = false,
            Columns = new List<TemplateColumn> { new TemplateColumn { LogicalName = "fullname", Width = 250 },
                new TemplateColumn { LogicalName = "telephone1", Width = 90 } } };
        var templatePath = Path.Combine(Path.GetTempPath(), "BulkViewTemplate-test-" + Guid.NewGuid().ToString("N") + ".xml");
        var resultsPath = Path.Combine(Path.GetTempPath(), "BulkViewResults-test-" + Guid.NewGuid().ToString("N") + ".csv");
        try
        {
            template.SaveNew(templatePath);
            var saved = TemplateFile.Load(templatePath, "contact", new[] { "fullname", "telephone1", "emailaddress1" });
            Check(saved.Mode == TemplateMode.ReplaceExact && !saved.KeepExistingWidths &&
                saved.Columns.Select(x => x.LogicalName).SequenceEqual(new[] { "fullname", "telephone1" }) &&
                saved.Columns.Select(x => x.Width).SequenceEqual(new[] { 250, 90 }), "portable template round-trip preserves order, widths, mode");
            bool rejected = false;
            try { TemplateFile.Load(templatePath, "account", new[] { "fullname", "telephone1" }); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "template rejects wrong entity");
            rejected = false;
            try { TemplateFile.Load(templatePath, "contact", new[] { "fullname" }); } catch (InvalidDataException) { rejected = true; }
            Check(rejected, "template rejects missing schema fields");
            rejected = false;
            try { template.SaveNew(templatePath); } catch (IOException) { rejected = true; }
            Check(rejected, "template does not overwrite existing file");
            var original = Sample();
            var result = ViewXmlEditor.PreviewTemplate(original, template.Columns, template.Mode, template.KeepExistingWidths, "contactid", "fullname");
            var comparison = LayoutComparison.Create(original.LayoutXml, result.LayoutXml);
            Check(comparison.Before.Any(x => x.Name == "emailaddress1" && x.Change == "Removed") &&
                comparison.After.Any(x => x.Name == "telephone1" && x.Change == "Added"), "layout comparison identifies added and removed fields");
            Check(comparison.After.Any(x => x.Name == "fullname" && x.Change == "Resized"), "layout comparison identifies resized fields");
            var move = Edit(EditOperation.Move, "emailaddress1", position: 0);
            Check(LayoutComparison.Create(original.LayoutXml, move.LayoutXml).After.Any(x => x.Name == "emailaddress1" && x.Change == "Moved"),
                "layout comparison identifies moved fields");
            Check(ResultExport.Csv("a,b\"c") == "\"a,b\"\"c\"", "CSV quoting handles commas and quotes");
            Check(ResultExport.Csv(" =1+1") == "\"' =1+1\"", "CSV neutralizes formula-like values");
            ResultExport.SaveNew(resultsPath, new[] { new ResultRow { ViewName = "A, B", ViewType = "savedquery", EntityName = "contact",
                Status = "Applied", Detail = "Verified" } });
            var csv = File.ReadAllText(resultsPath);
            Check(csv.Contains("View name,View type,Entity,Status,Result") && csv.Contains("\"A, B\",\"savedquery\",\"contact\",\"Applied\",\"Verified\"") &&
                !csv.Contains("<fetch"), "result export contains readable operation fields, no view XML");
            rejected = false;
            try { ResultExport.SaveNew(resultsPath, new ResultRow[0]); } catch (IOException) { rejected = true; }
            Check(rejected, "result export does not overwrite existing file");
        }
        finally
        {
            if (File.Exists(templatePath)) File.Delete(templatePath);
            if (File.Exists(resultsPath)) File.Delete(resultsPath);
        }
    }

    private static void TestTemplate()
    {
        var names = new[] { "fullname", "eventdate", "company", "statuscode", "createdon", "activity", "region",
            "management", "ownerid", "department", "description", "incidentdescription", "technicaldetails", "station", "stationtext" };
        var template = names.Select(n => new TemplateColumn { LogicalName = n, Width = 180 }).ToList();
        var exact = ViewXmlEditor.PreviewTemplate(Sample(), template, TemplateMode.ReplaceExact, true, "contactid", "fullname");
        Check(exact.Changed && Cells(exact).SequenceEqual(names) && Cells(exact).Length == 15, "exact ordered 15-column template");
        var oldEntity = XElement.Parse(Fetch).Element("entity");
        var newEntity = XElement.Parse(exact.FetchXml).Element("entity");
        Check(XNode.DeepEquals(oldEntity.Element("order"), newEntity.Element("order")) &&
            XNode.DeepEquals(oldEntity.Element("filter"), newEntity.Element("filter")) &&
            XNode.DeepEquals(oldEntity.Element("link-entity"), newEntity.Element("link-entity")),
            "template preserves view-specific sorting, filter and link entities");
        Check(newEntity.Elements("attribute").Any(a => (string)a.Attribute("name") == "emailaddress1") &&
            !Cells(exact).Contains("emailaddress1"), "extra display column removed without deleting existing projection");
        Check((string)XElement.Parse(exact.LayoutXml).Descendants("cell").First().Attribute("width") == "200",
            "template keeps existing width when requested");
        var fixedWidth = ViewXmlEditor.PreviewTemplate(Sample(), template, TemplateMode.ReplaceExact, false, "contactid", "fullname");
        Check(XElement.Parse(fixedWidth.LayoutXml).Descendants("cell").All(a => (string)a.Attribute("width") == "180"),
            "template standardizes all widths when requested");
        var secondFetch = Fetch.Replace("attribute='fullname'/><filter", "attribute='emailaddress1'/><filter").Replace("value='0'", "value='1'");
        var another = ViewXmlEditor.PreviewTemplate(Sample(fetch: secondFetch), template, TemplateMode.ReplaceExact, true, "contactid", "fullname");
        Check(another.Changed && Cells(another).SequenceEqual(names) &&
            XNode.DeepEquals(XElement.Parse(secondFetch).Element("entity").Element("filter"), XElement.Parse(another.FetchXml).Element("entity").Element("filter")) &&
            XNode.DeepEquals(XElement.Parse(secondFetch).Element("entity").Element("order"), XElement.Parse(another.FetchXml).Element("entity").Element("order")),
            "same ordered template applied to second view with different query");
        var repeat = ViewXmlEditor.PreviewTemplate(Sample(fetch: exact.FetchXml, layout: exact.LayoutXml), template, TemplateMode.ReplaceExact, true, "contactid", "fullname");
        Check(repeat.Status == "Unchanged", "exact template is idempotent");
        var appendCols = new[] { "emailaddress1", "telephone1", "createdon" }.Select(n => new TemplateColumn { LogicalName = n }).ToList();
        var appended = ViewXmlEditor.PreviewTemplate(Sample(), appendCols, TemplateMode.AppendMissing, true, "contactid", "fullname");
        Check(appended.Changed && Cells(appended).SequenceEqual(new[] { "fullname", "emailaddress1", "parent.name", "telephone1", "createdon" }),
            "bulk append missing columns without changing old order");
        var removeCols = new[] { "emailaddress1", "missing" }.Select(n => new TemplateColumn { LogicalName = n }).ToList();
        var removed = ViewXmlEditor.PreviewTemplate(Sample(), removeCols, TemplateMode.RemoveSelected, true, "contactid", "fullname");
        Check(removed.Changed && Cells(removed).SequenceEqual(new[] { "fullname", "parent.name" }) && removed.FetchXml == Fetch,
            "bulk remove selected columns only");
        var protectedCols = new[] { new TemplateColumn { LogicalName = "fullname" }, new TemplateColumn { LogicalName = "emailaddress1" } };
        Check(ViewXmlEditor.PreviewTemplate(Sample(), protectedCols, TemplateMode.RemoveSelected, true, "contactid", "fullname").Status == "Skipped",
            "bulk removal protects primary/navigation field");
        Check(ViewXmlEditor.PreviewTemplate(Sample(), new TemplateColumn[0], TemplateMode.ReplaceExact, true, "contactid", "fullname").Status == "Skipped",
            "reject empty template");
        Check(ViewXmlEditor.PreviewTemplate(Sample(), template.Skip(1), TemplateMode.ReplaceExact, true, "contactid", "fullname").Status == "Skipped",
            "exact replacement cannot silently remove navigation field");
        Check(ViewXmlEditor.PreviewTemplate(Sample(), template.Concat(template.Take(1)), TemplateMode.ReplaceExact, true, "contactid", "fullname").Status == "Skipped",
            "reject duplicate columns");
        var distinctFetch = Fetch.Replace("<fetch>", "<fetch distinct='true'>");
        Check(ViewXmlEditor.PreviewTemplate(Sample(fetch: distinctFetch), template, TemplateMode.ReplaceExact, true, "contactid", "fullname").Status == "Skipped",
            "distinct view cannot gain unprojected attributes automatically");
        var distinctLayoutOnly = ViewXmlEditor.PreviewTemplate(Sample(fetch: distinctFetch), protectedCols, TemplateMode.ReplaceExact, true, "contactid", "fullname");
        Check(distinctLayoutOnly.Changed && distinctLayoutOnly.FetchXml == distinctFetch && Cells(distinctLayoutOnly).SequenceEqual(new[] { "fullname", "emailaddress1" }),
            "distinct view can use safe layout-only template");
        var cellMeta = Layout.Replace("name='fullname' width='200'", "name='fullname' width='200' disableSorting='1'");
        var preserved = ViewXmlEditor.PreviewTemplate(Sample(layout: cellMeta), template, TemplateMode.ReplaceExact, false, "contactid", "fullname");
        Check((string)XElement.Parse(preserved.LayoutXml).Descendants("cell").First().Attribute("disableSorting") == "1",
            "preserve existing cell presentation attributes");
    }

    private static void TestWriteBatch()
    {
        var org = Guid.NewGuid();
        var source = Sample();
        source.Id = Guid.NewGuid();
        source.RecordType = "savedquery";
        source.Name = "Test view";
        var preview = Edit(EditOperation.Add, "telephone1", view: source);
        var batch = ChangeBatch.FromPreview(org, "contact", new[] { preview });
        var path = Path.Combine(Path.GetTempPath(), "BulkViewColumnEditor-test-" + Guid.NewGuid().ToString("N") + ".xml");
        var blockedPath = Path.Combine(Path.GetTempPath(), "BulkViewColumnEditor-test-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            var store = new FakeStore(org, source, path);
            var results = ChangeBatchRunner.Apply(store, batch, path);
            Check(File.Exists(path) && store.BackupWasPresent, "backup exists before first update");
            Check(results.Single().Status == "Applied" && store.Writes == 1, "apply and verify intended change");
            var loaded = ChangeBatch.Load(path);
            Check(loaded.OrganizationId == org && loaded.Changes.Count == 1 &&
                loaded.Changes[0].OriginalFetch == source.FetchXml && loaded.Changes[0].ProposedLayout == preview.LayoutXml,
                "backup round-trip retains original and proposed definitions");
            var restored = ChangeBatchRunner.Restore(store, loaded);
            Check(restored.Single().Status == "Restored" && store.Writes == 2 &&
                ChangeBatch.XmlMatch(store.Current.FetchXml, source.FetchXml) &&
                ChangeBatch.XmlMatch(store.Current.LayoutXml, source.LayoutXml), "restore exact original view");
            var already = ChangeBatchRunner.Restore(store, loaded);
            Check(already.Single().Status == "Unchanged" && store.Writes == 2, "repeat restore is idempotent");
            var wrong = new FakeStore(Guid.NewGuid(), source, path);
            bool rejected = false; try { ChangeBatchRunner.Restore(wrong, loaded); } catch (InvalidOperationException) { rejected = true; }
            Check(rejected && wrong.Writes == 0, "reject backup for another organization");
            var stale = new FakeStore(org, source, blockedPath);
            stale.Current.LayoutXml = source.LayoutXml.Replace("width='200'", "width='250'");
            var conflict = ChangeBatchRunner.Apply(stale, batch, blockedPath);
            Check(conflict.Single().Status == "Conflict" && stale.Writes == 0, "do not overwrite stale preview");
            rejected = false; try { ChangeBatchRunner.Apply(stale, batch, blockedPath); } catch (IOException) { rejected = true; }
            Check(rejected && stale.Writes == 0, "existing backup is never overwritten, no writes");
            store.Current.LayoutXml = preview.LayoutXml.Replace("width=\"150\"", "width=\"220\"");
            store.Current.FetchXml = preview.FetchXml;
            var rollbackConflict = ChangeBatchRunner.Restore(store, loaded);
            Check(rollbackConflict.Single().Status == "Conflict" && store.Writes == 2, "rollback preserves later external edits");
            Check(ChangeBatch.XmlMatch("<grid a='1' b='2'><row /></grid>", "<grid b='2' a='1'>\n<row/>\n</grid>"),
                "structural comparison tolerates XML formatting and attribute order");
            Check(!ChangeBatch.XmlMatch("<grid><cell name='a'/><cell name='b'/></grid>", "<grid><cell name='b'/><cell name='a'/></grid>"),
                "structural comparison detects changed cell order");
            var invalid = new FakeStore(org, source, path);
            invalid.Current.Customizable = false;
            Check(ChangeBatchRunner.Restore(invalid, loaded).Single().Status == "Skipped" && invalid.Writes == 0,
                "do not restore non-customizable view");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
            if (File.Exists(blockedPath)) File.Delete(blockedPath);
        }
    }

    private sealed class FakeStore : IViewStore
    {
        private readonly Guid id;
        private readonly string backup;
        public ViewDefinition Current { get; }
        public int Writes { get; private set; }
        public bool BackupWasPresent { get; private set; }
        public FakeStore(Guid id, ViewDefinition source, string backup)
        {
            this.id = id; this.backup = backup;
            Current = new ViewDefinition { Id = source.Id, RecordType = source.RecordType, Name = source.Name,
                EntityName = source.EntityName, Customizable = source.Customizable, FetchXml = source.FetchXml, LayoutXml = source.LayoutXml };
        }
        public Guid GetOrganizationId() => id;
        public ViewDefinition GetLatest(ViewChange change) => Current;
        public void UpdateDefinition(ViewDefinition current, string fetchXml, string layoutXml)
        {
            BackupWasPresent = File.Exists(backup);
            if (!BackupWasPresent) throw new InvalidOperationException("Backup is missing.");
            Writes++;
            Current.FetchXml = fetchXml;
            Current.LayoutXml = layoutXml;
        }
    }
}
