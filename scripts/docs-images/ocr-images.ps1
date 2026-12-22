# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-CISAL-1.1
# Reads the text in pictures with the OCR of Windows (no download, nothing leaves the PC). scan-images.mjs --ocr starts it with Windows
# PowerShell 5.1, which can call the Windows Runtime. Standard input: one picture path per line. Standard output: one JSON object per
# picture, {"file": path, "text": recognized text} or {"file": path, "error": message}.
$ErrorActionPreference = 'Stop'
[Console]::InputEncoding = [Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$null = [Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime]
$null = [Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics, ContentType = WindowsRuntime]
$null = [Windows.Graphics.Imaging.SoftwareBitmap, Windows.Graphics, ContentType = WindowsRuntime]
$null = [Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime]
$asTask = [WindowsRuntimeSystemExtensions].GetMethods() |
    Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' } |
    Select-Object -First 1

function Wait-Operation($operation, [Type] $type) {
    $task = $asTask.MakeGenericMethod($type).Invoke($null, @($operation))
    $null = $task.Wait(-1)
    $task.Result
}

$english = [Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages | Where-Object { $_.LanguageTag -like 'en*' } | Select-Object -First 1
$engine = if ($english) { [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($english) } else { [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages() }
if (-not $engine) { throw 'Windows has no OCR language installed.' }
$limit = [int] [Windows.Media.Ocr.OcrEngine]::MaxImageDimension

# A picture higher than the engine's limit is read in overlapping strips, at its own size.
while ($null -ne ($path = [Console]::In.ReadLine())) {
    $stream = $null
    try {
        $file = Wait-Operation ([Windows.Storage.StorageFile]::GetFileFromPathAsync($path)) ([Windows.Storage.StorageFile])
        $stream = Wait-Operation ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
        $decoder = Wait-Operation ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
        $text = [Text.StringBuilder]::new()
        $top = 0
        do {
            $height = [Math]::Min($limit, [int] $decoder.PixelHeight - $top)
            $transform = [Windows.Graphics.Imaging.BitmapTransform]::new()
            $bounds = [Windows.Graphics.Imaging.BitmapBounds]::new()
            $bounds.X = 0; $bounds.Y = $top; $bounds.Width = [Math]::Min($limit, [int] $decoder.PixelWidth); $bounds.Height = $height
            $transform.Bounds = $bounds
            $bitmap = Wait-Operation ($decoder.GetSoftwareBitmapAsync('Bgra8', 'Premultiplied', $transform, 'IgnoreExifOrientation', 'DoNotColorManage')) ([Windows.Graphics.Imaging.SoftwareBitmap])
            $result = Wait-Operation ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
            foreach ($line in $result.Lines) { $null = $text.AppendLine($line.Text) }
            $bitmap.Dispose()
            $top += $height - 200
        } while ($top + 200 -lt $decoder.PixelHeight)
        $answer = @{ file = $path; text = $text.ToString() }
    }
    catch { $answer = @{ file = $path; error = $_.Exception.GetBaseException().Message } }
    finally { if ($stream) { $stream.Dispose() } }
    [Console]::Out.WriteLine(($answer | ConvertTo-Json -Compress))
}
