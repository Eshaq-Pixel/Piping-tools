# Installs VFR Pipe Support Generator button & menus directly into AVEVA PDMS 12.1 SP4 Design
# Safe: creates appdesmain.pmlfrm.orig_bak before modifying, and is idempotent (can be re-run safely).
param(
    [string]$PdmsRoot = "D:\AVEVA\Plant\PDMS12.1.SP4"
)

$ErrorActionPreference = "Stop"
$repoPml = Split-Path -Parent $MyInvocation.MyCommand.Path
$funcDir = Join-Path $PdmsRoot "PMLLIB\design\functions"
$iconDir = Join-Path $PdmsRoot "PMLLIB\icons\actions"
$appMain = Join-Path $PdmsRoot "PMLLIB\design\forms\appdesmain.pmlfrm"

# 1. Copy PML functions
Copy-Item (Join-Path $repoPml "vfrsupport.pmlfnc") (Join-Path $funcDir "vfrsupport.pmlfnc") -Force
Copy-Item (Join-Path $repoPml "vfrsupportpickcb.pmlfnc") (Join-Path $funcDir "vfrsupportpickcb.pmlfnc") -Force

# 2. Generate crisp 16x16 toolbar icon (vfrsupport16.png)
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap(16, 16)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
$g.Clear([System.Drawing.Color]::Transparent)
# Pipe cross-section circle (blue)
$pipeBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(0, 112, 192))
$g.FillEllipse($pipeBrush, 3, 1, 10, 9)
$pipeHole = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(220, 238, 255))
$g.FillEllipse($pipeHole, 5, 3, 6, 5)
# Support T-shoe / frame underneath (orange-red steel)
$supBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(215, 80, 10))
$g.FillRectangle($supBrush, 6, 9, 4, 4)
$g.FillRectangle($supBrush, 2, 13, 12, 2)
$g.Dispose()

$repoIcon = Join-Path $repoPml "vfrsupport16.png"
$pdmsIcon = Join-Path $iconDir "vfrsupport16.png"
$bmp.Save($repoIcon, [System.Drawing.Imaging.ImageFormat]::Png)
if (Test-Path $iconDir) {
    $bmp.Save($pdmsIcon, [System.Drawing.Imaging.ImageFormat]::Png)
}
$bmp.Dispose()

# 3. Safely patch appdesmain.pmlfrm (idempotent + backup)
if (-not (Test-Path $appMain)) {
    throw "Could not find $appMain"
}
$bak = $appMain + ".orig_bak"
if (-not (Test-Path $bak)) {
    Copy-Item $appMain $bak
}

$content = Get-Content $appMain -Raw
$changed = $false

# 3a. Add Toolbar Button to Utilities toolbar (always visible in Design!)
if ($content -notmatch "mtbVfrSupport") {
    $targetToolbar = "    -- Auto Clasher toggle`r`n    !autoCPix = !!pml.getPathName('autoclashoff' & !iconSize & '.png')`r`n    button .sysCla toggle 'Auto Clash' tooltip 'Auto Clash' pixmap `"`$!<autoCPix>`" width `$!iconSize height `$!iconSize callback |CALLCL XAUTO `$`$_sysCla|`r`n  exit"
    $replaceToolbar = "    -- Auto Clasher toggle`r`n    !autoCPix = !!pml.getPathName('autoclashoff' & !iconSize & '.png')`r`n    button .sysCla toggle 'Auto Clash' tooltip 'Auto Clash' pixmap `"`$!<autoCPix>`" width `$!iconSize height `$!iconSize callback |CALLCL XAUTO `$`$_sysCla|`r`n`r`n    -- VFR Standard Pipe Support Generator`r`n    !vfrPix = !!pml.getPathName('vfrsupport' & !iconSize & '.png')`r`n    handle any`r`n      !vfrPix = '$pdmsIcon'`r`n    endhandle`r`n    button .mtbVfrSupport 'VFR Pipe Support' tooltip 'VFR Standard Pipe Support Generator (P0206)' pixmap `"`$!<vfrPix>`" width `$!iconSize height `$!iconSize callback |call !!vfrsupport()|`r`n  exit"
    if ($content.Contains($targetToolbar)) {
        $content = $content.Replace($targetToolbar, $replaceToolbar)
        $changed = $true
    } else {
        throw "Could not locate utilitiesToolbar insertion point in appdesmain.pmlfrm"
    }
}

# 3b. Add Menu Item under Design menu (sysDes)
if ($content -notmatch "vfrPipeSupportDes") {
    $targetDes = "  !menu.add('MENU', 'Modules', 'modules', 'modules')"
    $replaceDes = "  !menu.add('CALLBACK', 'VFR Pipe Support Generator...', 'call !!vfrsupport()', 'vfrPipeSupportDes')`r`n  !menu.add('SEPARATOR')`r`n  !menu.add('MENU', 'Modules', 'modules', 'modules')"
    if ($content.Contains($targetDes)) {
        $content = $content.Replace($targetDes, $replaceDes)
        $changed = $true
    }
}

# 3c. Add Menu Item under Utilities menu (sysUtil)
if ($content -notmatch "vfrPipeSupportUtil") {
    $targetUtil = "  !menu.add('CALLBACK', |Standard Model Library...|, |SHOW !!stdlibrarymgr| ,'stdlibrarymgr')"
    $replaceUtil = "  !menu.add('CALLBACK', |Standard Model Library...|, |SHOW !!stdlibrarymgr| ,'stdlibrarymgr')`r`n  !menu.add('SEPARATOR')`r`n  !menu.add('CALLBACK', 'VFR Pipe Support Generator...', 'call !!vfrsupport()', 'vfrPipeSupportUtil')"
    if ($content.Contains($targetUtil)) {
        $content = $content.Replace($targetUtil, $replaceUtil)
        $changed = $true
    }
}

if ($changed) {
    [System.IO.File]::WriteAllText($appMain, $content, [System.Text.Encoding]::ASCII)
    Write-Output "PATCHED_APPDESMAIN_OK"
} else {
    Write-Output "APPDESMAIN_ALREADY_INSTALLED"
}

Write-Output "PDMS_MENU_AND_TOOLBAR_INSTALLED_OK"
