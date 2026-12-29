param([string]$Engine)
$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
if(!$Engine) {
    $env:CARGO_TARGET_DIR = Join-Path $PSScriptRoot "target"
    cargo build --release --locked --bin batteryhub-json --manifest-path Engine\Cargo.toml
    if($LASTEXITCODE){throw "Rust build failed"}
    $Engine=Join-Path $PSScriptRoot 'target\release\batteryhub-json.exe'
}
if(!(Test-Path -LiteralPath $Engine)){ throw "Missing reader" }
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$flags=@('/nologo','/utf8output','/platform:x64','/target:winexe','/optimize+','/codepage:65001','/warn:4','/win32manifest:app.manifest','/win32icon:app.ico',
"/r:$fx\WPF\WindowsBase.dll", "/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\PresentationFramework.dll","/r:$fx\System.Xaml.dll",
"/r:$fx\System.Web.Extensions.dll", "/r:$fx\System.Drawing.dll", "/r:$fx\System.Windows.Forms.dll",
"/r:$fx\WPF\UIAutomationClient.dll","/r:$fx\WPF\UIAutomationTypes.dll",
'/resource:Panel.xaml,Panel.xaml',("/resource:"+$Engine+",Engine.exe"),'/out:ChargeBar.exe','App.cs','Shell.cs','Popup.cs','Device.cs','MagicPods.cs','Icons.cs','SmoothLayer.cs','Cards.cs','Features.cs','Tracker.cs','Settings.cs','Charts.cs')
& "$fx\csc.exe" @flags
if($LASTEXITCODE){throw "C# build failed"}
