# Bulk View Column Editor

An XrmToolBox plugin for bulk adding, removing, repositioning and resizing columns across Dynamics 365 views without replacing existing layouts, filters or sorting.

**Development status:** v0.1.0, read-only preview milestone. No changes are saved or published to CRM yet.

## Features in this milestone

- Load entity and attribute metadata.
- Select multiple active public and accessible personal views.
- Preview add, remove, move and resize operations.
- Compare original and proposed FetchXML and LayoutXML.
- Safely skip unsupported or non-customizable views.
- Preserve filters, sorting, existing relationships and unchanged layout cells.

See [development and validation](docs/development.md) for build instructions, integration tests and the next milestone.

## Planned

Explicit write-back with a backup and stale-view checks, rollback, user-controlled publishing, compatibility testing, and NuGet/XrmToolBox Tool Library packaging.

## Author and license

Abdallah Alhasan. Licensed under the [MIT License](LICENSE).
