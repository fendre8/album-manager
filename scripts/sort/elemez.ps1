param([string]$Source, [string]$CsvOut)
# Read-only: per image -> size, EXIF rotation, camera make/model, software.
Add-Type -AssemblyName PresentationCore
function Q($fr, [string[]]$qs) { foreach ($q in $qs) { try { $v = $fr.Metadata.GetQuery($q); if ($null -ne $v -and "$v" -ne '') { return "$v" } } catch {} }; return '' }
$rows = foreach ($f in Get-ChildItem -LiteralPath $Source -File) {
    $ext = $f.Extension.ToLower()
    $r = [ordered]@{ Fajl = $f.Name; Kit = $ext; Szel = $null; Mag = $null; Forgatas = ''; Gyarto = ''; Modell = ''; Szoftver = ''; Hiba = '' }
    $s = $null
    try {
        $s = [IO.File]::Open($f.FullName, 'Open', 'Read', 'Read')
        $fr = [Windows.Media.Imaging.BitmapDecoder]::Create($s, 'DelayCreation', 'None').Frames[0]
        $r.Szel = $fr.PixelWidth; $r.Mag = $fr.PixelHeight
        $r.Forgatas = Q $fr '/app1/ifd/{ushort=274}', '/ifd/{ushort=274}'
        $r.Gyarto = Q $fr '/app1/ifd/{ushort=271}', '/ifd/{ushort=271}'
        $r.Modell = Q $fr '/app1/ifd/{ushort=272}', '/ifd/{ushort=272}'
        $r.Szoftver = Q $fr '/app1/ifd/{ushort=305}', '/ifd/{ushort=305}'
        if (-not $r.Modell) { try { $r.Modell = $fr.Metadata.CameraModel } catch {} }
    } catch { $r.Hiba = $_.Exception.Message } finally { if ($s) { $s.Close() } }
    [pscustomobject]$r
}
$rows | Export-Csv -LiteralPath $CsvOut -NoTypeInformation -Encoding UTF8 -Delimiter ';'
