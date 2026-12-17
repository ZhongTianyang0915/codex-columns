param([int[]]$Handles)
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
 $labels=switch($s){
  'File' {'File';'文件';'檔案';'文件(&F)';'檔案(&F)'}
  'New Window' {'New Window';'新建窗口';'新窗口';'新視窗';'新增視窗'}
  'Show sidebar' {'Show sidebar';'显示侧边栏';'顯示側邊欄'}
  'Chat history' {'Chat history';'聊天历史记录';'對話記錄';'聊天记录'}
  default {$s}
 }
 foreach($label in $labels){
  $item=$root.FindFirst(4,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$label))
  if($item){return $item}
 }
}
function Get-PaneSlots([int[]]$windows,[int[]]$saved) {
 $slots=[int[]]@(0,0,0)
 for($i=0;$i -lt 3 -and $i -lt $saved.Count;$i++){
   if($saved[$i] -in $windows -and $saved[$i] -notin $slots){$slots[$i]=$saved[$i]}
 }
 foreach($window in $windows){
   $empty=[array]::IndexOf($slots,0)
   if($empty -lt 0){break}
   if($window -and $window -notin $slots){$slots[$empty]=$window}
 }
 $slots
}
function Wait-MenuAction([int]$hwnd,$label,$pattern,[int]$tries=80){
 for($i=0;$i -lt $tries;$i++){
   try{
     $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$hwnd)
     if($null -ne $root -and $root.Current.ProcessId -eq $appId){
       $item=FindControl $root $label
       $action=$null
       if($null -ne $item -and $item.Current.IsEnabled -and $item.TryGetCurrentPattern($pattern,[ref]$action) -and $null -ne $action){return $action}
     }
   }catch [Windows.Automation.ElementNotAvailableException]{}catch [System.Runtime.InteropServices.COMException]{}
   Start-Sleep -Milliseconds 250
 }
 throw "Codex menu '$label' was not ready. Wait for Codex to finish loading, then open Codex Columns again."
}
function Open-ExtraPane([int]$source){
 $before=@(FindWindows)
 if($source -notin $before){throw 'The original Codex window closed. Reopen Codex Columns.'}
 [void][Tile]::ShowWindowAsync([IntPtr]$source,9)
 $menu=Wait-MenuAction $source 'File' ([Windows.Automation.ExpandCollapsePattern]::Pattern)
 $menu.Expand()
 try{
   $command=Wait-MenuAction $source 'New Window' ([Windows.Automation.InvokePattern]::Pattern) 32
   $command.Invoke()
 }catch{
   try{$menu.Collapse()}catch{}
   throw
 }
 for($i=0;$i -lt 80;$i++){
   Start-Sleep -Milliseconds 300
   $fresh=@(FindWindows | Where-Object {$_ -notin $before})
   if($fresh.Count -eq 1){return $fresh[0]}
   if($fresh.Count -gt 1){throw 'Multiple new Codex windows detected. Reopen Codex Matrix Columns.'}
 }
 throw 'No new Codex window appeared. Reopen Codex Matrix Columns.'
}
Set-Location $PSScriptRoot
if(Get-Process Columns -ErrorAction SilentlyContinue){return}
try{
 $appId=(Get-Process ChatGPT | Where-Object {$_.MainWindowHandle -ne 0} | Select-Object -First 1).Id
 if(!$appId){throw 'Open Codex first.'}
 $all=@()
 for($i=0;$i -lt 60;$i++){
   $all=@(FindWindows)
   if($all.Count){break}
   Start-Sleep -Milliseconds 300
 }
 if(!$all.Count){throw 'No Codex window found. Open the Codex window from the system tray first.'}
 $created=@()
 if($Handles){
   if($Handles.Count -eq 4){$Handles=$Handles[1..3]}
   if($Handles.Count -ne 3 -or @($Handles|Select-Object -Unique).Count -ne 3 -or @($Handles | Where-Object {$_ -notin $all}).Count){throw 'Window mismatch'}
 }else{
   $saved=@()
   if(Test-Path handles.txt){$saved=@(Get-Content handles.txt |ForEach-Object {$_ -as [int]})}
   $Handles=@(Get-PaneSlots $all $saved)
   # Use the same ready source for every request. Newly created windows can take time to render.
   $source=$all[0]
   for($i=0;$i -lt 3;$i++){
     if($Handles[$i]){continue}
     $Handles[$i]=Open-ExtraPane $source
     $created+=$i
     [void](Wait-MenuAction $Handles[$i] 'File' ([Windows.Automation.ExpandCollapsePattern]::Pattern) 120)
   }
 }
 # Refresh cached entries without changing the sidebar on reused windows.
 if($created.Count){
   try{
     $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handles[$created[-1]])
     $toggle=FindControl $root 'Show sidebar'
     if($toggle){$toggle.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();Start-Sleep -Milliseconds 700}
     $history=FindControl $root 'Chat history'
     if($history){
       $condition=[Windows.Automation.AndCondition]::new(
         [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Group),
         [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsInvokePatternAvailableProperty,$true))
       $options=@($history.FindAll(4,$condition)|ForEach-Object {$_.Current.Name -replace '^(Unread|未读|未讀)',''}|Where-Object {$_ -and $_ -notmatch 'No chats$|[\\/\r\n]'}|Select-Object -Unique)
       if($options.Count -gt 0){$options | Set-Content names.txt -Encoding UTF8}
     }
   }catch{Write-Warning 'Sidebar unavailable. Keeping the existing menu cache.'}
 }
 $now=@(FindWindows)
 if(@($Handles|Where-Object {$_ -notin $now}).Count -or @($Handles|Select-Object -Unique).Count -ne 3){throw 'Codex windows changed during startup. Reopen Codex Matrix Columns.'}
 if(!(Test-Path .\Columns.exe)){throw 'Missing v4 Columns.exe'}
 if(Get-Process Columns -ErrorAction SilentlyContinue){return}
 $Handles | Set-Content handles.txt -Encoding ASCII
 Start-Process -FilePath "$PSScriptRoot\Columns.exe" -WorkingDirectory $PSScriptRoot -WindowStyle Maximized
}catch{[void][Windows.Forms.MessageBox]::Show($_.Exception.Message,"Codex Columns")}
