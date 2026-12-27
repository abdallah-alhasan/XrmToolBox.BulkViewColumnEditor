# Development and validation

Version 1.0.0 is the first public release candidate. It includes portable templates, visual before/after comparison, CSV result export, ordered templates and explicitly confirmed CRM updates and backup-based restoration. Preview never writes to CRM.

## Build

Requirements: Visual Studio 2022 or compatible MSBuild/.NET SDK, .NET Framework 4.8 developer pack, and the XrmToolBox SDK NuGet package.

From the repository root:

```powershell
dotnet build BulkViewColumnEditor.sln -c Release
dotnet run --project tests/BulkViewColumnEditor.Tests/BulkViewColumnEditor.Tests.csproj -c Release
```

For local development without restoring the XrmToolBox SDK, reference an installed XrmToolBox directory:

```powershell
dotnet build BulkViewColumnEditor.sln -c Release "-p:XrmToolBoxHome=C:\path\to\XrmToolBox"
```

Copy only the plugin DLL, not the CRM SDK or XrmToolBox dependencies, into the appropriate XrmToolBox plugin folder. Close/restart the application before replacing the DLL.

For a disconnected WinForms layout smoke test using the installed XrmToolBox assemblies (no CRM calls):

```powershell
.\scripts\test-layout.ps1 -XrmToolBoxHome "C:\path\to\XrmToolBox"
```

The test covers large, short and narrow window sizes, enlarged fonts, shrinking and restoring the same window, template button bounds, both scroll directions, and usable result/comparison grids. Repeat the resize check inside the real XrmToolBox host.

## Live DEV validation checklist

1. Connect to a development environment. Open the tool and load entities, then load views.
2. Choose disposable test public views. In the Column template tab, use Replace exact layout, Append missing columns, or Remove selected columns. Add several fields or paste one display/logical name per line; reorder and set widths as necessary. The Clear template button clears the editor only. Preview the template; confirm each view's order, original filters and sorting, and no CRM changes.
3. Save the template to a new file, clear it, reload it, and review order, widths and mode. Use the Column comparison and Raw XML tabs; export preview results as a new CSV file.
4. Apply the ready change and select a **new** local backup filename. Verify a backup was created before the update and the tool reports Applied.
5. Confirm the system view's unpublished definition changed in the CRM customization editor, not the published app view. Reload the tool and preview the same operation; it should report Unchanged.
6. Restore the backup before publishing. Confirm Restored and verify the original definition is back.
7. If permitted and coordinated with all customizers, test explicit entity publication in a dedicated test environment. It publishes ALL pending customizations for the selected entity; otherwise publish manually using the team's release process.
8. Repeat with a disposable personal view. Personal views save immediately.
9. Check exact replacement, bulk append/remove, per-column widths, paste matching, single-column operations, existing columns, skipped views, shared personal views without edit rights, pagination and switching connections.
10. Verify backup restoration refuses another organization and refuses a view changed after the original update.
11. Test simulated failures with one or more views, and manually inspect any Verify status before retrying.

## Persistence rules

- System views are loaded with RetrieveUnpublishedMultiple and re-read with RetrieveUnpublished before each write. Personal views use the normal retrieve messages.
- Writes update only the XML properties that actually differ. Successful updates are re-read. There is no automatic publication.
- Conflict checks compare both XML definitions structurally and preserve newer edits. They are not an atomic concurrency lock.
- Backup files are created using CreateNew and flushed before any write calls; duplicate filenames abort the batch. The backup includes organization and view identifiers and both original and proposed definitions. Restore is intentionally conditional.
- Preserve the backup even if an update fails or the outcome is uncertain. A Verify status requires manual investigation.

Never store environment URLs, credentials, customer data or exported CRM definitions in this repository.
