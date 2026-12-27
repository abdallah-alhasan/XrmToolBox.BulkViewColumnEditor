using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xrm.Sdk;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;

namespace BulkViewColumnEditor
{
    internal sealed class FieldChoice
    {
        public string LogicalName { get; set; }
        public string Label { get; set; }
        public override string ToString() => Label + " (" + LogicalName + ")";
    }

    internal sealed class EntityViews
    {
        public string EntityName { get; set; }
        public string PrimaryId { get; set; }
        public string PrimaryName { get; set; }
        public List<FieldChoice> Fields { get; set; }
        public List<ViewDefinition> Views { get; set; }
        public string PersonalViewWarning { get; set; }
    }

    internal sealed class CrmViewRepository : IViewStore
    {
        private readonly IOrganizationService service;
        public CrmViewRepository(IOrganizationService service)
        {
            this.service = service ?? throw new ArgumentNullException(nameof(service));
        }

        public List<FieldChoice> LoadEntities()
        {
            var response = (RetrieveAllEntitiesResponse)service.Execute(new RetrieveAllEntitiesRequest
            {
                EntityFilters = EntityFilters.Entity,
                RetrieveAsIfPublished = false
            });
            return response.EntityMetadata
                .Where(e => !string.IsNullOrEmpty(e.LogicalName) && e.IsIntersect != true)
                .Select(e => new FieldChoice { LogicalName = e.LogicalName, Label = LabelOf(e.DisplayName, e.LogicalName) })
                .OrderBy(e => e.Label, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        public EntityViews LoadViews(string entityName)
        {
            var meta = ((RetrieveEntityResponse)service.Execute(new RetrieveEntityRequest
            {
                LogicalName = entityName, EntityFilters = EntityFilters.Entity | EntityFilters.Attributes,
                RetrieveAsIfPublished = false
            })).EntityMetadata;
            var fields = meta.Attributes.Where(a => a.IsValidForRead == true && string.IsNullOrEmpty(a.AttributeOf) &&
                a.AttributeType != AttributeTypeCode.Virtual && a.AttributeType != AttributeTypeCode.PartyList)
                .Select(a => new FieldChoice { LogicalName = a.LogicalName, Label = LabelOf(a.DisplayName, a.LogicalName) })
                .OrderBy(a => a.Label, StringComparer.CurrentCultureIgnoreCase).ToList();

            var result = new EntityViews
            {
                EntityName = entityName, PrimaryId = meta.PrimaryIdAttribute, PrimaryName = meta.PrimaryNameAttribute,
                Fields = fields, Views = ReadViews("savedquery", entityName)
            };
            try { result.Views.AddRange(ReadViews("userquery", entityName)); }
            catch (System.ServiceModel.FaultException<OrganizationServiceFault> ex)
            {
                result.PersonalViewWarning = "Personal views could not be loaded: " + ex.Message;
            }
            return result;
        }

        private List<ViewDefinition> ReadViews(string type, string entityName)
        {
            var query = new QueryExpression(type)
            {
                ColumnSet = new ColumnSet("name", "fetchxml", "layoutxml"),
                PageInfo = new PagingInfo { Count = 500, PageNumber = 1 }
            };
            if (type == "savedquery") query.ColumnSet.AddColumn("iscustomizable");
            query.Criteria.AddCondition("returnedtypecode", ConditionOperator.Equal, entityName);
            query.Criteria.AddCondition("querytype", ConditionOperator.Equal, 0);
            query.Criteria.AddCondition("statecode", ConditionOperator.Equal, 0);
            query.AddOrder("name", OrderType.Ascending);
            query.AddOrder(type + "id", OrderType.Ascending);
            var results = new List<ViewDefinition>();
            while (true)
            {
                var page = type == "savedquery"
                    ? ((RetrieveUnpublishedMultipleResponse)service.Execute(new RetrieveUnpublishedMultipleRequest { Query = query })).EntityCollection
                    : service.RetrieveMultiple(query);
                foreach (var view in page.Entities)
                {
                    var custom = view.GetAttributeValue<BooleanManagedProperty>("iscustomizable");
                    results.Add(new ViewDefinition
                    {
                        Id = view.Id, Name = view.GetAttributeValue<string>("name") ?? view.Id.ToString(),
                        RecordType = type, EntityName = entityName,
                        FetchXml = view.GetAttributeValue<string>("fetchxml"),
                        LayoutXml = view.GetAttributeValue<string>("layoutxml"),
                        Customizable = custom == null || custom.Value
                    });
                }
                if (!page.MoreRecords) break;
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = page.PagingCookie;
            }
            return results;
        }

        public Guid GetOrganizationId() => ((WhoAmIResponse)service.Execute(new WhoAmIRequest())).OrganizationId;

        public ViewDefinition GetLatest(ViewChange change)
        {
            var columns = new ColumnSet("name", "fetchxml", "layoutxml", "returnedtypecode", "querytype", "statecode");
            Entity view;
            if (change.Type == "savedquery")
            {
                columns.AddColumn("iscustomizable");
                view = ((RetrieveUnpublishedResponse)service.Execute(new RetrieveUnpublishedRequest
                { Target = new EntityReference(change.Type, change.Id), ColumnSet = columns })).Entity;
            }
            else if (change.Type == "userquery") view = service.Retrieve(change.Type, change.Id, columns);
            else throw new InvalidOperationException("Unsupported view type.");
            var custom = view.GetAttributeValue<BooleanManagedProperty>("iscustomizable");
            return new ViewDefinition
            {
                Id = view.Id, RecordType = view.LogicalName, Name = view.GetAttributeValue<string>("name"),
                EntityName = view.GetAttributeValue<string>("returnedtypecode"), FetchXml = view.GetAttributeValue<string>("fetchxml"),
                LayoutXml = view.GetAttributeValue<string>("layoutxml"), Customizable = (custom == null || custom.Value) &&
                    view.GetAttributeValue<OptionSetValue>("statecode")?.Value == 0 && view.Contains("querytype") && view.GetAttributeValue<int>("querytype") == 0
            };
        }

        public void UpdateDefinition(ViewDefinition current, string fetchXml, string layoutXml)
        {
            var update = new Entity(current.RecordType, current.Id);
            if (!ChangeBatch.XmlMatch(current.FetchXml, fetchXml)) update["fetchxml"] = fetchXml;
            if (!ChangeBatch.XmlMatch(current.LayoutXml, layoutXml)) update["layoutxml"] = layoutXml;
            if (update.Attributes.Count > 0) service.Update(update);
        }

        public void PublishEntity(string entityName)
        {
            if (!ChangeBatch.ValidLogicalName(entityName)) throw new ArgumentException("Invalid entity logical name.");
            var parameter = new System.Xml.Linq.XElement("importexportxml",
                new System.Xml.Linq.XElement("entities", new System.Xml.Linq.XElement("entity", entityName)));
            service.Execute(new PublishXmlRequest { ParameterXml = parameter.ToString(System.Xml.Linq.SaveOptions.DisableFormatting) });
        }

        private static string LabelOf(Label label, string fallback) =>
            label?.UserLocalizedLabel?.Label ?? fallback;
    }
}
