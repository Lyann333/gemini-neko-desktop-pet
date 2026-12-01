param(
  [ValidateSet("single", "sheet", "video")]
  [string]$Mode = "sheet",
  [Parameter(Mandatory = $true)]
  [string]$InputFile,
  [Parameter(Mandatory = $true)]
  [string]$Action,
  [int]$Cols = 4,
  [int]$Rows = 2,
  [int]$Fps = 12,
  [ValidateSet("auto", "white", "green", "none")]
  [string]$Bg = "auto",
  [int]$OutW = 500,
  [int]$OutH = 530,
  [switch]$KeepExisting
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

if (-not (Test-Path $InputFile)) {
  throw "找不到输入文件: $InputFile"
}

$RepoRoot = Split-Path -Parent $PSScriptRoot
$DestRepo = Join-Path $RepoRoot "assets\animations\$Action"
$DestBin  = Join-Path $RepoRoot "bin\Release\net10.0-windows\assets\animations\$Action"
New-Item -ItemType Directory -Force -Path $DestRepo | Out-Null

if (-not $KeepExisting) {
  Get-ChildItem $DestRepo -Filter "*.png" -ErrorAction SilentlyContinue | Remove-Item -Force
}

function Detect-BgMode([System.Drawing.Bitmap]$bmp) {
  $c = $bmp.GetPixel(2, 2)
  if ($c.A -lt 20) { return "none" }
  if ($c.G -gt 160 -and ($c.G - $c.R) -gt 55 -and ($c.G - $c.B) -gt 55) { return "green" }
  if ($c.R -ge 225 -and $c.G -ge 225 -and $c.B -ge 225) { return "white" }
  return "white"
}

function Remove-BackgroundAndCenter {
  param(
    [System.Drawing.Bitmap]$RawCell,
    [string]$BgKind,
    [int]$TargetW,
    [int]$TargetH,
    [double[][]]$ExtraWhiteSeeds = @()
  )
  $w = $RawCell.Width
  $h = $RawCell.Height
  $bmp = [System.Drawing.Bitmap]::new($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.DrawImage($RawCell, 0, 0, $w, $h)
  $g.Dispose()

  $actualBg = if ($BgKind -eq "auto") { Detect-BgMode $bmp } else { $BgKind }
  $rect = [System.Drawing.Rectangle]::new(0, 0, $w, $h)
  $data = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadWrite, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $stride = $data.Stride
  $px = [byte[]]::new($stride * $h)
  [System.Runtime.InteropServices.Marshal]::Copy($data.Scan0, $px, 0, $px.Length)

  if ($actualBg -ne "none") {
    $isBg = [bool[]]::new($w * $h)
    $q = [System.Collections.Generic.Queue[int]]::new()

    $isBgPixel = {
      param([int]$b, [int]$gr, [int]$r, [int]$a)
      if ($a -lt 16) { return $true }
      if ($actualBg -eq "green") {
        return ($gr -gt 140 -and ($gr - $r) -gt 42 -and ($gr - $b) -gt 42)
      } else {
        return ($r -ge 236 -and $gr -ge 236 -and $b -ge 236)
      }
    }

    # Seed all 4 borders
    for ($x = 0; $x -lt $w; $x++) {
      foreach ($sy in @(0, ($h - 1))) {
        $p = $sy * $w + $x; $i = $sy * $stride + $x * 4
        if (-not $isBg[$p] -and (& $isBgPixel $px[$i] $px[$i+1] $px[$i+2] $px[$i+3])) { $isBg[$p] = $true; $q.Enqueue($p) }
      }
    }
    for ($y = 0; $y -lt $h; $y++) {
      foreach ($sx in @(0, ($w - 1))) {
        $p = $y * $w + $sx; $i = $y * $stride + $sx * 4
        if (-not $isBg[$p] -and (& $isBgPixel $px[$i] $px[$i+1] $px[$i+2] $px[$i+3])) { $isBg[$p] = $true; $q.Enqueue($p) }
      }
    }

    # Optional extra interior seeds (e.g. hair strand holes)
    foreach ($s in $ExtraWhiteSeeds) {
      $sx = [int]($w * $s[0]); $sy = [int]($h * $s[1])
      if ($sx -ge 0 -and $sx -lt $w -and $sy -ge 0 -and $sy -lt $h) {
        $p = $sy * $w + $sx; $i = $sy * $stride + $sx * 4
        if (-not $isBg[$p] -and (& $isBgPixel $px[$i] $px[$i+1] $px[$i+2] $px[$i+3])) { $isBg[$p] = $true; $q.Enqueue($p) }
      }
    }

    # For green screen, also catch enclosed green holes inside hair/legs automatically!
    if ($actualBg -eq "green") {
      for ($y = 1; $y -lt $h - 1; $y += 2) {
        for ($x = 1; $x -lt $w - 1; $x += 2) {
          $p = $y * $w + $x; $i = $y * $stride + $x * 4
          if (-not $isBg[$p] -and $px[$i+1] -gt 175 -and ($px[$i+1] - $px[$i+2]) -gt 75 -and ($px[$i+1] - $px[$i]) -gt 75) {
            $isBg[$p] = $true; $q.Enqueue($p)
          }
        }
      }
    }

    $dx = @(1, -1, 0, 0); $dy = @(0, 0, 1, -1)
    while ($q.Count -gt 0) {
      $cur = $q.Dequeue()
      $cx = $cur % $w
      $cy = [int][Math]::Floor($cur / $w)
      $px[$cy * $stride + $cx * 4 + 3] = 0
      for ($d = 0; $d -lt 4; $d++) {
        $nx = $cx + $dx[$d]; $ny = $cy + $dy[$d]
        if ($nx -ge 0 -and $nx -lt $w -and $ny -ge 0 -and $ny -lt $h) {
          $np = $ny * $w + $nx
          if (-not $isBg[$np]) {
            $ni = $ny * $stride + $nx * 4
            $ok = if ($actualBg -eq "green") {
              ($px[$ni+1] -gt 125 -and ($px[$ni+1] - $px[$ni+2]) -gt 34 -and ($px[$ni+1] - $px[$ni]) -gt 34)
            } else {
              ($px[$ni] -ge 236 -and $px[$ni+1] -ge 236 -and $px[$ni+2] -ge 236)
            }
            if ($ok) { $isBg[$np] = $true; $q.Enqueue($np) }
          }
        }
      }
    }

    # Anti-alias 1px fringe + green spill suppression
    for ($y = 1; $y -lt $h - 1; $y++) {
      for ($x = 1; $x -lt $w - 1; $x++) {
        $p = $y * $w + $x
        if ($isBg[$p]) { continue }
        $i = $y * $stride + $x * 4
        $touchBg = $isBg[$p-1] -or $isBg[$p+1] -or $isBg[$p-$w] -or $isBg[$p+$w]
        if ($actualBg -eq "green") {
          $maxRB = [Math]::Max($px[$i], $px[$i+2])
          if ($px[$i+1] -gt $maxRB) { $px[$i+1] = [byte]$maxRB } # despill
          if ($touchBg) { $px[$i+3] = [byte]([int]($px[$i+3] * 0.65)) }
        } elseif ($touchBg) {
          $minC = [Math]::Min($px[$i+2], [Math]::Min($px[$i+1], $px[$i]))
          if ($minC -ge 195) {
            $px[$i+3] = [byte][int][Math]::Floor([Math]::Max(0, [Math]::Min(255, (242 - $minC) * 5.2)))
          }
        }
      }
    }
  }

  # Compute tight non-transparent bounding box for jitter-free bottom-center stabilization
  $minX = $w; $minY = $h; $maxX = -1; $maxY = -1
  for ($y = 0; $y -lt $h; $y++) {
    $ro = $y * $stride
    for ($x = 0; $x -lt $w; $x++) {
      if ($px[$ro + $x * 4 + 3] -gt 24) {
        if ($x -lt $minX) { $minX = $x }
        if ($x -gt $maxX) { $maxX = $x }
        if ($y -lt $minY) { $minY = $y }
        if ($y -gt $maxY) { $maxY = $y }
      }
    }
  }

  [System.Runtime.InteropServices.Marshal]::Copy($px, 0, $data.Scan0, $px.Length)
  $bmp.UnlockBits($data)

  $outBmp = [System.Drawing.Bitmap]::new($TargetW, $TargetH, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
  $og = [System.Drawing.Graphics]::FromImage($outBmp)
  $og.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $og.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
  $og.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
  $og.Clear([System.Drawing.Color]::Transparent)

  if ($maxX -ge $minX -and $maxY -ge $minY) {
    $bw = $maxX - $minX + 1
    $bh = $maxY - $minY + 1
    $padBottom = [int]($TargetH * 0.025)
    $availW = $TargetW * 0.90
    $availH = $TargetH * 0.93
    $scale = [Math]::Min($availW / $bw, $availH / $bh)
    $dw = [int][Math]::Round($bw * $scale)
    $dh = [int][Math]::Round($bh * $scale)
    $dxPos = [int][Math]::Round(($TargetW - $dw) / 2.0)
    $dyPos = $TargetH - $padBottom - $dh
    $og.DrawImage($bmp, [System.Drawing.Rectangle]::new($dxPos, $dyPos, $dw, $dh), [System.Drawing.Rectangle]::new($minX, $minY, $bw, $bh), [System.Drawing.GraphicsUnit]::Pixel)
  }
  $og.Dispose()
  $bmp.Dispose()
  return $outBmp
}

$savedCount = 0

if ($Mode -eq "single") {
  $src = [System.Drawing.Bitmap]::new($InputFile)
  # Extra interior seeds tuned for gemini_origin.jpg hair/leg gaps (safe on white-bg art)
  $seeds = @(
    @(0.212, 0.300), @(0.215, 0.345), @(0.255, 0.405), @(0.218, 0.542), @(0.200, 0.570),
    @(0.215, 0.565), @(0.255, 0.595), @(0.268, 0.675), @(0.250, 0.705), @(0.275, 0.520),
    @(0.195, 0.610), @(0.260, 0.630),
    @(0.752, 0.475), @(0.770, 0.495), @(0.735, 0.515), @(0.745, 0.545), @(0.775, 0.575),
    @(0.732, 0.628), @(0.782, 0.678), @(0.762, 0.715),
    @(0.390, 0.635), @(0.562, 0.628),
    @(0.295, 0.815), @(0.328, 0.830), @(0.340, 0.865),
    @(0.478, 0.835), @(0.490, 0.915), @(0.488, 0.875),
    @(0.602, 0.870), @(0.625, 0.895), @(0.692, 0.822), @(0.708, 0.785), @(0.718, 0.750)
  )
  $clean = Remove-BackgroundAndCenter -RawCell $src -BgKind $Bg -TargetW $OutW -TargetH $OutH -ExtraWhiteSeeds $seeds
  $src.Dispose()
  $clean.Save((Join-Path $DestRepo "01.png"), [System.Drawing.Imaging.ImageFormat]::Png)
  $clean.Dispose()
  $savedCount = 1
}
elseif ($Mode -eq "sheet") {
  $sheet = [System.Drawing.Bitmap]::new($InputFile)
  $cellW = [int][Math]::Floor($sheet.Width / $Cols)
  $cellH = [int][Math]::Floor($sheet.Height / $Rows)
  $idx = 1
  for ($r = 0; $r -lt $Rows; $r++) {
    for ($c = 0; $c -lt $Cols; $c++) {
      $cell = [System.Drawing.Bitmap]::new($cellW, $cellH, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
      $cg = [System.Drawing.Graphics]::FromImage($cell)
      $cg.DrawImage($sheet, [System.Drawing.Rectangle]::new(0, 0, $cellW, $cellH), [System.Drawing.Rectangle]::new($c * $cellW, $r * $cellH, $cellW, $cellH), [System.Drawing.GraphicsUnit]::Pixel)
      $cg.Dispose()

      $clean = Remove-BackgroundAndCenter -RawCell $cell -BgKind $Bg -TargetW $OutW -TargetH $OutH
      $cell.Dispose()
      $outFile = Join-Path $DestRepo ("{0:D2}.png" -f $idx)
      $clean.Save($outFile, [System.Drawing.Imaging.ImageFormat]::Png)
      $clean.Dispose()
      $idx++
      $savedCount++
    }
  }
  $sheet.Dispose()
}
elseif ($Mode -eq "video") {
  $ffmpeg = (Get-Command ffmpeg -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1)
  if (-not $ffmpeg -and (Test-Path (Join-Path $PSScriptRoot "ffmpeg.exe"))) {
    $ffmpeg = Join-Path $PSScriptRoot "ffmpeg.exe"
  }
  if (-not $ffmpeg) {
    throw "未找到 ffmpeg！请执行 'winget install Gyan.FFmpeg' 或把 ffmpeg.exe 放到 tools\ 目录中。"
  }
  $tmpDir = Join-Path $env:TEMP ("gem_vid_" + [Guid]::NewGuid().ToString("N"))
  New-Item -ItemType Directory -Force -Path $tmpDir | Out-Null
  try {
    & $ffmpeg -y -i $InputFile -vf "fps=$Fps" (Join-Path $tmpDir "raw_%04d.png") 2>$null
    $rawFrames = Get-ChildItem $tmpDir -Filter "raw_*.png" | Sort-Object Name
    $idx = 1
    foreach ($rf in $rawFrames) {
      $cell = [System.Drawing.Bitmap]::new($rf.FullName)
      $clean = Remove-BackgroundAndCenter -RawCell $cell -BgKind $Bg -TargetW $OutW -TargetH $OutH
      $cell.Dispose()
      $outFile = Join-Path $DestRepo ("{0:D2}.png" -f $idx)
      $clean.Save($outFile, [System.Drawing.Imaging.ImageFormat]::Png)
      $clean.Dispose()
      $idx++
      $savedCount++
    }
  } finally {
    Remove-Item $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
  }
}

# Sync to compiled Release folder if it exists so user can Hot-Reload immediately!
if (Test-Path (Split-Path -Parent $DestBin)) {
  New-Item -ItemType Directory -Force -Path $DestBin | Out-Null
  Get-ChildItem $DestBin -Filter "*.png" -ErrorAction SilentlyContinue | Remove-Item -Force
  Copy-Item (Join-Path $DestRepo "*.png") $DestBin -Force
}

Write-Host "[OK] 已导入 $savedCount 帧到动作 [$Action]：$DestRepo"
Write-Host "提示：右键桌宠点击「🔄 重载动画帧」即可无需重启立刻生效！"
