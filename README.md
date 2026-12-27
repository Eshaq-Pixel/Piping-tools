# Piping Tools — Unified EPC Piping & Duct Engineering Suite

**Piping Tools** is an all-in-one industrial Piping & HVAC/Industrial Duct Engineering Suite for **Autodesk Revit (2024–2027)**, **AVEVA PDMS 12.1 SP4**, and **AVEVA E3D 2.10 / 3.1**.

---

## Key Modules

### 1. Industrial Piping Isometric Drawing Generator (`PipingTools.Core` & `PipingTools.Revit`)
- Automatic Revit piping network topology extraction (Pipes, Elbows, Tees, Olets, Reducers, Flanges, Valves, Caps, and **VFR Standard Pipe Supports**).
- Multi-sheet intelligent Plant 3D–style isometric splitting, cut-pipe piece list, shop/field weld numbering, slope & coordinate (`E / N / EL`) callouts, and customizable EPC Title Block with Client/Consultant logos.
- Exports **ISOGEN `.pcf`**, **AutoCAD `.dxf` / `.dwg`**, **High-Precision Vector `.pdf`** (with `WinAnsiEncoding` & embedded logos), **`.svg`**, native **Revit Drafting Sheets**, and per-line **Navisworks `.nwc` / `.ifc` / `.stp` (STEP)** 3D models.
- Includes **Auto Companion Flange** placement on Revit valves and **ASME B31.3 Line Spec Assistant**.

### 2. 3D CFD Hydraulics Analyzer — Pipes & HVAC / Industrial Ducts
- **Piping**: Darcy-Weisbach + Colebrook-White / Haaland friction, Crane TP-410 fitting $K$-factors, API RP 14E erosional velocity check, and Kirchhoff Multi-Outlet manifold flow solver.
- **Ducts (`Circular`, `Rectangular W × H`, `Flat-Oval W × H`)**:
  - Automatic extraction of Revit `Duct`, `FlexDuct`, `DuctFitting`, `DuctAccessory` (Volume/Fire Dampers), and `DuctTerminal` (Diffusers/Grilles).
  - Exact Hydraulic Diameter $D_h = \frac{4A}{P}$ and **ASHRAE Fundamentals Huebscher Equivalent Diameter** $D_{eq} = 1.30 \frac{(WH)^{0.625}}{(W+H)^{0.25}}$.
  - HVAC Air ($20^\circ\text{C}$) & Hot Industrial Flue Gas ($150^\circ\text{C} / 300^\circ\text{C}$) presets, SMACNA galvanized roughness ($0.09\text{ mm}$), `CFM` / `L/s` / `Pa` / `Pa/m` units, and true 3D shaded rectangular/oval/circular CFD contour rendering.

### 3. 3D Stress, Panel Bending & Thermal Flexibility Analyzer — Pipes & Ducts
- **Piping (CAESAR II / ANSYS 3D / ASME B31.3)**: Sustained ($S_L \le S_h$), Thermal Expansion ($S_E \le S_A$), Occasional + Seismic ($S_{Occ} \le 1.33 S_h$), 3D Von Mises contours, MSS SP-58 Variable Spring Hanger sizing, and API 610 Equipment Nozzle load checks.
- **Ducts (SMACNA & Hot Industrial Flue Ducts)**:
  - Exact thin-walled rectangular & oval cross-section properties ($A_m, I_y, I_z, Z_y, Z_z$) and Bredt-Batho closed-box torsional modulus $Z_t$.
  - Roark / SMACNA flat-panel static pressure plate bending check ($\sigma_{\text{panel}}$ & transverse angle stiffener diagnostics), beam span deflection ($\delta \le L/240$), SMACNA sheet gauges (`26ga`–`16ga` & industrial `A36` plate), and 3D Trapeze Hanger Revit placement.
- Automatic detection of placed **VFR Standard Pipe Supports** as CAESAR II boundary restraints (`Anchor`, `GuideXY`, `SpringHanger`, `ShoeZ`).

### 4. 119 Standard Parametric Pipe Supports (`P0206-000000-VFR-DRW-PD-001`) + Per-Line MTO
- Full 3D catalog of all **119 EPC Standard Pipe Supports** (Anchors, Directional Stops, Guides, Shoes, Portal Frames, Trunnions, Base Elbows, Spring Hangers, Riser Clamps).
- **Autodesk Revit**: Creates real Loadable `OST_PipeAccessory` Parametric Revit Families (`.rfa`) with **28 Shared Parameters** editable live in Revit's Properties palette!
- **AVEVA PDMS 12.1 SP4 & E3D**: Native extruded 3D structural profiles (`A3..A15`, `C10..C20`, `H10..H30`), centered `P0` P-Points, ISODRAFT `ATTA` creation, Fast-3D Orbit optimizer, and live Per-Line Steel MTO report.

### 5. AVEVA PDMS Piping Plan Deliverable Generator
- Generates dimensioned EPC Piping Plan deliverables (**DXF**, **Vector PDF**, **PDMS DRAFT Macro**, and **Line/Equipment Schedules**) from selected Zones or interactive 2D Window / Fence boxes.

---

## Repository Structure

```text
PipingTools/
├── PipingTools.sln
├── build.ps1                       # Builds all Revit, PDMS, E3D, CLI/App, Tests & Setup EXE
├── config/
│   ├── SupportConfig.json
│   └── symbols.json
├── PML/                            # AVEVA PDMS 12.1 SP4 & E3D PML functions and toolbar icons
├── src/
│   ├── PipingTools.Core/           # ISO, PCF, DXF, Vector PDF, Pipe+Duct Hydraulics & 3D Stress
│   ├── PipingTools.Supports/       # 119 Standard Pipe Supports Core, MTO & 4-View Preview UI
│   ├── PipingTools.Revit/          # Unified Revit 2024–2027 Add-in ("Piping Tools" Ribbon Tab)
│   ├── PipingTools.Pdms/           # PDMS 12.1 SP4 Supports + Piping Plan Generator (.NET 3.5 x86)
│   ├── PipingTools.E3d/            # AVEVA E3D Add-in (.NET 4.0 x86)
│   ├── PipingTools.Cli/            # Command-line PCF -> ISO/DXF/PDF/SVG generator
│   ├── PipingTools.App/            # Local Web Isometric viewer
│   └── PipingTools.Standalone/     # Desktop Standalone Pipe Support Generator
├── tests/
│   └── PipingTools.Tests/          # 1,362 automated engineering & geometry assertions
└── installer/
    └── PipingToolsSetup/           # Self-contained single-file Windows GUI Setup EXE
```

---

## Build & Installation

Run the unified build and verification script in PowerShell:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

Or run the single-file graphical installer **`dist\Installer\PipingTools_Setup.exe`** on any target workstation to install for **Autodesk Revit 2024–2027**, **AVEVA PDMS 12.1 SP4**, and **AVEVA E3D**.
