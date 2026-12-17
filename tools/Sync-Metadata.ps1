param(
    [string]$Repo = '',
    [string]$Dest = '',
    [string[]]$Langs = @('CHS', 'CHT', 'EN', 'VI'),
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $Dest) { $Dest = Join-Path $root 'src\launcher\Resources\Metadata' }
if (-not $Repo) { $Repo = $env:SNAP_METADATA_REPO }
if (-not $Repo) { $Repo = Join-Path (Split-Path $root -Parent) 'Metadata\Snap.Metadata' }
if (-not (Test-Path (Join-Path $Repo 'Genshin'))) { throw "Snap.Metadata not found at '$Repo'; pass -Repo or set SNAP_METADATA_REPO" }
$stats = @{ Same = 0; Updated = 0; Added = 0; Orphan = 0; Mismatch = 0 }
$changed = New-Object System.Collections.Generic.List[string]
$orphans = New-Object System.Collections.Generic.List[string]
$latin1 = [Text.Encoding]::GetEncoding(28591)
function ConvertTo-Lf([string]$Path) { $latin1.GetString([IO.File]::ReadAllBytes($Path)).Replace("`r`n", "`n") }
function Get-BytesHash([byte[]]$Bytes) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($sha.ComputeHash($Bytes)).Replace('-', '') } finally { $sha.Dispose() }
}

function Sync-One([string]$Src, [string]$Rel, [string]$DstRoot) {
    $target = Join-Path $DstRoot $Rel
    $srcHash = (Get-FileHash $Src -Algorithm SHA256).Hash
    if (Test-Path $target) {
        if ((Get-FileHash $target -Algorithm SHA256).Hash -eq $srcHash) { $script:stats.Same++; return }
        $text = ConvertTo-Lf $Src
        if ((ConvertTo-Lf $target) -ceq $text) { $script:stats.Same++; return }
        $kind = 'Updated'
    } else {
        $text = ConvertTo-Lf $Src
        $kind = 'Added'
    }
    if (-not $Check) {
        New-Item (Split-Path $target) -ItemType Directory -Force | Out-Null
        $bytes = $latin1.GetBytes($text)
        [IO.File]::WriteAllBytes($target, $bytes)
        if ((Get-FileHash $target -Algorithm SHA256).Hash -ne (Get-BytesHash $bytes)) {
            $script:stats.Mismatch++
            Write-Warning "post-write mismatch: $Rel"
        }
    }
    $script:stats[$kind]++
    $script:changed.Add(('{0,-7} {1}' -f $kind, $Rel))
}

foreach ($lang in $Langs) {
    $srcRoot = Join-Path $Repo "Genshin\$lang"
    $dstRoot = Join-Path $Dest $lang
    if (-not (Test-Path $srcRoot)) { Write-Warning "source missing: $srcRoot"; continue }

    $srcRel = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($f in Get-ChildItem $srcRoot -File -Filter *.json) {
        $rel = "$($f.BaseName)\$($f.Name)"
        [void]$srcRel.Add($rel)
        Sync-One $f.FullName $rel $dstRoot
    }
    foreach ($d in Get-ChildItem $srcRoot -Directory) {
        foreach ($f in Get-ChildItem $d.FullName -File -Recurse) {
            $rel = $f.FullName.Substring($srcRoot.Length).TrimStart('\')
            [void]$srcRel.Add($rel)
            Sync-One $f.FullName $rel $dstRoot
        }
    }

    if (Test-Path $dstRoot) {
        foreach ($f in Get-ChildItem $dstRoot -File -Recurse) {
            $rel = $f.FullName.Substring($dstRoot.Length).TrimStart('\')
            if (-not $srcRel.Contains($rel)) {
                $script:stats.Orphan++
                $script:orphans.Add("$lang\$rel")
            }
        }
    }
}

if ($changed.Count) { $changed | ForEach-Object { "  $_" } }
if ($orphans.Count) { "  Orphans:"; $orphans | Select-Object -First 20 | ForEach-Object { "  orphan  $_" } }
"mode      : " + $(if ($Check) { 'CHECK (no copy)' } else { 'SYNC' })
"repo HEAD : " + (git -C $Repo log --format='%h %ad %s' --date=format:'%Y-%m-%d %H:%M' -1)
"sames/updated/added/orphan/mismatch : {0} / {1} / {2} / {3} / {4}" -f $stats.Same, $stats.Updated, $stats.Added, $stats.Orphan, $stats.Mismatch
