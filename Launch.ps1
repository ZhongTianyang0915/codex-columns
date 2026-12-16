
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient, System.Windows.Forms
Add-Type @"
using System;
using System.Runtime.InteropServices;
public class Tile {
[DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
[DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h,int cmd);
[DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h,IntPtr z,int x,int y,int w,int height,int flags);
}
"@
[void][Tile]::SetThreadDpiAwarenessContext([IntPtr](-4))
function FindWindows {
  [Windows.Automation.AutomationElement]::RootElement.FindAll(2,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$appId)) | Where-Object {$_.Current.Name -eq 'ChatGPT' -and $_.Current.ClassName -eq 'Chrome_WidgetWin_1'} | ForEach-Object {$_.Current.NativeWindowHandle}
}
function FindControl($root,$s){
 $root.FindFirst(4,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$s))
}
Set-Location $PSScriptRoot
if(Get-Process Columns -ErrorAction SilentlyContinue){exit}
try{
$appId=(Get-Process ChatGPT | Where-Object {$_.MainWindowHandle -ne 0} | Select-Object -First 1).Id
if(!$appId){throw 'Open Codex first.'}
$all=@(FindWindows)
if(!$all.Count){throw 'No Codex window found.'}
if(Test-Path handles.txt){$prev=@(Get-Content handles.txt | ForEach-Object {[int]$_} | Where-Object {$_ -in $all}); if($prev.Count -eq 3){Start-Process .\Columns.exe;exit}}

 $Handles=@($all | Select-Object -First 1)
 [array]::Reverse($Handles)
 while($Handles.Count -lt 4){
 $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handles[-1])
 
 [void][Tile]::ShowWindowAsync([IntPtr]$Handles[-1],9); Start-Sleep -Milliseconds 400
 for($j=0;$j -lt 30;$j++){if(FindControl $root "File"){break};Start-Sleep -Milliseconds 300}
 (FindControl $root "File").GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand()
 Start-Sleep -Milliseconds 650
 (FindControl $root 'New Window').GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 for($i=0;$i -lt 30;$i++){
 Start-Sleep -Milliseconds 650
 $fresh=FindWindows | Where-Object {$_ -notin $Handles -and $_ -notin $all} | Select-Object -First 1
 if($fresh){break}
 }
 if(!$fresh){throw 'New window did not appear.'}
 $Handles+=$fresh
 Start-Sleep -Milliseconds 5500
 }


 $r=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handles[-1])
 if($b=FindControl $r 'Show sidebar'){$b.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Seconds 1}
 $history=FindControl $r 'Chat history'
 $options=@()
 if($history){
   $items=$history.FindAll(4,[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Group),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsInvokePatternAvailableProperty,$true)))
   $options=@($items|ForEach-Object {$_.Current.Name -replace '^Unread',''}|Where-Object {$_ -and $_ -notmatch 'No chats$|[\\/\r\n]'}|Select-Object -Unique)
 }
 [IO.File]::WriteAllLines("$PSScriptRoot\names.txt",[string[]]$options,[Text.Encoding]::UTF8)
 $Handles[1..3] | Set-Content handles.txt
 Start-Process .\Columns.exe
}catch{[void][Windows.Forms.MessageBox]::Show($_.Exception.Message,'Codex Columns')}
