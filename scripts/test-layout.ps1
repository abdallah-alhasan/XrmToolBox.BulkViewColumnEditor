param([Parameter(Mandatory = $true)][string] $XrmToolBoxHome)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$plugin = Join-Path $root 'src/BulkViewColumnEditor/bin/Release/net48/AbdallahAlhasan.BulkViewColumnEditor.dll'
if (!(Test-Path -LiteralPath $plugin)) { throw 'Build Release before testing layout.' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework C# compiler is required.' }
$output = Join-Path $root 'artifacts/UiLayoutSmokeTest.exe'
$source = Join-Path $PSScriptRoot 'UiLayoutSmokeTest.cs'
New-Item -ItemType Directory -Path (Split-Path -Parent $output) -Force | Out-Null
& $compiler /nologo /target:exe /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$output" $source
if ($LASTEXITCODE -ne 0) { throw 'Layout test compilation failed.' }
# Match the installed host's runtime and assembly bindings for its own DLLs.
# Do not copy connection settings, modify the host config, or publish this file.
$hostConfigPath = Join-Path $XrmToolBoxHome 'XrmToolBox.exe.config'
if (Test-Path -LiteralPath $hostConfigPath) {
    [xml] $hostConfig = Get-Content -LiteralPath $hostConfigPath -Raw
    [xml] $testConfig = '<configuration />'
    foreach ($node in $hostConfig.configuration.ChildNodes | Where-Object { $_.Name -in @('startup', 'runtime') }) {
        [void] $testConfig.DocumentElement.AppendChild($testConfig.ImportNode($node, $true))
    }
    $testConfig.Save($output + '.config')
}
& $output $plugin $XrmToolBoxHome
if ($LASTEXITCODE -ne 0) { throw 'Layout smoke test failed.' }
