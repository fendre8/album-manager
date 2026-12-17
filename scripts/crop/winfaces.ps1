param(
    [Parameter(Mandatory)] [string]$Source,   # folder with images (read only)
    [Parameter(Mandatory)] [string]$CsvOut
)
# Windows built-in face detection; writes face boxes as fractions of the upright image.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics.Imaging, ContentType = WindowsRuntime]
$null = [Windows.Media.FaceAnalysis.FaceDetector, Windows.Media.FaceAnalysis, ContentType = WindowsRuntime]
$asTaskGeneric = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($op, [Type]$t) { $task = $asTaskGeneric.MakeGenericMethod($t).Invoke($null, @($op)); $task.Wait(-1) | Out-Null; $task.Result }
$det = Await ([Windows.Media.FaceAnalysis.FaceDetector]::CreateAsync()) ([Windows.Media.FaceAnalysis.FaceDetector])
$inv = [Globalization.CultureInfo]::InvariantCulture

$rows = foreach ($f in Get-ChildItem -LiteralPath $Source -File) {
    try {
        $file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($f.FullName)) ([Windows.Storage.StorageFile])
        $stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
        try {
            $dec = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
            $tr = New-Object Windows.Graphics.Imaging.BitmapTransform
            $scale = [math]::Min(1.0, 1600 / [math]::Max($dec.PixelWidth, $dec.PixelHeight))
            $tr.ScaledWidth = [uint32]($dec.PixelWidth * $scale); $tr.ScaledHeight = [uint32]($dec.PixelHeight * $scale)
            $sb0 = Await ($dec.GetSoftwareBitmapAsync([Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8, [Windows.Graphics.Imaging.BitmapAlphaMode]::Ignore, $tr, [Windows.Graphics.Imaging.ExifOrientationMode]::RespectExifOrientation, [Windows.Graphics.Imaging.ColorManagementMode]::DoNotColorManage)) ([Windows.Graphics.Imaging.SoftwareBitmap])
            $sb = [Windows.Graphics.Imaging.SoftwareBitmap]::Convert($sb0, [Windows.Graphics.Imaging.BitmapPixelFormat]::Gray8); $sb0.Dispose()
            $faces = Await ($det.DetectFacesAsync($sb)) ([System.Collections.Generic.IList[Windows.Media.FaceAnalysis.DetectedFace]])
            $W = [double]$sb.PixelWidth; $H = [double]$sb.PixelHeight; $sb.Dispose()
            $boxes = ($faces | ForEach-Object { ($_.FaceBox.X / $W).ToString('0.#####', $inv) + ',' + ($_.FaceBox.Y / $H).ToString('0.#####', $inv) + ',' + ($_.FaceBox.Width / $W).ToString('0.#####', $inv) + ',' + ($_.FaceBox.Height / $H).ToString('0.#####', $inv) }) -join '|'
            [pscustomobject]@{ Name = $f.Name; Landscape = [int]($W -gt $H); Faces = $boxes; Error = '' }
        } finally { $stream.Dispose() }
    } catch {
        [pscustomobject]@{ Name = $f.Name; Landscape = ''; Faces = ''; Error = $_.Exception.Message }
    }
}
$rows | Export-Csv -LiteralPath $CsvOut -NoTypeInformation -Encoding UTF8 -Delimiter ';'
"Kesz: $(@($rows).Count) kep, hibas: $(@($rows | Where-Object Error).Count), arccal: $(@($rows | Where-Object Faces).Count)"
