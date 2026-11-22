param([string]$EvidenceDirectory = (Join-Path $PSScriptRoot '../../artifacts/processor-20261114/csc-full-closure-candidate-20261122'))
$ErrorActionPreference='Stop'
$env:DOTNET_ROOT=Join-Path $env:TEMP 'cw-integration-sdk-rc2'; $dotnet=Join-Path $env:DOTNET_ROOT 'dotnet.exe'
$core=(Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$shortTemp=Join-Path $env:TEMP 'cwf'; New-Item -ItemType Directory -Force $shortTemp|Out-Null
$art=Join-Path $core 'artifacts/processor-20261114'
$pre=Join-Path $art 'generated-output-preflight-golden-v1/positive.log'
$rep=Join-Path $art 'integration-20261121/golden-release/isolated-helper-replay-20261122.json'
$inv=Join-Path $art 'generated-output-preflight-golden-v1/sealed/inventory-v2.json'
$set=Join-Path $art 'generated-output-preflight-golden-v1/generated-output-set-v1.json'
$sealed=Join-Path $art 'generated-output-preflight-golden-v1/sealed'
$rawRoot=Join-Path $env:TEMP 'cw-golden-raw-20261121/HybridCPU_ISE/obj/Release/net11.0/generated'
$replayRoot=Join-Path $env:TEMP 'cw-golden-replay-helper-20261122-37978ee4e2234878937a2666c123bfa0/HybridCPU_ISE/obj/Release/net11.0/generated'
$rsp=Join-Path $art 'integration-20261121/golden-release/isolated-helper-replay-20261122.rsp'
function Sha($p){(Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash.ToLowerInvariant()}
function Invoke-Join($p,$ph,$r,$rh,$i,$ih,$s,$sh,$q,$w,$g,$x){$ErrorActionPreference='Continue'; & $dotnet run --no-build --project (Join-Path $PSScriptRoot 'CscFullClosureCandidate.csproj') -- $p $ph $r $rh $i $ih $s $sh $q $w $g $x}
function Copy-EvidenceTree($source,$destination){& robocopy $source $destination /E /NFL /NDL /NJH /NJS /NC /NS|Out-Null; if($LASTEXITCODE -gt 7){throw "robocopy failed: $LASTEXITCODE"}}
function Remove-EvidenceTree($path){$full=[IO.Path]::GetFullPath($path); $prefix=[IO.Path]::GetFullPath($shortTemp).TrimEnd('\')+'\'; if(-not $full.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw 'Refusing cleanup outside test temp directory'}; [IO.Directory]::Delete(('\\?\'+$full),$true)}
New-Item -ItemType Directory -Force $EvidenceDirectory|Out-Null
& $dotnet build (Join-Path $PSScriptRoot 'CscFullClosureCandidate.csproj')|Out-File (Join-Path $EvidenceDirectory 'build.log'); if($LASTEXITCODE -ne 0){throw 'Build failed'}
$args=@($pre,(Sha $pre),$rep,(Sha $rep),$inv,(Sha $inv),$set,(Sha $set),$rsp,$sealed,$rawRoot,$replayRoot)
$positive=Invoke-Join @args 2>&1; if($LASTEXITCODE -ne 0){throw "Positive join failed: $positive"}; $positive|Set-Content (Join-Path $EvidenceDirectory 'positive.json')
$positiveReceipt=$positive -join "`n" | ConvertFrom-Json
if($positiveReceipt.receiptIssuerAuthenticated -ne $false -or $positiveReceipt.historicalExecutionProven -ne $false -or $positiveReceipt.admission -ne 'NotAdmitted' -or $positiveReceipt.independentVerification -ne 'NotEstablished'){throw 'Positive receipt overstated evidence trust or admission'}
$cases=@()
$bad=@($args); $bad[10]=$replayRoot; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='identical-capture-and-replay-roots';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}
$bad=@($args); $bad[10]=(Join-Path $sealed 'generated-path-preserving'); $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='capture-root-nested-in-sealed';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}
$bad=@($args); $bad[9]=$replayRoot; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='identical-sealed-and-replay-roots';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}
$bad=@($args); $bad[10]=[IO.Path]::GetPathRoot($replayRoot); $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='capture-root-is-replay-drive-root';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}
if($cases.Where({-not $_.rejected -or $_.output -notmatch 'distinct, non-overlapping roots'}).Count){throw 'Overlapping roots were not rejected by the root guard'}
$bad=@($args); $bad[3]='0'*64; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='stale-replay-receipt-pin';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}
$bad=@($args); $bad[7]='0'*64; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='stale-generated-set-pin';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}
$bad=@($args); $bad[8]=(Join-Path $env:TEMP 'cwf-missing-response.rsp'); $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='missing-adjusted-response';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}
$rawCopyParent=Join-Path $shortTemp ('r'+[guid]::NewGuid().ToString('N')); $rawCopy=Join-Path $rawCopyParent 'generated'; New-Item -ItemType Directory $rawCopyParent|Out-Null; Copy-EvidenceTree $rawRoot $rawCopy
Set-Content -LiteralPath (Join-Path $rawCopy 'unexpected.txt') 'extra'; $bad=@($args); $bad[10]=$rawCopy; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='raw-root-extra-file';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}; Remove-EvidenceTree $rawCopyParent
$budgetCopyParent=Join-Path $shortTemp ('b'+[guid]::NewGuid().ToString('N')); $budgetCopy=Join-Path $budgetCopyParent 'generated'; New-Item -ItemType Directory $budgetCopyParent|Out-Null; Copy-EvidenceTree $rawRoot $budgetCopy
1..5001|ForEach-Object { New-Item -ItemType Directory (Join-Path $budgetCopy ('empty-'+$_))|Out-Null }; $bad=@($args); $bad[10]=$budgetCopy; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='empty-directory-entry-budget';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}; Remove-EvidenceTree $budgetCopyParent
$depthCopyParent=Join-Path $shortTemp ('d'+[guid]::NewGuid().ToString('N')); $depthCopy=Join-Path $depthCopyParent 'generated'; New-Item -ItemType Directory $depthCopyParent|Out-Null; Copy-EvidenceTree $rawRoot $depthCopy; $deep=$depthCopy; 1..65|ForEach-Object { $deep=Join-Path $deep 'a'; New-Item -ItemType Directory $deep|Out-Null }; $bad=@($args); $bad[10]=$depthCopy; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='empty-directory-depth-budget';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}; Remove-EvidenceTree $depthCopyParent
$replayCopyParent=Join-Path $shortTemp ('p'+[guid]::NewGuid().ToString('N')); $replayCopy=Join-Path $replayCopyParent 'generated'; New-Item -ItemType Directory $replayCopyParent|Out-Null; Copy-EvidenceTree $replayRoot $replayCopy
$altered=Join-Path $replayCopy 'System.Text.Json.SourceGeneration/System.Text.Json.SourceGeneration.JsonSourceGenerator/ProfileSerializerContext.AcceleratorByteCounters.g.cs'; Add-Content -LiteralPath $altered 'tampered'
$bad=@($args); $bad[11]=$replayCopy; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='replay-output-altered-copy';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}; Remove-EvidenceTree $replayCopyParent
$sealedCopyParent=Join-Path $shortTemp ('s'+[guid]::NewGuid().ToString('N')); $sealedCopy=Join-Path $sealedCopyParent 'sealed'; New-Item -ItemType Directory $sealedCopyParent|Out-Null; Copy-EvidenceTree $sealed $sealedCopy
$sealedAltered=Join-Path $sealedCopy 'generated-path-preserving/System.Text.Json.SourceGeneration/System.Text.Json.SourceGeneration.JsonSourceGenerator/ProfileSerializerContext.AcceleratorByteCounters.g.cs'; Add-Content -LiteralPath $sealedAltered 'tampered'
$bad=@($args); $bad[9]=$sealedCopy; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='sealed-generated-snapshot-altered-copy';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}; Remove-EvidenceTree $sealedCopyParent
$mutReplay=Join-Path $env:TEMP ('cwf-unlinked-response-'+[guid]::NewGuid().ToString('N')+'.json')
$replayDoc=Get-Content -Raw $rep|ConvertFrom-Json; $replayDoc.capturedResponseSha256='0'*64; $replayDoc|ConvertTo-Json -Depth 20 -Compress|Set-Content -NoNewline $mutReplay
$bad=@($args); $bad[2]=$mutReplay; $bad[3]=Sha $mutReplay; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='repinned-replay-with-unlinked-captured-response';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}; Remove-Item -LiteralPath $mutReplay
$mut=Join-Path $env:TEMP ('cwf-incomplete-set-'+[guid]::NewGuid().ToString('N')+'.json')
$setDoc=Get-Content -Raw $set|ConvertFrom-Json; $setDoc.entries=@($setDoc.entries|Select-Object -SkipLast 1); $setDoc|ConvertTo-Json -Depth 8 -Compress|Set-Content -NoNewline $mut
$mutPre=Join-Path $env:TEMP ('cwf-repinned-preflight-'+[guid]::NewGuid().ToString('N')+'.json')
$preDoc=Get-Content -Raw $pre|ConvertFrom-Json; $preDoc.GeneratedSetManifestSha256=Sha $mut; $preDoc.GeneratedFiles=$setDoc.entries.Count; $preDoc|ConvertTo-Json -Depth 8 -Compress|Set-Content -NoNewline $mutPre
$bad=@($args); $bad[0]=$mutPre; $bad[1]=Sha $mutPre; $bad[6]=$mut; $bad[7]=Sha $mut; $out=Invoke-Join @bad 2>&1; $cases += [pscustomobject]@{case='repinned-incomplete-generated-set-and-preflight';rejected=($LASTEXITCODE -ne 0);output=($out -join ' ')}; Remove-Item -LiteralPath $mut; Remove-Item -LiteralPath $mutPre
if($cases.Where({-not $_.rejected}).Count){throw 'Negative case unexpectedly accepted'}
[pscustomobject]@{schema='circuitweave.csc-full-closure-candidate-tests/v1';positive='accepted';negativeCases=$cases;scope='CandidateOnly'}|ConvertTo-Json -Depth 5|Set-Content (Join-Path $EvidenceDirectory 'negative-cases.json')
