using System;
using System.Linq;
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
        Console.WriteLine(count + " tests passed.");
    }
}
