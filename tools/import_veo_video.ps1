param(
  [Parameter(Mandatory = $true)]
  [string]$InputVideo,
  [Parameter(Mandatory = $true)]
  [string]$Action,
  [int]$Fps = 20,
  [double]$Similarity = 0.24,
  [double]$Blend = 0.08,
  [int]$OutW = 480,
  [int]$OutH = 518,
  [double]$TrimStartSec = 0,
  [double]$DurationSec = 0
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

if (-not (Test-Path $InputVideo)) { throw "找不到视频文件: $InputVideo" }

$ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1)
if (-not $ffmpeg) { throw "未找到 ffmpeg！" }

$RepoRoot = Split-Path -Parent $PSScriptRoot
$DestRepo = Join-Path $RepoRoot "assets\animations\$Action"
$DestBin  = Join-Path $RepoRoot "bin\Release\net10.0-windows\assets\animations\$Action"
New-Item -ItemType Directory -Force -Path $DestRepo | Out-Null

$tmpDir = Join-Path $env:TEMP ("veo_import_" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null

try {
  # 1. Sample exact green-screen key color from corner pixel of frame 1 using ffmpeg
  $samplePath = Join-Path $tmpDir "first.png"
  & $ffmpeg -y -i $InputVideo -frames:v 1 $samplePath 2>$null
  $sbmp = [System.Drawing.Bitmap]::new($samplePath)
  $kc = $sbmp.GetPixel(16, 16)
  $keyHex = ("0x{0:X2}{1:X2}{2:X2}" -f $kc.R, $kc.G, $kc.B)
  $isGreen = ($kc.G -gt 140 -and ($kc.G - $kc.R) -gt 40 -and ($kc.G - $kc.B) -gt 40)
  $sbmp.Dispose()
  Write-Host "Detected corner key color: $keyHex (isGreen=$isGreen)"

  # 2. Extract frames with FFmpeg chromakey + green despill (ultra-fast, cinema-grade edge anti-aliasing!)
  $vf = if ($isGreen) {
    "fps=$Fps,format=rgba,chromakey=${keyHex}:${Similarity}:${Blend},despill=type=green:mix=0.6:expand=0.1"
  } else {
    "fps=$Fps,format=rgba,colorkey=${keyHex}:0.12:0.06"
  }

  $ffArgs = @("-y")
  if ($TrimStartSec -gt 0) { $ffArgs += @("-ss", "$TrimStartSec") }
  $ffArgs += @("-i", $InputVideo)
  if ($DurationSec -gt 0) { $ffArgs += @("-t", "$DurationSec") }
  $ffArgs += @("-vf", $vf, (Join-Path $tmpDir "f_%04d.png"))
  & $ffmpeg @ffArgs 2>$null

  $rawFiles = Get-ChildItem $tmpDir -Filter "f_*.png" | Sort-Object Name
  if ($rawFiles.Count -eq 0) { throw "FFmpeg 未能抽取出任何帧！" }

  # 3. Compute UNIFORM global crop box across the entire clip so the character NEVER jitters or scales between frames!
  $gMinX = 99999; $gMinY = 99999; $gMaxX = -1; $gMaxY = -1
  $stepCheck = [Math]::Max(1, [int]($rawFiles.Count / 16))
  for ($idx = 0; $idx -lt $rawFiles.Count; $idx += $stepCheck) {
    $b = [System.Drawing.Bitmap]::new($rawFiles[$idx].FullName)
    $r = [System.Drawing.Rectangle]::new(0, 0, $b.Width, $b.Height)
    $d = $b.LockBits($r, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $buf = [byte[]]::new($d.Stride * $b.Height)
    [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $buf, 0, $buf.Length)
    $b.UnlockBits($d)
    for ($y = 0; $y -lt $b.Height; $y += 2) {
      $ro = $y * $d.Stride
      for ($x = 0; $x -lt $b.Width; $x += 2) {
        if ($buf[$ro + $x * 4 + 3] -gt 48) {
          if ($x -lt $gMinX) { $gMinX = $x }
          if ($x -gt $gMaxX) { $gMaxX = $x }
          if ($y -lt $gMinY) { $gMinY = $y }
          if ($y -gt $gMaxY) { $gMaxY = $y }
        }
      }
    }
    $b.Dispose()
  }

  $pad = 12
  $firstB = [System.Drawing.Bitmap]::new($rawFiles[0].FullName)
  $srcW = $firstB.Width; $srcH = $firstB.Height
  $firstB.Dispose()

  $gMinX = [Math]::Max(0, $gMinX - $pad)
  $gMinY = [Math]::Max(0, $gMinY - $pad)
  $gMaxX = [Math]::Min($srcW - 1, $gMaxX + $pad)
  $gMaxY = [Math]::Min($srcH - 1, $gMaxY + $pad)
  $cropW = [Math]::Max(32, $gMaxX - $gMinX + 1)
  $cropH = [Math]::Max(32, $gMaxY - $gMinY + 1)

  $scale = [Math]::Min(($OutW * 0.94) / $cropW, ($OutH * 0.94) / $cropH)
  $dw = [int][Math]::Round($cropW * $scale)
  $dh = [int][Math]::Round($cropH * $scale)
  $dx = [int][Math]::Round(($OutW - $dw) / 2.0)
  $dy = $OutH - 8 - $dh

  Get-ChildItem $DestRepo -Filter "*.png" -ErrorAction SilentlyContinue | Remove-Item -Force

  $outIdx = 1
  foreach ($rf in $rawFiles) {
    $srcB = [System.Drawing.Bitmap]::new($rf.FullName)
    $outB = [System.Drawing.Bitmap]::new($OutW, $OutH, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $og = [System.Drawing.Graphics]::FromImage($outB)
    $og.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $og.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $og.Clear([System.Drawing.Color]::Transparent)
    $og.DrawImage($srcB, [System.Drawing.Rectangle]::new($dx, $dy, $dw, $dh), [System.Drawing.Rectangle]::new($gMinX, $gMinY, $cropW, $cropH), [System.Drawing.GraphicsUnit]::Pixel)
    $og.Dispose(); $srcB.Dispose()

    $outB.Save((Join-Path $DestRepo ("{0:D3}.png" -f $outIdx)), [System.Drawing.Imaging.ImageFormat]::Png)
    $outB.Dispose()
    $outIdx++
  }

  # Update FPS in animations.json cleanly
  $manifestPath = Join-Path $RepoRoot "assets\animations\animations.json"
  if (Test-Path $manifestPath) {
    $json = Get-Content $manifestPath -Raw | ConvertFrom-Json
    if ($json.clips.PSObject.Properties.Name -contains $Action) {
      $json.clips.$Action.fps = $Fps
      $json.clips.$Action.pingPong = $false
      $json.clips.$Action.loop = $true
    }
    $txt = $json | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText($manifestPath, $txt, (New-Object System.Text.UTF8Encoding $false))
    $binManifest = Join-Path $RepoRoot "bin\Release\net10.0-windows\assets\animations\animations.json"
    if (Test-Path (Split-Path -Parent $binManifest)) { Copy-Item $manifestPath $binManifest -Force }
  }

  # Sync PNG sequence to runtime bin directory
  if (Test-Path (Split-Path -Parent $DestBin)) {
    New-Item -ItemType Directory -Force -Path $DestBin | Out-Null
    Get-ChildItem $DestBin -Filter "*.png" -ErrorAction SilentlyContinue | Remove-Item -Force
    Copy-Item (Join-Path $DestRepo "*.png") $DestBin -Force
  }

  Write-Host "[Veo OK] 已用 FFmpeg 绿幕抠图导入 $($rawFiles.Count) 帧 (${Fps}fps) 到动作 [$Action]！"
  Write-Host "右键桌宠点击「🔄 重载动画帧」即可立刻播放丝滑 20FPS 动画！"
} finally {
  Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
}
