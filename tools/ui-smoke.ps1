# Smoke UI test: opens every section of the app and dumps the automation tree to %TEMP%\uiasmoke.txt
# Usage: powershell -ExecutionPolicy Bypass -File tools\ui-smoke.ps1
# Note: keep this file ASCII-only (Windows PowerShell 5.1 reads .ps1 as ANSI without BOM).
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

$exe = Join-Path $PSScriptRoot '..\bin\x64\Debug\net8.0-windows10.0.19041.0\win-x64\DocsTagger.exe'
$report = Join-Path $env:TEMP 'uiasmoke.txt'

# Navigation captions as code points: "Добавить запись", "Журнал", "Параметры", "Документы"
$sections = @(
    ([string][char]0x0414 + [char]0x043E + [char]0x0431 + [char]0x0430 + [char]0x0432 + [char]0x0438 + [char]0x0442 + [char]0x044C + [char]0x0020 + [char]0x0437 + [char]0x0430 + [char]0x043F + [char]0x0438 + [char]0x0441 + [char]0x044C),
    ([string][char]0x0416 + [char]0x0443 + [char]0x0440 + [char]0x043D + [char]0x0430 + [char]0x043B),
    ([string][char]0x041F + [char]0x0430 + [char]0x0440 + [char]0x0430 + [char]0x043C + [char]0x0435 + [char]0x0442 + [char]0x0440 + [char]0x044B),
    ([string][char]0x0414 + [char]0x043E + [char]0x043A + [char]0x0443 + [char]0x043C + [char]0x0435 + [char]0x043D + [char]0x0442 + [char]0x044B)
)

$process = Start-Process $exe -PassThru
Start-Sleep -Seconds 8

$root = [System.Windows.Automation.AutomationElement]::RootElement
$condition = New-Object System.Windows.Automation.PropertyCondition(
    [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $process.Id)
$window = $root.FindFirst([System.Windows.Automation.TreeScope]::Children, $condition)

if (-not $window) {
    "WINDOW NOT FOUND (process exited: $($process.HasExited))" | Set-Content $report -Encoding UTF8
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

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("WINDOW: $($window.Current.Name)")

foreach ($section in $sections) {
    $element = Find-ByName $section
    $clicked = Click-Element $element
    Start-Sleep -Seconds 3

    $lines.Add('')
    $lines.Add("=== SECTION: $section (clicked: $clicked) ===")

    $all = $window.FindAll([System.Windows.Automation.TreeScope]::Descendants,
        [System.Windows.Automation.Condition]::TrueCondition)
    foreach ($item in $all) {
        if ($item.Current.Name) {
            $lines.Add("   $($item.Current.ControlType.ProgrammaticName) :: $($item.Current.Name)")
        }
    }
}

$lines | Set-Content $report -Encoding UTF8

if (-not $process.HasExited) { $process.CloseMainWindow() | Out-Null; Start-Sleep -Seconds 2 }
if (-not $process.HasExited) { $process.Kill() }

"Report: $report"
