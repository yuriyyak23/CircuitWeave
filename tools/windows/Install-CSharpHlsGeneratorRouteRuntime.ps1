[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $BundleDirectory,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-fA-F]{64}$')]
    [string] $LockSha256,

    [Parameter(Mandatory = $true)]
    [string] $InstallDirectory,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9._-]{0,62}$')]
    [string] $WslDistributionName,

    [Parameter(Mandatory = $true)]
    [string] $CoreRuntimeLockFile,

    [Parameter(Mandatory = $true)]
    [string] $CaptureRuntimeLockFile,

    [Parameter(Mandatory = $true)]
    [string] $CaptureRuntimeAcquisitionReceiptFile
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Get-Sha256Bytes([byte[]] $Bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [Convert]::ToHexString($sha.ComputeHash($Bytes)).ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-Sha256File([string] $Path) {
    $stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [Convert]::ToHexString($sha.ComputeHash($stream)).ToLowerInvariant() }
    finally { $sha.Dispose(); $stream.Dispose() }
}

function Read-BoundedJson([byte[]] $Bytes, [long] $MaximumBytes, [string] $Label) {
    if ($Bytes.Length -lt 2 -or $Bytes.Length -gt $MaximumBytes) { throw "$Label size is outside its bound." }
    $encoding = [System.Text.UTF8Encoding]::new($false, $true)
    try { $text = $encoding.GetString($Bytes) }
    catch { throw "$Label is not valid UTF-8." }
    try { return ConvertFrom-Json -InputObject $text -AsHashtable -Depth 100 -ErrorAction Stop }
    catch { throw "$Label is malformed JSON: $($_.Exception.Message)" }
}

function Assert-ExactFields($Object, [string[]] $Expected, [string] $Label) {
    if ($Object -isnot [System.Collections.IDictionary]) { throw "$Label must be a JSON object." }
    $actual = @($Object.Keys | ForEach-Object { [string] $_ } | Sort-Object -CaseSensitive)
    $expectedSorted = @($Expected | Sort-Object -CaseSensitive)
    if (($actual -join "`n") -cne ($expectedSorted -join "`n")) { throw "$Label has an unexpected field set." }
}

function Test-Sha([object] $Value) {
    return ($Value -is [string] -and $Value -cmatch '^[0-9a-f]{64}$')
}

function ConvertFrom-LockedPath([string] $Encoded) {
    if ([string]::IsNullOrEmpty($Encoded) -or $Encoded.Length -gt 1024 -or
        $Encoded -notmatch '^(?:[A-Za-z0-9._+-]|%[0-9A-F]{2})+(?:/(?:[A-Za-z0-9._+-]|%[0-9A-F]{2})+)*$') {
        throw 'Route lock contains a malformed encoded POSIX path.'
    }
    $segments = [System.Collections.Generic.List[string]]::new()
    foreach ($segment in $Encoded.Split('/')) {
        $bytes = [System.Collections.Generic.List[byte]]::new()
        for ($i = 0; $i -lt $segment.Length;) {
            if ($segment[$i] -eq '%') {
                $bytes.Add([Convert]::ToByte($segment.Substring($i + 1, 2), 16))
                $i += 3
            } else {
                $bytes.Add([byte][char]$segment[$i])
                $i++
            }
        }
        try { $decoded = [System.Text.UTF8Encoding]::new($false, $true).GetString($bytes.ToArray()) }
        catch { throw 'Route lock path contains invalid UTF-8 percent encoding.' }
        if ($decoded -in @('', '.', '..') -or $decoded -match '[\\/:*?"<>|\x00-\x1f]' -or
            $decoded.EndsWith('.') -or $decoded.EndsWith(' ') -or
            $decoded -match '^(?i:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\..*)?$') {
            throw 'Route lock path cannot be represented safely on Windows.'
        }
        $segments.Add($decoded)
    }
    return [pscustomobject]@{ Posix = ($segments -join '/'); Windows = ($segments -join '\') }
}

function Test-ReparsePoint([System.IO.FileSystemInfo] $Item) {
    return (($Item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) -ne 0)
}

function Assert-NoReparseTree([string] $Root, [string] $Label) {
    $rootItem = Get-Item -LiteralPath $Root -Force -ErrorAction Stop
    if (Test-ReparsePoint $rootItem) { throw "$Label root is a reparse point." }
    if (-not $rootItem.PSIsContainer) { throw "$Label root is not a directory." }
    $stack = [System.Collections.Generic.Stack[string]]::new()
    $stack.Push($rootItem.FullName)
    while ($stack.Count -gt 0) {
        $directory = $stack.Pop()
        foreach ($child in Get-ChildItem -LiteralPath $directory -Force -ErrorAction Stop) {
            if (Test-ReparsePoint $child) { throw "$Label contains a reparse point: $($child.FullName)" }
            if ($child.PSIsContainer) { $stack.Push($child.FullName) }
        }
    }
}

function Invoke-Wsl([string] $WslExe, [string[]] $Arguments, [string] $Label) {
    $result = @(& $WslExe --distribution $WslDistributionName --exec @Arguments 2>&1)
    $code = $LASTEXITCODE
    if ($code -ne 0) { throw "$Label failed in WSL '$WslDistributionName' (exit $code): $($result -join ' ')" }
    return ($result -join "`n").Trim()
}

function Assert-WslRelease([string] $WslExe, [string] $ExpectedRelease) {
    $osRelease = Invoke-Wsl $WslExe @('/bin/cat', '/etc/os-release') 'WSL distribution identity check'
    $idMatch = [regex]::Match($osRelease, '(?m)^ID=(?:"(?<id>[^"]+)"|(?<id>[^\r\n]+))$')
    $versionMatch = [regex]::Match($osRelease, '(?m)^VERSION_ID=(?:"(?<version>[^"]+)"|(?<version>[^\r\n]+))$')
    if (-not $idMatch.Success -or $idMatch.Groups['id'].Value -cne 'ubuntu' -or
        -not $versionMatch.Success -or $versionMatch.Groups['version'].Value -cne $ExpectedRelease) {
        throw "WSL alias '$WslDistributionName' does not identify Ubuntu $ExpectedRelease."
    }
}

function Invoke-ModeRestore([string] $WslExe, [string] $StageRoot, [string[]] $ModeEntries) {
    $runtimePath = Join-Path $StageRoot 'runtime'
    $manifestPath = Join-Path $StageRoot '.cw-hls-route-executables.txt'
    $scriptPath = Join-Path $StageRoot '.cw-hls-route-restore-modes.sh'
    $utf8NoBom = [System.Text.UTF8Encoding]::new($false)
    [System.IO.File]::WriteAllText($manifestPath, (($ModeEntries -join "`n") + "`n"), $utf8NoBom)
    $shell = @'
#!/bin/sh
set -eu
runtime=$1
manifest=$2
case "$runtime" in /mnt/*) ;; *) echo 'runtime is not on the Windows-mounted volume' >&2; exit 2 ;; esac
if find "$runtime" -type l -print -quit | grep -q .; then echo 'runtime contains a symlink' >&2; exit 2; fi
find "$runtime" -type d -exec chmod 0755 -- {} +
find "$runtime" -type f -exec chmod 0644 -- {} +
while IFS="$(printf '\t')" read -r mode path; do
    [ -n "$path" ] || continue
    case "$path" in /*|../*|*/../*|*/..|*\\*) echo 'unsafe executable path' >&2; exit 2 ;; esac
    case "$mode" in 0644|0755) ;; *) echo 'unsafe mode marker' >&2; exit 2 ;; esac
done < "$manifest"
expected="$manifest.expected"
actual="$manifest.actual"
executable_paths="$manifest.executable-paths"
awk -F '\t' '{ print substr($1, 2) "\t" $2 }' "$manifest" | LC_ALL=C sort -t "$(printf '\t')" -k2,2 > "$expected"
awk -F '\t' -v root="$runtime/" '$1 == "0755" { print root $2 }' "$manifest" | LC_ALL=C sort > "$executable_paths"
xargs -r -d '\n' chmod 0755 -- < "$executable_paths"
find "$runtime" -type f -printf '%m\t%P\n' | LC_ALL=C sort -t "$(printf '\t')" -k2,2 > "$actual"
if ! cmp -s "$expected" "$actual"; then echo 'file mode restore failed' >&2; exit 2; fi
if find "$runtime" -type d ! -perm 0755 -print -quit | grep -q .; then echo 'directory mode restore failed' >&2; exit 2; fi
'@
    [System.IO.File]::WriteAllText($scriptPath, $shell.Replace("`r`n", "`n"), $utf8NoBom)
    $runtimeWsl = Invoke-Wsl $WslExe @('/usr/bin/wslpath', '-a', '-u', $runtimePath) 'runtime path conversion'
    $manifestWsl = Invoke-Wsl $WslExe @('/usr/bin/wslpath', '-a', '-u', $manifestPath) 'mode manifest path conversion'
    $scriptWsl = Invoke-Wsl $WslExe @('/usr/bin/wslpath', '-a', '-u', $scriptPath) 'mode script path conversion'
    Invoke-Wsl $WslExe @('/bin/sh', $scriptWsl, $runtimeWsl, $manifestWsl) 'POSIX mode restoration' | Out-Null
}

function Invoke-RouteDeployment {
    if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 or later is required for safe native argument forwarding.' }
    if (-not [System.OperatingSystem]::IsWindows()) { throw 'This deployment script must run in Windows PowerShell.' }

    $bundle = [System.IO.Path]::GetFullPath($BundleDirectory)
    $runtimeSource = Join-Path $bundle 'runtime'
    $routeLockPath = Join-Path $bundle 'csharp-hls-generator-route-runtime-lock.json'
    $destination = [System.IO.Path]::GetFullPath($InstallDirectory)
    $parent = [System.IO.Path]::GetDirectoryName($destination)
    if ([string]::IsNullOrWhiteSpace($parent) -or -not [System.IO.Directory]::Exists($parent)) { throw 'Install parent directory must already exist.' }
    if ($destination.Equals($parent, [StringComparison]::OrdinalIgnoreCase) -or
        [System.IO.Directory]::Exists($destination) -or [System.IO.File]::Exists($destination)) { throw 'Install destination must be new.' }
    if ($destination.Length -gt 1024) { throw 'Install destination path exceeds the supported Windows path bound.' }
    $bundlePrefix = $bundle.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar
    if ($destination.StartsWith($bundlePrefix, [StringComparison]::OrdinalIgnoreCase) -or
        $bundle.StartsWith($destination.TrimEnd('\', '/') + [System.IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Install destination and source bundle must not overlap.'
    }
    Assert-NoReparseTree $bundle 'Source bundle'

    $routeLockBytes = [System.IO.File]::ReadAllBytes($routeLockPath)
    $routeLockSha = Get-Sha256Bytes $routeLockBytes
    if ($routeLockSha -cne $LockSha256.ToLowerInvariant()) { throw 'Route lock SHA differs from the external pin.' }
    $lock = Read-BoundedJson $routeLockBytes 16777216 'Route lock'
    Assert-ExactFields $lock @('schema','runtime','rid','sourceHead','sourceSnapshotSha256','producerImageSha256','components','fileCount','totalBytes','files','pathEncoding') 'Route lock'
    if ($lock.schema -cne 'circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9' -or
        $lock.runtime -cne 'csharp-hls-generator-route-runtime' -or $lock.rid -cne 'linux-x64' -or
        $lock.pathEncoding -cne 'percent-utf8-upper-hex-v1' -or
        $lock.sourceHead -cnotmatch '^[0-9a-f]{40}$' -or -not (Test-Sha $lock.sourceSnapshotSha256) -or
        -not (Test-Sha $lock.producerImageSha256)) { throw 'Route lock identity or schema is unsupported.' }
    Assert-ExactFields $lock.components @('core','capture','system','python','cgroupHelper') 'Route lock components'
    Assert-ExactFields $lock.components.core @('lockSha256','sourceHead','sourceSnapshotSha256','buildToolchain') 'Core component'
    Assert-ExactFields $lock.components.capture @('lockSha256','sdkVersion','acquisitionReceiptSha256','manifestSha256','treeSha256','fileCount','totalBytes') 'Capture component'
    if (-not (Test-Sha $lock.components.core.lockSha256) -or
        -not (Test-Sha $lock.components.capture.lockSha256) -or
        -not (Test-Sha $lock.components.capture.acquisitionReceiptSha256) -or
        $lock.components.core.sourceHead -cne $lock.sourceHead -or
        $lock.components.core.sourceSnapshotSha256 -cne $lock.sourceSnapshotSha256) { throw 'Route lock component identity pins are malformed or inconsistent.' }
    if ($lock.components.capture.sdkVersion -cne '11.0.100' -or
        $lock.components.capture.fileCount -le 0 -or $lock.components.capture.totalBytes -le 0) { throw 'Route capture component metadata is unsupported.' }
    if ($lock.components.system.distribution -cne 'ubuntu' -or
        $lock.components.system.release -notin @('24.04','26.04') -or
        $lock.components.system.architecture -cne 'amd64') { throw 'Route lock must contain a supported full Ubuntu system identity.' }
    if ($lock.fileCount -isnot [int] -and $lock.fileCount -isnot [long]) { throw 'Route lock fileCount is malformed.' }
    if ($lock.totalBytes -isnot [int] -and $lock.totalBytes -isnot [long]) { throw 'Route lock totalBytes is malformed.' }
    if ($lock.fileCount -lt 1 -or $lock.fileCount -gt 30000 -or $lock.files.Count -ne $lock.fileCount -or
        $lock.totalBytes -lt 1 -or $lock.totalBytes -gt 8589934592) { throw 'Route lock inventory counters are outside bounds.' }

    $coreLockPath = [System.IO.Path]::GetFullPath($CoreRuntimeLockFile)
    $captureLockPath = [System.IO.Path]::GetFullPath($CaptureRuntimeLockFile)
    $receiptPath = [System.IO.Path]::GetFullPath($CaptureRuntimeAcquisitionReceiptFile)
    foreach ($path in @($coreLockPath,$captureLockPath,$receiptPath)) {
        $item = Get-Item -LiteralPath $path -Force -ErrorAction Stop
        if ($item.PSIsContainer -or (Test-ReparsePoint $item)) { throw 'A component sidecar is not a regular file.' }
    }
    $coreLockBytes = [System.IO.File]::ReadAllBytes($coreLockPath)
    $captureLockBytes = [System.IO.File]::ReadAllBytes($captureLockPath)
    $captureReceiptBytes = [System.IO.File]::ReadAllBytes($receiptPath)
    if ((Get-Sha256Bytes $coreLockBytes) -cne $lock.components.core.lockSha256) { throw 'Core runtime lock SHA disagrees with route-lock components.core.lockSha256.' }
    if ((Get-Sha256Bytes $captureLockBytes) -cne $lock.components.capture.lockSha256) { throw 'Capture runtime lock SHA disagrees with route-lock components.capture.lockSha256.' }
    if ((Get-Sha256Bytes $captureReceiptBytes) -cne $lock.components.capture.acquisitionReceiptSha256) { throw 'Capture acquisition receipt SHA disagrees with route-lock components.capture.acquisitionReceiptSha256.' }
    $coreLock = Read-BoundedJson $coreLockBytes 1048576 'Core runtime lock sidecar'
    if ($coreLock.schema -cne 'circuitweave.csharp-hls-runtime-lock/v4' -or
        $coreLock.producerImageSha256 -cne $lock.producerImageSha256 -or
        $coreLock.sourceSnapshotSha256 -cne $lock.sourceSnapshotSha256) { throw 'Core runtime lock sidecar identity disagrees with the route lock.' }
    $captureLock = Read-BoundedJson $captureLockBytes 8388608 'Capture runtime lock sidecar'
    if ($captureLock.schema -cne 'circuitweave.csharp-hls-capture-runtime-lock/v3' -or
        $captureLock.acquisition.receiptFile -cne 'csharp-hls-capture-runtime-acquisition-receipt.json' -or
        $captureLock.acquisition.receiptSha256 -cne $lock.components.capture.acquisitionReceiptSha256 -or
        $captureLock.acquisition.manifestSha256 -cne $lock.components.capture.manifestSha256 -or
        $captureLock.acquisition.treeSha256 -cne $lock.components.capture.treeSha256 -or
        $captureLock.fileCount -ne $lock.components.capture.fileCount -or
        $captureLock.totalBytes -ne $lock.components.capture.totalBytes) { throw 'Capture runtime lock sidecar identity disagrees with route component pins.' }
    $receipt = Read-BoundedJson $captureReceiptBytes 1048576 'Capture acquisition receipt sidecar'
    if ($receipt.schema -cne 'circuitweave.csharp-hls-capture-runtime-acquisition/v2' -or
        $receipt.manifestSha256 -cne $lock.components.capture.manifestSha256 -or
        $receipt.treeSha256 -cne $lock.components.capture.treeSha256 -or
        $receipt.fileCount -ne $lock.components.capture.fileCount -or
        $receipt.totalBytes -ne $lock.components.capture.totalBytes) { throw 'Capture acquisition receipt sidecar disagrees with route component pins.' }

    $rows = [System.Collections.Generic.List[object]]::new()
    $pathSet = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $allTargetTypes = [System.Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    [long]$total = 0
    foreach ($row in $lock.files) {
        Assert-ExactFields $row @('path','bytes','sha256','executable') 'Route file row'
        if ($row.bytes -isnot [int] -and $row.bytes -isnot [long]) { throw 'Route file row has a malformed byte count.' }
        if ($row.bytes -lt 0 -or $row.bytes -gt 536870912 -or -not (Test-Sha $row.sha256) -or $row.executable -isnot [bool]) {
            throw 'Route file row has invalid size, digest, or executable marker.'
        }
        $decoded = ConvertFrom-LockedPath ([string]$row.path)
        if (-not $pathSet.Add($decoded.Posix)) { throw 'Route lock contains a duplicate path or Windows case collision.' }
        $parts = $decoded.Windows.Split('\')
        for ($i = 0; $i -lt $parts.Length; $i++) {
            $key = ($parts[0..$i] -join '\')
            $kind = if ($i -eq $parts.Length - 1) { 'file' } else { 'directory' }
            if ($allTargetTypes.ContainsKey($key)) {
                if ($kind -ne 'directory' -or $allTargetTypes[$key] -ne 'directory') { throw 'Route lock contains a path/file-directory collision.' }
            } else {
                $allTargetTypes.Add($key, $kind)
            }
        }
        $source = Join-Path $runtimeSource $decoded.Windows
        if ($source.Length -gt 32760) { throw 'A source runtime path exceeds the Windows path bound.' }
        $item = Get-Item -LiteralPath $source -Force -ErrorAction Stop
        if ($item.PSIsContainer -or (Test-ReparsePoint $item) -or $item.Length -ne $row.bytes) { throw "Route source row is unavailable, indirect, or has wrong size: $($row.path)" }
        if ((Get-Sha256File $source) -cne $row.sha256) { throw "Route source row SHA differs from lock: $($row.path)" }
        $total += [long]$row.bytes
        $rows.Add([pscustomobject]@{ Encoded = [string]$row.path; Posix = $decoded.Posix; Windows = $decoded.Windows; Bytes = [long]$row.bytes; Sha256 = [string]$row.sha256; Executable = [bool]$row.executable })
    }
    if ($total -ne [long]$lock.totalBytes) { throw 'Route lock totalBytes does not equal its rows.' }

    # Require the runtime source to contain exactly the locked regular-file and directory closure.
    $expectedDirectories = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($row in $rows) {
        $parts = $row.Windows.Split('\')
        for ($i = 0; $i -lt $parts.Length - 1; $i++) { [void]$expectedDirectories.Add(($parts[0..$i] -join '\')) }
    }
    $sourceFiles = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $sourceDirectories = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $stack = [System.Collections.Generic.Stack[string]]::new()
    $stack.Push($runtimeSource)
    while ($stack.Count -gt 0) {
        $directory = $stack.Pop()
        foreach ($child in Get-ChildItem -LiteralPath $directory -Force -ErrorAction Stop) {
            if (Test-ReparsePoint $child) { throw "Route source contains a reparse point: $($child.FullName)" }
            $relative = $child.FullName.Substring($runtimeSource.Length).TrimStart('\','/')
            if ($child.PSIsContainer) {
                if (-not $expectedDirectories.Contains($relative)) { throw "Route source contains an unlisted directory: $relative" }
                [void]$sourceDirectories.Add($relative)
                $stack.Push($child.FullName)
            } else {
                if (-not $sourceFiles.Add($relative)) { throw "Route source contains a case-colliding file: $relative" }
            }
        }
    }
    if ($sourceFiles.Count -ne $rows.Count -or $sourceDirectories.Count -ne $expectedDirectories.Count) { throw 'Route source inventory is not exact.' }
    foreach ($row in $rows) { if (-not $sourceFiles.Contains($row.Windows)) { throw "Route source inventory omits $($row.Encoded)." } }

    $wslExe = Join-Path $env:SystemRoot 'System32\wsl.exe'
    if (-not [System.IO.File]::Exists($wslExe)) { throw 'wsl.exe is unavailable.' }
    Assert-WslRelease $wslExe ([string]$lock.components.system.release)

    $stage = Join-Path $parent ('.cw-hls-route-stage-' + [Guid]::NewGuid().ToString('N'))
    [void][System.IO.Directory]::CreateDirectory($stage)
    $published = $false
    try {
        $stageRuntime = Join-Path $stage 'runtime'
        [void][System.IO.Directory]::CreateDirectory($stageRuntime)
        foreach ($row in $rows) {
            $target = Join-Path $stageRuntime $row.Windows
            $targetDirectory = [System.IO.Path]::GetDirectoryName($target)
            [void][System.IO.Directory]::CreateDirectory($targetDirectory)
            $source = Join-Path $runtimeSource $row.Windows
            $input = [System.IO.File]::Open($source, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
            try {
                $output = [System.IO.File]::Open($target, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
                try { $input.CopyTo($output) } finally { $output.Dispose() }
            } finally { $input.Dispose() }
            if ((Get-Item -LiteralPath $target).Length -ne $row.Bytes -or (Get-Sha256File $target) -cne $row.Sha256) {
                throw "Staged route file changed during copy: $($row.Encoded)"
            }
        }
        [System.IO.File]::WriteAllBytes((Join-Path $stage 'csharp-hls-generator-route-runtime-lock.json'), $routeLockBytes)
        [System.IO.File]::WriteAllBytes((Join-Path $stage 'csharp-hls-runtime-lock.json'), $coreLockBytes)
        [System.IO.File]::WriteAllBytes((Join-Path $stage 'csharp-hls-capture-runtime-lock.json'), $captureLockBytes)
        [System.IO.File]::WriteAllBytes((Join-Path $stage 'csharp-hls-capture-runtime-acquisition-receipt.json'), $captureReceiptBytes)
        if ((Get-Sha256File (Join-Path $stage 'csharp-hls-generator-route-runtime-lock.json')) -cne $routeLockSha -or
            (Get-Sha256File (Join-Path $stage 'csharp-hls-runtime-lock.json')) -cne $lock.components.core.lockSha256 -or
            (Get-Sha256File (Join-Path $stage 'csharp-hls-capture-runtime-lock.json')) -cne $lock.components.capture.lockSha256 -or
            (Get-Sha256File (Join-Path $stage 'csharp-hls-capture-runtime-acquisition-receipt.json')) -cne $lock.components.capture.acquisitionReceiptSha256) {
            throw 'Staged component lock sidecars changed during copy.'
        }
        $modeEntries = @($rows | ForEach-Object { "$(if ($_.Executable) { '0755' } else { '0644' })`t$($_.Posix)" })
        Invoke-ModeRestore $wslExe $stage $modeEntries
        Remove-Item -LiteralPath (Join-Path $stage '.cw-hls-route-executables.txt'),
            (Join-Path $stage '.cw-hls-route-restore-modes.sh') -Force -ErrorAction Stop
        if (Get-Item -LiteralPath $destination -Force -ErrorAction SilentlyContinue) { throw 'Install destination was created while staging.' }
        [System.IO.Directory]::Move($stage, $destination)
        $published = $true
        return [pscustomobject]@{
            status = 'Installed'
            bundleDirectory = $destination
            runtimeDirectory = (Join-Path $destination 'runtime')
            routeLockFilePath = (Join-Path $destination 'csharp-hls-generator-route-runtime-lock.json')
            routeLockSha256 = $routeLockSha
            coreRuntimeLockPath = (Join-Path $destination 'csharp-hls-runtime-lock.json')
            coreRuntimeLockSha256 = [string]$lock.components.core.lockSha256
            captureRuntimeLockPath = (Join-Path $destination 'csharp-hls-capture-runtime-lock.json')
            captureRuntimeLockSha256 = [string]$lock.components.capture.lockSha256
            captureRuntimeAcquisitionReceiptPath = (Join-Path $destination 'csharp-hls-capture-runtime-acquisition-receipt.json')
            captureRuntimeAcquisitionReceiptSha256 = [string]$lock.components.capture.acquisitionReceiptSha256
            sourceHead = [string]$lock.sourceHead
            sourceSnapshotSha256 = [string]$lock.sourceSnapshotSha256
            producerImageSha256 = [string]$lock.producerImageSha256
            fileCount = [int]$lock.fileCount
            totalBytes = [long]$lock.totalBytes
            wslDistributionName = $WslDistributionName
        }
    } finally {
        if (-not $published -and [System.IO.Directory]::Exists($stage)) {
            [System.IO.Directory]::Delete($stage, $true)
        }
    }
}

try {
    $result = Invoke-RouteDeployment
    $result | ConvertTo-Json -Compress -Depth 8
    exit 0
} catch {
    [Console]::Error.WriteLine((ConvertTo-Json -Compress -InputObject @{ status = 'Refused'; code = 'CWHLS4004'; message = $_.Exception.Message }))
    exit 2
}
