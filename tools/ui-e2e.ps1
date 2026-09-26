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
Add-Type -AssemblyName System.Windows.Forms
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
    # ToggleSwitch (переключатель режима поиска) поддерживает только TogglePattern.
    try {
        $pattern = $element.GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern)
        $pattern.Toggle()
        return $true
    } catch { }
    try {
        $pattern = $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
        $pattern.Invoke()
        return $true
    } catch { }
    return $false
}

# Поле выпадающего селектора (SelectField) ищется по AutomationId кнопки-поля.
function Find-ById([string]$id) {
    $c = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    return $window.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
}

# Открывает список селектора.
function Open-SelectField([string]$id) {
    $element = Find-ById $id
    if (-not $element) { return $false }
    # Флайаут закрывается, если окно теряет активацию, поэтому окно выводится на передний план.
    [Native.Mouse]::SetForegroundWindow([System.IntPtr]$window.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 200
    try {
        $element.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
    } catch {
        return $false
    }
    # Список наполняется не мгновенно: ждём появления пунктов, иначе проверка «плавает».
    for ($i = 0; $i -lt 12; $i++) {
        Start-Sleep -Milliseconds 500
        if ((Get-Options $id).Count -gt 0) { return $true }
    }
    return $false
}

# Пункты открытого списка: узкие элементы списка рядом с полем (строки таблицы шире и отсекаются).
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
                $list += [pscustomobject]@{ Name = $item.Current.Name; Top = [int]$r.Top; Element = $item }
            }
        } catch { }
    }
    return $list
}

function Send-Escape {
    [Native.Mouse]::SetForegroundWindow([System.IntPtr]$window.Current.NativeWindowHandle) | Out-Null
    Start-Sleep -Milliseconds 300
    [System.Windows.Forms.SendKeys]::SendWait('{ESC}')
    Start-Sleep -Milliseconds 1000
}

# Проверяет главное требование: список открывается в одном и том же месте независимо от выбранного пункта.
function Test-DropdownAnchor([string]$label, [string]$id) {
    if (-not (Open-SelectField $id)) {
        Check "$label list opens" $false "field '$id' not found or list did not open"
        return
    }

    $first = @(Get-Options $id)
    Check "$label list opens" ($first.Count -gt 0) 'no options found'
    if ($first.Count -eq 0) { Send-Escape; return }

    # Выбираем другой пункт и открываем список повторно.
    $index = [math]::Min(2, $first.Count - 1)
    Click-Element $first[$index].Element | Out-Null
    Start-Sleep -Seconds 2

    if (-not (Open-SelectField $id)) {
        Check "$label list reopens" $false "field '$id' not found"
        return
    }

    $second = @(Get-Options $id)
    if ($second.Count -eq 0) {
        Check "$label list reopens" $false 'no options found'
        return
    }

    $sameCount = ($first.Count -eq $second.Count)
    $sameTops = $true
    for ($k = 0; $k -lt [math]::Min($first.Count, $second.Count); $k++) {
        if ($first[$k].Top -ne $second[$k].Top) { $sameTops = $false }
    }

    $before = ($first | ForEach-Object { $_.Top }) -join ','
    $after = ($second | ForEach-Object { $_.Top }) -join ','
    Check "$label list keeps position" ($sameCount -and $sameTops) "tops before: $before / after: $after"

    # Выбор применился к полю.
    $field = Find-ById $id
    $selected = ($first[$index].Name)
    $fieldName = if ($field) { $field.Current.Name } else { '' }
    Check "$label shows selected value" ($fieldName -like "*$selected*") "field name '$fieldName' does not contain '$selected'"

    Send-Escape
    $left = @(Get-Options $id)
    Check "$label list closes on Escape" ($left.Count -eq 0) 'list is still open'
}

# Переключатель режима поиска подписан своим текущим значением: «Нечёткий» (вкл.) / «Точный» (выкл.).
# Режим сохраняется в настройках, поэтому перед проверками состояние приводится к нужному.
function Set-SearchMode([bool]$fuzzy) {
    $target = if ($fuzzy) { $cfg.test.fuzzyToggle } else { $cfg.test.exactToggle }
    $other = if ($fuzzy) { $cfg.test.exactToggle } else { $cfg.test.fuzzyToggle }

    if (Find-ByName $target) { return $true }

    $element = Find-ByName $other
    if (-not $element) { return $false }

    Click-Element $element | Out-Null
    Start-Sleep -Seconds 2
    return ($null -ne (Find-ByName $target))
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

# Строка фильтров: подпись «Записей» вынесена из NumberBox.Header (штатный заголовок рисуется
# крупнее), поэтому все три поля и кнопка «Обновить» должны стоять на одной линии.
$auditTops = @()
foreach ($id in @('ActionBox', 'SourceBox', 'LimitBox')) {
    $element = Find-ById $id
    if ($element) { $auditTops += [int]$element.Current.BoundingRectangle.Top }
}
$refresh = Find-ByName 'Обновить'
$refreshTop = if ($refresh) { [int]$refresh.Current.BoundingRectangle.Top } else { -1 }
$tops = @($auditTops + $refreshTop)
$onOneLine = ($auditTops.Count -eq 3) -and (($tops | Select-Object -Unique).Count -eq 1)
Check 'audit filter row is on one line' $onOneLine "tops: $($tops -join ',')"

$captions = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
    (New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, 'Записей')))
$captionBottom = -1
foreach ($item in $captions) {
    if ($item.Current.ControlType -eq [System.Windows.Automation.ControlType]::Text) {
        $captionBottom = [int]$item.Current.BoundingRectangle.Bottom
    }
}
$captionOk = ($captionBottom -gt 0) -and ($auditTops.Count -eq 3) -and ($captionBottom -le $auditTops[2])
Check 'limit caption sits above the field' $captionOk "caption bottom: $captionBottom"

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
Check 'duplicate dialog title' (Contains-Anywhere $cfg.test.mergeDialogTitle) "title '$($cfg.test.mergeDialogTitle)' not found"
Check 'duplicate dialog hides source' (-not (Contains-Anywhere $cfg.test.mergeDialogWithoutSource)) 'source in parentheses still shown'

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

# --- exact search mode: notice hidden, layout stays still -------------------
Set-SearchMode $true | Out-Null

$searchBox = Find-ByName $cfg.fields.search
$searchRectBefore = $null
if ($searchBox) { $searchRectBefore = $searchBox.Current.BoundingRectangle }

Check 'fuzzy mode shows N label' (Contains $cfg.test.distanceLabel) "label '$($cfg.test.distanceLabel)' not found"
Check 'search mode toggle found' ($null -ne (Find-ByName $cfg.test.fuzzyToggle)) "toggle '$($cfg.test.fuzzyToggle)' not found"

Set-SearchMode $false | Out-Null
Start-Sleep -Seconds 1
Dump-Tree (Join-Path $env:TEMP 'e2e-exact-mode.txt')

Check 'exact mode hides the notice' (-not (Contains $cfg.test.exactNotice)) "text '$($cfg.test.exactNotice)' found"
Check 'exact mode clears N label' (-not (Contains $cfg.test.distanceLabel)) "label '$($cfg.test.distanceLabel)' still shown"

$searchBox = Find-ByName $cfg.fields.search
if ($searchBox -and $searchRectBefore) {
    $searchRectAfter = $searchBox.Current.BoundingRectangle
    $widthDelta = [math]::Abs($searchRectAfter.Width - $searchRectBefore.Width)
    $leftDelta = [math]::Abs($searchRectAfter.Left - $searchRectBefore.Left)
    Check 'search box does not move in exact mode' (($widthDelta -lt 2) -and ($leftDelta -lt 2)) `
        "left $($searchRectBefore.Left)->$($searchRectAfter.Left), width $($searchRectBefore.Width)->$($searchRectAfter.Width)"
}

# Возвращаем нечёткий режим, чтобы следующий запуск начинался в предсказуемом состоянии.
Set-SearchMode $true | Out-Null
Check 'fuzzy mode restored' (Contains $cfg.test.distanceLabel) "label '$($cfg.test.distanceLabel)' not restored"

# --dropdown lists: opening position must not depend on the selected item ----
Nav $cfg.nav.audit | Out-Null
Start-Sleep -Seconds 2
Test-DropdownAnchor 'action filter' $cfg.test.dropdowns.action
Test-DropdownAnchor 'source filter' $cfg.test.dropdowns.source

Nav $cfg.nav.form | Out-Null
Start-Sleep -Seconds 2
Test-DropdownAnchor 'save target' $cfg.test.dropdowns.target

Nav $cfg.nav.settings | Out-Null
Start-Sleep -Seconds 2
Test-DropdownAnchor 'theme field' $cfg.test.dropdowns.theme

# --- finish ----------------------------------------------------------------
$results.Add('')
$results.Add("FAILURES: $failures")
$results | Set-Content $report -Encoding UTF8

if (-not $process.HasExited) { $process.CloseMainWindow() | Out-Null; Start-Sleep -Seconds 2 }
if (-not $process.HasExited) { $process.Kill() }

"Report: $report (failures: $failures)"
