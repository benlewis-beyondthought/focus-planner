# Runs the real app against a throwaway data folder and uses it through UI Automation.
$ErrorActionPreference = 'Stop'
$OutputEncoding = New-Object System.Text.UTF8Encoding $false
[Console]::OutputEncoding = $OutputEncoding
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing @'
using System; using System.Drawing; using System.Runtime.InteropServices;
public static class Win {
  [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  public struct R { public int L, T, Rt, B; }
  public static void Save(IntPtr h, string path) {
    R r; GetWindowRect(h, out r);
    using (var b = new Bitmap(r.Rt - r.L, r.B - r.T)) { using (var g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(h, dc, 2); g.ReleaseHdc(dc); } b.Save(path); }
  }
}
'@
$root = Split-Path $PSScriptRoot
$exe = Join-Path $root 'bin\FocusPlanner.exe'
$data = Join-Path $root 'bin\try'
if (Test-Path $data) { Remove-Item -Recurse -Force $data }
$shots = Join-Path $root 'bin\shots'
$AE = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$script:bad = 0

function Test-That($ok, $what) { if ($ok) { "ok    $what" } else { $script:bad++; "FAIL  $what" } }
function Start-App { $script:app = Start-Process $exe -ArgumentList '--aside', '--data', ('"' + $data + '"') -PassThru; Start-Sleep -Milliseconds 2500 }
function Get-Win($name) {
    foreach ($i in 1..20) {
        $c = New-Object System.Windows.Automation.AndCondition (New-Object System.Windows.Automation.PropertyCondition ($AE::ProcessIdProperty, $app.Id)), (New-Object System.Windows.Automation.PropertyCondition ($AE::NameProperty, $name))
        $w = $AE::RootElement.FindFirst($TS::Children, $c)
        if (-not $w) { $w = $AE::RootElement.FindFirst($TS::Descendants, $c) }
        if ($w) { return $w }
        Start-Sleep -Milliseconds 200
    }
}
function Get-El($win, $like) {
    foreach ($i in 1..15) {
        foreach ($e in $win.FindAll($TS::Descendants, [System.Windows.Automation.Condition]::TrueCondition)) { if ($e.Current.Name -like $like -and $e.Current.ControlType.ProgrammaticName -ne 'ControlType.Text') { return $e } }
        Start-Sleep -Milliseconds 200
    }
}
function Invoke-El($win, $like) {
    $e = Get-El $win $like
    if (-not $e) { $script:bad++; "FAIL  no button like '$like'"; return }
    $e.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Milliseconds 700
}
function Read-Plan { Get-Content (Join-Path $data 'plan.json') -Raw -Encoding UTF8 | ConvertFrom-Json }
function Save-Shot($win, $name) { [Win]::Save([IntPtr]$win.Current.NativeWindowHandle, (Join-Path $shots "live-$name.png")) }

# Talks to the app the way Claude does: one connector process, one line of JSON per message.
$con = Join-Path $root 'plugin\plugins\focus\connector\FocusConnector.exe'
function Invoke-Claude($tool, $toolArgs) {
    $msgs = @(
        '{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}',
        '{"jsonrpc":"2.0","method":"notifications/initialized"}',
        '{"jsonrpc":"2.0","id":2,"method":"tools/list"}',
        (@{ jsonrpc = '2.0'; id = 3; method = 'tools/call'; params = @{ name = $tool; arguments = $toolArgs } } | ConvertTo-Json -Depth 8 -Compress))
    $out = $msgs | & $con --data $data | ForEach-Object { $_ | ConvertFrom-Json }
    $script:listed = @(($out | Where-Object id -eq 2).result.tools)
    $r = ($out | Where-Object id -eq 3).result
    @{ bad = $r.isError; text = $r.content[0].text }
}

try {
    $r = Invoke-Claude 'get_plan' @{}
    Test-That ($r.bad -and $r.text -like '*not running*') 'with the app closed, Claude gets a clear message'

    Start-App
    $island = Get-Win 'Focus'
    Test-That $island 'the island shows'
    $mine = New-Object System.Windows.Automation.PropertyCondition ($AE::ProcessIdProperty, $app.Id)
    Test-That ($AE::RootElement.FindAll($TS::Children, $mine).Count -eq 1) 'and is the only window'
    Test-That ($island.Current.BoundingRectangle.Right -lt 0) 'off the screen, clear of the real island'

    # ---- Planning by hand ----
    Invoke-El $island '*Show details'
    foreach ($t in 'Write case study draft', 'Prototype review') {
        Invoke-El $island 'Add task'
        (Get-El $island 'Task').GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($t)
        Start-Sleep -Milliseconds 300
        Invoke-El $island 'Add to to*'
    }
    $p = Read-Plan
    Test-That ($p.blocks.Count -eq 2 -and $p.blocks[0].title -eq 'Write case study draft' -and $p.blocks[0].estimatedAt) 'two tasks added, with the estimate saved'
    Save-Shot $island 'today'
    Invoke-El $island 'Prototype review,*'
    Test-That (Get-El $island 'Edit') 'a block shows its actions'
    Save-Shot $island 'picked'
    Invoke-El $island 'Later day'
    Save-Shot $island 'tomorrow'
    Invoke-El $island 'Week'
    Test-That (Get-El $island '*Hide details') 'Week opens in the island'
    Invoke-El $island 'Stats'
    Save-Shot $island 'stats'
    Invoke-El $island 'Now'
    Invoke-El $island 'Set finish time. Change'
    (Get-El $island 'Finish time').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).SetValue(1425)
    Start-Sleep -Milliseconds 500
    Test-That (Get-El $island 'Finish time 23:45. Close') 'the slider sets the finish time'
    Test-That ((Get-El $island 'Finish time').GetCurrentPattern([System.Windows.Automation.RangeValuePattern]::Pattern).Current.Value -eq 1425) 'and stays where it was put'
    Invoke-El $island 'Finish time 23:45. Close'

    # ---- A session ----
    Invoke-El $island 'Start'
    $p = Read-Plan
    Test-That ($p.run.phase -eq 'focus' -and $p.run.running) 'Start begins a session'
    Start-Sleep -Seconds 3
    Save-Shot $island 'focus'
    Invoke-El $island 'Pause session'
    $p = Read-Plan
    Test-That (-not $p.run.running -and $p.blocks[0].pauses.Count -eq 1) 'Pause pauses, and is recorded'
    Save-Shot $island 'paused'
    $at = $p.run.remaining
    Test-That ($at -lt 1500 -and $at -gt 1480) "the clock ran ($at s left)"

    Start-Process $exe -ArgumentList '--aside', '--data', ('"' + $data + '"'); Start-Sleep -Seconds 2
    Test-That (@(Get-CimInstance Win32_Process -Filter "Name='FocusPlanner.exe'" | Where-Object CommandLine -like "*$data*").Count -eq 1) 'a second start reuses the running app'
    Invoke-El $island 'Resume session'
    Test-That (Read-Plan).run.running 'and opens the island: Resume resumes'
    Stop-Process -Id $app.Id -Force; Start-Sleep -Seconds 2
    Start-App
    $island = Get-Win 'Focus'
    $p = Read-Plan
    Test-That ($p.run.phase -eq 'focus' -and $p.blocks.Count -eq 2) 'a crash loses nothing'
    Test-That ([Math]::Abs($p.run.remaining - $at) -lt 10) "the session comes back where it was ($($p.run.remaining) s left)"

    Invoke-El $island '*Show details'
    Invoke-El $island 'Finish task'
    $p = Read-Plan
    Test-That ($p.blocks[0].status -eq 'finished' -and $p.run.phase -eq 'focus') 'Finish task keeps the session running'
    Invoke-El $island 'Start Prototype review'
    $p = Read-Plan
    Test-That ($p.run.pulled -and $p.run.blockId -eq $p.blocks[1].id) 'the next task joins the session'
    Invoke-El $island '*Hide details'
    Test-That ((Get-El $island '*Show details').Current.Name -like 'Prototype review*') 'the island collapses to the task'

    # ---- Planning with Claude ----
    $r = Invoke-Claude 'get_plan' @{}
    Test-That ($listed.Count -eq 12 -and -not $r.bad) 'Claude sees twelve tools, and reads the plan'
    Test-That (($r.text | ConvertFrom-Json).session.task -eq 'Prototype review') 'with the running session'
    $r = Invoke-Claude 'get_history' @{}
    Test-That (-not $r.bad -and @(($r.text | ConvertFrom-Json).tasks).Count -ge 1) 'Claude reads the history'
    $plan = @{ date = 'tomorrow'; add = @(
        @{ title = 'Send the revised quote'; type = 'Client deliverable'; sessions = 2; note = 'Reply on the Acme thread'; link = 'https://example.com/mail/1' },
        @{ kind = 'event'; title = ('Caf' + [char]0xe9 + ' review'); start = '11:00'; minutes = 45; event_id = 'e1' },
        @{ title = 'Write case study'; type = 'Writing'; sessions = 2; interval = '50/10' },
        @{ kind = 'rest'; start = '13:00' }, @{ kind = 'reactive'; title = 'Email and calls'; start = '16:00' }) }
    $r = Invoke-Claude 'check_plan' $plan
    Test-That (-not $r.bad -and (Read-Plan).blocks.Count -eq 2) 'checking a plan saves nothing'
    $r = Invoke-Claude 'save_plan' $plan
    $p = Read-Plan
    Test-That (-not $r.bad -and $p.blocks.Count -eq 7) 'saving a plan saves all of it'
    if ($r.bad) { $r.text }
    Test-That (($p.blocks | Where-Object kind -eq 'event').title -eq ('Caf' + [char]0xe9 + ' review')) 'with its accents'
    Test-That (($p.run.phase -eq 'focus') -and $p.run.running) 'and the session keeps running'
    $r = Invoke-Claude 'save_plan' @{ date = 'tomorrow'; add = @(@{ title = 'Clash'; type = 'Admin'; sessions = 1; start = '13:10' }) }
    Test-That ($r.bad -and $r.text -like '*overlaps*Lunch*') 'a clash is refused, with the reason'
    $r = Invoke-Claude 'add_to_inbox' @{ items = @(@{ title = 'Call Sam back' }) }
    Test-That (-not $r.bad) 'a new task goes to the inbox'

    Invoke-El $island '*Show details'
    Invoke-El $island 'Day'
    Invoke-El $island 'Later day'
    Save-Shot $island 'claude-plan'
    Invoke-El $island 'Send the revised quote,*'
    Test-That (Get-El $island 'Open link') 'a task from Claude has its link'
    Save-Shot $island 'claude-picked'

    # ---- The end of the day ----
    Invoke-El $island 'Now'
    Invoke-El $island 'Finish time *Change'
    Invoke-El $island 'End the day'
    Test-That (Get-El $island 'Abandon: Prototype review') 'End the day lists what is not finished'
    Save-Shot $island 'end'
    Invoke-El $island 'End the day'
    $p = Read-Plan
    Test-That (($p.run.phase -eq 'idle') -and ($p.blocks[1].status -eq 'carried')) 'and one click carries it over'
    Invoke-El $island 'Plan tomorrow'
    Test-That (Get-El $island 'Open inbox') 'where it waits for tomorrow'
    Invoke-El $island 'Open inbox'
    Invoke-El $island 'Add to tomorrow: Prototype review'
    $p = Read-Plan
    Test-That (@($p.blocks | Where-Object { $_.title -eq 'Prototype review' -and $_.status -eq 'planned' }).Count -eq 1) 'and can be planned again'
    Save-Shot $island 'inbox'

    $log = Join-Path $data 'focus.log'
    Test-That (-not (Test-Path $log)) 'no errors logged'
    if (Test-Path $log) { Get-Content $log }
}
finally {
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id -Force }
}
if ($script:bad) { "$($script:bad) failed"; exit 1 } else { 'All live checks passed' }
