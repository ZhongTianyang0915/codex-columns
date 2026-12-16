param([switch]$Check)
$ErrorActionPreference='Stop'
$dest=Join-Path $env:LOCALAPPDATA 'CodexColumnsPublic'
if($Check){$dest=Join-Path $env:TEMP ('ColumnsTest-'+[guid]::NewGuid())}
elseif(Get-Process Columns -ErrorAction SilentlyContinue){Write-Host 'Close the existing Columns window first.';exit 1}
New-Item -ItemType Directory -Path $dest -Force|Out-Null
foreach($file in 'Host.cs','Launch.ps1','MatrixColumns.ico'){Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $dest -Force}
Set-Location $dest
foreach($file in @('Launch.ps1')){[void][scriptblock]::Create((Get-Content $file -Raw))}
$wpf="$env:windir\Microsoft.NET\Framework64\v4.0.30319\WPF"
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /reference:"$wpf\UIAutomationClient.dll" /reference:"$wpf\UIAutomationTypes.dll" /reference:"$wpf\WindowsBase.dll" /win32icon:MatrixColumns.ico /out:Columns.exe Host.cs
if($LASTEXITCODE){throw 'Compilation failed'}
if($Check){
 $p=Start-Process .\Columns.exe -ArgumentList '--check' -Wait -PassThru -WindowStyle Hidden
 if($p.ExitCode -or !(Test-Path test-layout.txt)){throw 'Layout test failed'}
 Write-Host 'Build and layout checks passed.';exit 0
}
& .\Launch.ps1
