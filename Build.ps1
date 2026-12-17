param([switch]$Test,[string]$Destination,[switch]$ThemeOnly)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$cfg = @('/nologo','/platform:anycpu','/optimize+','/codepage:65001','/r:System.Core.dll','/r:System.Web.Extensions.dll','/r:System.Xml.dll','/r:System.IO.Compression.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll','/r:System.Xaml.dll',"/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll",'/win32manifest:app.manifest','/win32icon:Cherry.ico')
if ($ThemeOnly -and $Test) { throw 'Run the full test suite without -ThemeOnly.' }
if (!$ThemeOnly) { $cfg += '/resource:Builtins.zip,Builtins.zip' }
foreach($entry in 'Logo.png','Styles.xaml','Main.xaml'){$cfg += "/resource:$entry,$entry"}
$sources = (Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter '*.cs').Name
if($Test){
    & "$fx\csc.exe" @cfg '/main:CursorStudio.Validation' '/out:qa\Validation.exe' '/target:exe' @sources 'qa\Validation.cs'
    if($LASTEXITCODE -ne 0){throw 'QA compilation failed'}
    & '.\qa\Validation.exe'
    if($LASTEXITCODE -ne 0){throw 'QA failed'}
}else{
    if(-not $Destination){
        $Destination=Join-Path $PSScriptRoot 'bin'
        if($ThemeOnly){$Destination=Join-Path $Destination 'theme-only'}
    }
    if(-not (Test-Path -LiteralPath $Destination -PathType Container)){
        New-Item -ItemType Directory -Path $Destination | Out-Null
    }
    $name=Join-Path $Destination '樱桃光标.exe'
    & "$fx\csc.exe" @cfg '/main:CursorStudio.App' "/out:$name" '/target:winexe' @sources
    if($LASTEXITCODE -ne 0){throw 'Build failed'}
    Get-Item -LiteralPath $name | Select-Object FullName,Length
}
