using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Media.Imaging;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;

namespace PipingIso.Revit
{
    public class App : IExternalApplication
    {
        static ExternalEvent _flangeEvent;
        // Auto-Flange is hidden from the Ribbon while kept in code for future debugging
        internal static bool EnableAutoFlangeRibbonDebug = false;

        public Result OnStartup(UIControlledApplication app)
        {
            const string tab = "Piping Tools";
            try { app.CreateRibbonTab(tab); } catch { }

            string dll = Assembly.GetExecutingAssembly().Location;

            // Panel 1: Isometric Drawing & BIM / CAD Export
            var panelIso = app.CreateRibbonPanel(tab, "1. Isometric & BIM Export");
            AddBtn(panelIso, "Manager", "ISO\nManager", dll, "PipingIso.Revit.ManagerCommand",
                "Open Piping Isometric Manager, MTO, Live Preview, DXF/PDF/SVG & Revit Sheet Generator", "manager");
            AddBtn(panelIso, "Parameters", "Setup\nParameters", dll, "PipingIso.Revit.SetupParametersCommand",
                "Create and bind PipingISO shared parameters to Pipes, Fittings & Accessories", "params");
            AddBtn(panelIso, "ExportPcf", "Quick\nPCF", dll, "PipingIso.Revit.ExportPcfCommand",
                "Quick export ISOGEN PCF files (including VFR Pipe Supports) for all piping lines", "pcf");
            AddBtn(panelIso, "ExportNwcIfc", "Export\nNWC / NWD", dll, "PipingIso.Revit.ExportNwcIfcCommand",
                "Export piping lines to Navisworks (NWC / NWD) with custom RGB colors by Line Class (Pipe Spec), plus IFC, DWG, SAT & STEP", "nwcifc");
            AddBtn(panelIso, "IfcPipingPlan", "IFC Piping Plan\n& Sections", dll, "PipingIso.Revit.RevitIfcPipingPlanCommand",
                "Auto-create Elevation Piping Plans, collision-free Pipe/Valve/Equipment Tags, and Pipe-Rack Cross-Sections directly from imported/linked IFC & Revit pipes", "ifcplan");
            panelIso.AddSeparator();
            AddBtn(panelIso, "ValveFlangeV2", "Auto Flange\n(Valve)", dll, "PipingIso.Revit.ValveFlangeCommand",
                "Choose flange type (Weld Neck, Slip-On, Socket, etc.) and click any valve to place companion flanges on both sides", "flange");

            // Panel 2: Hydraulics & 3D Stress Analysis (Pipes + HVAC / Industrial Ducts)
            var panelCalc = app.CreateRibbonPanel(tab, "2. Hydraulics & Stress (Pipe / Duct)");
            AddBtn(panelCalc, "Hydraulics", "Hydraulics\n(Pipe & Duct)", dll, "PipingIso.Revit.HydraulicsCommand",
                "3D ANSYS CFD Hydraulic & ASHRAE Equal-Friction Pressure Drop Calculator for Piping & Rectangular/Oval/Round Ducts", "hydraulics");
            AddBtn(panelCalc, "PipingStress", "3D Stress\n(Pipe & Duct)", dll, "PipingIso.Revit.PipingStressCommand",
                "CAESAR II & ANSYS 3D Stress, Thermal Flexibility, ASME B31.3 & SMACNA Duct Structural/Panel Analyzer", "stress");

            // Panel 3: Standard Pipe Supports (119 Parametric Revit Families + Single-Monitor Options Bar + MTO)
            var panelSup = app.CreateRibbonPanel(tab, "3. Standard Supports (119 Types)");
            AddBtn(panelSup, "VfrPipeSupportBtn", "Pipe Support\nOptions Bar", dll, "VfrPipeSupport.Revit.OpenSupportGeneratorCommand",
                "Open the compact horizontal Pipe Support Options Bar right below Revit's Ribbon (like Modify | Place Pipe) — ideal for single-monitor placement & live editing", "support_gen");
            AddBtn(panelSup, "VfrEditSupportFamilyBtn", "Modify\nSupport", dll, "VfrPipeSupport.Revit.EditSelectedSupportCommand",
                "Select any placed VFR Pipe Support and edit all parameters live in the top horizontal Modify Bar without blocking the 3D view", "support_edit");
            AddBtn(panelSup, "VfrAutoTagSupportsBtn", "Auto-Tag\nSupports", dll, "VfrPipeSupport.Revit.AutoTagSupportsCommand",
                "1-Click collision-free Support Tagging on all placed Pipe Supports in the active Plan, Section, Elevation, or 3D view", "params");
            AddBtn(panelSup, "VfrFullSupportStudioBtn", "Full 4-View\nStudio", dll, "VfrPipeSupport.Revit.OpenFullSupportStudioCommand",
                "Open the full 4-View Engineering Preview & MTO Studio window", "params");
            AddBtn(panelSup, "VfrAutoAttaSupportsBtn", "Auto-Build\nfrom IFC ATTA", dll, "PipingIso.Revit.RevitIfcAttaSupportCommand",
                "Scan PDMS ATTA support tags embedded inside linked/imported IFC files and auto-place Parametric VFR Pipe Support Families (all 119 standards)", "support_atta");
            AddBtn(panelSup, "VfrExportSupportRfaBtn", "Export .RFA\nFamily", dll, "VfrPipeSupport.Revit.ExportSupportRfaCommand",
                "Export any placed VFR Pipe Support Family directly to a standalone .rfa Revit Family file", "support_rfa");

            try
            {
                VfrPipeSupport.Revit.RevitFamilyEngine.RegisterLiveParameterSync(app);
            }
            catch { }

            try
            {
                PipingIso.Core.SymbolsFile.EnsureDefault();
                if (EnableAutoFlangeRibbonDebug)
                {
                    AutoFlangeUpdater.Register(app);
                    _flangeEvent = ExternalEvent.Create(new PendingFlangeHandler());
                    app.Idling += (s, e) =>
                    {
                        try { if (AutoFlangeUpdater.HasPending) _flangeEvent?.Raise(); }
                        catch (Exception ex) { AutoFlangeEngine.Log("Idle raise failed: " + ex); }
                    };
                    AutoFlangeEngine.Log("Startup OK: updater registered=" + AutoFlangeUpdater.Registered + ", idle handler attached.");
                }
            }
            catch (Exception ex) { AutoFlangeEngine.Log("Startup FAILED: " + ex); }

            return Result.Succeeded;
        }

        static void AddBtn(RibbonPanel panel, string name, string text, string dll, string cls, string tip, string iconKind)
        {
            var data = new PushButtonData(name, text, dll, cls)
            {
                ToolTip = tip,
                LargeImage = MakeIcon(iconKind, 32),
                Image = MakeIcon(iconKind, 16)
            };
            panel.AddItem(data);
        }

        static BitmapImage MakeIcon(string kind, int sz)
        {
            try
            {
                using (var bmp = new Bitmap(sz, sz))
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(System.Drawing.Color.Transparent);
                    float s = sz / 32f;

                    // Background rounded badge
                    System.Drawing.Color bg = kind switch
                    {
                        "manager"    => System.Drawing.Color.FromArgb(14, 116, 144),
                        "params"     => System.Drawing.Color.FromArgb(79, 70, 229),
                        "pcf"        => System.Drawing.Color.FromArgb(217, 119, 6),
                        "nwcifc"     => System.Drawing.Color.FromArgb(2, 132, 199),
                        "ifcplan"    => System.Drawing.Color.FromArgb(13, 148, 136),
                        "stress"     => System.Drawing.Color.FromArgb(147, 51, 234),
                        "pickflange" => System.Drawing.Color.FromArgb(220, 38, 38),
                        "flange"     => System.Drawing.Color.FromArgb(5, 150, 105),
                        "donate"     => System.Drawing.Color.FromArgb(225, 29, 72),
                        "support_gen"  => System.Drawing.Color.FromArgb(215, 90, 35),
                        "support_edit" => System.Drawing.Color.FromArgb(25, 135, 84),
                        "support_atta" => System.Drawing.Color.FromArgb(13, 148, 136),
                        "support_rfa"  => System.Drawing.Color.FromArgb(115, 70, 175),
                        "hydraulics"   => System.Drawing.Color.FromArgb(3, 105, 161),
                        _              => System.Drawing.Color.FromArgb(37, 99, 235)
                    };
                    using (var br = new SolidBrush(bg))
                        g.FillEllipse(br, 1 * s, 1 * s, 30 * s, 30 * s);

                    using (var penW = new Pen(System.Drawing.Color.White, Math.Max(1.5f, 2.4f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    using (var penC = new Pen(System.Drawing.Color.FromArgb(165, 243, 252), Math.Max(1.2f, 2.0f * s)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    using (var brW = new SolidBrush(System.Drawing.Color.White))
                    using (var brR = new SolidBrush(System.Drawing.Color.FromArgb(248, 113, 113)))
                    {
                        if (kind == "manager")
                        {
                            // Isometric pipe routing icon with weld dots
                            g.DrawLines(penW, new[] { new PointF(7 * s, 21 * s), new PointF(16 * s, 16 * s), new PointF(16 * s, 8 * s), new PointF(25 * s, 13 * s) });
                            g.FillEllipse(brR, 14 * s, 14 * s, 4 * s, 4 * s);
                            g.FillEllipse(brR, 14 * s, 6 * s, 4 * s, 4 * s);
                        }
                        else if (kind == "params")
                        {
                            // Tag / Sliders icon
                            g.DrawLine(penW, 8 * s, 11 * s, 24 * s, 11 * s);
                            g.DrawLine(penW, 8 * s, 16 * s, 24 * s, 16 * s);
                            g.DrawLine(penW, 8 * s, 21 * s, 24 * s, 21 * s);
                            g.FillEllipse(brR, 11 * s, 8.5f * s, 5 * s, 5 * s);
                            g.FillEllipse(brR, 18 * s, 13.5f * s, 5 * s, 5 * s);
                            g.FillEllipse(brR, 13 * s, 18.5f * s, 5 * s, 5 * s);
                        }
                        else if (kind == "pcf")
                        {
                            // Document + export arrow
                            g.DrawRectangle(penW, 9 * s, 6 * s, 14 * s, 19 * s);
                            g.DrawLine(penC, 12 * s, 12 * s, 20 * s, 12 * s);
                            g.DrawLine(penC, 12 * s, 16 * s, 20 * s, 16 * s);
                            g.DrawLine(penW, 16 * s, 19 * s, 16 * s, 27 * s);
                        }
                        else if (kind == "nwcifc")
                        {
                            // 3D Isometric BIM cube icon
                            g.DrawPolygon(penW, new[] {
                                new PointF(16 * s, 6 * s),
                                new PointF(25 * s, 11 * s),
                                new PointF(25 * s, 21 * s),
                                new PointF(16 * s, 26 * s),
                                new PointF(7 * s, 21 * s),
                                new PointF(7 * s, 11 * s)
                            });
                            g.DrawLine(penC, 16 * s, 16 * s, 16 * s, 26 * s);
                            g.DrawLine(penC, 16 * s, 16 * s, 7 * s, 11 * s);
                            g.DrawLine(penC, 16 * s, 16 * s, 25 * s, 11 * s);
                        }
                        else if (kind == "ifcplan")
                        {
                            // Plan sheet + pipe rack lines + section cut arrow
                            g.DrawRectangle(penW, 6 * s, 7 * s, 20 * s, 18 * s);
                            g.DrawLine(penC, 9 * s, 12 * s, 23 * s, 12 * s);
                            g.DrawLine(penC, 9 * s, 16 * s, 23 * s, 16 * s);
                            g.DrawLine(penW, 16 * s, 8 * s, 16 * s, 24 * s);
                            g.FillEllipse(brR, 14 * s, 18.5f * s, 4 * s, 4 * s);
                        }
                        else if (kind == "stress")
                        {
                            // Expansion loop + spring / stress contour icon
                            g.DrawLines(penW, new[] {
                                new PointF(6 * s, 21 * s),
                                new PointF(11 * s, 21 * s),
                                new PointF(11 * s, 10 * s),
                                new PointF(21 * s, 10 * s),
                                new PointF(21 * s, 21 * s),
                                new PointF(26 * s, 21 * s)
                            });
                            g.FillEllipse(brR, 9 * s, 8 * s, 4.5f * s, 4.5f * s);
                            g.FillEllipse(brR, 19 * s, 8 * s, 4.5f * s, 4.5f * s);
                        }
                        else if (kind == "pickflange" || kind == "flange")
                        {
                            // Valve bowtie + companion flanges
                            g.DrawLine(penC, 7 * s, 9 * s, 7 * s, 23 * s);
                            g.DrawLine(penC, 25 * s, 9 * s, 25 * s, 23 * s);
                            g.DrawPolygon(penW, new[] { new PointF(10 * s, 10 * s), new PointF(10 * s, 22 * s), new PointF(22 * s, 10 * s), new PointF(22 * s, 22 * s) });
                            if (kind == "pickflange")
                                g.FillEllipse(brW, 14 * s, 14 * s, 4 * s, 4 * s);
                        }
                        else if (kind == "donate")
                        {
                            // Heart icon
                            g.FillEllipse(brW, 8 * s, 9 * s, 9 * s, 9 * s);
                            g.FillEllipse(brW, 15 * s, 9 * s, 9 * s, 9 * s);
                            g.FillPolygon(brW, new[] { new PointF(8.3f * s, 15 * s), new PointF(23.7f * s, 15 * s), new PointF(16 * s, 25 * s) });
                        }
                        else if (kind == "support_gen" || kind == "support_edit" || kind == "support_rfa")
                        {
                            // Pipe cross-section resting on steel T-shoe pedestal
                            g.DrawEllipse(penW, 10 * s, 6.5f * s, 12 * s, 12 * s);
                            g.DrawLine(penW, 16 * s, 18.5f * s, 16 * s, 25 * s);
                            g.DrawLine(penC, 8 * s, 25 * s, 24 * s, 25 * s);
                        }
                        else if (kind == "hydraulics")
                        {
                            // CFD Wave streamlines
                            g.DrawBezier(penW, new PointF(6 * s, 12 * s), new PointF(12 * s, 7 * s), new PointF(20 * s, 17 * s), new PointF(26 * s, 12 * s));
                            g.DrawBezier(penC, new PointF(6 * s, 19 * s), new PointF(12 * s, 14 * s), new PointF(20 * s, 24 * s), new PointF(26 * s, 19 * s));
                        }
                        else
                        {
                            // Lightning / Auto toggle
                            g.FillPolygon(brW, new[] { new PointF(18 * s, 6 * s), new PointF(9 * s, 17 * s), new PointF(15 * s, 17 * s), new PointF(13 * s, 26 * s), new PointF(23 * s, 14 * s), new PointF(17 * s, 14 * s) });
                        }
                    }

                    using (var ms = new MemoryStream())
                    {
                        bmp.Save(ms, ImageFormat.Png);
                        ms.Position = 0;
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.StreamSource = ms;
                        bi.EndInit();
                        bi.Freeze();
                        return bi;
                    }
                }
            }
            catch { return null; }
        }

        public Result OnShutdown(UIControlledApplication app)
        {
            try { VfrPipeSupport.Revit.RevitSupportQuickBarController.Shutdown(app); } catch { }
            try { VfrPipeSupport.Revit.RevitFamilyEngine.UnregisterLiveParameterSync(app); } catch { }
            return Result.Succeeded;
        }
    }

    public class ValveSelectionFilter : Autodesk.Revit.UI.Selection.ISelectionFilter
    {
        public bool AllowElement(Element elem) =>
            elem is FamilyInstance fi &&
            fi.Category != null &&
            fi.Category.BuiltInCategory == BuiltInCategory.OST_PipeAccessory &&
            AutoFlangeEngine.GetPipingConnectors(fi).Count == 2;

        public bool AllowReference(Reference reference, XYZ position) => false;
    }

    [Transaction(TransactionMode.Manual)]
    public class DonateCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            try
            {
                using (var f = new ManagerForm(new RevitBridge(data.Application.ActiveUIDocument)))
                {
                    f.SelectDonateTab();
                    f.ShowDialog();
                }
                return Result.Succeeded;
            }
            catch (Exception ex) { message = ex.ToString(); return Result.Failed; }
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class PickValveFlangeCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument uidoc = data.Application.ActiveUIDocument;
            if (uidoc == null) return Result.Cancelled;
            Document doc = uidoc.Document;

            var st = SettingsStore.Load(doc);
            var flangeSymbol = AutoFlangeEngine.FindBestFlangeSymbol(doc, st.FlangeFamilyKey);
            if (flangeSymbol == null)
            {
                TaskDialog.Show("Flange 1 Valve", "No 2-connector flange family (Pipe Fitting -> Flange) is loaded in this project.");
                return Result.Cancelled;
            }

            FamilyInstance targetValve = null;
            var selIds = uidoc.Selection.GetElementIds();
            if (selIds.Count == 1)
            {
                if (doc.GetElement(selIds.First()) is FamilyInstance fi && AutoFlangeEngine.IsValveNeedsFlange(fi))
                    targetValve = fi;
            }

            if (targetValve == null)
            {
                try
                {
                    var pickedRef = uidoc.Selection.PickObject(
                        Autodesk.Revit.UI.Selection.ObjectType.Element,
                        new ValveSelectionFilter(),
                        "Select a valve to place 3D companion flanges on (Press ESC to cancel)");
                    if (pickedRef != null)
                        targetValve = doc.GetElement(pickedRef.ElementId) as FamilyInstance;
                }
                catch (Autodesk.Revit.Exceptions.OperationCanceledException)
                {
                    return Result.Cancelled;
                }
            }

            if (targetValve == null) return Result.Cancelled;

            var r = AutoFlangeEngine.PlaceOne(doc, targetValve, flangeSymbol, st.FlangeRating, st.FlangeSwapEnds);
            AutoFlangeEngine.Log($"Single valve run: valve={targetValve.Id.Value}, placed={r.placed}, status={r.status}, family={AutoFlangeEngine.SymbolKey(flangeSymbol)}");

            if (r.placed > 0)
            {
                if (AutoFlangeEngine.LastPlacedFlangeIds.Count > 0)
                {
                    try { uidoc.Selection.SetElementIds(AutoFlangeEngine.LastPlacedFlangeIds); } catch { }
                }
                TaskDialog.Show("Flange 1 Valve", $"Placed {r.placed} 3D companion flange(s) on valve ({targetValve.Id.Value}).");
            }
            else if (AutoFlangeEngine.LastAllFlanged)
                TaskDialog.Show("Flange 1 Valve", $"Valve ({targetValve.Id.Value}) already has flanges on both ends.");
            else
                TaskDialog.Show("Flange 1 Valve", $"Could not place flanges on valve ({targetValve.Id.Value}).\nCheck log file:\n%AppData%\\PipingIso\\autoflange-log.txt");

            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class PlaceFlangesCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument uidoc = data.Application.ActiveUIDocument;
            if (uidoc == null) return Result.Cancelled;
            Document doc = uidoc.Document;

            var st = SettingsStore.Load(doc);
            var flangeSymbol = AutoFlangeEngine.FindBestFlangeSymbol(doc, st.FlangeFamilyKey);
            if (flangeSymbol == null)
            {
                TaskDialog.Show("Auto Flange 3D", "No 2-connector flange family (Pipe Fitting -> Flange) is loaded in this project.");
                return Result.Cancelled;
            }

            var selIds = uidoc.Selection.GetElementIds();
            List<FamilyInstance> valves = selIds.Count > 0
                ? selIds.Select(id => doc.GetElement(id) as FamilyInstance).Where(fi => fi != null && AutoFlangeEngine.IsValveNeedsFlange(fi)).ToList()
                : new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_PipeAccessory).WhereElementIsNotElementType().OfType<FamilyInstance>().Where(AutoFlangeEngine.IsValveNeedsFlange).ToList();

            if (valves.Count == 0)
            {
                TaskDialog.Show("Auto Flange 3D", "No valves requiring companion flanges were found.");
                return Result.Succeeded;
            }

            int placedCount = 0;
            var allPlacedIds = new List<ElementId>();
            var failed = new List<string>();
            foreach (var v in valves)
            {
                var r = AutoFlangeEngine.PlaceOne(doc, v, flangeSymbol, st.FlangeRating, st.FlangeSwapEnds);
                placedCount += r.placed;
                allPlacedIds.AddRange(AutoFlangeEngine.LastPlacedFlangeIds);
                if (r.status != TransactionStatus.Committed) failed.Add(v.Id.Value + " (" + r.status + ")");
            }
            if (allPlacedIds.Count > 0)
            {
                try { uidoc.Selection.SetElementIds(allPlacedIds); } catch { }
            }
            AutoFlangeEngine.Log($"Manual run: valves={valves.Count}, placed={placedCount}, failed={failed.Count}, family={AutoFlangeEngine.SymbolKey(flangeSymbol)}");

            if (failed.Count > 0)
                TaskDialog.Show("Auto Flange 3D", "Flanges were not kept for valve(s): " + string.Join(", ", failed) + "\nDetails: %AppData%\\PipingIso\\autoflange-log.txt");
            else
                TaskDialog.Show("Auto Flange 3D", $"Valves processed: {valves.Count}\n3D companion flanges placed: {placedCount}");

            return Result.Succeeded;
        }
    }

    [Transaction(TransactionMode.Manual)]
    public class ToggleAutoFlangeCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            AutoFlangeUpdater.IsEnabled = !AutoFlangeUpdater.IsEnabled;
            TaskDialog.Show("Auto-Flange", AutoFlangeUpdater.IsEnabled ? "Automatic 3D Flange Placement: ON" : "Automatic 3D Flange Placement: OFF");
            return Result.Succeeded;
        }
    }

    public class AutoFlangeUpdater : IUpdater
    {
        public static bool IsEnabled { get; set; } = false;
        public static readonly HashSet<long> Pending = new HashSet<long>();
        public static bool HasPending { get { lock (Pending) return Pending.Count > 0; } }
        static readonly Guid UpdaterGuid = new Guid("9a8b7c6d-5e4f-4a3b-8c2d-1e0f9a8b7c6d");
        readonly UpdaterId _id;

        public AutoFlangeUpdater(AddInId addinId) => _id = new UpdaterId(addinId, UpdaterGuid);

        public static void Register(UIControlledApplication app)
        {
            try
            {
                var updater = new AutoFlangeUpdater(app.ActiveAddInId);
                if (!UpdaterRegistry.IsUpdaterRegistered(updater.GetUpdaterId()))
                {
                    UpdaterRegistry.RegisterUpdater(updater, true);
                    UpdaterRegistry.AddTrigger(updater.GetUpdaterId(), new ElementCategoryFilter(BuiltInCategory.OST_PipeAccessory), Element.GetChangeTypeElementAddition());
                }
                Registered = true;
            }
            catch (Exception ex) { AutoFlangeEngine.Log("Updater registration FAILED: " + ex.Message); }
        }

        public static bool Registered { get; private set; }

        public void Execute(UpdaterData data)
        {
            try
            {
                if (!IsEnabled) return;
                Document doc = data.GetDocument();
                foreach (ElementId id in data.GetAddedElementIds())
                {
                    var fi = doc.GetElement(id) as FamilyInstance;
                    if (fi == null) continue;
                    if (AutoFlangeEngine.IsValveNeedsFlange(fi))
                    {
                        lock (Pending) Pending.Add(id.Value);
                        AutoFlangeEngine.Log($"queued valve {id.Value} ({fi.Symbol?.Family?.Name} : {fi.Symbol?.Name})");
                    }
                }
            }
            catch (Exception ex) { AutoFlangeEngine.Log("Updater Execute failed: " + ex); }
        }

        public UpdaterId GetUpdaterId() => _id;
        public ChangePriority GetChangePriority() => ChangePriority.MEPAccessoriesFittingsSegmentsWires;
        public string GetUpdaterName() => "PipingIso Auto-Flange Updater";
        public string GetAdditionalInformation() => "Auto flange placement.";
    }

    public class FlangeFailureLogger : IFailuresPreprocessor
    {
        public FailureProcessingResult PreprocessFailures(FailuresAccessor fa)
        {
            IList<FailureMessageAccessor> msgs = fa.GetFailureMessages();
            if (msgs == null || msgs.Count == 0) return FailureProcessingResult.Continue;

            bool resolvedAnyError = false;
            bool unresolvableError = false;

            foreach (FailureMessageAccessor m in msgs)
            {
                FailureSeverity sev = m.GetSeverity();
                AutoFlangeEngine.Log($"Revit {sev}: {m.GetDescriptionText()}");

                if (sev == FailureSeverity.Warning)
                {
                    fa.DeleteWarning(m);
                }
                else if (sev == FailureSeverity.Error)
                {
                    if (m.HasResolutions())
                    {
                        if (m.HasResolutionOfType(FailureResolutionType.DetachElements))
                        {
                            m.SetCurrentResolutionType(FailureResolutionType.DetachElements);
                            fa.ResolveFailure(m);
                            resolvedAnyError = true;
                        }
                        else if (!m.HasResolutionOfType(FailureResolutionType.DeleteElements))
                        {
                            fa.ResolveFailure(m);
                            resolvedAnyError = true;
                        }
                        else unresolvableError = true;
                    }
                    else unresolvableError = true;
                }
            }

            if (unresolvableError) return FailureProcessingResult.ProceedWithRollBack;
            if (resolvedAnyError) return FailureProcessingResult.ProceedWithCommit;
            return FailureProcessingResult.Continue;
        }

        public static void Attach(Transaction t)
        {
            FailureHandlingOptions o = t.GetFailureHandlingOptions();
            o.SetFailuresPreprocessor(new FlangeFailureLogger());
            o.SetForcedModalHandling(false);
            o.SetClearAfterRollback(true);
            t.SetFailureHandlingOptions(o);
        }
    }

    public class PendingFlangeHandler : IExternalEventHandler
    {
        public void Execute(UIApplication app)
        {
            try { Run(app); }
            catch (Exception ex) { AutoFlangeEngine.Log("Handler crashed: " + ex); }
        }

        void Run(UIApplication app)
        {
            List<long> ids;
            lock (AutoFlangeUpdater.Pending) { ids = AutoFlangeUpdater.Pending.ToList(); AutoFlangeUpdater.Pending.Clear(); }
            if (ids.Count == 0) return;
            Document doc = app.ActiveUIDocument?.Document;
            if (doc == null) return;

            var st = SettingsStore.Load(doc);
            var symbol = AutoFlangeEngine.FindBestFlangeSymbol(doc, st.FlangeFamilyKey);
            if (symbol == null)
            {
                AutoFlangeEngine.Log("No flange FamilySymbol found in project. Load a WN/SO flange family first, then set it in ISO Manager → Flange family.");
                TaskDialog.Show("Auto-Flange",
                    "No flange family found in this project.\n\n" +
                    "1. Load a weld-neck or slip-on flange family (Pipe Fitting).\n" +
                    "2. Open ISO Manager → choose it under Flange family.\n" +
                    "3. Place the valve again, or use Place 3D Flanges.");
                return;
            }

            int placedTotal = 0;
            var failed = new List<string>();
            foreach (long id in ids)
            {
                var fi = doc.GetElement(new ElementId(id)) as FamilyInstance;
                if (fi == null || !AutoFlangeEngine.IsValveNeedsFlange(fi)) continue;
                var r = AutoFlangeEngine.PlaceOne(doc, fi, symbol, st.FlangeRating, st.FlangeSwapEnds);
                placedTotal += r.placed;
                if (r.status != TransactionStatus.Committed) failed.Add(id + " (" + r.status + ")");
                else AutoFlangeEngine.Log($"valve {id}: placed {r.placed} flange(s)");
            }
            if (failed.Count > 0)
                TaskDialog.Show("Auto-Flange", "Flanges were not kept for valve(s): " + string.Join(", ", failed) + "\nDetails: %AppData%\\PipingIso\\autoflange-log.txt");
        }

        public string GetName() => "PipingIso Auto-Flange";
    }

    public static class AutoFlangeEngine
    {
        public static readonly List<ElementId> LastPlacedFlangeIds = new List<ElementId>();

        public static void Log(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PipingIso");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "autoflange-log.txt"), DateTime.Now.ToString("s") + "  " + message + "\n");
            }
            catch { }
        }

        static readonly string[] ThicknessNames = { "Flange Thickness", "Thickness", "Length", "Flange Length" };
        static double FlangeThicknessFt(FamilySymbol sym, double nbMm, string rating)
        {
            foreach (string n in ThicknessNames)
            {
                Parameter p = sym.LookupParameter(n);
                if (p != null && p.HasValue && p.StorageType == StorageType.Double && p.AsDouble() > 0.0) return p.AsDouble();
            }
            return PipingIso.Core.FlangeTool.Thickness(nbMm, rating) / 304.8;
        }

        public static bool IsValveNeedsFlange(FamilyInstance fi)
        {
            if (fi?.Category == null || fi.Category.BuiltInCategory != BuiltInCategory.OST_PipeAccessory) return false;
            string name = ((fi.Symbol?.Family?.Name ?? "") + " " + (fi.Symbol?.Name ?? "")).ToLowerInvariant();
            string[] supWords = { "hanger", "support", "clevis", "shoe", "saddle", "anchor", "guide", "bracket", "spring" };
            if (supWords.Any(w => name.Contains(w))) return false;
            if (name.Contains("thread") || name.Contains("screw") || name.Contains("socket") || name.Contains("npt")) return false;
            return GetPipingConnectors(fi).Count == 2;
        }

        public static List<Connector> GetPipingConnectors(Element e)
        {
            ConnectorManager cm = null;
            if (e is MEPCurve mc) cm = mc.ConnectorManager;
            else if (e is FamilyInstance fi) cm = fi.MEPModel?.ConnectorManager;
            var list = new List<Connector>();
            if (cm == null) return list;
            foreach (Connector c in cm.Connectors)
                if (c.Domain == Domain.DomainPiping && c.ConnectorType == ConnectorType.End) list.Add(c);
            return list;
        }

        public static (int placed, TransactionStatus status) PlaceOne(Document doc, FamilyInstance fi, FamilySymbol symbol, string rating, bool swapEnds = false)
        {
            int placed = 0;
            LastPlacedFlangeIds.Clear();
            TransactionStatus status = TransactionStatus.Uninitialized;
            long vid = fi.Id.Value;

            // Ensure the flange family has a parameter linked to its connectors if its default connector radius is tiny (e.g. 5 mm)
            symbol = EnsureResizableFlangeFamily(doc, symbol, fi);

            try
            {
                using (var t = new Transaction(doc, "PipingIso: flanges for valve " + vid))
                {
                    FlangeFailureLogger.Attach(t);
                    t.Start();
                    try
                    {
                        if (!symbol.IsActive) { symbol.Activate(); doc.Regenerate(); }
                        placed = InsertFlangesAroundValve(doc, fi, symbol, rating, swapEnds);
                        if (placed > 0) status = t.Commit();
                        else
                        {
                            t.RollBack();
                            if (LastAllFlanged) { Log($"valve {vid}: already flanged on both sides - nothing to do"); status = TransactionStatus.Committed; }
                            else { Log($"valve {vid}: no flange inserted"); status = TransactionStatus.RolledBack; }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"valve {vid}: exception: {ex}");
                        if (t.GetStatus() == TransactionStatus.Started) t.RollBack();
                        status = t.GetStatus();
                    }
                }
            }
            catch (Exception ex) { Log($"valve {vid}: transaction setup failed: {ex.Message}"); }
            if (status != TransactionStatus.Committed) { placed = 0; LastPlacedFlangeIds.Clear(); }
            return (placed, status);
        }

        class SilentFamilyLoadOptions : IFamilyLoadOptions
        {
            public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
            {
                overwriteParameterValues = true;
                return true;
            }
            public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
            {
                source = FamilySource.Family;
                overwriteParameterValues = true;
                return true;
            }
        }

        static readonly HashSet<long> _patchedFamilies = new HashSet<long>();

        /// In Revit content libraries, families like "Flange - Slip-on - Steel - PN 16" have their
        /// Connector Radius / Nominal Diameter associated with a FamilyParameter that uses a lookup table
        /// formula or is hidden as a non-editable Type parameter, locking the flange at 5mm radius (DN 10).
        /// Here we check if the family's connector is stuck at a small default size; if so, we open the
        /// FamilyDocument in memory, clear any locking formula on the connector-linked parameter, convert
        /// it to an Instance parameter, and reload the family so every placed flange resizes to the valve DN!
        static FamilySymbol EnsureResizableFlangeFamily(Document doc, FamilySymbol symbol, FamilyInstance valve)
        {
            if (symbol?.Family == null) return symbol;
            long famId = symbol.Family.Id.Value;
            if (_patchedFamilies.Contains(famId)) return symbol;

            try
            {
                if (!symbol.Family.IsEditable)
                {
                    Log($"Family '{symbol.Family.Name}' IsEditable=false");
                    _patchedFamilies.Add(famId);
                    return symbol;
                }

                Document famDoc = doc.EditFamily(symbol.Family);
                if (famDoc == null || !famDoc.IsFamilyDocument)
                {
                    Log($"Family '{symbol.Family.Name}' EditFamily returned null");
                    return symbol;
                }

                FamilyManager fm = famDoc.FamilyManager;
                var famParams = new List<string>();
                foreach (FamilyParameter fp in fm.Parameters)
                {
                    famParams.Add($"{fp.Definition?.Name}[inst={fp.IsInstance},ro={fp.IsReadOnly},formula={fp.Formula}]");
                }
                Log($"Family '{symbol.Family.Name}' parameters: {string.Join("; ", famParams)}");

                bool modified = false;
                using (var ft = new Transaction(famDoc, "Make Flange Size Instance-Editable"))
                {
                    ft.Start();

                    var targetParams = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        "Nominal Diameter", "Nominal Radius", "NominalDiameter", "NominalRadius",
                        "Pipe Diameter", "Pipe Radius", "Nominal Diameter 1", "Nominal Diameter 2",
                        "Nominal Radius 1", "Nominal Radius 2", "Size", "DN", "ND"
                    };

                    // First inspect ConnectorElements inside the family document to see which family parameter drives their Radius
                    foreach (ConnectorElement ce in new FilteredElementCollector(famDoc).OfClass(typeof(ConnectorElement)))
                    {
                        if (ce.Domain != Domain.DomainPiping) continue;
                        foreach (Parameter cp in ce.Parameters)
                        {
                            if (cp?.Definition == null) continue;
                            FamilyParameter assoc = fm.GetAssociatedFamilyParameter(cp);
                            if (assoc != null && assoc.Definition != null)
                            {
                                Log($"Family '{symbol.Family.Name}' connector param '{cp.Definition.Name}' -> '{assoc.Definition.Name}' (inst={assoc.IsInstance}, formula={assoc.Formula})");
                                targetParams.Add(assoc.Definition.Name);
                            }
                        }
                    }

                    // Clear formulas on target parameters first, then make them Instance parameters
                    foreach (FamilyParameter fp in fm.Parameters)
                    {
                        string n = (fp.Definition?.Name ?? "").Trim();
                        if (!targetParams.Contains(n)) continue;

                        if (!string.IsNullOrEmpty(fp.Formula))
                        {
                            try
                            {
                                fm.SetFormula(fp, null);
                                modified = true;
                                Log($"Family '{symbol.Family.Name}': cleared formula on '{n}'");
                            }
                            catch (Exception ex)
                            {
                                Log($"Family '{symbol.Family.Name}': SetFormula(null) on '{n}' failed: {ex.Message}");
                            }
                        }

                        if (!fp.IsInstance)
                        {
                            try
                            {
                                fm.MakeInstance(fp);
                                modified = true;
                                Log($"Family '{symbol.Family.Name}': converted '{n}' to Instance parameter");
                            }
                            catch (Exception ex)
                            {
                                Log($"Family '{symbol.Family.Name}': MakeInstance('{n}') failed: {ex.Message}");
                            }
                        }
                    }

                    // Also if Flange Outside Diameter / Flange Diameter / Thickness are driven by size_lookup on Nominal Diameter,
                    // keeping their formulas intact means changing Nominal Diameter automatically updates the entire 3D flange!
                    if (modified) ft.Commit();
                    else ft.RollBack();
                }

                _patchedFamilies.Add(famId);

                if (modified)
                {
                    Family reloaded = famDoc.LoadFamily(doc, new SilentFamilyLoadOptions());
                    famDoc.Close(false);
                    if (reloaded != null)
                    {
                        Log($"Family '{reloaded.Name}' reloaded into project successfully.");
                        var firstId = reloaded.GetFamilySymbolIds().FirstOrDefault();
                        if (firstId != null && doc.GetElement(firstId) is FamilySymbol newSym)
                            return newSym;
                    }
                }
                else
                {
                    famDoc.Close(false);
                }
            }
            catch (Exception ex)
            {
                Log($"EnsureResizableFlangeFamily exception: {ex}");
            }
            return symbol;
        }

        public static string SymbolKey(FamilySymbol s) => (s.Family?.Name ?? "") + " : " + s.Name;

        public static List<FamilySymbol> FlangeSymbols(Document doc)
        {
            return new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_PipeFitting)
                .WhereElementIsElementType().OfType<FamilySymbol>()
                .Where(s =>
                {
                    string n = SymbolKey(s).ToLowerInvariant();
                    // accept names that look like a companion flange (EN/FA keywords)
                    bool looksFlange = PipingIso.Core.TextMatch.Has(n, @"\bflange\b")
                                    || n.Contains("فلنج")
                                    || PipingIso.Core.TextMatch.Has(n, @"\b(wn|weld\s*neck|slip[\s-]?on|sorf|so\b|sw\s*flange)\b");
                    if (!looksFlange) return false;
                    return !PipingIso.Core.TextMatch.Has(n, @"\b(blind|tee|cross|elbow|bend|reducer|union|valve|olet|cap|wye|adapter|coupling|saddle|orifice)\b");
                })
                .OrderBy(s =>
                {
                    // prefer WN then SO
                    string n = SymbolKey(s).ToLowerInvariant();
                    if (n.Contains("weld neck") || n.Contains("wn")) return 0;
                    if (n.Contains("slip") || n.Contains("so")) return 1;
                    return 2;
                })
                .ThenBy(SymbolKey).ToList();
        }

        public static FamilySymbol FindBestFlangeSymbol(Document doc, string preferredKey = null)
        {
            var list = FlangeSymbols(doc);
            if (!string.IsNullOrWhiteSpace(preferredKey))
            {
                var hit = list.FirstOrDefault(s => SymbolKey(s) == preferredKey
                    || SymbolKey(s).Equals(preferredKey, StringComparison.OrdinalIgnoreCase)
                    || (s.Family?.Name ?? "").Equals(preferredKey, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit;
            }
            return list.FirstOrDefault();
        }

        static bool IsFlangeInstance(FamilyInstance fi)
        {
            if (fi == null) return false;
            string n = ((fi.Symbol?.Family?.Name ?? "") + " " + (fi.Symbol?.Name ?? "")).ToLowerInvariant();
            if (n.Contains("valve") || n.Contains("شیر")) return false;
            return n.Contains("flange") || n.Contains("فلنج")
                || PipingIso.Core.TextMatch.Has(n, @"\b(wn|slip[\s-]?on|sorf)\b");
        }

        public static int InsertFlangesAroundValve(Document doc, FamilyInstance valve, FamilySymbol flangeSymbol, string rating = "ASME150", bool swapEnds = false)
        {
            var vCons = GetPipingConnectors(valve);
            LastAllFlanged = false;
            int skippedFlanged = 0;
            if (vCons.Count != 2) { AutoFlangeEngine.Log($"valve {valve.Id.Value}: {vCons.Count} piping connector(s), need 2 - skipped"); return 0; }
            int placed = 0;
            ElementId levelId = valve.LevelId;

            foreach (Connector vc in vCons)
            {
                Pipe connectedPipe = null;
                Connector pipeCon = null;
                bool alreadyHasFlange = false;

                foreach (Connector r in vc.AllRefs)
                {
                    if (r.ConnectorType != ConnectorType.End || r.Owner.Id == valve.Id) continue;
                    if (r.Owner is FamilyInstance fiAdj)
                    {
                        // only skip if a real flange is already there (not another valve/fitting)
                        if (IsFlangeInstance(fiAdj)) { alreadyHasFlange = true; break; }
                        continue;
                    }
                    if (r.Owner is Pipe p) { connectedPipe = p; pipeCon = r; }
                }
                if (!alreadyHasFlange) alreadyHasFlange = HasFlangeNear(doc, vc.Origin);   // geometric check: a flange whose face sits on the valve connector, even when Revit shows it unconnected
                if (alreadyHasFlange) { skippedFlanged++; AutoFlangeEngine.Log($"valve {valve.Id.Value}: a flange already sits on one side - skipped"); continue; }

                if (connectedPipe == null)
                {
                    foreach (Pipe p in new FilteredElementCollector(doc).OfClass(typeof(Pipe)))
                    {
                        foreach (var pc in GetPipingConnectors(p))
                        {
                            if (pc.Origin.DistanceTo(vc.Origin) < 0.15) { connectedPipe = p; pipeCon = pc; break; }
                        }
                        if (connectedPipe != null) break;
                    }
                }
                if (connectedPipe == null || pipeCon == null) { AutoFlangeEngine.Log($"valve {valve.Id.Value}: no pipe found at connector - skipped"); continue; }

                if (!(connectedPipe.Location is LocationCurve lc) || !(lc.Curve is Line pipeLine)) { AutoFlangeEngine.Log($"valve {valve.Id.Value}: pipe {connectedPipe.Id.Value} is not a straight line - skipped"); continue; }
                XYZ p0 = pipeLine.GetEndPoint(0);
                XYZ p1 = pipeLine.GetEndPoint(1);
                bool isStart = p0.DistanceTo(vc.Origin) < p1.DistanceTo(vc.Origin);
                XYZ valvePt = vc.Origin;
                XYZ farPt = isStart ? p1 : p0;

                double totalDist = valvePt.DistanceTo(farPt);
                double flangeThickness = FlangeThicknessFt(flangeSymbol, vc.Radius * 2.0 * 304.8, rating);
                if (totalDist <= flangeThickness + 0.1) { AutoFlangeEngine.Log($"valve {valve.Id.Value}: pipe length {totalDist * 304.8:0} mm is shorter than the flange ({flangeThickness * 304.8:0} mm) - skipped"); continue; }

                if (vc.IsConnectedTo(pipeCon))
                {
                    try { vc.DisconnectFrom(pipeCon); } catch { }
                }

                Level lvl = doc.GetElement(levelId) as Level
                            ?? doc.GetElement(connectedPipe.ReferenceLevel?.Id ?? ElementId.InvalidElementId) as Level;

                FamilyInstance flange = lvl != null
                    ? doc.Create.NewFamilyInstance(valvePt, flangeSymbol, lvl, Autodesk.Revit.DB.Structure.StructuralType.NonStructural)
                    : doc.Create.NewFamilyInstance(valvePt, flangeSymbol, Autodesk.Revit.DB.Structure.StructuralType.NonStructural);

                doc.Regenerate();
                SetFlangeSize(flange, vc.Radius, connectedPipe);
                doc.Regenerate();

                var fCons = GetPipingConnectors(flange);
                if (fCons.Count != 2) { AutoFlangeEngine.Log($"valve {valve.Id.Value}: flange family has {fCons.Count} piping connector(s), need 2 - removed"); doc.Delete(flange.Id); continue; }

                bool sizeMatched = EnsureFlangeSize(doc, flange, vc.Radius, valve.Id.Value, connectedPipe);
                if (!sizeMatched)
                {
                    double got = GetPipingConnectors(flange).Select(c => c.Radius).DefaultIfEmpty(0).Max() * 304.8;
                    Log($"valve {valve.Id.Value}: flange '{SymbolKey(flange.Symbol)}' connector radius is {got.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} mm (valve is {(vc.Radius * 304.8).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)} mm); proceeding with placement and connection.");
                }

                var ordered = GetPipingConnectors(flange).OrderBy(c => c.Id).ToList();
                int faceId = (swapEnds ? ordered[1] : ordered[0]).Id;
                AlignFlangeToValveConnector(doc, flange, ordered[swapEnds ? 1 : 0], vc);
                doc.Regenerate();

                fCons = GetPipingConnectors(flange);
                Connector fcToValve = fCons.First(c => c.Id == faceId);
                Connector fcToPipe = fCons.First(c => c.Id != faceId);

                double flangeLen = fcToValve.Origin.DistanceTo(fcToPipe.Origin);
                if (flangeLen < 1.0 / 304.8)
                    flangeLen = FlangeThicknessFt(flange.Symbol, vc.Radius * 2.0 * 304.8, rating);

                if (totalDist <= flangeLen + 0.1)
                {
                    AutoFlangeEngine.Log($"valve {valve.Id.Value}: pipe shorter than flange face-to-face - removed");
                    doc.Delete(flange.Id);
                    try { vc.ConnectTo(pipeCon); } catch { }
                    continue;
                }

                XYZ moveVec = vc.Origin - fcToValve.Origin;
                if (moveVec.GetLength() > 1e-6)
                {
                    ElementTransformUtils.MoveElement(doc, flange.Id, moveVec);
                    doc.Regenerate();
                }

                fCons = GetPipingConnectors(flange);
                fcToValve = fCons.First(c => c.Id == faceId);
                fcToPipe = fCons.First(c => c.Id != faceId);

                double actualSpan = fcToValve.Origin.DistanceTo(fcToPipe.Origin);
                XYZ pipeDir = (farPt - valvePt).Normalize();
                XYZ newPipeStart = actualSpan >= 1.0 / 304.8 ? fcToPipe.Origin : (valvePt + pipeDir * flangeLen);
                lc.Curve = isStart ? Line.CreateBound(newPipeStart, farPt) : Line.CreateBound(farPt, newPipeStart);
                doc.Regenerate();

                try { fcToValve.Radius = vc.Radius; } catch { }
                try { fcToPipe.Radius = vc.Radius; } catch { }

                try { fcToValve.ConnectTo(vc); } catch (Exception ex) { Log($"valve {valve.Id.Value}: flange could not connect to the valve ({ex.Message}); flange radius {fcToValve.Radius * 304.8:0.0} vs valve {vc.Radius * 304.8:0.0} mm"); }
                try
                {
                    var updatedPipeCon = GetPipingConnectors(connectedPipe).OrderBy(c => c.Origin.DistanceTo(fcToPipe.Origin)).FirstOrDefault();
                    if (updatedPipeCon != null)
                    {
                        try { fcToPipe.Radius = updatedPipeCon.Radius; } catch { }
                        fcToPipe.ConnectTo(updatedPipeCon);
                    }
                }
                catch (Exception ex) { Log($"valve {valve.Id.Value}: flange could not connect to the pipe ({ex.Message})"); }

                doc.Regenerate();
                SetFlangeSize(flange, vc.Radius, connectedPipe);
                doc.Regenerate();

                try
                {
                    double nl = (lc.Curve as Line)?.Length ?? 0;
                    Log($"valve {valve.Id.Value}: flange {flange.Id.Value} placed at ({fcToValve.Origin.X * 304.8:0},{fcToValve.Origin.Y * 304.8:0},{fcToValve.Origin.Z * 304.8:0}) mm; valve-face connected={fcToValve.IsConnected}, pipe-face connected={fcToPipe.IsConnected}, flange length {flangeLen * 304.8:0} mm, flange radius {fcToValve.Radius * 304.8:0.0} / valve radius {vc.Radius * 304.8:0.0} mm, pipe {connectedPipe.Id.Value} length now {nl * 304.8:0} mm");
                }
                catch { }

                LastPlacedFlangeIds.Add(flange.Id);
                placed++;
            }
            LastAllFlanged = placed == 0 && skippedFlanged == vCons.Count;
            return placed;
        }

        public static bool LastAllFlanged;

        static bool HasFlangeNear(Document doc, XYZ pt)
        {
            foreach (FamilyInstance f in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_PipeFitting).WhereElementIsNotElementType().OfType<FamilyInstance>())
            {
                if (!IsFlangeInstance(f)) continue;
                foreach (var c in GetPipingConnectors(f)) if (c.Origin.DistanceTo(pt) < 0.05) return true;
            }
            return false;
        }

        static bool SizeOk(FamilyInstance f, double radiusFt)
        {
            var cs = GetPipingConnectors(f);
            return cs.Count > 0 && cs.All(c => Math.Abs(c.Radius - radiusFt) <= 1.5 / 304.8);
        }

        static FamilySymbol FindFlangeFromPipeRouting(Document doc, Pipe pipe, double diaFt)
        {
            try
            {
                var rpm = pipe?.PipeType?.RoutingPreferenceManager;
                if (rpm == null) return null;
                foreach (RoutingPreferenceRuleGroupType grp in Enum.GetValues(typeof(RoutingPreferenceRuleGroupType)))
                {
                    if (grp.ToString().IndexOf("Flange", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int n = rpm.GetNumberOfRules(grp);
                    for (int i = 0; i < n; i++)
                    {
                        var rule = rpm.GetRule(grp, i);
                        if (rule == null || rule.MEPPartId == ElementId.InvalidElementId) continue;
                        if (doc.GetElement(rule.MEPPartId) is FamilySymbol fs) return fs;
                    }
                }
            }
            catch { }
            return null;
        }

        /// Makes the flange connectors match the valve connector across all Revit family conventions:
        /// 1) BuiltInParameter / named size parameters on instance + connector.Radius,
        /// 2) matching double parameters on instance,
        /// 3) matching FamilySymbol in the same family or duplicated/resized type,
        /// 4) Pipe Routing Preferences flange rule or any other loaded flange family that supports the DN.
        static bool EnsureFlangeSize(Document doc, FamilyInstance flange, double radiusFt, long valveId, Pipe connectedPipe = null)
        {
            ElementId origTypeId = flange.GetTypeId();

            if (SizeOk(flange, radiusFt)) return true;

            SetFlangeSize(flange, radiusFt, connectedPipe);
            doc.Regenerate();
            if (SizeOk(flange, radiusFt)) return true;

            // Step 2: Any writable instance double parameter matching current connector radius/diameter
            try
            {
                var cons = GetPipingConnectors(flange);
                if (cons.Count > 0)
                {
                    double curR = cons[0].Radius, curD = curR * 2.0;
                    foreach (Parameter p in flange.Parameters)
                    {
                        if (p.IsReadOnly || p.StorageType != StorageType.Double) continue;
                        double v = p.AsDouble();
                        try
                        {
                            if (Math.Abs(v - curR) < 1e-4) p.Set(radiusFt);
                            else if (Math.Abs(v - curD) < 1e-4) p.Set(radiusFt * 2.0);
                        }
                        catch { }
                    }
                    doc.Regenerate();
                    if (SizeOk(flange, radiusFt)) return true;
                }
            }
            catch (Exception ex) { Log($"valve {valveId}: flange resize by parameter failed: {ex.Message}"); }

            string nd = Math.Round(radiusFt * 2.0 * 304.8).ToString("0", System.Globalization.CultureInfo.InvariantCulture);

            // Step 3: Check existing types in the same family
            try
            {
                var fam = flange.Symbol?.Family;
                if (fam != null)
                {
                    foreach (ElementId sid in fam.GetFamilySymbolIds())
                    {
                        var s = doc.GetElement(sid) as FamilySymbol;
                        if (s == null) continue;
                        if (!System.Text.RegularExpressions.Regex.IsMatch(s.Name, @"(^|\D)" + nd + @"(\D|$)")) continue;
                        if (!s.IsActive) { s.Activate(); doc.Regenerate(); }
                        flange.ChangeTypeId(s.Id);
                        doc.Regenerate();
                        SetFlangeSize(flange, radiusFt, connectedPipe);
                        doc.Regenerate();
                        if (SizeOk(flange, radiusFt)) { Log($"valve {valveId}: flange type changed to '{s.Name}' (DN {nd})"); return true; }
                    }

                    // Step 3b: If the family uses Type Parameters for Nominal Diameter/Radius, create or reuse a DN-specific FamilySymbol
                    string targetTypeName = $"DN {nd}";
                    FamilySymbol dnSym = null;
                    bool createdDnSym = false;
                    foreach (ElementId sid in fam.GetFamilySymbolIds())
                    {
                        var s = doc.GetElement(sid) as FamilySymbol;
                        if (s != null && s.Name.Equals(targetTypeName, StringComparison.OrdinalIgnoreCase)) { dnSym = s; break; }
                    }
                    if (dnSym == null && flange.Symbol != null)
                    {
                        try { dnSym = flange.Symbol.Duplicate(targetTypeName) as FamilySymbol; createdDnSym = dnSym != null; } catch { }
                    }
                    if (dnSym != null)
                    {
                        if (!dnSym.IsActive) { dnSym.Activate(); doc.Regenerate(); }
                        SetElementSizeParameters(dnSym, radiusFt, connectedPipe);
                        flange.ChangeTypeId(dnSym.Id);
                        doc.Regenerate();
                        SetFlangeSize(flange, radiusFt, connectedPipe);
                        doc.Regenerate();
                        if (SizeOk(flange, radiusFt)) { Log($"valve {valveId}: resized via type '{dnSym.Name}'"); return true; }
                        try
                        {
                            flange.ChangeTypeId(origTypeId);
                            if (createdDnSym) doc.Delete(dnSym.Id);
                            doc.Regenerate();
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { Log($"valve {valveId}: flange type switch failed: {ex.Message}"); }

            // Step 4: Try Pipe Routing Preferences or other loaded flange families in the project,
            // ONLY keeping a switch if it genuinely resizes to match the valve; otherwise restore origTypeId!
            try
            {
                var candidates = new List<FamilySymbol>();
                var rpSym = FindFlangeFromPipeRouting(doc, connectedPipe, radiusFt * 2.0);
                if (rpSym != null) candidates.Add(rpSym);
                foreach (var fs in FlangeSymbols(doc))
                    if (!candidates.Any(x => x.Id == fs.Id)) candidates.Add(fs);

                foreach (var cand in candidates)
                {
                    if (cand.Id == origTypeId) continue;
                    if (!cand.IsActive) { cand.Activate(); doc.Regenerate(); }
                    try
                    {
                        flange.ChangeTypeId(cand.Id);
                        doc.Regenerate();
                        SetFlangeSize(flange, radiusFt, connectedPipe);
                        doc.Regenerate();
                        if (SizeOk(flange, radiusFt))
                        {
                            Log($"valve {valveId}: switched to compatible flange family '{SymbolKey(cand)}'");
                            return true;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            // Restore the user's chosen flange family so it is never left on a random wrong family
            try
            {
                if (flange.GetTypeId() != origTypeId)
                {
                    flange.ChangeTypeId(origTypeId);
                    doc.Regenerate();
                }
                SetFlangeSize(flange, radiusFt, connectedPipe);
                doc.Regenerate();
            }
            catch { }

            return SizeOk(flange, radiusFt);
        }

        static void SetElementSizeParameters(Element elem, double radiusFt, Pipe connectedPipe = null)
        {
            if (elem == null) return;
            double diaFt = radiusFt * 2.0;
            double nbMm = Math.Round(diaFt * 304.8);
            double odFt = diaFt;
            try
            {
                Parameter pOd = connectedPipe?.get_Parameter(BuiltInParameter.RBS_PIPE_OUTER_DIAMETER);
                if (pOd != null && pOd.HasValue && pOd.AsDouble() > diaFt) odFt = pOd.AsDouble();
            }
            catch { }

            BuiltInParameter[] diaBips =
            {
                BuiltInParameter.RBS_PIPE_DIAMETER_PARAM,
                BuiltInParameter.RBS_CONDUIT_DIAMETER_PARAM
            };
            foreach (var bip in diaBips)
            {
                try
                {
                    Parameter p = elem.get_Parameter(bip);
                    if (p != null && !p.IsReadOnly && p.StorageType == StorageType.Double) p.Set(diaFt);
                }
                catch { }
            }

            string[] radiusNames =
            {
                "Nominal Radius", "NominalRadius", "Radius", "Flange Radius", "Pipe Radius",
                "Nominal Radius 1", "Nominal Radius 2", "r", "R", "NR", "r1", "r2"
            };
            string[] diaNames =
            {
                "Nominal Diameter", "NominalDiameter", "Diameter", "Pipe Diameter",
                "Nominal Diameter 1", "Nominal Diameter 2", "Flange Diameter",
                "Size", "Nominal Size", "Pipe Size", "ND", "DN", "D", "d", "D1", "D2"
            };
            string[] odNames =
            {
                "Pipe Outer Diameter", "Outside Diameter", "Outer Diameter", "OD", "Pipe OD"
            };

            foreach (Parameter p in elem.Parameters)
            {
                if (p == null || p.IsReadOnly) continue;
                string pn = (p.Definition?.Name ?? "").Trim();
                if (string.IsNullOrEmpty(pn)) continue;

                if (p.StorageType == StorageType.Double)
                {
                    if (odNames.Any(n => pn.Equals(n, StringComparison.OrdinalIgnoreCase)))
                    {
                        try { p.Set(odFt); } catch { }
                    }
                    else if (radiusNames.Any(n => pn.Equals(n, StringComparison.OrdinalIgnoreCase)) ||
                        (pn.IndexOf("Radius", StringComparison.OrdinalIgnoreCase) >= 0 &&
                         pn.IndexOf("Bend", StringComparison.OrdinalIgnoreCase) < 0 &&
                         pn.IndexOf("Fillet", StringComparison.OrdinalIgnoreCase) < 0 &&
                         pn.IndexOf("Bolt", StringComparison.OrdinalIgnoreCase) < 0))
                    {
                        try { p.Set(radiusFt); } catch { }
                    }
                    else if (diaNames.Any(n => pn.Equals(n, StringComparison.OrdinalIgnoreCase)) ||
                             (pn.IndexOf("Nominal", StringComparison.OrdinalIgnoreCase) >= 0 && pn.IndexOf("Diameter", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        try { p.Set(diaFt); }
                        catch
                        {
                            try { p.SetValueString(nbMm.ToString("0", System.Globalization.CultureInfo.InvariantCulture)); } catch { }
                        }
                    }
                }
                else if (p.StorageType == StorageType.Integer)
                {
                    if (pn.Equals("DN", StringComparison.OrdinalIgnoreCase) || pn.Equals("ND", StringComparison.OrdinalIgnoreCase))
                    {
                        try { p.Set((int)nbMm); } catch { }
                    }
                }
            }
        }

        static void SetFlangeSize(FamilyInstance flange, double radiusFt, Pipe connectedPipe = null)
        {
            SetElementSizeParameters(flange, radiusFt, connectedPipe);

            foreach (var c in GetPipingConnectors(flange))
            {
                try { if (Math.Abs(c.Radius - radiusFt) > 1e-5) c.Radius = radiusFt; } catch { }
            }
        }

        static void AlignFlangeToValveConnector(Document doc, FamilyInstance flange, Connector fc, Connector vc)
        {
            XYZ targetDir = -vc.CoordinateSystem.BasisZ.Normalize();
            XYZ curDir = fc.CoordinateSystem.BasisZ.Normalize();

            double dot = Math.Max(-1.0, Math.Min(1.0, curDir.DotProduct(targetDir)));
            double angle = Math.Acos(dot);
            if (angle < 1e-4) return;

            XYZ rotAxis = curDir.CrossProduct(targetDir);
            if (rotAxis.GetLength() < 1e-4)
                rotAxis = Math.Abs(curDir.Z) < 0.9 ? curDir.CrossProduct(XYZ.BasisZ) : curDir.CrossProduct(XYZ.BasisX);

            ElementTransformUtils.RotateElement(doc, flange.Id, Line.CreateUnbound(fc.Origin, rotAxis.Normalize()), angle);
        }
    }
}