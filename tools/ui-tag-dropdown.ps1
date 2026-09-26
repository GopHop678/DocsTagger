# Checks the tag suggestion dropdown with real mouse clicks:
#   1) clicking the tag text field opens the dropdown;
#   2) clicking a suggestion adds the tag chip and closes the dropdown;
#   3) clicking outside the dropdown closes it.
# ASCII-only on purpose (PowerShell 5.1 reads .ps1 as ANSI).
# Usage: powershell -ExecutionPolicy Bypass -File tools\ui-tag-dropdown.ps1
param(
    [string]$Exe = ''
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
Add-Type -Namespace Native -Name Mouse -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
[DllImport("user32.dll")] public static extern bool SetForegroundWindow(System.IntPtr hWnd);
[DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, System.UIntPtr extra);
'@

$cfg = Get-Content -Raw -Encoding UTF8 (Join-Path $PSScriptRoot 'ui-e2e.json') | ConvertFrom-Json
$report = Join-Path $env:TEMP 'uitagdrop.txt'
$results = New-Object System.Collections.Generic.List[string]
$failures = 0
$seedTag = 'drop_seed'

function Check([string]$name, [bool]$ok, [string]$details) {
    $line = if ($ok) { "PASS  $name" } else { "FAIL  $name :: $details" }
    if (-not $ok) { $script:failures++ }
    $script:results.Add($line)
}

Remove-Item (Join-Path $env:LOCALAPPDATA 'DocsTagger') -Recurse -Force -ErrorAction SilentlyContinue

$testRoot = Join-Path $env:TEMP 'DocsTaggerDropTest'
Remove-Item $testRoot -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $testRoot | Out-Null
$filePath = Join-Path $testRoot $cfg.test.fileName
Set-Content -Path $filePath -Value 'drop test' -Encoding UTF8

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

[Native.Mouse]::SetForegroundWindow([System.IntPtr]$window.Current.NativeWindowHandle) | Out-Null
function Find-Any([string]$name, [string]$typeName) {
    $conditions = New-Object System.Collections.Generic.List[System.Windows.Automation.Condition]
    $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)))
    $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)))
    if (-not [string]::IsNullOrEmpty($typeName)) {
        $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::$typeName)))
    }

    # WinUI popups (the suggestion list) may live in a separate HWND,
    # so the whole desktop tree of this process is searched.
    $condition = New-Object System.Windows.Automation.AndCondition($conditions.ToArray())
    return [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Find-ByName([string]$name) { return Find-Any $name '' }

function Center-Of($element) {
    $rect = $element.Current.BoundingRectangle
    if ($rect.Width -le 0 -or $rect.Height -le 0) { return $null }
    return @([int]($rect.Left + $rect.Width / 2), [int]($rect.Top + $rect.Height / 2))
}

function Click-Point([int]$x, [int]$y) {
    [Native.Mouse]::SetCursorPos($x, $y) | Out-Null
    Start-Sleep -Milliseconds 250
    [Native.Mouse]::mouse_event(0x0002, 0, 0, 0, [System.UIntPtr]::Zero)
    Start-Sleep -Milliseconds 150
    [Native.Mouse]::mouse_event(0x0004, 0, 0, 0, [System.UIntPtr]::Zero)
    Start-Sleep -Milliseconds 800
}

function Click-Element($element) {
    if (-not $element) { return $false }
    $point = Center-Of $element
    if (-not $point) { return $false }

    # Real mouse clicks land in whatever window is on top, so the tested window
    # is brought back to the foreground before every click.
    [Native.Mouse]::SetForegroundWindow([System.IntPtr]$window.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 250

    Click-Point $point[0] $point[1]
    return $true
}

function Set-Field([string]$name, [string]$value) {
    $element = Find-ByName $name
    if (-not $element) { return $false }
    $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
    Start-Sleep -Milliseconds 900
    return $true
}

function Get-Field([string]$name) {
    $element = Find-ByName $name
    if (-not $element) { return '' }
    return $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
}

function Get-Texts {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
    $all = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants, $condition)
    $list = @()
    foreach ($item in $all) {
        try { if ($item.Current.Name) { $list += $item.Current.Name } } catch { }
    }
    return $list
}

function Contains([string]$needle) {
    foreach ($text in Get-Texts) {
        if ($text -like "*$needle*") { return $true }
    }
    return $false
}

# Waits until the probe returns true (UI updates are asynchronous).
function Wait-Until([scriptblock]$probe, [int]$seconds) {
    for ($attempt = 0; $attempt -lt ($seconds * 2); $attempt++) {
        if (& $probe) { return $true }
        Start-Sleep -Milliseconds 500
    }
    return [bool](& $probe)
}

# Saves all element names of the tested process (used to inspect failures).
function Dump-Tree([string]$file) {
    (Get-Texts) | Set-Content $file -Encoding UTF8
}

function Suggestion-Visible([string]$tag) {
    return (Find-Any $tag 'ListItem') -ne $null
}

# Chips are rendered as Text elements; returns their names with screen rectangles.
function Get-ChipRects([string]$prefix) {
    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)),
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Text)))
    $all = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants, $condition)
    $list = @()
    foreach ($item in $all) {
        try {
            if ($item.Current.Name -like "$prefix*") {
                $list += [pscustomobject]@{ Name = $item.Current.Name; Rect = $item.Current.BoundingRectangle }
            }
        } catch { }
    }
    return $list
}

# Возвращает кнопки «×» в полосе строки чипов (кнопки удаления тега не имеют имени).
function Get-RemoveButtons([double]$chipTop, [double]$chipBottom) {
    $condition = New-Object System.Windows.Automation.AndCondition(
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)),
        (New-Object System.Windows.Automation.PropertyCondition(
            [System.Windows.Automation.AutomationElement]::ControlTypeProperty,
            [System.Windows.Automation.ControlType]::Button)))
    $all = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
        [System.Windows.Automation.TreeScope]::Descendants, $condition)
    $list = @()
    foreach ($item in $all) {
        try {
            $rect = $item.Current.BoundingRectangle
            if ([string]::IsNullOrEmpty($item.Current.Name) -and
                $rect.Top -ge ($chipTop - 30) -and $rect.Bottom -le ($chipBottom + 30)) {
                $list += $item
            }
        } catch { }
    }
    return $list
}

function Invoke-Element($element) {
    if (-not $element) { return $false }
    try {
        $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
        return $true
    } catch { }
    return (Click-Element $element)
}

# --- open the form ---------------------------------------------------------
Click-Element (Find-Any $cfg.nav.form 'ListItem') | Out-Null
Start-Sleep -Seconds 2

if (-not (Find-ByName $cfg.fields.tags)) {
    Click-Element (Find-Any $cfg.nav.form 'ListItem') | Out-Null
    Start-Sleep -Seconds 2
}

# seed one known tag in the database so the dropdown has something to show:
# the tag is saved as a record, then the form is opened again.
Set-Field $cfg.fields.path $filePath | Out-Null
Set-Field $cfg.fields.tags $seedTag | Out-Null
Click-Element (Find-ByName $cfg.buttons.addTag) | Out-Null
Start-Sleep -Seconds 1
Click-Element (Find-ByName $cfg.buttons.save) | Out-Null
Start-Sleep -Seconds 3
Check 'seed record saved' (Contains $seedTag) 'seed tag not found after save'

Click-Element (Find-Any $cfg.nav.form 'ListItem') | Out-Null
Start-Sleep -Seconds 2

if (-not (Find-ByName $cfg.fields.tags)) {
    Click-Element (Find-Any $cfg.nav.form 'ListItem') | Out-Null
    Start-Sleep -Seconds 2
}

$tagField = Find-ByName $cfg.fields.tags
Check 'tag field found' ($null -ne $tagField) 'tag input not found'

if (-not $tagField) {
    $results.Add('')
    $results.Add("FAILURES: $failures")
    $results | Set-Content $report -Encoding UTF8
    if (-not $process.HasExited) { $process.Kill() }
    exit 1
}

# --- 1. click on the text field opens the dropdown -------------------------
Click-Element $tagField | Out-Null
Check 'dropdown opens on field click' (Suggestion-Visible $seedTag) 'suggestion list not found'

# --- 2. click on the field again keeps it open (field already focused) -----
Click-Element $tagField | Out-Null
Check 'dropdown reopens on second click' (Suggestion-Visible $seedTag) 'suggestion list closed'

# --- 3. click outside closes the dropdown ----------------------------------
Click-Element (Find-ByName $cfg.fields.path) | Out-Null
Check 'dropdown closes on outside click' (-not (Suggestion-Visible $seedTag)) 'list still open'

# --- 4. typing a query filters the suggestions -----------------------------
Set-Field $cfg.fields.tags 'dro' | Out-Null
Check 'query shows matching suggestion' (Suggestion-Visible $seedTag) 'suggestion not found'

Set-Field $cfg.fields.tags 'zzzq' | Out-Null
Check 'foreign query hides suggestions' (-not (Suggestion-Visible $seedTag)) 'suggestion still shown'

# --- 5. picking a suggestion adds the chip and closes the list -------------
Set-Field $cfg.fields.tags '' | Out-Null
Click-Element $tagField | Out-Null
$item = Find-Any $seedTag 'ListItem'
Check 'suggestion item reachable' ($null -ne $item) 'list item not found'

Click-Element $item | Out-Null
Start-Sleep -Seconds 1
Check 'suggestion click closes dropdown' (-not (Suggestion-Visible $seedTag)) 'list still open'
Check 'suggestion click adds chip' (Wait-Until { Contains $seedTag } 5) 'tag chip not found'

$remaining = Get-Field $cfg.fields.tags
Check 'tag field cleared after pick' ($remaining -eq '') "field still contains '$remaining'"

# --- 6. the list does not reopen by itself after a pick ---------------------
Start-Sleep -Seconds 2
Check 'list stays closed after pick' (-not (Suggestion-Visible $seedTag)) 'list reopened automatically'

Click-Element $tagField | Out-Null
Check 'list opens on click after pick' (Suggestion-Visible $seedTag) 'suggestion list not found'
Click-Element (Find-ByName $cfg.fields.path) | Out-Null

# --- 7. adding a second tag via the Add button clears the field -------------
$secondTag = 'drop_second'
Set-Field $cfg.fields.tags $secondTag | Out-Null
$typed = Get-Field $cfg.fields.tags
Check 'second tag typed into field' ($typed -eq $secondTag) "field contains '$typed'"
Click-Element (Find-ByName $cfg.buttons.addTag) | Out-Null
Start-Sleep -Seconds 1
Check 'add button adds second tag' (Wait-Until { Contains $secondTag } 5) 'second tag chip not found'
Dump-Tree (Join-Path $env:TEMP 'tagdrop-step7.txt')
Check 'first chip still visible' (Contains $seedTag) 'first chip disappeared'

$remaining = Get-Field $cfg.fields.tags
Check 'tag field empty after second tag' ($remaining -eq '') "field still contains '$remaining'"
Check 'list closed after add button' (-not (Suggestion-Visible $seedTag)) 'list still open'

# --- 8. many long tags wrap onto the next line and stay inside the field ----
$wrapTags = @()
for ($index = 1; $index -le 12; $index++) {
    $wrapTags += ('wrap_layout_tag_{0:d2}' -f $index)
}

foreach ($wrapTag in $wrapTags) {
    Set-Field $cfg.fields.tags $wrapTag | Out-Null
    Click-Element (Find-ByName $cfg.buttons.addTag) | Out-Null
    Start-Sleep -Milliseconds 300
}

Start-Sleep -Seconds 1
$chips = @()
for ($attempt = 0; $attempt -lt 12; $attempt++) {
    $chips = @(Get-ChipRects 'wrap_layout_tag_')
    if ($chips.Count -eq 12) { break }
    Start-Sleep -Milliseconds 500
}
Check 'all wrap tags added as chips' ($chips.Count -eq 12) "expected 12 chips, got $($chips.Count)"

$rows = @{}
$tooWide = @()
$rowRight = 0.0

# The chips row spans the whole editor width, up to the right edge of the Add button.
$addButton = Find-ByName $cfg.buttons.addTag
if ($addButton) { $rowRight = $addButton.Current.BoundingRectangle.Right }

foreach ($chip in $chips) {
    if ($chip.Rect.Width -le 0) { continue }

    $rowKey = [int][math]::Round($chip.Rect.Top / 4) * 4
    $rows[$rowKey] = $true

    if ($rowRight -gt 0 -and $chip.Rect.Right -gt ($rowRight + 2)) {
        $tooWide += $chip.Name
    }
}

Check 'chips wrap onto several rows' ($rows.Count -ge 2) "rows found: $($rows.Count)"
Check 'chips stay inside the field width' ($tooWide.Count -eq 0) "overflowing chips: $($tooWide -join ', ')"

# --- 9. chip removal by the × button ----------------------------------------
$target = @(Get-ChipRects 'drop_second')
Check 'removable chip found' ($target.Count -eq 1) "expected 1 chip, got $($target.Count)"

if ($target.Count -eq 1) {
    $removeButtons = @(Get-RemoveButtons $target[0].Rect.Top $target[0].Rect.Bottom)
    Check 'chip remove button found' ($removeButtons.Count -ge 1) 'no remove button in the chips row'

    if ($removeButtons.Count -ge 1) {
        $first = $removeButtons | Sort-Object { $_.Current.BoundingRectangle.Left } | Select-Object -First 1
        Invoke-Element $first | Out-Null
        Start-Sleep -Seconds 2

        $left = @(Get-ChipRects 'drop_second')
        Check 'chip removed by × button' ($left.Count -eq 0) "chip 'drop_second' still visible"
    }
}

# --- finish ----------------------------------------------------------------
$results.Add('')
$results.Add("FAILURES: $failures")
$results | Set-Content $report -Encoding UTF8

if (-not $process.HasExited) { $process.CloseMainWindow() | Out-Null; Start-Sleep -Seconds 2 }
if (-not $process.HasExited) { $process.Kill() }

"Report: $report (failures: $failures)"

