# Release checklist

## Completion gates

- Confirm the final candidate loads without a CRM connection and prompts on Load entities.
- Verify ordered replacement, bulk append/remove, original filters/sorting, backups, conditional restore and publication on a disposable CRM development environment.
- Verify the saved-template round trip, wrong-entity/missing-field rejection, visual before/after panels and CSV export.
- Repeat the integration checks against Dynamics 365 Online, and test supported XrmToolBox versions and resizing.
- Review changes and merge the reviewed pull request into main. Keep CRM environment data and backups outside version control.
- Confirm the repository and public icon URL are visible when ready to publish; the tool repository is private during development.
- Update the assembly/project version and release notes together for the approved public release.
- Check that the package ID is available and create/verify your NuGet publisher account. Run the automated build and package validation.
- Publish the verified package to NuGet.org only with explicit approval. After it is indexed, register the NuGet package ID in the XrmToolBox portal and await validation.

## Package layout

The package is produced locally by `scripts/pack.ps1` after a Release build. It contains exactly one plugin DLL under `lib/net48/Plugins/`, an embedded icon, README and MIT license metadata. The NuGet package declares the minimum **XrmToolBox** host version, not the development SDK package.

GitHub Actions validates builds, tests and packaging without publishing anything to NuGet or creating public releases.

Official guidance:
- https://www.xrmtoolbox.com/documentation/for-developers/deploy-your-plugin-in-plugins-store/
- https://www.xrmtoolbox.com/documentation/for-developers/deploy-your-plugin-in-plugins-store/plugin-validation-check-list/
