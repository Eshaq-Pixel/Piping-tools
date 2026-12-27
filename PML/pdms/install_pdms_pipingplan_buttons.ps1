# Installs AVEVA PDMS 12.1 SP4 Piping Plan Plugin cleanly:
# - Generates crisp 16x16 blueprint icon (pipingplan16.png)
# - Copies pipingplan.pmlfnc & pipingplan16.png into PMLLIB
# - Registers them under exact /common/functions/ and /icons/actions/ sections of pml.index
# - Adds "Piping Plan" button & menu items to BOTH PDMS DESIGN (appdesmain.pmlfrm) and PDMS DRAFT (appdramain.pmlfrm)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$pdmsRoot = "D:\AVEVA\Plant\PDMS12.1.SP4"
$pmlLib = "$pdmsRoot\PMLLIB"
$iconDir = "$pmlLib\icons\actions"
$fncDir = "$pmlLib\common\functions"
$iconSrc = "$root\PML\pipingplan16.png"
$iconDst = "$iconDir\pipingplan16.png"
$fncDst = "$fncDir\pipingplan.pmlfnc"

# 1. Generate crisp 16x16 Piping Plan blueprint icon
Add-Type -AssemblyName System.Drawing
$bmp = New-Object System.Drawing.Bitmap 16, 16
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::FromArgb(18, 72, 148))
$penWhite = New-Object System.Drawing.Pen([System.Drawing.Color]::White, 1)
$penCyan = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(90, 235, 255), 1.5)
$penYellow = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 215, 65), 1)
$g.DrawRectangle($penWhite, 1, 1, 13, 13)
$g.DrawLine($penCyan, 3, 5, 12, 5)
$g.DrawLine($penCyan, 7, 5, 7, 11)
$g.DrawLine($penCyan, 7, 11, 12, 11)
$g.DrawEllipse($penYellow, 3, 9, 3, 3)
$g.DrawRectangle($penWhite, 10, 10, 4, 4)
$g.Dispose()
$bmp.Save($iconSrc, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()

# 2. Copy icon & PML function into PMLLIB
Copy-Item $iconSrc $iconDst -Force
Copy-Item "$root\PML\pipingplan.pmlfnc" $fncDst -Force

# 3. Register under exact section headers in pml.index (AVEVA format: /section/ header + bare filename lines)
$pmlIndex = "$pmlLib\pml.index"
if (Test-Path $pmlIndex) {
    $rawLines = [System.IO.File]::ReadAllLines($pmlIndex)
    $list = New-Object System.Collections.Generic.List[string]
    foreach ($l in $rawLines) {
        # Remove any malformed lines containing space + relative path
        if ($l -match '^(pipingplan|vfrsupport).*\s+.*\\') { continue }
        $list.Add($l)
    }

    function Add-ToPmlSection([System.Collections.Generic.List[string]]$lines, [string]$sectionHeader, [string]$fileName) {
        $secIdx = -1
        for ($i = 0; $i -lt $lines.Count; $i++) {
            if ($lines[$i].Trim().Equals($sectionHeader, [System.StringComparison]::OrdinalIgnoreCase)) {
                $secIdx = $i
                break
            }
        }
        if ($secIdx -lt 0) {
            $lines.Add($sectionHeader)
            $lines.Add($fileName)
            return
        }
        # Check if already present in this section
        for ($j = $secIdx + 1; $j -lt $lines.Count; $j++) {
            if ($lines[$j].StartsWith("/")) { break }
            if ($lines[$j].Trim().Equals($fileName, [System.StringComparison]::OrdinalIgnoreCase)) { return }
        }
        $lines.Insert($secIdx + 1, $fileName)
    }

    Add-ToPmlSection $list "/common/functions/" "pipingplan.pmlfnc"
    Add-ToPmlSection $list "/icons/actions/" "pipingplan16.png"
    Add-ToPmlSection $list "/design/functions/" "vfrsupport.pmlfnc"
    Add-ToPmlSection $list "/design/functions/" "vfrsupport_pdms.pmlfnc"
    Add-ToPmlSection $list "/design/functions/" "vfrsupportpickcb.pmlfnc"
    Add-ToPmlSection $list "/icons/actions/" "vfrsupport16.png"

    [System.IO.File]::WriteAllLines($pmlIndex, $list.ToArray(), [System.Text.Encoding]::ASCII)
    Write-Host "Updated pml.index cleanly under /common/functions/, /design/functions/, and /icons/actions/."
}

# 4. Patch PDMS DESIGN (appdesmain.pmlfrm): Toolbar button + Design Menu + Utilities Menu
$desForm = "$pmlLib\design\forms\appdesmain.pmlfrm"
if (Test-Path $desForm) {
    $txt = [System.IO.File]::ReadAllText($desForm)
    $changed = $false

    if ($txt -notmatch 'mtbPipingPlan') {
        $marker = "button .mtbVfrSupport"
        $idx = $txt.IndexOf($marker)
        if ($idx -gt 0) {
            $eol = $txt.IndexOf("`n", $idx)
            $insert = "`r`n" +
                      "    -- Piping Plan Deliverable Generator`r`n" +
                      "    !ppPix = !!pml.getPathName('pipingplan' & !iconSize & '.png')`r`n" +
                      "    handle any`r`n" +
                      "      !ppPix = 'D:\AVEVA\Plant\PDMS12.1.SP4\PMLLIB\icons\actions\pipingplan16.png'`r`n" +
                      "    endhandle`r`n" +
                      "    button .mtbPipingPlan 'Piping Plan' tooltip 'PDMS Piping Plan Deliverable Generator (DXF / PDF / DRAFT)' pixmap `"`$!<ppPix>`" width `$!iconSize height `$!iconSize callback |call !!pipingplan()|`r`n"
            $txt = $txt.Insert($eol + 1, $insert)
            $changed = $true
        }
    }

    if ($txt -notmatch 'pipingPlanDes') {
        $targetDes = "  !menu.add('CALLBACK', 'VFR Pipe Support Generator...', 'call !!vfrsupport()', 'vfrPipeSupportDes')"
        if ($txt.Contains($targetDes)) {
            $txt = $txt.Replace($targetDes, $targetDes + "`r`n  !menu.add('CALLBACK', 'Piping Plan Generator (DXF/PDF/DRAFT)...', 'call !!pipingplan()', 'pipingPlanDes')")
            $changed = $true
        }
    }

    if ($txt -notmatch 'pipingPlanUtil') {
        $targetUtil = "  !menu.add('CALLBACK', 'VFR Pipe Support Generator...', 'call !!vfrsupport()', 'vfrPipeSupportUtil')"
        if ($txt.Contains($targetUtil)) {
            $txt = $txt.Replace($targetUtil, $targetUtil + "`r`n  !menu.add('CALLBACK', 'Piping Plan Generator (DXF/PDF/DRAFT)...', 'call !!pipingplan()', 'pipingPlanUtil')")
            $changed = $true
        }
    }

    if ($changed) {
        [System.IO.File]::WriteAllText($desForm, $txt, [System.Text.Encoding]::ASCII)
        Write-Host "Updated PDMS DESIGN toolbar + Design & Utilities menus."
    }
}

# 5. Patch PDMS DRAFT (appdramain.pmlfrm): Toolbar button + Draft Menu
$draForm = "$pmlLib\draft\forms\appdramain.pmlfrm"
if (Test-Path $draForm) {
    if (-not (Test-Path "$draForm.orig_bak")) {
        Copy-Item $draForm "$draForm.orig_bak" -Force
    }
    $txt = [System.IO.File]::ReadAllText($draForm)
    $changed = $false

    if ($txt -notmatch 'mtbPipingPlan') {
        $marker = "button .mtbPrintCe"
        $idx = $txt.IndexOf($marker)
        if ($idx -gt 0) {
            $eol = $txt.IndexOf("`n", $idx)
            $insert = "`r`n" +
                      "  -- Piping Plan Deliverable Generator`r`n" +
                      "  !ppPix = !!pml.getPathName('pipingplan' & !iconSize & '.png')`r`n" +
                      "  handle any`r`n" +
                      "    !ppPix = 'D:\AVEVA\Plant\PDMS12.1.SP4\PMLLIB\icons\actions\pipingplan16.png'`r`n" +
                      "  endhandle`r`n" +
                      "  button .mtbPipingPlan 'Piping Plan' tooltip 'PDMS Piping Plan Deliverable Generator (DXF / PDF / DRAFT)' pixmap `"`$!<ppPix>`" width `$!iconSize height `$!iconSize callback |call !!pipingplan()|`r`n"
            $txt = $txt.Insert($eol + 1, $insert)
            $changed = $true
        }
    }

    if ($txt -notmatch 'pipingPlanDra') {
        $targetDra = "  !menu.add('MENU', 'Modules', 'modules', 'modules')"
        if ($txt.Contains($targetDra)) {
            $txt = $txt.Replace($targetDra, "  !menu.add('CALLBACK', 'Piping Plan Generator (DXF/PDF/DRAFT)...', 'call !!pipingplan()', 'pipingPlanDra')`r`n  !menu.add('SEPARATOR')`r`n" + $targetDra)
            $changed = $true
        }
    }

    if ($changed) {
        [System.IO.File]::WriteAllText($draForm, $txt, [System.Text.Encoding]::ASCII)
        Write-Host "Updated PDMS DRAFT toolbar + Draft menu."
    }
}
