# Narrow UI test for the audit page filters.
# Verifies that changing a filter refreshes the table WITHOUT pressing the "Refresh" button:
#   - action  -> in-memory filter (instant)
#   - source  -> reload from the selected database(s)
#   - limit   -> debounced reload
# Also checks that the "Refresh" button still works.
# ASCII-only on purpose: Windows PowerShell 5.1 reads .ps1 as ANSI without BOM.
# Usage: powershell -ExecutionPolicy Bypass -File tools\ui-audit-filters.ps1
param(
    [string]$Exe = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -AssemblyName System.Windows.Forms
Add-Type -Namespace Native -Name Mouse -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr hWnd);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, System.UIntPtr extra);
'@

$cfg = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'ui-audit-filters.json') | ConvertFrom-Json
$report = Join-Path $env:TEMP 'uiauditfilters.txt'
$results = New-Object System.Collections.Generic.List[string]
$failures = 0

function Check([string]$name, [bool]$ok, [string]$details) {
    $line = if ($ok) { "PASS  $name" } else { "FAIL  $name :: $details" }
    if (-not $ok) { $script:failures++ }
    $script:results.Add($line)
}

# --- test data -------------------------------------------------------------
$dataDir = Join-Path $env:LOCALAPPDATA 'DocsTagger'
Remove-Item $dataDir -Recurse -Force -ErrorAction SilentlyContinue

$testRoot = Join-Path $env:TEMP 'DocsTaggerAuditTest'
Remove-Item $testRoot -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $testRoot | Out-Null

$filePath = Join-Path $testRoot $cfg.test.fileName
Set-Content -Path $filePath -Value 'audit filter test' -Encoding UTF8
$folderPath = Join-Path $testRoot $cfg.test.folderName
New-Item -ItemType Directory -Path $folderPath | Out-Null

# --- application -----------------------------------------------------------
if ([string]::IsNullOrWhiteSpace($Exe)) {
    $Exe = Join-Path $PSScriptRoot '..\bin\x64\Debug\net8.0-windows10.0.19041.0\win-x64\DocsTagger.exe'
}
$Exe = (Resolve-Path $Exe).Path
Write-Host "EXE: $Exe"

$process = Start-Process $Exe -PassThru
Start-Sleep -Seconds 8

$root = [System.Windows.Automation.AutomationElement]::RootElement
$condition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
$window = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $condition)

if (-not $window) {
    "WINDOW NOT FOUND" | Set-Content $report -Encoding UTF8
    exit 1
}

function Find-ByName([string]$name) {
    $c = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
}

function Find-ById([string]$id) {
    $c = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
}

function Click-Element($element) {
    if (-not $element) { return $false }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        return $true
    } catch { }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        return $true
    } catch { }
    return $false
}

function Get-Texts {
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    $list = @()
    foreach ($item in $all) {
        if ($item.Current.Name) { $list += $item.Current.Name }
    }
    return $list
}

function Contains([string]$needle) {
    foreach ($text in Get-Texts) {
        if ($text -like "*$needle*") { return $true }
    }
    return $false
}

function Nav([string]$name) {
    $ok = Click-Element (Find-ByName $name)
    Start-Sleep -Seconds 2
    return $ok
}

function Set-Field([string]$name, [string]$value) {
    $element = Find-ByName $name
    if (-not $element) { return $false }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
        Start-Sleep -Milliseconds 900
        return $true
    } catch {
        return $false
    }
}

function Open-SelectField([string]$id) {
    $element = Find-ById $id
    if (-not $element) { return $false }
    [Native.Mouse]::SetForegroundWindow([System.IntPtr]$window.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 200
    try {
        $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    } catch {
        return $false
    }
    for ($i = 0; $i -lt 12; $i++) {
        Start-Sleep -Milliseconds 500
        if ((Get-Options $id).Count -gt 0) { return $true }
    }
    return $false
}

function Get-Options([string]$id) {
    $field = Find-ById $id
    if (-not $field) { return @() }

    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)),
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::ListItem)))

    $all = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants, $condition)
    $rect = $field.Current.BoundingRectangle

    $list = @()
    foreach ($item in $all) {
        try {
            $r = $item.Current.BoundingRectangle
            if ($r.Width -ge 50 -and $r.Width -le 500 -and $r.Height -ge 20 -and $r.Height -le 70 -and
                $r.X -ge ($rect.X - 120) -and $r.X -le ($rect.X + 320) -and
                $r.Top -ge ($rect.Top - 60) -and $r.Top -le ($rect.Bottom + 520)) {
                $list += [pscustomobject]@{ Name = $item.Current.Name; Element = $item }
            }
        } catch { }
    }
    return $list
}

function Send-Escape {
    [Native.Mouse]::SetForegroundWindow([System.IntPtr]$window.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    Start-Sleep -Milliseconds 800
}

# Opens a SelectField and clicks the option with the given caption.
function Select-Option([string]$id, [string]$optionName) {
    if (-not (Open-SelectField $id)) { return $false }
    foreach ($option in (Get-Options $id)) {
        if ($option.Name -eq $optionName) {
            Click-Element $option.Element | Out-Null
            Start-Sleep -Seconds 2
            return $true
        }
    }
    Send-Escape
    return $false
}

# The NumberBox inner edit commits only through its spinner buttons, so they are
# clicked with the real mouse (UIA patterns do not raise ValueChanged here).
function Click-Point([int]$x, [int]$y) {
    [Native.Mouse]::SetForegroundWindow([System.IntPtr]$window.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 200
    [Native.Mouse]::SetCursorPos($x, $y) | Out-Null
    Start-Sleep -Milliseconds 100
    [Native.Mouse]::mouse_event(0x0002, 0, 0, 0, [System.UIntPtr]::Zero)
    [Native.Mouse]::mouse_event(0x0004, 0, 0, 0, [System.UIntPtr]::Zero)
    Start-Sleep -Milliseconds 250
}

function Click-Spin([string]$fieldId, [string]$buttonName, [int]$times) {
    for ($i = 0; $i -lt $times; $i++) {
        $field = Find-ById $fieldId
        if (-not $field) { return $false }

        $condition = New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button)
        $buttons = $field.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)

        $target = $null
        foreach ($b in $buttons) {
            if ($b.Current.Name -eq $buttonName) { $target = $b }
        }
        if (-not $target) { return $false }

        $r = $target.Current.BoundingRectangle
        Click-Point ([int]($r.X + $r.Width / 2)) ([int]($r.Y + $r.Height / 2))
    }
    return $true
}

function Get-Number-Value([string]$fieldId) {
    $field = Find-ById $fieldId
    if (-not $field) { return '' }

    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Edit)
    $edit = $field.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
    if (-not $edit) { return '' }

    try {
        return $edit.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    } catch {
        return ''
    }
}

# ToggleSwitch / CheckBox expose TogglePattern.
function Toggle-Element($element) {
    if (-not $element) { return $false }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle()
        Start-Sleep -Milliseconds 700
        return $true
    } catch {
        return $false
    }
}

# Reads the row counter from the status line "<statusMarker>: N (loaded M)".
function Get-LoggedCount {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
        [System.Windows.Automation.ControlType]::Text)
    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    foreach ($item in $all) {
        $name = $item.Current.Name
        if ($name -like "*$($cfg.audit.statusMarker)*") {
            $match = [regex]::Match($name, '(\d+)')
            if ($match.Success) { return [int]$match.Groups[1].Value }
        }
    }
    return -1
}

# --- prepare audit data: 2 creates + 1 settings change ---------------------
Nav $cfg.nav.form | Out-Null
Set-Field $cfg.fields.path $filePath | Out-Null
Set-Field $cfg.fields.tags $cfg.test.fileTags | Out-Null
Click-Element (Find-ByName $cfg.buttons.save) | Out-Null
Start-Sleep -Seconds 3

Nav $cfg.nav.documents | Out-Null
Nav $cfg.nav.form | Out-Null
Set-Field $cfg.fields.path $folderPath | Out-Null
Set-Field $cfg.fields.tags $cfg.test.folderTags | Out-Null
Click-Element (Find-ByName $cfg.buttons.save) | Out-Null
Start-Sleep -Seconds 3

Nav $cfg.nav.settings | Out-Null
Start-Sleep -Seconds 1
Toggle-Element (Find-ByName $cfg.audit.logOpenCheck) | Out-Null
Click-Element (Find-ByName $cfg.buttons.saveSettings) | Out-Null
Start-Sleep -Seconds 3

# --- audit page: every filter refreshes the table without the refresh button
Nav $cfg.nav.audit | Out-Null
Start-Sleep -Seconds 2

$total = Get-LoggedCount
Check 'audit page loads records' ($total -eq 3) "expected 3 rows, got $total"

# Action: in-memory filter (no database round trip).
$picked = Select-Option $cfg.audit.actionField $cfg.audit.actionSettings
$afterSettings = Get-LoggedCount
Check 'action filter applies without refresh' ($picked -and $afterSettings -eq 1) "picked=$picked, rows=$afterSettings"

$picked = Select-Option $cfg.audit.actionField $cfg.audit.actionCreate
$afterCreate = Get-LoggedCount
Check 'create filter applies without refresh' ($picked -and $afterCreate -eq 2) "picked=$picked, rows=$afterCreate"

$picked = Select-Option $cfg.audit.actionField $cfg.audit.actionAll
$afterAll = Get-LoggedCount
Check 'all-actions filter restores rows' ($picked -and $afterAll -eq 3) "picked=$picked, rows=$afterAll"

# Source: switching the database requires a reload (shared DB is not configured -> empty).
$picked = Select-Option $cfg.audit.sourceField $cfg.audit.sourceShared
$afterShared = Get-LoggedCount
Check 'source filter reloads shared database' ($picked -and $afterShared -eq 0) "picked=$picked, rows=$afterShared"

$picked = Select-Option $cfg.audit.sourceField $cfg.audit.sourceBoth
$afterBoth = Get-LoggedCount
Check 'source filter restores local rows' ($picked -and $afterBoth -eq 3) "picked=$picked, rows=$afterBoth"

# Limit: changing the value refreshes the table (debounced) without the refresh button.
$clicked = Click-Spin $cfg.audit.limitField $cfg.audit.decreaseButton ([int]$cfg.audit.limitClicks)
Start-Sleep -Seconds 2
$limitValue = Get-Number-Value $cfg.audit.limitField
$afterLimit = Get-LoggedCount
Check 'limit change keeps table without refresh' ($clicked -and $limitValue -eq $cfg.audit.limitValue -and $afterLimit -eq 3) "clicked=$clicked, value=$limitValue, rows=$afterLimit"

# The refresh button still works.
Click-Element (Find-ByName $cfg.buttons.refresh) | Out-Null
Start-Sleep -Seconds 3
$afterRefresh = Get-LoggedCount
Check 'refresh button still works' ($afterRefresh -eq 3) "expected 3 rows, got $afterRefresh"

# --- finish ----------------------------------------------------------------
$results.Add('')
$results.Add("FAILURES: $failures")
$results | Set-Content $report -Encoding UTF8

if (-not $process.HasExited) { $process.CloseMainWindow() | Out-Null; Start-Sleep -Seconds 2 }
if (-not $process.HasExited) { $process.Kill() }

"Report: $report (failures: $failures)"
