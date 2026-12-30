# Builds TabletHome.exe with the compiler included in Windows.
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /win32manifest:"$PSScriptRoot\app.manifest" /out:"$PSScriptRoot\TabletHome.exe" `
  /lib:"$fw\WPF" /r:PresentationCore.dll /r:PresentationFramework.dll /r:WindowsBase.dll /r:"$fw\System.Xaml.dll" `
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:Microsoft.CSharp.dll /r:System.Web.Extensions.dll `
  /r:UIAutomationTypes.dll /r:UIAutomationClient.dll "$PSScriptRoot\TabletHome.cs" "$PSScriptRoot\trackpad\Trackpad.cs"
exit $LASTEXITCODE
