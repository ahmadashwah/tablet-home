# Builds and runs the checks in tests.cs. Does not touch settings.txt or TabletHome.exe.
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$exe = Join-Path $env:TEMP ("TabletHomeTests-" + [Guid]::NewGuid().ToString("N") + ".exe")
& "$fw\csc.exe" /nologo /target:exe /platform:x64 /main:TabletHome.Tests /out:"$exe" `
  /lib:"$fw\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:"$fw\System.Xaml.dll" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Web.Extensions.dll `
  /r:UIAutomationTypes.dll /r:UIAutomationClient.dll "$PSScriptRoot\TabletHome.cs" "$PSScriptRoot\trackpad\Trackpad.cs" "$PSScriptRoot\tests.cs"
$code = $LASTEXITCODE
if ($code -eq 0) { & $exe; $code = $LASTEXITCODE; Remove-Item $exe }
exit $code
