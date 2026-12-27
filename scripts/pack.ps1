param(
    [string] $XrmToolBoxHome,
    [string[]] $AdditionalMSBuildArgs = @()
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/BulkViewColumnEditor/BulkViewColumnEditor.csproj'
$dll = Join-Path $root 'src/BulkViewColumnEditor/bin/Release/net48/AbdallahAlhasan.BulkViewColumnEditor.dll'
$nuspec = Join-Path $root 'packaging/AbdallahAlhasan.BulkViewColumnEditor.nuspec'
$output = Join-Path $root 'artifacts'
if (!(Test-Path -LiteralPath $dll)) { throw 'Build the Release solution before packaging.' }
$version = [Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString(3)
$projectVersion = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
if ($projectVersion -ne $version) { throw "Project version ($projectVersion) differs from built DLL ($version)." }
$arguments = @('pack', $project, '-c', 'Release', '--no-build', '--no-restore', '-o', $output,
    "-p:NuspecFile=$nuspec", "-p:NuspecBasePath=$root", "-p:NuspecProperties=version=$version")
if ($XrmToolBoxHome) { $arguments += "-p:XrmToolBoxHome=$XrmToolBoxHome" }
$arguments += $AdditionalMSBuildArgs
& dotnet @arguments
if ($LASTEXITCODE -ne 0) { throw "dotnet pack failed ($LASTEXITCODE)." }
$package = Join-Path $output "AbdallahAlhasan.BulkViewColumnEditor.$version.nupkg"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($package)
try {
    $entries = $zip.Entries | ForEach-Object FullName
    $required = @('lib/net48/Plugins/AbdallahAlhasan.BulkViewColumnEditor.dll', 'icon.png', 'README.md')
    foreach ($entry in $required) {
        if ($entries -notcontains $entry) { throw "Missing package entry: $entry" }
    }
    if (($entries | Where-Object { $_ -like '*.dll' }).Count -ne 1) { throw 'Package must contain exactly one plugin DLL, no host dependencies.' }
    $manifest = $zip.Entries | Where-Object { $_.FullName -like '*.nuspec' } | Select-Object -First 1
    $reader = [IO.StreamReader]::new($manifest.Open())
    try { $manifestXml = [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
    $metadata = $manifestXml.package.metadata
    if ($metadata.version -ne $version -or $metadata.id -ne 'AbdallahAlhasan.BulkViewColumnEditor' -or
        $metadata.dependencies.group.dependency.id -ne 'XrmToolBox') { throw 'Unexpected package metadata.' }
}
finally { $zip.Dispose() }
Write-Output "Validated package: $package"
