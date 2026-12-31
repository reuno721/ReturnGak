param([switch]$ProbeOnly,[switch]$NoTest,[string]$OutDir='dist')
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$ref = Join-Path ${env:ProgramFiles(x86)} 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if (-not (Test-Path -LiteralPath (Join-Path $ref 'PresentationFramework.dll'))) { throw 'Install the .NET Framework 4.8 developer pack.' }
$compiler = Join-Path (Split-Path (Get-Command dotnet.exe).Source) ('sdk\' + (& dotnet --version) + '\Roslyn\bincore\csc.dll')
$build = New-Item -Path 'build' -ItemType Directory -Force
$base = @('/nologo','/noconfig','/nostdlib+','/optimize+','/deterministic','/utf8output','/codepage:65001','/warn:4','/warnaserror+','/langversion:9','/platform:anycpu')
$base += 'mscorlib','System','System.Core','System.Runtime.Serialization','System.Web.Extensions','System.Xml','System.Drawing','System.Windows.Forms','System.Xaml','WindowsBase','PresentationCore','PresentationFramework' | ForEach-Object { '/r:'+(Join-Path $ref ($_+'.dll')) }
function Invoke-Compiler([string[]]$Inputs) {
    & dotnet $compiler @base @Inputs
    if($LASTEXITCODE -ne 0){throw 'Compilation failed.'}
}
if($ProbeOnly){
    Invoke-Compiler @('/target:exe','/out:build\Probe.exe','src\Signals.cs','tests\Probe.cs')
    return
}
$code = @(Get-ChildItem -LiteralPath 'src' -Filter '*.cs' | ForEach-Object { $_.FullName })
if(-not $NoTest){
    Invoke-Compiler (@('/target:exe','/main:ReturnBell.LiveCheck','/out:build\LiveCheck.exe','tests\LiveCheck.cs')+$code)
    Invoke-Compiler (@('/target:exe','/main:ReturnBell.Tests','/out:build\Tests.exe','tests\Tests.cs')+$code)
    & '.\build\Tests.exe'
    if($LASTEXITCODE -ne 0){ throw 'Tests failed.' }
}
& '.\tools\Icon.ps1'
$dist=New-Item -Path $OutDir -ItemType Directory -Force
$appName=([string][char]0xBCF5)+([char]0xADC0)+([char]0xAC01)
Invoke-Compiler (@('/target:winexe','/win32manifest:src\app.manifest','/win32icon:build\icon.ico',('/out:'+(Join-Path $dist.FullName ($appName+'.exe'))))+$code)
Get-Item -LiteralPath (Join-Path $dist ($appName+'.exe')) | Select-Object FullName,Length
