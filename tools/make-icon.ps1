# Disegna l'icona dell'app (un cubo) in tutte le dimensioni usate da Windows.
Add-Type -AssemblyName System.Drawing
$sizes = 16, 24, 32, 48, 64, 256
$faces = @(
    @{ Color = '#8CC8F5'; Points = @(128, 16), @(232, 72), @(128, 128), @(24, 72) },
    @{ Color = '#3E8ACB'; Points = @(24, 72), @(128, 128), @(128, 244), @(24, 188) },
    @{ Color = '#2A6296'; Points = @(232, 72), @(128, 128), @(128, 244), @(232, 188) }
)
$images = foreach ($n in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($n, $n)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = 'AntiAlias'
    foreach ($face in $faces) {
        $brush = [Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($face.Color))
        $points = [Drawing.PointF[]]($face.Points | ForEach-Object { [Drawing.PointF]::new($_[0] * $n / 256, $_[1] * $n / 256) })
        $graphics.FillPolygon($brush, $points)
    }
    $graphics.Dispose()
    $stream = [IO.MemoryStream]::new()
    $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
    , $stream.ToArray()
}
$target = Join-Path $PSScriptRoot '..\src\ThreeDHelper.App\Assets\3dhelper.ico'
$writer = [IO.BinaryWriter]::new([IO.File]::Create([IO.Path]::GetFullPath($target)))
foreach ($v in 0, 1, $sizes.Count) { $writer.Write([uint16]$v) }
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $side = [byte]($sizes[$i] % 256)
    $writer.Write($side); $writer.Write($side); $writer.Write([uint16]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $writer.Write([byte[]]$image) }
$writer.Close()
