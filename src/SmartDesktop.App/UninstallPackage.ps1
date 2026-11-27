$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$request = $env:SMARTDESKTOP_UNINSTALL_REQUEST | ConvertFrom-Json

function Assert-PlainDirectory([string]$Path) {
    for ($current = $Path; $null -ne $current -and $current -ne ''; $current = [IO.Path]::GetDirectoryName($current)) {
        $item = Get-Item -LiteralPath $current -Force
        if (!$item.PSIsContainer -or ($item.Attributes -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Offline))) {
            throw "Unavailable directory: $current"
        }
    }
}

function Assert-Hash([string]$Path, [string]$Hash) {
    Assert-PlainDirectory ([IO.Path]::GetDirectoryName($Path))
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -or ($item.Attributes -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::Offline -bor [IO.FileAttributes]::ReadOnly))) {
        throw "Package file changed: $Path"
    }
    $source = [IO.File]::OpenRead($Path)
    try {
        $sha = [Security.Cryptography.SHA256]::Create()
        try {
            $actualHash = [BitConverter]::ToString($sha.ComputeHash($source)).Replace('-', '')
            if ($actualHash -ne $Hash) { throw "Package file changed: $Path" }
        } finally { $sha.Dispose() }
    } finally { $source.Dispose() }
}

function Save-Receipt([string]$Message) {
    $folder = [IO.Path]::GetDirectoryName($request.receiptPath)
    [void][IO.Directory]::CreateDirectory($folder)
    Assert-PlainDirectory $folder
    $temporary = Join-Path $folder ('.uninstall-' + [guid]::NewGuid().ToString('N') + '.txt')
    [IO.File]::WriteAllText($temporary, $Message)
    if ([IO.File]::Exists($request.receiptPath)) {
        $previous = $temporary + '.previous'
        [IO.File]::Replace($temporary, $request.receiptPath, $previous)
        [IO.File]::Delete($previous)
    } else {
        [IO.File]::Move($temporary, $request.receiptPath)
    }
}

$code = 1
$moves = [Collections.Generic.List[object]]::new()
$staging = $null
$root = [IO.Path]::GetDirectoryName($request.executable)
try {
    if ([IO.Path]::GetFileName($request.executable) -ine 'SmartDesktop.App.exe' -or
        $root -eq [IO.Path]::GetPathRoot($root) -or $root -ieq $env:windir -or
        $root.StartsWith($env:windir + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Invalid SmartDesktop installation location.'
    }
    $parent = Get-Process -Id ([int]$request.processId) -ErrorAction SilentlyContinue
    if ($null -ne $parent) {
        try {
            if ($parent.Path -ine $request.executable -or
                $parent.StartTime.ToUniversalTime().Ticks -ne [long]$request.processStarted) { throw 'Process identity changed.' }
            if (!$parent.WaitForExit(60000)) { throw 'SmartDesktop did not exit in time.' }
        } finally { $parent.Dispose() }
    }
    $manifestPath = Join-Path $root 'smartdesktop-package.json'
    Assert-Hash $manifestPath $request.manifestHash
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.product -cne 'SmartDesktop' -or $manifest.version -ne 1 -or
        $manifest.files.Count -lt 4 -or $manifest.files.Count -gt 4096) { throw 'Invalid package manifest.' }

    $files = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $manifest.files) {
        $parts = $entry.path.Split('/')
        if ($entry.path.Length -gt 260 -or $entry.sha256 -notmatch '^[A-Fa-f0-9]{64}$' -or
            @($parts | Where-Object { $_ -eq '' -or $_.EndsWith('.') -or $_.EndsWith(' ') -or $_.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 }).Count -gt 0) {
            throw 'Invalid entry in package manifest.'
        }
        $full = Join-Path $root ($parts -join '\')
        Assert-Hash $full $entry.sha256
        $files.Add($full, $entry.sha256)
    }
    foreach ($name in @('SmartDesktop.App.exe', 'hostfxr.dll', 'coreclr.dll', 'PresentationFramework.dll')) {
        if (!$files.ContainsKey((Join-Path $root $name))) { throw 'Incomplete package manifest.' }
    }
    $files.Add($manifestPath, $request.manifestHash)
    $staging = Join-Path $root ('.smartdesktop-uninstall-' + [guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($staging)
    Assert-PlainDirectory $staging
    try {
        foreach ($entry in $files.GetEnumerator()) {
            Assert-Hash $entry.Key $entry.Value
            $to = Join-Path $staging ([string]$moves.Count)
            [IO.File]::Move($entry.Key, $to)
            $moves.Add([pscustomobject]@{ Source = $entry.Key; Staged = $to })
        }
    } catch {
        for ($i = $moves.Count - 1; $i -ge 0; $i--) {
            $move = $moves[$i]
            Assert-PlainDirectory ([IO.Path]::GetDirectoryName($move.Source))
            [IO.File]::Move($move.Staged, $move.Source)
        }
        [IO.Directory]::Delete($staging)
        throw
    }

    foreach ($move in $moves) { [IO.File]::Delete($move.Staged) }
    [IO.Directory]::Delete($staging)
    $directories = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($file in $files.Keys) {
        for ($directory = [IO.Path]::GetDirectoryName($file); $directory -ne $root; $directory = [IO.Path]::GetDirectoryName($directory)) {
            [void]$directories.Add($directory)
        }
    }
    foreach ($directory in (@($directories) + @($root) | Sort-Object { $_.Length } -Descending)) {
        Assert-PlainDirectory $directory
        if (![IO.Directory]::EnumerateFileSystemEntries($directory).GetEnumerator().MoveNext()) {
            [IO.Directory]::Delete($directory)
        }
    }
    Save-Receipt ('completed ' + [DateTimeOffset]::UtcNow.ToString('o'))
    $code = 0
} catch {
    Save-Receipt ('failed ' + $_.Exception.Message)
}
exit $code
