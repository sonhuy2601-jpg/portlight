# Generate the application resource from the same native geometry as the sidebar mark.
Add-Type -AssemblyName PresentationCore,WindowsBase
$visual=[Windows.Media.DrawingVisual]::new()
$drawing=$visual.RenderOpen()
$drawing.PushTransform([Windows.Media.ScaleTransform]::new(6.73684210526,6.73684210526))
$brush=[Windows.Media.SolidColorBrush]::new([Windows.Media.Color]::FromRgb(54,89,213))
$drawing.DrawRoundedRectangle($brush,$null,[Windows.Rect]::new(0,0,38,38),11,11)
$pen=[Windows.Media.Pen]::new([Windows.Media.Brushes]::White,2.6)
$pen.StartLineCap='Round'
$pen.EndLineCap='Round'
$drawing.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse("M12,24 L21,15 M17,12 L19,10 A6,6 0 0 1 28,19 L24,23 M21,26 L19,28 A6,6 0 0 1 10,19 L13,16"))
$drawing.Pop()
$drawing.Close()
$bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new(256,256,96,96,[Windows.Media.PixelFormats]::Pbgra32)
$bmp.Render($visual)
$enc=[Windows.Media.Imaging.PngBitmapEncoder]::new()
$enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
$stream=[IO.MemoryStream]::new()
$enc.Save($stream)
$file=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot '..\src\Portlight.Desktop\Portlight.ico')))
try {
  $file.Write([byte[]](0,0,1,0,1,0,0,0,0,0,1,0,32,0))
  $file.Write([int]$stream.Length)
  $file.Write([int]22)
  $file.Write($stream.ToArray())
} finally { $file.Dispose(); $stream.Dispose() }
