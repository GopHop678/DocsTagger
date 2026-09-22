# Removes duplicated "## ... v2" blocks from README.md, keeping the first one.
# ASCII-only on purpose (Windows PowerShell 5.1 reads .ps1 as ANSI without BOM).
$path = 'c:\Users\ADMIN\Desktop\DocsTagger\README.md'
$lines = [IO.File]::ReadAllLines($path)
$out = New-Object System.Collections.Generic.List[string]
$seenHeader = $false
$i = 0

while ($i -lt $lines.Count) {
    $line = $lines[$i]

    if ($line -match '^## .*v2$') {
        if ($seenHeader) {
            # skip the duplicate block, including its trailing blank lines
            $i++
            while ($i -lt $lines.Count -and $lines[$i] -notmatch '^## ') { $i++ }
            while ($out.Count -gt 0 -and $out[$out.Count - 1].Trim().Length -eq 0) { $out.RemoveAt($out.Count - 1) }
            $out.Add('')
            continue
        }
        $seenHeader = $true
    }

    $out.Add($line)
    $i++
}

[IO.File]::WriteAllLines($path, $out, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "lines: $($out.Count) (was $($lines.Count))"
