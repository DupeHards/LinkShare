$ErrorActionPreference='Stop'
$f="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$f\csc.exe" /nologo /codepage:65001 /target:winexe /out:LinkShare.exe /r:"$f\WPF\PresentationFramework.dll" /r:"$f\WPF\PresentationCore.dll" /r:"$f\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Management.dll /r:System.Windows.Forms.dll LinkShare.cs
if($LASTEXITCODE){throw 'Compilation impossible'}
