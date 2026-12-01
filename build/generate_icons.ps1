# Generate Stream Deck action icons (SVG and high-res PNG)
Add-Type -AssemblyName System.Drawing

$baseDir = "integrations\streamdeck\com.mtdstudio.quickaudioswitcher.sdPlugin\assets"
$actionsDir = Join-Path $baseDir "actions"

if (-not (Test-Path $actionsDir)) {
    New-Item -ItemType Directory -Force $actionsDir | Out-Null
}

function Save-Icon([string]$pathNoExt, [string]$svgContent, [scriptblock]$drawAction) {
    # 1. Save SVG
    $svgPath = "$pathNoExt.svg"
    [System.IO.File]::WriteAllText($svgPath, $svgContent, [System.Text.Encoding]::UTF8)

    # 2. Render 144x144 (@2x) and 72x72 PNGs
    foreach ($size in @(72, 144)) {
        $bmp = New-Object System.Drawing.Bitmap($size, $size)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.Clear([System.Drawing.Color]::Transparent)

        $scale = $size / 144.0
        $g.ScaleTransform($scale, $scale)

        & $drawAction $g

        $g.Dispose()
        $outPath = if ($size -eq 144) { "$pathNoExt@2x.png" } else { "$pathNoExt.png" }
        $bmp.Save($outPath, [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    }
}

# 1. plugin-icon
$svgPlugin = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="28" fill="#18181b"/>
  <circle cx="72" cy="72" r="54" fill="#0284c7" opacity="0.15"/>
  <path d="M42 56 C42 42, 102 42, 102 56 C102 62, 98 70, 94 70" stroke="#38bdf8" stroke-width="8" stroke-linecap="round" fill="none"/>
  <rect x="36" y="66" width="14" height="26" rx="7" fill="#38bdf8"/>
  <rect x="94" y="66" width="14" height="26" rx="7" fill="#38bdf8"/>
  <path d="M42 78 Q52 104, 76 104 L84 104" stroke="#38bdf8" stroke-width="6" stroke-linecap="round" fill="none"/>
  <circle cx="86" cy="104" r="5" fill="#38bdf8"/>
</svg>
'@
Save-Icon (Join-Path $baseDir "plugin-icon") $svgPlugin {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 24, 27))
    $rect = New-Object System.Drawing.Rectangle(0, 0, 144, 144)
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, 40, 40, 180, 90)
    $path.AddArc(104, 0, 40, 40, 270, 90)
    $path.AddArc(104, 104, 40, 40, 0, 90)
    $path.AddArc(0, 104, 40, 40, 90, 90)
    $path.CloseFigure()
    $g.FillPath($bgBrush, $path)

    $glowBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(40, 56, 189, 248))
    $g.FillEllipse($glowBrush, 18, 18, 108, 108)

    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(56, 189, 248), 8)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($pen, 40, 36, 64, 50, 180, 180)

    $cyanBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(56, 189, 248))
    $g.FillRectangle($cyanBrush, 34, 62, 14, 26)
    $g.FillRectangle($cyanBrush, 96, 62, 14, 26)

    $penMic = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(56, 189, 248), 6)
    $penMic.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawBezier($penMic, 41, 75, 50, 104, 72, 104, 84, 104)
    $g.FillEllipse($cyanBrush, 82, 100, 8, 8)
}

# 2. category-icon
$svgCategory = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="28" fill="#1e1e24"/>
  <rect x="34" y="32" width="12" height="80" rx="6" fill="#3f3f46"/>
  <rect x="66" y="32" width="12" height="80" rx="6" fill="#3f3f46"/>
  <rect x="98" y="32" width="12" height="80" rx="6" fill="#3f3f46"/>
  <circle cx="40" cy="54" r="14" fill="#38bdf8"/>
  <circle cx="72" cy="88" r="14" fill="#38bdf8"/>
  <circle cx="104" cy="46" r="14" fill="#38bdf8"/>
</svg>
'@
Save-Icon (Join-Path $baseDir "category-icon") $svgCategory {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(30, 30, 36))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)
    $barBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(63, 63, 70))
    $g.FillRectangle($barBrush, 34, 32, 12, 80)
    $g.FillRectangle($barBrush, 66, 32, 12, 80)
    $g.FillRectangle($barBrush, 98, 32, 12, 80)
    $cyanBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(56, 189, 248))
    $g.FillEllipse($cyanBrush, 26, 40, 28, 28)
    $g.FillEllipse($cyanBrush, 58, 74, 28, 28)
    $g.FillEllipse($cyanBrush, 90, 32, 28, 28)
}

# 3. device-toggle
$svgDevice = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="24" fill="#18181b"/>
  <path d="M40 54 L62 38 L62 106 L40 90 Z" fill="#38bdf8"/>
  <rect x="28" y="60" width="14" height="24" rx="3" fill="#38bdf8"/>
  <path d="M78 48 C88 56, 88 88, 78 96" stroke="#38bdf8" stroke-width="7" stroke-linecap="round" fill="none"/>
  <path d="M92 36 C108 50, 108 94, 92 108" stroke="#38bdf8" stroke-width="7" stroke-linecap="round" fill="none"/>
  <path d="M102 72 L118 72 M112 66 L118 72 L112 78" stroke="#f59e0b" stroke-width="6" stroke-linecap="round" stroke-linejoin="round" fill="none"/>
</svg>
'@
Save-Icon (Join-Path $actionsDir "device-toggle") $svgDevice {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 24, 27))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)
    $cyan = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(56, 189, 248))
    $g.FillRectangle($cyan, 26, 60, 14, 24)
    $pts = @(
        (New-Object System.Drawing.Point(40, 60)),
        (New-Object System.Drawing.Point(64, 40)),
        (New-Object System.Drawing.Point(64, 104)),
        (New-Object System.Drawing.Point(40, 84))
    )
    $g.FillPolygon($cyan, $pts)

    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(56, 189, 248), 7)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($pen, 58, 48, 40, 48, -45, 90)
    $g.DrawArc($pen, 62, 34, 60, 76, -45, 90)

    # Cycle arrow
    $goldPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(245, 158, 11), 6)
    $goldPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $goldPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($goldPen, 104, 72, 122, 72)
    $g.DrawLine($goldPen, 116, 66, 122, 72)
    $g.DrawLine($goldPen, 116, 78, 122, 72)
}

# 4. mic-mute
$svgMicMute = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="24" fill="#18181b"/>
  <rect x="58" y="32" width="28" height="48" rx="14" fill="#94a3b8"/>
  <path d="M42 58 C42 84, 102 84, 102 58" stroke="#94a3b8" stroke-width="7" stroke-linecap="round" fill="none"/>
  <line x1="72" y1="88" x2="72" y2="108" stroke="#94a3b8" stroke-width="7" stroke-linecap="round"/>
  <line x1="52" y1="108" x2="92" y2="108" stroke="#94a3b8" stroke-width="7" stroke-linecap="round"/>
</svg>
'@
Save-Icon (Join-Path $actionsDir "mic-mute") $svgMicMute {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 24, 27))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)
    $slate = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(148, 163, 184))
    $g.FillEllipse($slate, 58, 30, 28, 28)
    $g.FillRectangle($slate, 58, 44, 28, 26)
    $g.FillEllipse($slate, 58, 56, 28, 28)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(148, 163, 184), 7)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($pen, 42, 40, 60, 48, 0, 180)
    $g.DrawLine($pen, 72, 88, 72, 108)
    $g.DrawLine($pen, 52, 108, 92, 108)
}

# 5. mic-unmuted (LIVE - Green)
$svgMicLive = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="24" fill="#064e3b"/>
  <rect x="58" y="32" width="28" height="48" rx="14" fill="#34d399"/>
  <path d="M42 58 C42 84, 102 84, 102 58" stroke="#34d399" stroke-width="7" stroke-linecap="round" fill="none"/>
  <line x1="72" y1="88" x2="72" y2="108" stroke="#34d399" stroke-width="7" stroke-linecap="round"/>
  <line x1="52" y1="108" x2="92" y2="108" stroke="#34d399" stroke-width="7" stroke-linecap="round"/>
</svg>
'@
Save-Icon (Join-Path $actionsDir "mic-unmuted") $svgMicLive {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(6, 78, 59))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)
    $green = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(52, 211, 153))
    $g.FillEllipse($green, 58, 30, 28, 28)
    $g.FillRectangle($green, 58, 44, 28, 26)
    $g.FillEllipse($green, 58, 56, 28, 28)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(52, 211, 153), 7)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($pen, 42, 40, 60, 48, 0, 180)
    $g.DrawLine($pen, 72, 88, 72, 108)
    $g.DrawLine($pen, 52, 108, 92, 108)
}

# 6. mic-muted (MUTED - Red with slash)
$svgMicMuted = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="24" fill="#7f1d1d"/>
  <rect x="58" y="32" width="28" height="48" rx="14" fill="#f87171"/>
  <path d="M42 58 C42 84, 102 84, 102 58" stroke="#f87171" stroke-width="7" stroke-linecap="round" fill="none"/>
  <line x1="72" y1="88" x2="72" y2="108" stroke="#f87171" stroke-width="7" stroke-linecap="round"/>
  <line x1="52" y1="108" x2="92" y2="108" stroke="#f87171" stroke-width="7" stroke-linecap="round"/>
  <line x1="32" y1="112" x2="112" y2="32" stroke="#ef4444" stroke-width="10" stroke-linecap="round"/>
</svg>
'@
Save-Icon (Join-Path $actionsDir "mic-muted") $svgMicMuted {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(127, 29, 29))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)
    $redLight = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(248, 113, 113))
    $g.FillEllipse($redLight, 58, 30, 28, 28)
    $g.FillRectangle($redLight, 58, 44, 28, 26)
    $g.FillEllipse($redLight, 58, 56, 28, 28)
    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(248, 113, 113), 7)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($pen, 42, 40, 60, 48, 0, 180)
    $g.DrawLine($pen, 72, 88, 72, 108)
    $g.DrawLine($pen, 52, 108, 92, 108)

    $slashPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(239, 68, 68), 10)
    $slashPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $slashPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawLine($slashPen, 30, 114, 114, 30)
}

# 7. app-volume
$svgVolume = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="24" fill="#18181b"/>
  <path d="M36 56 L56 42 L56 102 L36 88 Z" fill="#00d2ff"/>
  <rect x="24" y="62" width="12" height="20" rx="2" fill="#00d2ff"/>
  <path d="M72 50 C80 58, 80 86, 72 94" stroke="#00d2ff" stroke-width="7" stroke-linecap="round" fill="none"/>
  <path d="M86 38 C100 52, 100 92, 86 106" stroke="#00d2ff" stroke-width="7" stroke-linecap="round" fill="none"/>
  <path d="M100 26 C120 44, 120 100, 100 118" stroke="#00d2ff" stroke-width="7" stroke-linecap="round" fill="none"/>
</svg>
'@
Save-Icon (Join-Path $actionsDir "app-volume") $svgVolume {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 24, 27))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)
    $cyan = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0, 210, 255))
    $g.FillRectangle($cyan, 22, 62, 14, 20)
    $pts = @(
        (New-Object System.Drawing.Point(36, 62)),
        (New-Object System.Drawing.Point(58, 42)),
        (New-Object System.Drawing.Point(58, 102)),
        (New-Object System.Drawing.Point(36, 82))
    )
    $g.FillPolygon($cyan, $pts)

    $pen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(0, 210, 255), 7)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($pen, 54, 50, 36, 44, -45, 90)
    $g.DrawArc($pen, 56, 36, 58, 72, -45, 90)
    $g.DrawArc($pen, 58, 24, 82, 96, -45, 90)
}

# 8. chatmix
$svgChatMix = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="24" fill="#18181b"/>
  <!-- Gamepad icon on left -->
  <path d="M30 66 C24 72, 24 86, 34 88 C40 88, 44 82, 48 82 C52 82, 56 88, 62 88 C72 86, 72 72, 66 66 C62 60, 34 60, 30 66 Z" fill="#38bdf8"/>
  <circle cx="38" cy="72" r="3" fill="#18181b"/>
  <circle cx="58" cy="72" r="3" fill="#18181b"/>
  <!-- Headset icon on right -->
  <path d="M86 64 C86 52, 118 52, 118 64 L118 80" stroke="#a855f7" stroke-width="6" stroke-linecap="round" fill="none"/>
  <rect x="80" y="72" width="10" height="18" rx="5" fill="#a855f7"/>
  <rect x="114" y="72" width="10" height="18" rx="5" fill="#a855f7"/>
  <!-- Center balance bar -->
  <rect x="36" y="102" width="72" height="10" rx="5" fill="#3f3f46"/>
  <circle cx="72" cy="107" r="9" fill="#e4e4e7"/>
</svg>
'@
Save-Icon (Join-Path $actionsDir "chatmix") $svgChatMix {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 24, 27))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)

    # Gamepad Left
    $blue = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(56, 189, 248))
    $g.FillEllipse($blue, 26, 60, 44, 30)
    $dark = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 24, 27))
    $g.FillEllipse($dark, 36, 70, 7, 7)
    $g.FillEllipse($dark, 53, 70, 7, 7)

    # Headset Right
    $purplePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(168, 85, 247), 6)
    $purplePen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $purplePen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($purplePen, 86, 50, 32, 32, 180, 180)
    $purpleBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(168, 85, 247))
    $g.FillRectangle($purpleBrush, 82, 66, 8, 16)
    $g.FillRectangle($purpleBrush, 114, 66, 8, 16)

    # Balance Bar Bottom
    $gray = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(63, 63, 70))
    $g.FillRectangle($gray, 32, 102, 80, 10)
    $white = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(228, 228, 231))
    $g.FillEllipse($white, 63, 98, 18, 18)
}

# 9. profile-switch
$svgProfile = @'
<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 144 144" width="144" height="144">
  <rect width="144" height="144" rx="24" fill="#18181b"/>
  <rect x="36" y="32" width="72" height="80" rx="12" fill="#27272a" stroke="#f59e0b" stroke-width="6"/>
  <line x1="48" y1="52" x2="96" y2="52" stroke="#f59e0b" stroke-width="6" stroke-linecap="round"/>
  <line x1="48" y1="72" x2="84" y2="72" stroke="#f59e0b" stroke-width="6" stroke-linecap="round"/>
  <line x1="48" y1="92" x2="72" y2="92" stroke="#f59e0b" stroke-width="6" stroke-linecap="round"/>
</svg>
'@
Save-Icon (Join-Path $actionsDir "profile-switch") $svgProfile {
    param($g)
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(24, 24, 27))
    $g.FillRectangle($bgBrush, 0, 0, 144, 144)

    $cardBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(39, 39, 42))
    $g.FillRectangle($cardBrush, 36, 30, 72, 84)

    $goldPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(245, 158, 11), 6)
    $goldPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $goldPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawRectangle($goldPen, 36, 30, 72, 84)

    $g.DrawLine($goldPen, 48, 52, 96, 52)
    $g.DrawLine($goldPen, 48, 72, 84, 72)
    $g.DrawLine($goldPen, 48, 92, 72, 92)
}

Write-Host "All icons generated successfully!" -ForegroundColor Green
