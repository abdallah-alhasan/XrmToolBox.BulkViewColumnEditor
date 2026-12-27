# Bulk View Column Editor

An XrmToolBox plugin for bulk adding, removing, repositioning and resizing columns across Dynamics 365 views while preserving each view's filters, sorting and existing relationships.

**Version:** 1.0.0. Tested in a Dynamics 365 CE 9.1 on-premises development environment, including bulk updates, backup/restore, disconnected connection prompts and window resizing. Local validation passed 56 logic tests and 70 WinForms layout checks; hosted CI and live Dataverse Online integration remain unverified. Test in your own development environment before use.

## Features

- Load entity and attribute metadata, active public and accessible personal views.
- Build an ordered multicolumn template with searchable field selection, multiselect, per-column widths, move up/down, and ordered list paste.
- Replace exact layouts, append missing columns, or remove multiple columns across selected views simultaneously.
- Preview template and single-column add, remove, move and resize operations.
- Save and load portable templates (entity and ordered logical field names, widths and mode; no CRM credentials or view queries).
- Compare before and target layouts side by side, with added/removed/moved/resized indicators, or inspect the raw XML.
- Scroll the entire workspace at small window sizes, with horizontal scrolling only when needed and fully accessible template actions.
- Export preview and update/restore results to CSV.
- Skip unsupported or non-customizable views.
- Preserve filters, sorting, existing relationships and unchanged layout cells.
- Require a new XML backup before any updates.
- Check the latest saved definition before every write; stop an individual update if it has changed since preview.
- Verify updates, report individual outcomes, and restore from a backup only when the current definition matches the proposed definition.
- Save system views without automatic publication; explicit entity publication includes a warning about unrelated customizations.

## Quick start

1. Open Bulk View Column Editor in XrmToolBox and connect to a development organization.
2. Load entities, select a table, and load its views. Select only the views you intend to modify.
3. In **Column template**, choose Replace exact layout, Append missing columns, or Remove selected columns. Add and order the required fields and set their widths. Save the template if you need to reuse it.
4. Preview the changes and review the visual comparison and per-view status. No CRM updates occur during preview.
5. Select **Apply ready changes**, choose a new backup filename, and confirm the update. Review the results. Use **Restore backup** if a verified update must be reversed.
6. Publish system view changes separately, following your organization's release process. The built-in entity publication command affects all pending customizations for that entity.

## Important limitations

- Do not use against production until the change and restore workflows have been verified in a test environment.
- System view publication affects all pending customizations for the selected entity. Personal views can change immediately.
- Stale-definition checks are best effort, not an atomic lock. Coordinate with other customizers.
- Backups contain CRM view configuration; keep them in an appropriate secure location and never commit them to source control.
- Aggregate and special system views require individual review. Distinct views may use layout-only templates, but adding new FetchXML projections is skipped.

See [development and validation](https://github.com/abdallah-alhasan/XrmToolBox.BulkViewColumnEditor/blob/main/docs/development.md) for build instructions and the integration test checklist; [release preparation](https://github.com/abdallah-alhasan/XrmToolBox.BulkViewColumnEditor/blob/main/docs/release.md) explains local NuGet packaging and approval gates.

## Author and license

Abdallah Alhasan. Licensed under the [MIT License](https://github.com/abdallah-alhasan/XrmToolBox.BulkViewColumnEditor/blob/main/LICENSE).

