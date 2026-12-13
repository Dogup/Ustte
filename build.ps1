param([switch]$Tests, [switch]$Unbranded)
$ErrorActionPreference = 'Stop'
$compilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compilerPath -PathType Leaf)) { throw '.NET Framework C# compiler not found.' }
$brandIconPath = Join-Path $PSScriptRoot 'assets\ustte.ico'
$brandMarkPath = Join-Path $PSScriptRoot 'assets\ustte.png'
function Test-BrandAssets {
    $brandIconBytes = [System.IO.File]::ReadAllBytes($brandIconPath)
    if ($brandIconBytes.Length -lt 6 -or [BitConverter]::ToUInt16($brandIconBytes, 0) -ne 0 -or [BitConverter]::ToUInt16($brandIconBytes, 2) -ne 1) { throw 'assets/ustte.ico must be a valid ICO file.' }
    $brandFrameCount = [BitConverter]::ToUInt16($brandIconBytes, 4)
    if ($brandFrameCount -lt 2 -or $brandIconBytes.Length -lt (6 + 16 * $brandFrameCount)) { throw 'assets/ustte.ico must contain multiple icon resolutions.' }
    $brandSizes = @{}
    for ($brandIndex = 0; $brandIndex -lt $brandFrameCount; $brandIndex++) {
        $brandEntry = 6 + 16 * $brandIndex
        $brandSizes[('{0}x{1}' -f $brandIconBytes[$brandEntry], $brandIconBytes[$brandEntry + 1])] = $true
        $brandLength = [uint64][BitConverter]::ToUInt32($brandIconBytes, $brandEntry + 8)
        $brandOffset = [uint64][BitConverter]::ToUInt32($brandIconBytes, $brandEntry + 12)
        if ($brandLength -eq 0 -or $brandOffset -lt (6 + 16 * $brandFrameCount) -or ($brandOffset + $brandLength) -gt $brandIconBytes.Length) { throw 'assets/ustte.ico contains an invalid frame.' }
    }
    if ($brandSizes.Count -lt 2) { throw 'assets/ustte.ico must contain at least two distinct resolutions.' }
    $brandMarkBytes = [System.IO.File]::ReadAllBytes($brandMarkPath)
    $brandPngSignature = [byte[]](137,80,78,71,13,10,26,10)
    if ($brandMarkBytes.Length -lt 8) { throw 'assets/ustte.png is not a PNG file.' }
    for ($brandIndex = 0; $brandIndex -lt 8; $brandIndex++) {
        if ($brandMarkBytes[$brandIndex] -ne $brandPngSignature[$brandIndex]) { throw 'assets/ustte.png is not a PNG file.' }
    }
    Add-Type -AssemblyName System.Drawing
    $brandStream = [System.IO.File]::OpenRead($brandIconPath)
    try {
        $brandDecodedIcon = New-Object System.Drawing.Icon -ArgumentList $brandStream
        try { if ($brandDecodedIcon.Width -lt 1) { throw 'Invalid brand icon.' } } finally { $brandDecodedIcon.Dispose() }
    } finally { $brandStream.Dispose() }
    $brandStream = [System.IO.File]::OpenRead($brandMarkPath)
    try {
        $brandDecodedMark = [System.Drawing.Image]::FromStream($brandStream, $true, $true)
        try { if ($brandDecodedMark.Width -lt 1 -or $brandDecodedMark.Height -lt 1) { throw 'Invalid brand mark.' } } finally { $brandDecodedMark.Dispose() }
    } finally { $brandStream.Dispose() }
}
$outputName = if ($Tests) { 'Ustte.Tests.exe' } else { 'Ustte.exe' }
$outputPath = Join-Path $PSScriptRoot $outputName
$files = @('Ustte.cs', 'ModernUi.cs', 'Interactions.cs', 'CaptureOverlay.cs', 'Preferences.cs', 'AppVisuals.cs')
$options = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/langversion:5', '/codepage:65001',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll', '/r:Accessibility.dll',
    "/win32manifest:$PSScriptRoot\app.manifest", "/resource:$PSScriptRoot\LICENSE,Ustte.License", "/out:$outputPath")
if ($Tests) {
    $options += '/define:SELF_TESTS'
    $files += @('ReleasePickerTests.cs', 'PanelAccessTests.cs')
}
if ($Unbranded) {
    Write-Warning 'Source-only build. Using the Windows application icon.'
    $options += '/define:UNBRANDED'
} else {
    Test-BrandAssets
    $options += @("/win32icon:$brandIconPath", "/resource:$brandIconPath,Ustte.AppIcon", "/resource:$brandMarkPath,Ustte.AppMark")
}
$sources = foreach ($file in $files) { Join-Path $PSScriptRoot $file }
& $compilerPath @options @sources
if ($LASTEXITCODE -ne 0) { throw "Build failed: $LASTEXITCODE" }
$assembly = [System.Reflection.Assembly]::Load([System.IO.File]::ReadAllBytes($outputPath))
foreach ($name in @('InteractionTests','CaptureTests','PanelAccessTests','ReleasePickerTests')) {
    if (($null -ne $assembly.GetType($name)) -ne [bool]$Tests) { throw "Unexpected build type: $name" }
}
if ($assembly.GetManifestResourceNames() -notcontains 'Ustte.License') { throw 'Missing MIT license' }
if (!$Unbranded) {
    foreach ($pair in @(@('Ustte.AppIcon', $brandIconPath), @('Ustte.AppMark', $brandMarkPath))) {
        $stream = $assembly.GetManifestResourceStream($pair[0])
        if ($null -eq $stream) { throw "Embedded resource missing: $($pair[0])" }
        $sha = [System.Security.Cryptography.SHA256]::Create()
        try {
            $sourceHash = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($pair[1])))
            if ([BitConverter]::ToString($sha.ComputeHash($stream)) -ne $sourceHash) { throw "Resource mismatch: $($pair[0])" }
        } finally { $stream.Dispose(); $sha.Dispose() }
    }
}
Write-Output "Built: $outputPath"
