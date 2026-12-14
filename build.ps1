# Builds Focus Planner with the C# compiler that is part of Windows. Nothing to install.
#   build.ps1         builds bin\FocusPlanner.exe, and the connector inside the Claude plugin
#   build.ps1 -Test   also builds and runs the tests, and writes a picture of every view to bin\shots
param([switch]$Test)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$bin = Join-Path $root 'bin'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
New-Item -ItemType Directory -Force $bin | Out-Null

# The app, the connector and the plugin have one version.
$version = ([System.IO.File]::ReadAllText("$root\plugin\plugins\focus\.claude-plugin\plugin.json") | ConvertFrom-Json).version
foreach ($file in 'src\App.cs', 'connector\Connector.cs') {
    if (-not [System.IO.File]::ReadAllText("$root\$file").Contains('"' + $version)) { throw "$file is not version $version" }
}

# The icon: the island's progress ring on its dark pill.
$ico = Join-Path $bin 'focus.ico'
if (-not (Test-Path $ico)) {
    Add-Type -AssemblyName System.Drawing
    $images = foreach ($size in 16, 24, 32, 48, 256) {
        $bmp = New-Object System.Drawing.Bitmap $size, $size
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = 'AntiAlias'
        $k = $size / 32.0
        $dark = New-Object System.Drawing.SolidBrush ([System.Drawing.ColorTranslator]::FromHtml('#0e0e10'))
        $g.FillEllipse($dark, 0, 0, $size - 1, $size - 1)
        $track = New-Object System.Drawing.Pen ([System.Drawing.ColorTranslator]::FromHtml('#383840')), (4 * $k)
        $arc = New-Object System.Drawing.Pen ([System.Drawing.ColorTranslator]::FromHtml('#6d93ff')), (4 * $k)
        $arc.StartCap = 'Round'; $arc.EndCap = 'Round'
        $g.DrawEllipse($track, 8 * $k, 8 * $k, 15 * $k, 15 * $k)
        $g.DrawArc($arc, 8 * $k, 8 * $k, 15 * $k, 15 * $k, -90, 235)
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        [pscustomobject]@{ Size = $size; Bytes = $ms.ToArray() }
    }
    $out = New-Object System.IO.BinaryWriter ([System.IO.File]::Create($ico))
    $out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($i in $images) {
        $out.Write([byte]($i.Size % 256)); $out.Write([byte]($i.Size % 256)); $out.Write([byte]0); $out.Write([byte]0)
        $out.Write([uint16]1); $out.Write([uint16]32); $out.Write([uint32]$i.Bytes.Length); $out.Write([uint32]$offset)
        $offset += $i.Bytes.Length
    }
    foreach ($i in $images) { $out.Write([byte[]]$i.Bytes) }
    $out.Close()
}

$refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.Web.Extensions.dll', 'System.Xaml.dll',
    'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll', 'WPF\UIAutomationTypes.dll', 'WPF\UIAutomationClient.dll' | ForEach-Object { '/r:' + (Join-Path $fw $_) }
$common = @('/nologo', '/optimize+', '/platform:anycpu', '/codepage:65001', "/win32manifest:$root\src\app.manifest", "/resource:$root\src\Look.xaml,Look.xaml") + $refs

& $csc @common /target:winexe "/win32icon:$ico" "/out:$bin\FocusPlanner.exe" "$root\src\*.cs"
if ($LASTEXITCODE) { throw 'Build failed' }
"Built bin\FocusPlanner.exe ({0:n0} KB)" -f ((Get-Item "$bin\FocusPlanner.exe").Length / 1KB)

# The connector that Claude starts. The two plan tools share one schema.
$schema = [System.IO.File]::ReadAllText("$root\connector\plan-schema.json")
$tools = [System.IO.File]::ReadAllText("$root\connector\tools.json").Replace('{ "$ref": "PLAN" }', $schema)
[System.IO.File]::WriteAllText("$bin\tools.json", $tools)
$out = "$root\plugin\plugins\focus\connector"
New-Item -ItemType Directory -Force $out | Out-Null
& $csc /nologo /optimize+ /codepage:65001 /target:exe "/resource:$bin\tools.json,tools.json" "/out:$out\FocusConnector.exe" @refs "$root\connector\Connector.cs" "$root\src\PipeName.cs"
if ($LASTEXITCODE) { throw 'Connector build failed' }
'Built the Claude connector'

if ($Test) {
    & $csc @common /target:exe /main:FocusPlanner.Tests "/out:$bin\FocusTests.exe" "$root\src\*.cs" "$root\tests\*.cs"
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & "$bin\FocusTests.exe" "$bin\shots"
    if ($LASTEXITCODE) { throw 'Tests failed' }
}
