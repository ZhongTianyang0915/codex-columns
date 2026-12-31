param([string]$Directory=(Join-Path $env:LOCALAPPDATA 'CodexColumnsPublic'),[switch]$Check,[switch]$Matrix,[switch]$Protect)
$ErrorActionPreference='Stop'
$matrixScript=Join-Path $env:LOCALAPPDATA 'CodexMatrix\Start-CodexMatrix.ps1'
$framePath=Join-Path $Directory 'Columns.exe'

function Get-ColumnLaunchAction([bool]$running,[bool]$shown,[bool]$hostOpen,[bool]$attached) {
    if($hostOpen -and $attached){return 'Focus'}
    if(!$running){return 'Start'}
    if(!$shown){return 'Wake'}
    if($hostOpen){return 'Reconnect'}
    return 'Attach'
}

function Initialize-ColumnWindows {
    if('ColumnLaunchWindows' -as [type]){return}
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class ColumnLaunchWindows {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p,IntPtr after,string cls,string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w,out int pid);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr w,uint which);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr w);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w,int cmd);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr w);
    public static int Status(int[] pids,IntPtr frame,out int desktopId) { desktopId=0;
        IntPtr w=IntPtr.Zero;
        int state=0;
        // An owned pane has no MainWindowHandle on the Codex process.
        while((w=FindWindowEx(IntPtr.Zero,w,"Chrome_WidgetWin_1","ChatGPT"))!=IntPtr.Zero){
            int pid;
            if(GetWindowThreadProcessId(w,out pid)==0||Array.IndexOf(pids,pid)<0)continue;
            var parent=GetWindow(w,4);
            if(frame!=IntPtr.Zero&&parent!=IntPtr.Zero){
                int ownerId,frameId;
                if(parent==frame || (GetWindowThreadProcessId(parent,out ownerId)!=0 &&
                    GetWindowThreadProcessId(frame,out frameId)!=0 && ownerId==frameId))return 2;
            }
            if(parent==IntPtr.Zero&&IsWindowVisible(w)&&state==0){state=1;desktopId=pid;}
        }
        return state;
    }
    public static void Focus(IntPtr w) {
        if(w==IntPtr.Zero)return;
        if(IsIconic(w))ShowWindowAsync(w,9);
        SetForegroundWindow(w);
    }
}
"@
}

function Get-ColumnDesktopState([string]$exe) {
    $frame=Get-Process -Name Columns -ErrorAction SilentlyContinue |
        Where-Object {$_.Path -eq $framePath} |
        Select-Object -First 1
    $handle=[IntPtr]::Zero
    if($frame){$handle=$frame.MainWindowHandle}
    $ids=[int[]]@(Get-Process -Name ChatGPT -ErrorAction SilentlyContinue |
        Where-Object {$_.Path -eq $exe} | Select-Object -ExpandProperty Id)
    $desktopId=0; $mode=[ColumnLaunchWindows]::Status($ids,$handle,[ref]$desktopId)
    $action=Get-ColumnLaunchAction ($ids.Count -gt 0) ($mode -gt 0) ($null -ne $frame) ($mode -eq 2)
    [pscustomobject]@{Action=$action;Frame=$frame;Handle=$handle;DesktopId=$desktopId}
}

function Start-ProtectedDesktop([string]$exe) {
    $node=Get-Command node.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if(!$node -or [int](& $node.Source -p 'parseInt(process.versions.node)') -lt 24){
        throw 'Install Node.js 24 or newer for protected mode, or use the regular launcher.'
    }
    foreach($file in 'guard-session.mjs','scroll-guard.js'){
        if(!(Test-Path -LiteralPath (Join-Path $PSScriptRoot $file))){throw "Missing $file. Extract the full ZIP."}
    }
    Start-Process -FilePath $node.Source -WindowStyle Hidden -WorkingDirectory $PSScriptRoot -ArgumentList ('"'+$PSScriptRoot+'\guard-session.mjs" "'+$exe+'"')
}

function Start-ColumnDesktop {
    $info=[Diagnostics.ProcessStartInfo]::new()
    $info.FileName=Join-Path $PSHOME 'powershell.exe'
    $info.Arguments='-NoProfile -STA -ExecutionPolicy Bypass -WindowStyle Hidden -File "'+$matrixScript+'"'
    $info.WorkingDirectory=Split-Path -Parent $matrixScript
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.WindowStyle=[Diagnostics.ProcessWindowStyle]::Hidden
    $child=[Diagnostics.Process]::Start($info)
    $child.Dispose()
}

function Show-ColumnDesktop([string]$family) {
    # Reopen the registered app once if only a tray process remains.
    Start-Process -FilePath "$env:SystemRoot\explorer.exe" -WindowStyle Hidden -ArgumentList ('shell:AppsFolder\'+$family+'!App')
}

function Show-ColumnFrame($state) {
    if($state.Handle -ne [IntPtr]::Zero){[ColumnLaunchWindows]::Focus($state.Handle)}
    if($state.Frame -and !$state.Frame.HasExited){
        [void](New-Object -ComObject WScript.Shell).AppActivate($state.Frame.Id)
    }
}

function Connect-Columns([int]$desktopId) {
    if($desktopId -le 0){throw 'The Codex window is no longer available.'}
    $instance=Start-Process -FilePath $framePath -WorkingDirectory $Directory -WindowStyle Maximized -ArgumentList "--reconnect $desktopId" -PassThru
    try{
        if($instance.WaitForExit(1000)){
            throw 'The Columns frame closed during startup. Open Codex and try again.'
        }
    }finally{$instance.Dispose()}
}

function Invoke-ColumnLaunch([string]$exe,[string]$family) {
    if($Protect -and $Matrix){throw 'Choose --protect or --matrix. Matrix 1.4 and later already include scroll protection.'}
    if($Protect -and (Get-Process ChatGPT -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $exe})){throw 'Save work and quit Codex including its tray icon before starting protected mode.'}
    $started=$false
    $woken=$false
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $wakeAt=1800
    while($clock.ElapsedMilliseconds -lt 90000){
        $state=Get-ColumnDesktopState $exe
        switch($state.Action){
            'Focus'     { Show-ColumnFrame $state; return }
            'Reconnect' { Show-ColumnFrame $state; return }
            'Attach'    { Connect-Columns $state.DesktopId; return }
            'Start'     {
                if(!$started){
                    if($Protect){
                        Start-ProtectedDesktop $exe
                    }elseif($Matrix){
                        if(!(Test-Path -LiteralPath $matrixScript)){throw 'Install Codex Matrix first, or start Codex Columns without --matrix.'}
                        Start-ColumnDesktop
                    }else{
                        Show-ColumnDesktop $family
                    }
                    $started=$true
                    $wakeAt=$clock.ElapsedMilliseconds+27000
                }
            }
            'Wake' {
                if(!$woken -and $clock.ElapsedMilliseconds -ge $wakeAt){
                    Show-ColumnDesktop $family
                    $woken=$true
                }
            }
        }
        Start-Sleep -Milliseconds 450
    }
    throw 'Codex did not show a window. Finish signing in, then open Codex Columns again.'
}

Initialize-ColumnWindows
if($Check){
    foreach($item in @(
        @($false,$false,$false,$false,'Start'),
        @($true,$true,$false,$false,'Attach'),
        @($true,$true,$true,$true,'Focus'),
        @($true,$false,$true,$true,'Focus'),
        @($true,$false,$false,$false,'Wake'),
        @($false,$false,$true,$false,'Start'),
        @($true,$true,$true,$false,'Reconnect'),
        @($true,$false,$true,$false,'Wake')
    )){
        if((Get-ColumnLaunchAction $item[0] $item[1] $item[2] $item[3]) -ne $item[4]){throw 'Launch routing test failed.'}
    }
    return
}
if(!(Test-Path -LiteralPath $framePath)){throw 'Run Start.cmd first.'}
$package=Get-AppxPackage -Name OpenAI.Codex|Sort-Object Version -Descending|Select-Object -First 1
if(!$package){throw 'Microsoft Store Codex was not found.'}
$exe=Join-Path $package.InstallLocation 'app\ChatGPT.exe'
if(!(Test-Path -LiteralPath $exe)){throw 'This desktop app version does not match the supported Windows build.'}
Invoke-ColumnLaunch $exe $package.PackageFamilyName
