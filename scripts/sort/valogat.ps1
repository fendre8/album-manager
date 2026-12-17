param(
    [Parameter(Mandatory)] [string]$Source,
    [Parameter(Mandatory)] [string]$CsvOut,
    [string]$WorkDir,
    [switch]$Copy
)
# Read-only on $Source. Only Copy-Item (never Move/Remove) when -Copy is given.
Add-Type -AssemblyName PresentationCore

function Get-Orientation($frame) {
    foreach ($q in '/app1/ifd/{ushort=274}', '/ifd/{ushort=274}', '/xmp/tiff:Orientation') {
        try { $v = $frame.Metadata.GetQuery($q); if ($null -ne $v -and "$v" -ne '') { return [int]"$v" } } catch {}
    }
    return $null
}

$rows = foreach ($f in Get-ChildItem -LiteralPath $Source -File) {
    $ext = $f.Extension.ToLower()
    if ($ext -notin '.jpg', '.jpeg', '.heic', '.heif', '.png') { continue }
    $w = $null; $h = $null; $o = $null; $cat = $null; $err = ''
    $s = $null
    try {
        $s = [IO.File]::Open($f.FullName, 'Open', 'Read', 'Read')
        $d = [Windows.Media.Imaging.BitmapDecoder]::Create($s, 'DelayCreation', 'None')
        $fr = $d.Frames[0]
        $w = $fr.PixelWidth; $h = $fr.PixelHeight
        $o = Get-Orientation $fr
    } catch { $err = $_.Exception.Message } finally { if ($s) { $s.Close() } }

    if ($ext -eq '.png') { $cat = '1_kepernyokepek' }
    elseif ($err -or -not $w) { $cat = '1_hibas' }
    else {
        $dw = $w; $dh = $h
        if ($o -ge 5 -and $o -le 8) { $dw = $h; $dh = $w }
        if ($dw -gt $dh) { $cat = '1_fekvo' } elseif ($dh -gt $dw) { $cat = '1_allo' } else { $cat = '1_negyzetes' }
    }
    [pscustomobject]@{ Fajl = $f.Name; Szel = $w; Mag = $h; Forgatas = $o; Kategoria = $cat; Meret = $f.Length; Hiba = $err }
}

$rows | Export-Csv -LiteralPath $CsvOut -NoTypeInformation -Encoding UTF8 -Delimiter ';'
$rows | Group-Object Kategoria | Select-Object Name, Count | Format-Table -AutoSize | Out-String | Write-Output
"Osszesen: $(@($rows).Count)"

if ($Copy) {
    if (-not $WorkDir) { throw 'WorkDir kell' }
    $skipped = 0; $copied = 0
    foreach ($r in $rows) {
        $dir = Join-Path $WorkDir $r.Kategoria
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
        $dst = Join-Path $dir $r.Fajl
        if (Test-Path -LiteralPath $dst) { $skipped++; continue }
        Copy-Item -LiteralPath (Join-Path $Source $r.Fajl) -Destination $dst
        $copied++
    }
    "Masolva: $copied, kihagyva (mar letezett): $skipped"
}
