[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'Install .NET Framework 4.8 for Windows x64.' }
$build = Join-Path $PSScriptRoot 'build'
New-Item -Path $build -ItemType Directory -Force | Out-Null
Push-Location -LiteralPath (Join-Path $PSScriptRoot 'src')
try {
    $options = @(
        '/nologo', '/platform:x64', '/optimize+', '/codepage:65001', '/win32icon:Qiye.ico',
        '/resource:Main.xaml,Main.xaml', '/resource:brand.png,brand.png', '/resource:folder.png,folder.png', '/resource:Qiye.ico,Qiye.ico',
        '/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Web.Extensions.dll','/r:System.Xaml.dll','/r:System.Windows.Forms.dll',
        "/r:$framework\WPF\WindowsBase.dll", "/r:$framework\WPF\PresentationCore.dll",
        "/r:$framework\WPF\PresentationFramework.dll"
    )
    $sources = @('I18n.cs','HotkeyHost.cs','App.cs','ShellPane.cs','Library.cs','Favorites.cs','Tabs.cs','FolderTree.cs')
    & $compiler @options /target:winexe "/out:$build\Qiye.exe" /main:Qiye.Entry @sources
    if ($LASTEXITCODE) { throw "Build failed ($LASTEXITCODE)" }
    Copy-Item -LiteralPath '..\LICENSE','..\README.md' -Destination $build
    if ($Test) {
        & $compiler @options /target:exe "/out:$build\Smoke.exe" /main:Qiye.Smoke @sources '..\tests\Smoke.cs'
        if ($LASTEXITCODE) { throw "Test build failed ($LASTEXITCODE)" }
        & "$build\Smoke.exe"
        if ($LASTEXITCODE) { throw 'Integration test failed' }
    }
    Write-Host "Built $build\Qiye.exe"
}
finally { Pop-Location }
