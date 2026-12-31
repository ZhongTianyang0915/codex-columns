param([switch]$Check,[switch]$Matrix,[switch]$Protect)
$ErrorActionPreference='Stop'
$dest=Join-Path $env:LOCALAPPDATA 'CodexColumnsPublic'
if($Check){$dest=Join-Path $env:TEMP ('ColumnsTest-'+[guid]::NewGuid())}
New-Item -ItemType Directory -Path $dest -Force|Out-Null
$frame=Join-Path $dest 'Columns.exe'
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf=Join-Path (Split-Path $compiler) 'WPF'
$launch=Join-Path $PSScriptRoot 'Launch.ps1'
[void][scriptblock]::Create([IO.File]::ReadAllText($launch))
$mutex=[Threading.Mutex]::new($false,'Local\CodexColumnsPublicLaunch')
$owned=$false
try{
    if(!$Check){
        try{$owned=$mutex.WaitOne(0)}catch [Threading.AbandonedMutexException]{$owned=$true}
        if(!$owned){return}
    }
    $running=Get-Process -Name Columns -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $frame} | Select-Object -First 1
    if(!$running){
        $sources=@('Host.cs','MultiWindow.cs','MultiNotify.cs','NotificationBridge.cs','notification-router.mjs','guard-session.mjs','scroll-guard.js','Quota.cs','QuotaModel.cs','MatrixColumns.ico')
        $rebuild=$Check -or !(Test-Path -LiteralPath $frame)
        foreach($name in $sources){
            $from=Join-Path $PSScriptRoot $name
            $to=Join-Path $dest $name
            if(!(Test-Path -LiteralPath $to) -or (Get-FileHash -LiteralPath $from).Hash -ne (Get-FileHash -LiteralPath $to).Hash){$rebuild=$true}
        }
        if($rebuild){
            if(!(Test-Path -LiteralPath $compiler)){throw 'The Windows .NET Framework x64 compiler is required.'}
            $temp=Join-Path $dest ('build-'+[guid]::NewGuid()+'.exe')
            $params=@('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',
                "/reference:$wpf\UIAutomationClient.dll","/reference:$wpf\UIAutomationTypes.dll","/reference:$wpf\WindowsBase.dll",
                "/win32icon:$PSScriptRoot\MatrixColumns.ico","/out:$temp","/reference:System.Web.Extensions.dll","/reference:System.Management.dll","$PSScriptRoot\Host.cs","$PSScriptRoot\MultiWindow.cs","$PSScriptRoot\MultiNotify.cs","$PSScriptRoot\NotificationBridge.cs","$PSScriptRoot\Quota.cs","$PSScriptRoot\QuotaModel.cs")
            $log=& $compiler @params
            if($LASTEXITCODE -ne 0){throw "Build failed. $($log -join ' ')"}
            if(Test-Path -LiteralPath $frame){[IO.File]::Replace($temp,$frame,"$dest\previous.exe")}
            else{[IO.File]::Move($temp,$frame)}
            foreach($name in $sources){
                if((Join-Path $PSScriptRoot $name) -ne (Join-Path $dest $name)){
                    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $dest -Force
                }
            }
        }
    }
    if($Check){
        $p=Start-Process -FilePath $frame -WorkingDirectory $dest -ArgumentList '--check' -Wait -PassThru -WindowStyle Hidden
        if($p.ExitCode -or !(Test-Path -LiteralPath "$dest\test-layout.txt")){throw "Layout test failed ($($p.ExitCode))."}
        & $compiler /nologo /codepage:65001 /platform:x64 /target:exe /r:System.Web.Extensions.dll "/out:$dest\QuotaTests.exe" "$PSScriptRoot\QuotaModel.cs" "$PSScriptRoot\QuotaTests.cs"
        if($LASTEXITCODE){throw 'Quota self-test build failed.'}
        & "$dest\QuotaTests.exe"
        if($LASTEXITCODE){throw 'Quota self-test failed.'}
        # Build the UI checks with the same host code and references as Columns.
        foreach($suite in 'AutoListTests','TaskbarTests','CategoryTests','FrameTests','BridgeTests','MultiWindowTests'){
            $testArgs=@('/nologo','/target:exe','/platform:x64','/optimize+','/codepage:65001',
                "/reference:$wpf\UIAutomationClient.dll","/reference:$wpf\UIAutomationTypes.dll","/reference:$wpf\WindowsBase.dll",
                '/reference:System.Web.Extensions.dll',"/main:$suite","/out:$dest\$suite.exe",
                "/reference:System.Management.dll","$PSScriptRoot\Host.cs","$PSScriptRoot\MultiWindow.cs","$PSScriptRoot\MultiNotify.cs","$PSScriptRoot\NotificationBridge.cs","$PSScriptRoot\Quota.cs","$PSScriptRoot\QuotaModel.cs","$PSScriptRoot\tests\$suite.cs")
            & $compiler @testArgs
            if($LASTEXITCODE){throw "$suite build failed."}
            Push-Location -LiteralPath $dest
            try{
                & "$dest\$suite.exe"
                if($LASTEXITCODE){throw "$suite failed."}
            }finally{Pop-Location}
        }
        & $launch -Check -Directory $dest
        Write-Output 'Passed offline build, layout, language, menu, session and launch checks.'
        return
    }
    & $launch -Directory $dest -Matrix:$Matrix -Protect:$Protect
}finally{
    if($owned){$mutex.ReleaseMutex()}
    $mutex.Dispose()
    if($Check){
        foreach($name in 'Columns.exe','QuotaTests.exe','AutoListTests.exe','TaskbarTests.exe','CategoryTests.exe','FrameTests.exe','BridgeTests.exe','MultiWindowTests.exe','Host.cs','MultiWindow.cs','MultiNotify.cs','NotificationBridge.cs','notification-router.mjs','guard-session.mjs','scroll-guard.js','Quota.cs','QuotaModel.cs','MatrixColumns.ico','test-layout.txt','check-spaces.txt','check-session.txt'){
            $testFile=Join-Path $dest $name
            if(Test-Path -LiteralPath $testFile){Remove-Item -LiteralPath $testFile -Force -ErrorAction SilentlyContinue}
        }
        if(!(Get-ChildItem -LiteralPath $dest -Force)){[IO.Directory]::Delete($dest)}
    }
}
