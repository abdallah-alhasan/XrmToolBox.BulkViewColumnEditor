# Bulk View Column Editor

An XrmToolBox plugin for bulk adding, removing, repositioning and resizing columns across Dynamics 365 views without replacing existing layouts, filters or sorting.

**Development status:** v0.3.0, ordered-template development build. The read-only preview was exercised in Dynamics 365 CE 9.1 on-premises; the write-back and restore workflows require live DEV validation before public release.

## Features

- Load entity and attribute metadata, active public and accessible personal views.
- Build an ordered multicolumn template with searchable field selection, multiselect, per-column widths, move up/down, and ordered list paste.
- Replace exact layouts, append missing columns, or remove multiple columns across selected views simultaneously.
- Preview template and single-column add, remove, move and resize operations.
- Compare original and proposed FetchXML and LayoutXML.
- Skip unsupported or non-customizable views.
- Preserve filters, sorting, existing relationships and unchanged layout cells.
- Require a new XML backup before any updates.
- Check the latest saved definition before every write; stop an individual update if it has changed since preview.
- Verify updates, report individual outcomes, and restore from a backup only when the current definition matches the proposed definition.
- Save system views without automatic publication; explicit entity publication includes a warning about unrelated customizations.

## Important limitations

- Do not use against production until the change and restore workflows have been verified in a test environment.
- System view publication affects all pending customizations for the selected entity. Personal views can change immediately.
- Stale-definition checks are best effort, not an atomic lock. Coordinate with other customizers.
- Backups contain CRM view configuration; keep them in an appropriate secure location and never commit them to source control.
- Aggregate and special system views require individual review. Distinct views may use layout-only templates, but adding new FetchXML projections is skipped.

See [development and validation](docs/development.md) for build instructions and the integration test checklist.

## Author and license

Abdallah Alhasan. Licensed under the [MIT License](LICENSE).
