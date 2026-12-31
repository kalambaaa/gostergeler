# Builds Göstergeler.exe with the C# compiler that ships with Windows; nothing to install.
param([string]$Out = (Join-Path $PSScriptRoot 'Göstergeler.exe'))
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = 'PresentationCore.dll', 'PresentationFramework.dll', 'WindowsBase.dll' | ForEach-Object { "/r:$fw\WPF\$_" }
$refs += "/r:$fw\System.Xaml.dll", "/r:$fw\System.Web.Extensions.dll"
$icon = Join-Path $PSScriptRoot 'logo\gostergeler.ico'
$src = Get-ChildItem (Join-Path $PSScriptRoot 'src\*.cs') | ForEach-Object { $_.FullName }
& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ "/win32icon:$icon" "/out:$Out" $refs $src
exit $LASTEXITCODE