$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
$fx=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
& "$fx\csc.exe" /nologo /platform:x64 /codepage:65001 /nowarn:0649 /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/r:$fx\WPF\WindowsBase.dll" "/r:$fx\WPF\UIAutomationClient.dll" "/r:$fx\WPF\UIAutomationTypes.dll" "/r:$fx\WPF\PresentationCore.dll" "/r:$fx\WPF\PresentationFramework.dll" "/r:$fx\System.Xaml.dll" /resource:Panel.xaml,Panel.xaml /utf8output /out:Tests.exe Tests.cs Cards.cs Features.cs Tracker.cs Settings.cs Popup.cs Charts.cs Shell.cs Device.cs MagicPods.cs Icons.cs SmoothLayer.cs
if($LASTEXITCODE){throw "Tests could not build"}
& ".\Tests.exe"
if($LASTEXITCODE){throw "Tests failed"}
