param([int]$hw,[string]$chat)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
$r=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$hw)
if((Get-Process -Id $r.Current.ProcessId).ProcessName -ne "ChatGPT"){throw "Window unavailable"}
function FindNamed($s){$r.FindFirst(4,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$s))}
function InvokeChatItem($s){
 $it=$r.FindFirst(4,[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$s)))
 if(!$it){$it=$r.FindAll(4,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::ListItem)) |Where-Object {($_.Current.Name -replace "^Unread","") -eq $s}|Select-Object -First 1}
 if(!$it){throw "Chat not in sidebar"}
 $g=$it.FindFirst(4,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Group))
 $g.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
}
if($b=FindNamed 'Show sidebar'){$b.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand();Start-Sleep -Milliseconds 950}
if($chat -match "^@(\d+)$"){$chat=@(Get-Content "$PSScriptRoot\names.txt" -Encoding UTF8)[[int]$Matches[1]]}
InvokeChatItem $chat
Start-Sleep -Milliseconds 800
if($b=FindNamed 'Hide sidebar'){$b.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Collapse()}
