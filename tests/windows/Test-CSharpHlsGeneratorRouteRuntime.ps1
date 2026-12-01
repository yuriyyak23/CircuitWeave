[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$installer = Join-Path $repoRoot 'tools\windows\Install-CSharpHlsGeneratorRouteRuntime.ps1'
$pwshExe = Join-Path $PSHOME 'pwsh.exe'
$tempRoot = Join-Path ([System.IO.Path]::GetTempPath()) ('cw-hls-route-deploy-tests-' + [Guid]::NewGuid().ToString('N'))
[void][System.IO.Directory]::CreateDirectory($tempRoot)
$tests = 0
$failures = [System.Collections.Generic.List[string]]::new()
$skips = [System.Collections.Generic.List[string]]::new()
$junctionToCleanup = $null

function Assert([bool] $Condition, [string] $Message) {
    if (-not $Condition) { throw $Message }
}

function Get-Hash([byte[]] $Bytes) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try { return [Convert]::ToHexString($sha.ComputeHash($Bytes)).ToLowerInvariant() }
    finally { $sha.Dispose() }
}

function Get-FileHashHex([string] $Path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $stream = [System.IO.File]::OpenRead($Path)
    try { return [Convert]::ToHexString($sha.ComputeHash($stream)).ToLowerInvariant() }
    finally { $stream.Dispose(); $sha.Dispose() }
}

function New-Fixture([string] $Name, [string] $WslDistributionName, [string] $Release) {
    $root = Join-Path $tempRoot $Name
    $bundle = Join-Path $root 'bundle'
    $runtime = Join-Path $bundle 'runtime'
    [void][System.IO.Directory]::CreateDirectory((Join-Path $runtime 'usr\bin'))
    [void][System.IO.Directory]::CreateDirectory((Join-Path $runtime 'data'))
    $execBytes = [System.Text.Encoding]::UTF8.GetBytes("probe-runtime`n")
    $dataBytes = [System.Text.Encoding]::UTF8.GetBytes("fixture payload`n")
    [System.IO.File]::WriteAllBytes((Join-Path $runtime 'usr\bin\probe tool'), $execBytes)
    [System.IO.File]::WriteAllBytes((Join-Path $runtime 'data\hello world.txt'), $dataBytes)
    $execSha = Get-Hash $execBytes
    $dataSha = Get-Hash $dataBytes

    $core = [ordered]@{
        schema = 'circuitweave.csharp-hls-runtime-lock/v4'
        sourceHead = ('a' * 40)
        sourceSnapshotSha256 = ('b' * 64)
        producerImageSha256 = ('c' * 64)
    }
    $coreBytes = [System.Text.UTF8Encoding]::new($false).GetBytes(($core | ConvertTo-Json -Compress -Depth 20))
    $coreLock = Join-Path $root 'core-runtime-lock.input.json'
    [System.IO.File]::WriteAllBytes($coreLock, $coreBytes)
    $coreSha = Get-Hash $coreBytes

    $receipt = [ordered]@{
        schema = 'circuitweave.csharp-hls-capture-runtime-acquisition/v2'
        manifestSha256 = ('d' * 64)
        treeSha256 = ('e' * 64)
        fileCount = 2
        totalBytes = ($execBytes.Length + $dataBytes.Length)
    }
    $receiptBytes = [System.Text.UTF8Encoding]::new($false).GetBytes(($receipt | ConvertTo-Json -Compress -Depth 20))
    $receiptPath = Join-Path $root 'csharp-hls-capture-runtime-acquisition-receipt.json'
    [System.IO.File]::WriteAllBytes($receiptPath, $receiptBytes)
    $receiptSha = Get-Hash $receiptBytes

    $capture = [ordered]@{
        schema = 'circuitweave.csharp-hls-capture-runtime-lock/v3'
        runtime = 'dotnet-sdk-msbuild-reference-packs'
        rid = 'linux-x64'
        sdkVersion = '11.0.100'
        referencePacks = @()
        acquisition = [ordered]@{
            schema = 'circuitweave.csharp-hls-capture-runtime-acquisition/v2'
            receiptFile = 'csharp-hls-capture-runtime-acquisition-receipt.json'
            receiptSha256 = $receiptSha
            manifestSha256 = $receipt.manifestSha256
            treeSha256 = $receipt.treeSha256
            fileCount = 2
            totalBytes = $receipt.totalBytes
        }
        fileCount = 2
        totalBytes = $receipt.totalBytes
        files = @()
    }
    $captureBytes = [System.Text.UTF8Encoding]::new($false).GetBytes(($capture | ConvertTo-Json -Compress -Depth 20))
    $captureLock = Join-Path $root 'capture-runtime-lock.input.json'
    [System.IO.File]::WriteAllBytes($captureLock, $captureBytes)
    $captureSha = Get-Hash $captureBytes
    $manifestSha = [string]$capture.acquisition.manifestSha256
    $treeSha = [string]$capture.acquisition.treeSha256

    $rows = @(
        [ordered]@{ path = 'data/hello%20world.txt'; bytes = $dataBytes.Length; sha256 = $dataSha; executable = $false },
        [ordered]@{ path = 'usr/bin/probe%20tool'; bytes = $execBytes.Length; sha256 = $execSha; executable = $true }
    )
    $total = [long]($execBytes.Length + $dataBytes.Length)
    $route = [ordered]@{
        schema = 'circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9'
        runtime = 'csharp-hls-generator-route-runtime'
        rid = 'linux-x64'
        sourceHead = $core.sourceHead
        sourceSnapshotSha256 = $core.sourceSnapshotSha256
        producerImageSha256 = $core.producerImageSha256
        components = [ordered]@{
            core = [ordered]@{ lockSha256 = $coreSha; sourceHead = $core.sourceHead; sourceSnapshotSha256 = $core.sourceSnapshotSha256; buildToolchain = @{} }
            capture = [ordered]@{ lockSha256 = $captureSha; sdkVersion = '11.0.100'; acquisitionReceiptSha256 = $receiptSha; manifestSha256 = $manifestSha; treeSha256 = $treeSha; fileCount = 2; totalBytes = $total }
            system = [ordered]@{ distribution = 'ubuntu'; release = $Release; architecture = 'amd64' }
            python = @{}
            cgroupHelper = @{}
        }
        fileCount = $rows.Count
        totalBytes = $total
        files = $rows
        pathEncoding = 'percent-utf8-upper-hex-v1'
    }
    $routeBytes = [System.Text.UTF8Encoding]::new($false).GetBytes(($route | ConvertTo-Json -Compress -Depth 20))
    $routeLock = Join-Path $bundle 'csharp-hls-generator-route-runtime-lock.json'
    [System.IO.File]::WriteAllBytes($routeLock, $routeBytes)
    return [pscustomobject]@{
        Root = $root; Bundle = $bundle; Runtime = $runtime; RouteLock = $routeLock; RouteSha = (Get-Hash $routeBytes)
        CoreLock = $coreLock; CoreSha = $coreSha; CaptureLock = $captureLock; CaptureSha = $captureSha
        Receipt = $receiptPath; ReceiptSha = $receiptSha; WslDistributionName = $WslDistributionName
        ExecFile = (Join-Path $runtime 'usr\bin\probe tool'); DataFile = (Join-Path $runtime 'data\hello world.txt')
    }
}

function Invoke-Installer($Fixture, [string] $Destination, [string] $CorePath = $Fixture.CoreLock,
    [string] $CapturePath = $Fixture.CaptureLock, [string] $ReceiptFile = $Fixture.Receipt,
    [string] $RoutePin = $Fixture.RouteSha) {
    $arguments = @(
        '-NoLogo', '-NoProfile', '-File', $installer,
        '-BundleDirectory', $Fixture.Bundle,
        '-LockSha256', $RoutePin,
        '-InstallDirectory', $Destination,
        '-WslDistributionName', $Fixture.WslDistributionName,
        '-CoreRuntimeLockFile', $CorePath,
        '-CaptureRuntimeLockFile', $CapturePath,
        '-CaptureRuntimeAcquisitionReceiptFile', $ReceiptFile
    )
    $output = @(& $pwshExe @arguments 2>&1)
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = ($output -join "`n") }
}

function Assert-Refused($Fixture, [string] $Label, [string] $Destination, [string] $CorePath = $Fixture.CoreLock,
    [string] $CapturePath = $Fixture.CaptureLock, [string] $ReceiptFile = $Fixture.Receipt,
    [string] $RoutePin = $Fixture.RouteSha) {
    $result = Invoke-Installer $Fixture $Destination $CorePath $CapturePath $ReceiptFile $RoutePin
    Assert ($result.ExitCode -eq 2) "$Label should refuse with exit 2; received $($result.ExitCode): $($result.Output)"
    Assert (-not [System.IO.Directory]::Exists($Destination) -and -not [System.IO.File]::Exists($Destination)) "$Label created or changed its destination."
}

try {
    Assert (Test-Path -LiteralPath $installer) 'Installer script is missing.'
    Assert (Test-Path -LiteralPath $pwshExe) 'PowerShell 7 executable is required.'
    $wslExe = Join-Path $env:SystemRoot 'System32\wsl.exe'
    if (-not [System.IO.File]::Exists($wslExe)) { throw 'WSL is required for mode restoration tests.' }
    $available = @(& $wslExe --list --quiet 2>$null | ForEach-Object { ([string]$_).Trim([char]0,[char]13,[char]10,' ') } | Where-Object { $_ })
    $alias = if ($available -contains 'Ubuntu') { 'Ubuntu' } elseif ($available -contains 'Ubuntu-24.04') { 'Ubuntu-24.04' } else { $null }
    if ($null -eq $alias) { throw 'A registered Ubuntu WSL distribution is required by this test.' }
    $osReleaseText = @(& $wslExe --distribution $alias --exec /bin/cat /etc/os-release 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "Unable to read /etc/os-release from '$alias': $osReleaseText" }
    $id = [regex]::Match($osReleaseText, '(?m)^ID=(?:"(?<v>[^"]+)"|(?<v>[^\r\n]+))$').Groups['v'].Value
    $release = [regex]::Match($osReleaseText, '(?m)^VERSION_ID=(?:"(?<v>[^"]+)"|(?<v>[^\r\n]+))$').Groups['v'].Value
    Assert ($id -ceq 'ubuntu' -and $release -in @('24.04','26.04')) "Test WSL distro '$alias' must be Ubuntu 24.04 or 26.04."

    # Positive route v9 deployment, including exact POSIX mode restoration and the three sidecars.
    $positive = New-Fixture 'positive' $alias $release
    $positiveDestination = Join-Path $tempRoot 'positive-installed'
    $result = Invoke-Installer $positive $positiveDestination
    Assert ($result.ExitCode -eq 0) "Positive install failed: $($result.Output)"
    $summary = $result.Output | ConvertFrom-Json -ErrorAction Stop
    Assert ($summary.status -ceq 'Installed' -and $summary.fileCount -eq 2 -and $summary.totalBytes -gt 0) 'Positive install summary is malformed.'
    Assert ((Get-FileHashHex (Join-Path $positiveDestination 'csharp-hls-runtime-lock.json')) -ceq $positive.CoreSha) 'Installed Core lock sidecar SHA differs.'
    Assert ((Get-FileHashHex (Join-Path $positiveDestination 'csharp-hls-capture-runtime-lock.json')) -ceq $positive.CaptureSha) 'Installed capture lock sidecar SHA differs.'
    Assert ((Get-FileHashHex (Join-Path $positiveDestination 'csharp-hls-capture-runtime-acquisition-receipt.json')) -ceq $positive.ReceiptSha) 'Installed capture acquisition receipt SHA differs.'
    $execWsl = @(& $wslExe --distribution $alias --exec /usr/bin/wslpath -a -u (Join-Path $positiveDestination 'runtime\usr\bin\probe tool') 2>&1) -join "`n"
    Assert ($LASTEXITCODE -eq 0) "Cannot convert installed executable path: $execWsl"
    $mode = @(& $wslExe --distribution $alias --exec /usr/bin/stat -c '%a' $execWsl.Trim() 2>&1) -join "`n"
    Assert ($LASTEXITCODE -eq 0 -and $mode.Trim() -ceq '755') "Executable mode was not restored from the route row: $mode"
    $dataWsl = @(& $wslExe --distribution $alias --exec /usr/bin/wslpath -a -u (Join-Path $positiveDestination 'runtime\data\hello world.txt') 2>&1) -join "`n"
    Assert ($LASTEXITCODE -eq 0) "Cannot convert installed data path: $dataWsl"
    $dataMode = @(& $wslExe --distribution $alias --exec /usr/bin/stat -c '%a' $dataWsl.Trim() 2>&1) -join "`n"
    Assert ($LASTEXITCODE -eq 0 -and $dataMode.Trim() -ceq '644') "Non-executable mode was not restored from the route row: $dataMode"
    $dataDirectoryWsl = @(& $wslExe --distribution $alias --exec /usr/bin/dirname $dataWsl.Trim() 2>&1) -join "`n"
    Assert ($LASTEXITCODE -eq 0) "Cannot resolve installed data directory: $dataDirectoryWsl"
    $directoryMode = @(& $wslExe --distribution $alias --exec /usr/bin/stat -c '%a' $dataDirectoryWsl.Trim() 2>&1) -join "`n"
    Assert ($LASTEXITCODE -eq 0 -and $directoryMode.Trim() -ceq '755') "Directory mode was not restored: $directoryMode"
    $tests += 1
    Write-Output 'PASS route v9 copy, sidecar pins, atomic install and executable mode'

    # Externally pinned route lock containing a traversal row must be rejected before staging.
    $traversal = New-Fixture 'traversal' $alias $release
    $lock = Get-Content -Raw -LiteralPath $traversal.RouteLock | ConvertFrom-Json -AsHashtable
    $lock.files[0].path = '../escape.txt'
    $badBytes = [System.Text.UTF8Encoding]::new($false).GetBytes(($lock | ConvertTo-Json -Compress -Depth 20))
    [System.IO.File]::WriteAllBytes($traversal.RouteLock, $badBytes)
    $traversal.RouteSha = Get-Hash $badBytes
    $traversalDestination = Join-Path $tempRoot 'traversal-installed'
    Assert-Refused $traversal 'Traversal path' $traversalDestination
    $tests += 1
    Write-Output 'PASS traversal path refusal'

    # The source file must match its locked SHA before any copy can be published.
    $tampered = New-Fixture 'tampered-source' $alias $release
    [System.IO.File]::AppendAllText($tampered.ExecFile, 'tampered')
    $tamperedDestination = Join-Path $tempRoot 'tampered-installed'
    Assert-Refused $tampered 'Tampered source' $tamperedDestination
    $tests += 1
    Write-Output 'PASS route file tamper refusal'

    # A missing capture sidecar and a capture-lock SHA mismatch are both closed before staging.
    $missing = New-Fixture 'missing-sidecar' $alias $release
    $missingDestination = Join-Path $tempRoot 'missing-sidecar-installed'
    Assert-Refused $missing 'Missing capture receipt sidecar' $missingDestination $missing.CoreLock $missing.CaptureLock (Join-Path $missing.Root 'missing-receipt.json')
    $tests += 1
    Write-Output 'PASS missing capture sidecar refusal'

    $mismatch = New-Fixture 'mismatched-sidecar' $alias $release
    [System.IO.File]::AppendAllText($mismatch.CaptureLock, ' ') # Deliberately breaks its route-lock SHA pin.
    $mismatchDestination = Join-Path $tempRoot 'mismatched-sidecar-installed'
    Assert-Refused $mismatch 'Mismatched capture lock sidecar' $mismatchDestination
    $tests += 1
    Write-Output 'PASS mismatched component sidecar refusal'

    $receiptMismatch = New-Fixture 'mismatched-receipt' $alias $release
    [System.IO.File]::AppendAllText($receiptMismatch.Receipt, 'tampered')
    $receiptMismatchDestination = Join-Path $tempRoot 'mismatched-receipt-installed'
    Assert-Refused $receiptMismatch 'Mismatched acquisition receipt sidecar' $receiptMismatchDestination
    $tests += 1
    Write-Output 'PASS mismatched acquisition receipt refusal'

    # An existing destination must remain byte-for-byte unchanged.
    $existing = New-Fixture 'existing-destination' $alias $release
    $existingDestination = Join-Path $tempRoot 'existing-installed'
    [void][System.IO.Directory]::CreateDirectory($existingDestination)
    $sentinel = Join-Path $existingDestination 'sentinel.txt'
    [System.IO.File]::WriteAllText($sentinel, 'keep')
    $result = Invoke-Installer $existing $existingDestination
    Assert ($result.ExitCode -eq 2) "Existing destination should refuse: $($result.Output)"
    Assert ([System.IO.File]::ReadAllText($sentinel) -ceq 'keep') 'Existing destination sentinel changed.'
    $tests += 1
    Write-Output 'PASS existing destination no-replace refusal'

    # Junction/symlink creation can be blocked by Windows policy; exercise the refusal when available.
    $reparse = New-Fixture 'reparse-source' $alias $release
    $outside = Join-Path $reparse.Root 'outside'
    [void][System.IO.Directory]::CreateDirectory($outside)
    $junctionPath = Join-Path $reparse.Runtime 'unlisted-junction'
    $junctionCreated = $false
    try {
        New-Item -ItemType Junction -Path $junctionPath -Target $outside -ErrorAction Stop | Out-Null
        $junctionCreated = $true
        $junctionToCleanup = $junctionPath
    } catch {
        $skips.Add('reparse-point fixture could not be created without Windows symlink/junction privilege')
        Write-Output 'SKIP source reparse point refusal fixture (junction creation unavailable)'
    }
    if ($junctionCreated) {
        $reparseDestination = Join-Path $tempRoot 'reparse-installed'
        Assert-Refused $reparse 'Source reparse point' $reparseDestination
        $tests += 1
        Write-Output 'PASS source reparse point refusal'
    }

    Write-Output ("SUMMARY passed={0} skipped={1}" -f $tests, $skips.Count)
} catch {
    $failures.Add($_.Exception.Message)
    [Console]::Error.WriteLine("FAIL $($_.Exception.Message)")
} finally {
    if ($junctionToCleanup -and [System.IO.Directory]::Exists($junctionToCleanup)) {
        try { [System.IO.Directory]::Delete($junctionToCleanup, $false) } catch { }
    }
    if ([System.IO.Directory]::Exists($tempRoot)) { [System.IO.Directory]::Delete($tempRoot, $true) }
}

if ($failures.Count -gt 0) { exit 1 }
exit 0

