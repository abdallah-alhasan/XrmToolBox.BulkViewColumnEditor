# Development and validation

The first milestone is deliberately read-only. It loads metadata and active public and personal views (as permitted by the connected user), then computes and displays proposed XML changes without updating CRM.

## Build

Requirements: Visual Studio 2022 or a compatible MSBuild/.NET SDK, .NET Framework 4.8 developer pack, and the XrmToolBox SDK NuGet package.

From the repository root:

```powershell
dotnet build src/BulkViewColumnEditor/BulkViewColumnEditor.csproj -c Release
dotnet run --project tests/BulkViewColumnEditor.Tests/BulkViewColumnEditor.Tests.csproj -c Release
```

For offline development, reference an installed XrmToolBox directory instead of restoring its SDK:

```powershell
dotnet build src/BulkViewColumnEditor/BulkViewColumnEditor.csproj -c Release "-p:XrmToolBoxHome=C:\path\to\XrmToolBox"
```

Only copy the plugin DLL, not the CRM SDK or XrmToolBox dependencies, into an appropriate XrmToolBox plugin folder. Restart XrmToolBox and select **Bulk View Column Editor**.

## Integration test checklist

- Start XrmToolBox without a connection and open the tool.
- Click Load entities; select a supported test environment if prompted.
- Choose Contact and load views. Compare the list to active public and personal views accessible to the connected user.
- Select several views that have different columns and filters.
- Preview Add, Remove, Move and Resize. Compare the original and proposed XML.
- Confirm no CRM changes were made.
- Switch connections and confirm the old entity, view and preview data are cleared.

## Next milestone

Enable explicit write-back only after integration testing, with pre-change export, stale-view detection, clear permission/error reporting, and a distinct publish decision. No CRM update/publish operation exists in the current build. Special system views, distinct/aggregate queries and complex alias cases need dedicated compatibility validation.

Never store environment URLs, credentials, customer data or exported CRM definitions in this repository.
