# Release checklist

## Completion gates

- Confirm the final candidate loads without a CRM connection and prompts on Load entities.
- Verify ordered replacement, bulk append/remove, original filters/sorting, backups, conditional restore and publication on a disposable CRM development environment.
- Verify the saved-template round trip, wrong-entity/missing-field rejection, visual before/after panels and CSV export.
- Repeat the integration checks against Dynamics 365 Online, and test supported XrmToolBox versions and resizing.
- Review changes and merge the reviewed pull request into main. Keep CRM environment data and backups outside version control.
- Confirm the repository owner is authorized to release the source code. The repository is public; confirm the icon URL resolves on main after merging.
- Confirm assembly/project version and release notes match the approved public release. The candidate is 1.0.0.
- Verify that the NuGet package ID and version are available. Run the local automated build, tests and package validation. Public CI is supplementary; do not increase spending limits or use paid resources.
- Publish the verified package to NuGet.org only with explicit approval. After it is indexed, register the NuGet package ID in the XrmToolBox portal and await validation.

## Package layout

The package is produced locally by `scripts/pack.ps1` after a Release build. It contains exactly one plugin DLL under `lib/net48/Plugins/`, an embedded icon, README and MIT license metadata. The NuGet package declares the minimum **XrmToolBox** host version, not the development SDK package.

GitHub Actions validates builds, tests and packaging only on public repositories using a standard runner, without uploading artifacts or publishing to NuGet. Local validation is the release fallback.

Official guidance:
- https://www.xrmtoolbox.com/documentation/for-developers/deploy-your-plugin-in-plugins-store/
- https://www.xrmtoolbox.com/documentation/for-developers/deploy-your-plugin-in-plugins-store/plugin-validation-check-list/
