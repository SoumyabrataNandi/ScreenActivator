# Builds ScreenActivator.exe using the C# compiler bundled with Windows (.NET Framework 4.x).
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
& $csc /nologo /target:winexe /optimize+ /out:"$PSScriptRoot\ScreenActivator.exe" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll "$PSScriptRoot\ScreenActivator.cs"
if ($LASTEXITCODE -eq 0) { Write-Host "Built $PSScriptRoot\ScreenActivator.exe" }
