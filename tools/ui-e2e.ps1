# End-to-end smoke test through UI Automation.
# Creates a test file/folder, saves two records (file + folder), checks fuzzy search,
# audit journal and alphabetical tags. ASCII-only on purpose (PowerShell 5.1 reads .ps1 as ANSI).
# Usage:
#   powershell -ExecutionPolicy Bypass -File tools\ui-e2e.ps1
#   powershell -ExecutionPolicy Bypass -File tools\ui-e2e.ps1 -Exe "bin\Release\...\publish\DocsTagger.exe"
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
$report = Join-Path $env:TEMP 'uie2e.txt'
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

$testRoot = Join-Path $env:TEMP 'DocsTaggerTest'
Remove-Item $testRoot -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $testRoot | Out-Null

$filePath = Join-Path $testRoot $cfg.test.fileName
Set-Content -Path $filePath -Value 'test content' -Encoding UTF8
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

function Click-Element($element) {
    if (-not $element) { return $false }
    try {
        $pattern = $element.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
        $pattern.Select()
        return $true
    } catch { }
    try {
        $pattern = $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $pattern.Invoke()
        return $true
    } catch { }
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

function Get-Field([string]$name) {
    $element = Find-ByName $name
    if (-not $element) { return '' }
    try {
        return $element.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).Current.Value
    } catch {
        return ''
    }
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

function Dump-Tree([string]$file) {
    (Get-Texts) | Set-Content $file -Encoding UTF8
}

function Contains([string]$needle) {
    foreach ($text in Get-Texts) {
        if ($text -like "*$needle*") { return $true }
    }
    return $false
}

# WinUI popups (suggestion lists, ContentDialog) may live in a separate HWND,
# so dialog checks search the whole desktop tree of this process.
function Find-Anywhere([string]$name) {
    $conditions = New-Object System.Collections.Generic.List[System.Windows.Automation.Condition]
    $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)))
    $conditions.Add((New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)))
    $condition = New-Object System.Windows.Automation.AndCondition($conditions.ToArray())
    return [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
        [System.Windows.Automation.TreeScope]::Descendants, $condition)
}

function Get-Texts-Anywhere {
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

function Contains-Anywhere([string]$needle) {
    foreach ($text in Get-Texts-Anywhere) {
        if ($text -like "*$needle*") { return $true }
    }
    return $false
}

# --- create file record ----------------------------------------------------
Nav $cfg.nav.form | Out-Null
Set-Field $cfg.fields.path $filePath | Out-Null
Set-Field $cfg.fields.description $cfg.test.description | Out-Null
Set-Field $cfg.fields.tags $cfg.test.fileTags | Out-Null
Set-Field $cfg.fields.tags $cfg.test.buttonTag | Out-Null
Click-Element (Find-ByName $cfg.buttons.addTag) | Out-Null
Check 'add-button tag chip' (Contains $cfg.test.expectedButtonTag) 'chip not found'

$autoName = Get-Field $cfg.fields.name
Check 'auto name from path' ($autoName -eq $cfg.test.fileName) "got '$autoName'"

Click-Element (Find-ByName $cfg.buttons.save) | Out-Null
Start-Sleep -Seconds 3
Dump-Tree (Join-Path $env:TEMP 'e2e-form-file.txt')
Check 'file record saved' (Contains 'Запись сохранена') 'status message not found'

# --- notification auto-close (5 s) -----------------------------------------
Start-Sleep -Seconds 7
Check 'notification auto-closes in 5s' (-not (Contains 'Запись сохранена')) 'status message still visible'

# --- create folder record --------------------------------------------------
Nav $cfg.nav.documents | Out-Null
Nav $cfg.nav.form | Out-Null
Set-Field $cfg.fields.path $folderPath | Out-Null
Set-Field $cfg.fields.tags $cfg.test.folderTags | Out-Null
Click-Element (Find-ByName $cfg.buttons.save) | Out-Null
Start-Sleep -Seconds 3

# --- documents page --------------------------------------------------------
Nav $cfg.nav.documents | Out-Null
Start-Sleep -Seconds 1
Dump-Tree (Join-Path $env:TEMP 'e2e-documents.txt')
Check 'file visible in table' (Contains $cfg.test.fileName) 'file name not found'
Check 'folder visible in table' (Contains $cfg.test.folderName) 'folder name not found'
Check 'tags alphabetical' (Contains $cfg.test.expectedFolderTags) "expected '$($cfg.test.expectedFolderTags)'"
Check 'two records counted' (Contains 'Всего записей: 2') 'record counter not found'

# --- fuzzy search ----------------------------------------------------------
Set-Field $cfg.fields.search $cfg.test.fuzzyQuery | Out-Null
Start-Sleep -Seconds 2
Dump-Tree (Join-Path $env:TEMP 'e2e-search-fuzzy.txt')
Check 'fuzzy search finds record' (Contains $cfg.test.fileName) "query '$($cfg.test.fuzzyQuery)' did not match"
Check 'fuzzy search result count' (Contains 'Найдено: 1 из 2') 'unexpected result count'

Set-Field $cfg.fields.search $cfg.test.foreignQuery | Out-Null
Start-Sleep -Seconds 2
Check 'foreign query filters out record' (-not (Contains $cfg.test.fileName)) 'record still visible'

Set-Field $cfg.fields.search '' | Out-Null
Start-Sleep -Seconds 2

# --- audit page ------------------------------------------------------------
Nav $cfg.nav.audit | Out-Null
Start-Sleep -Seconds 2
Dump-Tree (Join-Path $env:TEMP 'e2e-audit.txt')
Check 'audit contains create action' (Contains $cfg.test.expectedAction) 'create action not found'
Check 'folder detected as folder' (Contains $cfg.test.expectedFolderType) 'folder was recorded as a file'

# --- settings page ---------------------------------------------------------
Nav $cfg.nav.settings | Out-Null
Start-Sleep -Seconds 2
Check 'settings shows N threshold' (Contains 'Расстояние Левенштейна (N)') 'N field not found'

# --- value label, arbitrary text record, auto-hiding notification ----------
Nav $cfg.nav.form | Out-Null
Set-Field $cfg.fields.path $cfg.test.linkValue | Out-Null
Set-Field $cfg.fields.name $cfg.test.textName | Out-Null
Check 'link label shown' (Contains $cfg.test.expectedLinkLabel) "label '$($cfg.test.expectedLinkLabel)' not found"

Set-Field $cfg.fields.path $cfg.test.textValue | Out-Null
Check 'text label shown' (Contains $cfg.test.expectedTextLabel) "label '$($cfg.test.expectedTextLabel)' not found"

Set-Field $cfg.fields.name $cfg.test.textName | Out-Null
Set-Field $cfg.fields.tags $cfg.test.textTags | Out-Null
Click-Element (Find-ByName $cfg.buttons.save) | Out-Null
Start-Sleep -Seconds 2
Dump-Tree (Join-Path $env:TEMP 'e2e-form-text.txt')
Check 'text record saved' (Contains $cfg.test.expectedSaved) 'status message not found'

Start-Sleep -Seconds 6
Check 'notification auto-closed after 5s' (-not (Contains $cfg.test.expectedSaved)) 'notification is still visible'

# --- duplicate value: update the record and merge tags ---------------------
Nav $cfg.nav.form | Out-Null
Set-Field $cfg.fields.path $cfg.test.textValue | Out-Null
Set-Field $cfg.fields.name $cfg.test.secondTextName | Out-Null
Set-Field $cfg.fields.tags $cfg.test.mergeTag | Out-Null
Click-Element (Find-ByName $cfg.buttons.save) | Out-Null
Start-Sleep -Seconds 2
Dump-Tree (Join-Path $env:TEMP 'e2e-duplicate-dialog.txt')

Check 'duplicate dialog shown' (Contains-Anywhere $cfg.test.mergeButton) "button '$($cfg.test.mergeButton)' not found"

Click-Element (Find-Anywhere $cfg.test.mergeButton) | Out-Null
Start-Sleep -Seconds 3
Dump-Tree (Join-Path $env:TEMP 'e2e-merge.txt')
Check 'merge status shown' (Contains $cfg.test.expectedMergedStatus) "status '$($cfg.test.expectedMergedStatus)' not found"

Nav $cfg.nav.documents | Out-Null
Start-Sleep -Seconds 2
Dump-Tree (Join-Path $env:TEMP 'e2e-merge-documents.txt')
Check 'merge keeps single record' (Contains $cfg.test.expectedRecordCountAfterMerge) 'unexpected record count'
Check 'merge updates name' (Contains $cfg.test.secondTextName) 'updated name not found'
Check 'merge unions tags' (Contains $cfg.test.expectedMergedTags) "expected '$($cfg.test.expectedMergedTags)'"

# --- finish ----------------------------------------------------------------
$results.Add('')
$results.Add("FAILURES: $failures")
$results | Set-Content $report -Encoding UTF8

if (-not $process.HasExited) { $process.CloseMainWindow() | Out-Null; Start-Sleep -Seconds 2 }
if (-not $process.HasExited) { $process.Kill() }

"Report: $report (failures: $failures)"
