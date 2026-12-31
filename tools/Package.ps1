param([string]$OutDir='dist')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
if(-not [IO.Path]::IsPathRooted($OutDir)){$OutDir=Join-Path $root $OutDir}
$exe=Get-Item -LiteralPath (Join-Path $OutDir '복귀각.exe')
$version=([version]$exe.VersionInfo.FileVersion).ToString(3)
$files=@($exe.FullName)
$utf8=[Text.UTF8Encoding]::new($true)
foreach($name in '처음 사용하기.txt','Quick Start.txt'){
    $guide=[IO.File]::ReadAllText((Join-Path $root "docs\$name"),[Text.Encoding]::UTF8)
    if(-not (($guide -split "\r?\n",2)[0] -like "*$version*")){throw "Check guide version: $name"}
    $file=Join-Path $OutDir $name
    $text=($guide.TrimEnd() -replace '\r?\n',"`r`n")+"`r`n"
    if(-not [IO.File]::Exists($file) -or [IO.File]::ReadAllText($file) -cne $text){
        [IO.File]::WriteAllText($file,$text,$utf8)
    }
    $files+=$file
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dest=Join-Path $OutDir "ReturnGak-v$version-win.zip"
$tmp=$dest+'.'+[guid]::NewGuid().ToString('N')+'.tmp'
try {
    $archive=[IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create,[Text.Encoding]::UTF8)
    try {
        foreach($file in $files){
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                $archive,$file,[IO.Path]::GetFileName($file),[IO.Compression.CompressionLevel]::Optimal)
        }
    } finally {$archive.Dispose()}
    if([IO.File]::Exists($dest)){[IO.File]::Replace($tmp,$dest,[NullString]::Value)}
    else {[IO.File]::Move($tmp,$dest)}
} finally {if([IO.File]::Exists($tmp)){[IO.File]::Delete($tmp)}}
Get-FileHash -LiteralPath $dest -Algorithm SHA256
