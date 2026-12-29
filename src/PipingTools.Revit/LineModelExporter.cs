using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Visual;
using Autodesk.Revit.UI;
using PipingIso.Core;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.UI;
using Button = System.Windows.Forms.Button;
using CheckBox = System.Windows.Forms.CheckBox;
using Color = System.Drawing.Color;
using ComboBox = System.Windows.Forms.ComboBox;
using Font = System.Drawing.Font;
using Form = System.Windows.Forms.Form;
using Label = System.Windows.Forms.Label;
using Panel = System.Windows.Forms.Panel;
using ProgressBar = System.Windows.Forms.ProgressBar;
using TextBox = System.Windows.Forms.TextBox;
using Point = System.Drawing.Point;
using Control = System.Windows.Forms.Control;
using View = Autodesk.Revit.DB.View;
using TaskDialog = Autodesk.Revit.UI.TaskDialog;
using Rectangle = System.Drawing.Rectangle;
using RectangleF = System.Drawing.RectangleF;
using PointF = System.Drawing.PointF;

namespace PipingIso.Revit
{
    public class LineExportItem
    {
        public string LineReference { get; set; }
        public string SystemName { get; set; }
        public string Service { get; set; }
        public string Spec { get; set; }
        public string LineClass { get; set; } = "UNCLASSIFIED";
        public int PipeCount { get; set; }
        public int FittingCount { get; set; }
        public int AccessoryCount { get; set; }
        public int TotalCount => ElementIds.Count;
        public double MinDiameterMm { get; set; }
        public double MaxDiameterMm { get; set; }
        public HashSet<ElementId> ElementIds { get; } = new HashSet<ElementId>();
        public HashSet<ElementId> InsulationIds { get; } = new HashSet<ElementId>();
        public HashSet<ElementId> SupportIds { get; } = new HashSet<ElementId>();
        public bool IsSelected { get; set; } = true;

        public string DiameterRangeText
        {
            get
            {
                if (MinDiameterMm <= 0 && MaxDiameterMm <= 0) return "-";
                if (Math.Abs(MinDiameterMm - MaxDiameterMm) < 0.5) return $"DN{Math.Round(MinDiameterMm)}";
                return $"DN{Math.Round(MinDiameterMm)} - DN{Math.Round(MaxDiameterMm)}";
            }
        }
    }

    public enum LineExportColorMode
    {
        ByLineClass = 0,
        ByPipingSystem = 1,
        None = 2
    }

    public class LineExportConfig
    {
        public bool ExportNwc { get; set; } = true;
        public bool ExportIfc { get; set; } = true;
        public bool ExportStep { get; set; } = true;
        public bool ExportDwg { get; set; } = true;
        public bool ExportSat { get; set; } = true;
        public bool ApplyPipingSystemMaterial { get; set; } = true;
        public LineExportColorMode ColorMode { get; set; } = LineExportColorMode.ByLineClass;
        public Dictionary<string, LineClassRgb> LineClassColors { get; set; } = new Dictionary<string, LineClassRgb>(StringComparer.OrdinalIgnoreCase);
        public bool CompileCombinedNwd { get; set; } = true;
        public bool PersistMaterialInModel { get; set; } = false;
        public string OutputFolder { get; set; }
        public IFCVersion IfcVersion { get; set; } = IFCVersion.IFC2x3;
        public bool IncludeInsulation { get; set; } = true;
        public bool IncludeSupports { get; set; } = true;
        public bool SeparateSubfolders { get; set; } = false;
        public bool UseSharedCoordinates { get; set; } = true;
    }

    public class LineExportResult
    {
        public int TotalLines { get; set; }
        public int SucceededLines { get; set; }
        public int TotalNwcFiles { get; set; }
        public int TotalIfcFiles { get; set; }
        public int TotalStepFiles { get; set; }
        public int TotalDwgFiles { get; set; }
        public int TotalSatFiles { get; set; }
        public string CompiledNwdPath { get; set; }
        public string AppearanceProfilerXmlPath { get; set; }
        public List<string> GeneratedFiles { get; } = new List<string>();
        public List<string> Warnings { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();
        public string OutputDirectory { get; set; }
    }

    public class PipingSystemMaterialInfo
    {
        public ElementId MaterialId { get; set; } = ElementId.InvalidElementId;
        public string MaterialName { get; set; } = "Piping System Material";
        public System.Drawing.Color SystemColor { get; set; } = System.Drawing.Color.FromArgb(70, 130, 180);
        public double Red => SystemColor.R / 255.0;
        public double Green => SystemColor.G / 255.0;
        public double Blue => SystemColor.B / 255.0;
        public double Transparency { get; set; } = 0.0;
    }

    public static class PipingSystemMaterialHelper
    {
        public static PipingSystemMaterialInfo ResolvePipingSystemMaterial(Document doc, LineExportItem line)
        {
            var info = new PipingSystemMaterialInfo();
            if (doc == null || line == null) return info;

            PipingSystemType sysType = null;
            Pipe samplePipe = null;

            foreach (var eid in line.ElementIds)
            {
                Element elem = doc.GetElement(eid);
                if (elem is Pipe p)
                {
                    samplePipe = p;
                    if (p.MEPSystem != null)
                    {
                        var typeId = p.MEPSystem.GetTypeId();
                        if (typeId != ElementId.InvalidElementId)
                            sysType = doc.GetElement(typeId) as PipingSystemType;
                    }
                    if (sysType == null)
                    {
                        var sysParam = p.get_Parameter(BuiltInParameter.RBS_PIPING_SYSTEM_TYPE_PARAM);
                        if (sysParam != null && sysParam.AsElementId() != ElementId.InvalidElementId)
                            sysType = doc.GetElement(sysParam.AsElementId()) as PipingSystemType;
                    }
                    if (sysType != null) break;
                }
            }

            if (sysType == null && !string.IsNullOrWhiteSpace(line.SystemName))
            {
                sysType = new FilteredElementCollector(doc)
                    .OfClass(typeof(PipingSystemType))
                    .Cast<PipingSystemType>()
                    .FirstOrDefault(st => string.Equals(st.Name, line.SystemName, StringComparison.OrdinalIgnoreCase));
            }

            if (sysType != null)
            {
                info.MaterialName = !string.IsNullOrWhiteSpace(sysType.Name) ? sysType.Name : "PipingSystem";

                ElementId matId = ElementId.InvalidElementId;
                try
                {
                    matId = sysType.MaterialId;
                }
                catch
                {
                    var pMat = sysType.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                    if (pMat != null) matId = pMat.AsElementId();
                }

                if (matId != null && matId != ElementId.InvalidElementId)
                {
                    if (doc.GetElement(matId) is Material mat)
                    {
                        info.MaterialId = matId;
                        if (!string.IsNullOrWhiteSpace(mat.Name)) info.MaterialName = mat.Name;
                        if (mat.Color != null && mat.Color.IsValid)
                        {
                            info.SystemColor = System.Drawing.Color.FromArgb(mat.Color.Red, mat.Color.Green, mat.Color.Blue);
                        }
                        info.Transparency = mat.Transparency / 100.0;
                        return info;
                    }
                }

                try
                {
                    if (sysType.LineColor != null && sysType.LineColor.IsValid)
                    {
                        info.SystemColor = System.Drawing.Color.FromArgb(sysType.LineColor.Red, sysType.LineColor.Green, sysType.LineColor.Blue);
                    }
                }
                catch { }
            }

            if (samplePipe != null)
            {
                var pMat = samplePipe.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                if (pMat != null && pMat.AsElementId() != ElementId.InvalidElementId)
                {
                    if (doc.GetElement(pMat.AsElementId()) is Material mat)
                    {
                        info.MaterialId = mat.Id;
                        if (!string.IsNullOrWhiteSpace(mat.Name)) info.MaterialName = mat.Name;
                        if (mat.Color != null && mat.Color.IsValid)
                        {
                            info.SystemColor = System.Drawing.Color.FromArgb(mat.Color.Red, mat.Color.Green, mat.Color.Blue);
                        }
                        return info;
                    }
                }
            }

            return info;
        }

        public static PipingSystemMaterialInfo ResolveLineClassMaterial(
            LineExportItem line,
            IDictionary<string, LineClassRgb> colorMap)
        {
            string cls = (line != null && !string.IsNullOrWhiteSpace(line.LineClass))
                ? line.LineClass.Trim().ToUpperInvariant()
                : "UNCLASSIFIED";
            LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, colorMap);

            return new PipingSystemMaterialInfo
            {
                MaterialId = ElementId.InvalidElementId,
                MaterialName = "LineClass_" + LineModelExporter.SanitizeFileName(cls),
                SystemColor = System.Drawing.Color.FromArgb(rgb.R, rgb.G, rgb.B),
                Transparency = 0.0
            };
        }

        public static ElementId EnsureMaterialExists(Document doc, PipingSystemMaterialInfo info, bool forceSyncColor = false)
        {
            if (info == null) return ElementId.InvalidElementId;
            if (!forceSyncColor && info.MaterialId != ElementId.InvalidElementId && doc.GetElement(info.MaterialId) is Material)
                return info.MaterialId;

            string targetName = info.MaterialName.StartsWith("LineClass_", StringComparison.OrdinalIgnoreCase)
                ? info.MaterialName
                : ("PipingSystem_" + LineModelExporter.SanitizeFileName(info.MaterialName));

            var existing = new FilteredElementCollector(doc)
                .OfClass(typeof(Material))
                .Cast<Material>()
                .FirstOrDefault(m => string.Equals(m.Name, targetName, StringComparison.OrdinalIgnoreCase) ||
                                     string.Equals(m.Name, info.MaterialName, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                if (forceSyncColor)
                {
                    SyncRevitMaterialShadingAndRenderColor(doc, existing, info.SystemColor, info.Transparency);
                }
                info.MaterialId = existing.Id;
                return existing.Id;
            }

            try
            {
                ElementId newId = Material.Create(doc, targetName);
                if (newId != ElementId.InvalidElementId && doc.GetElement(newId) is Material newMat)
                {
                    SyncRevitMaterialShadingAndRenderColor(doc, newMat, info.SystemColor, info.Transparency);
                    info.MaterialId = newId;
                    return newId;
                }
            }
            catch { }

            return ElementId.InvalidElementId;
        }

        /// <summary>
        /// Synchronizes BOTH Revit's Shading Color AND Autodesk Render Appearance Asset (generic_diffuse)
        /// so Navisworks NWC/NWD displays the exact Line Class RGB color in both Shaded and Realistic modes!
        /// </summary>
        private static void SyncRevitMaterialShadingAndRenderColor(
            Document doc,
            Material mat,
            System.Drawing.Color rgb,
            double transparency)
        {
            if (mat == null) return;
            try
            {
                mat.Color = new Autodesk.Revit.DB.Color(rgb.R, rgb.G, rgb.B);
                mat.Transparency = (int)(transparency * 100);
                mat.UseRenderAppearanceForShading = false;
            }
            catch { }

            try
            {
                string assetName = "VFR_Asset_" + mat.Name;
                AppearanceAssetElement targetAsset = new FilteredElementCollector(doc)
                    .OfClass(typeof(AppearanceAssetElement))
                    .Cast<AppearanceAssetElement>()
                    .FirstOrDefault(a => string.Equals(a.Name, assetName, StringComparison.OrdinalIgnoreCase));

                if (targetAsset == null)
                {
                    AppearanceAssetElement seed = new FilteredElementCollector(doc)
                        .OfClass(typeof(AppearanceAssetElement))
                        .Cast<AppearanceAssetElement>()
                        .FirstOrDefault();
                    if (seed != null)
                    {
                        targetAsset = seed.Duplicate(assetName);
                    }
                }

                if (targetAsset != null)
                {
                    mat.AppearanceAssetId = targetAsset.Id;
                    using (var scope = new AppearanceAssetEditScope(doc))
                    {
                        Asset editable = scope.Start(targetAsset.Id);
                        var diffuse = editable.FindByName("generic_diffuse") as AssetPropertyDoubleArray4d;
                        if (diffuse != null && diffuse.IsEditable())
                        {
                            diffuse.SetValueAsColor(new Autodesk.Revit.DB.Color(rgb.R, rgb.G, rgb.B));
                        }
                        scope.Commit(true);
                    }
                }
            }
            catch
            {
            }
        }

        public static void ApplyViewGraphicColorOverride(
            Document doc,
            View3D view,
            IEnumerable<ElementId> elementIds,
            System.Drawing.Color rgb)
        {
            if (doc == null || view == null || elementIds == null) return;
            try
            {
                FillPatternElement solidFill = new FilteredElementCollector(doc)
                    .OfClass(typeof(FillPatternElement))
                    .Cast<FillPatternElement>()
                    .FirstOrDefault(fp => fp.GetFillPattern() != null && fp.GetFillPattern().IsSolidFill);

                var rCol = new Autodesk.Revit.DB.Color(rgb.R, rgb.G, rgb.B);
                var ogs = new OverrideGraphicSettings();
                ogs.SetProjectionLineColor(rCol);
                if (solidFill != null)
                {
                    ogs.SetSurfaceForegroundPatternId(solidFill.Id);
                    ogs.SetSurfaceForegroundPatternColor(rCol);
                }

                foreach (ElementId id in elementIds)
                {
                    try { view.SetElementOverrides(id, ogs); } catch { }
                }
            }
            catch { }
        }

        public static void ApplyMaterialToElements(
            Document doc,
            IEnumerable<ElementId> elementIds,
            ElementId targetMaterialId,
            Dictionary<ElementId, ElementId> originalMaterials)
        {
            if (targetMaterialId == null || targetMaterialId == ElementId.InvalidElementId) return;

            foreach (var eid in elementIds)
            {
                Element elem = doc.GetElement(eid);
                if (elem == null) continue;

                Parameter matParam = elem.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                if (matParam != null && !matParam.IsReadOnly)
                {
                    if (originalMaterials != null && !originalMaterials.ContainsKey(elem.Id))
                    {
                        originalMaterials[elem.Id] = matParam.AsElementId();
                    }
                    try { matParam.Set(targetMaterialId); } catch { }
                }
                else if (elem is FamilyInstance fi)
                {
                    Parameter p = fi.LookupParameter("Material") ?? fi.LookupParameter("متریال");
                    if (p != null && !p.IsReadOnly && p.StorageType == StorageType.ElementId)
                    {
                        if (originalMaterials != null && !originalMaterials.ContainsKey(elem.Id))
                        {
                            originalMaterials[elem.Id] = p.AsElementId();
                        }
                        try { p.Set(targetMaterialId); } catch { }
                    }
                }
            }
        }

        public static void RestoreElementsMaterial(Document doc, Dictionary<ElementId, ElementId> originalMaterials)
        {
            if (originalMaterials == null || originalMaterials.Count == 0) return;

            foreach (var kvp in originalMaterials)
            {
                Element elem = doc.GetElement(kvp.Key);
                if (elem == null) continue;

                Parameter matParam = elem.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                if (matParam != null && !matParam.IsReadOnly)
                {
                    try { matParam.Set(kvp.Value); } catch { }
                }
                else if (elem is FamilyInstance fi)
                {
                    Parameter p = fi.LookupParameter("Material") ?? fi.LookupParameter("متریال");
                    if (p != null && !p.IsReadOnly && p.StorageType == StorageType.ElementId)
                    {
                        try { p.Set(kvp.Value); } catch { }
                    }
                }
            }
        }
    }

    public static class StepExporter
    {
        public static void ExportToStep(
            Document doc,
            IEnumerable<ElementId> elementIds,
            string filePath,
            string lineReference,
            PipingSystemMaterialInfo materialInfo,
            Autodesk.Revit.DB.View view = null)
        {
            if (doc == null || string.IsNullOrWhiteSpace(filePath)) return;

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            using (var sw = new StreamWriter(filePath, false, System.Text.Encoding.ASCII, 65536))
            {
                sw.WriteLine("ISO-10303-21;");
                sw.WriteLine("HEADER;");
                sw.WriteLine($"FILE_DESCRIPTION(('Piping ISO 3D Model', 'Line {Escape(lineReference)}'), '2;1');");
                sw.WriteLine($"FILE_NAME('{Escape(Path.GetFileName(filePath))}', '{DateTime.UtcNow:yyyy-MM-ddTHH:mm:ss}', ('Piping Engineer'), ('Piping ISO'), 'Piping ISO STEP Exporter', 'Autodesk Revit', '');");
                sw.WriteLine("FILE_SCHEMA(('CONFIG_CONTROL_DESIGN', 'AUTOMOTIVE_DESIGN'));");
                sw.WriteLine("ENDSEC;");
                sw.WriteLine("DATA;");

                int id = 1;
                int idAppCtx = id++;
                sw.WriteLine($"#{idAppCtx} = APPLICATION_CONTEXT('configuration controlled 3D designs of mechanical parts and assemblies');");

                int idAppProto = id++;
                sw.WriteLine($"#{idAppProto} = APPLICATION_PROTOCOL_DEFINITION('international standard', 'config_control_design', 1994, #{idAppCtx});");

                int idProdCtx = id++;
                sw.WriteLine($"#{idProdCtx} = PRODUCT_CONTEXT('', #{idAppCtx}, 'mechanical');");

                int idProduct = id++;
                string prodName = string.IsNullOrWhiteSpace(lineReference) ? "PIPING_LINE" : Sanitize(lineReference);
                sw.WriteLine($"#{idProduct} = PRODUCT('{prodName}', '{prodName}', '', (#{idProdCtx}));");

                int idProdForm = id++;
                sw.WriteLine($"#{idProdForm} = PRODUCT_DEFINITION_FORMATION('1', '', #{idProduct});");

                int idDefCtx = id++;
                sw.WriteLine($"#{idDefCtx} = PRODUCT_DEFINITION_CONTEXT('part definition', #{idAppCtx}, 'design');");

                int idProdDef = id++;
                sw.WriteLine($"#{idProdDef} = PRODUCT_DEFINITION('design', '', #{idProdForm}, #{idDefCtx});");

                int idProdShape = id++;
                sw.WriteLine($"#{idProdShape} = PRODUCT_DEFINITION_SHAPE('', '', #{idProdDef});");

                int idUnitLen = id++;
                sw.WriteLine($"#{idUnitLen} = ( LENGTH_UNIT() NAMED_UNIT(*) SI_UNIT(.MILLI., .METRE.) );");

                int idUnitAng = id++;
                sw.WriteLine($"#{idUnitAng} = ( NAMED_UNIT(*) PLANE_ANGLE_UNIT() SI_UNIT($, .RADIAN.) );");

                int idUnitSol = id++;
                sw.WriteLine($"#{idUnitSol} = ( NAMED_UNIT(*) SI_UNIT($, .STERADIAN.) SOLID_ANGLE_UNIT() );");

                int idUncertainty = id++;
                sw.WriteLine($"#{idUncertainty} = UNCERTAINTY_MEASURE_WITH_UNIT(LENGTH_MEASURE(1.E-05), #{idUnitLen}, 'distance_accuracy_value', 'confusion accuracy');");

                int idRepCtx = id++;
                sw.WriteLine($"#{idRepCtx} = ( GEOMETRIC_REPRESENTATION_CONTEXT(3) GLOBAL_UNCERTAINTY_ASSIGNED_CONTEXT((#{idUncertainty})) GLOBAL_UNIT_ASSIGNED_CONTEXT((#{idUnitLen}, #{idUnitAng}, #{idUnitSol})) REPRESENTATION_CONTEXT('3D', '3D Context') );");

                int idOrigin = id++;
                sw.WriteLine($"#{idOrigin} = CARTESIAN_POINT('', (0., 0., 0.));");

                int idDirZ = id++;
                sw.WriteLine($"#{idDirZ} = DIRECTION('', (0., 0., 1.));");

                int idDirX = id++;
                sw.WriteLine($"#{idDirX} = DIRECTION('', (1., 0., 0.));");

                int idAxisPlacement = id++;
                sw.WriteLine($"#{idAxisPlacement} = AXIS2_PLACEMENT_3D('', #{idOrigin}, #{idDirZ}, #{idDirX});");

                string matName = !string.IsNullOrWhiteSpace(materialInfo?.MaterialName) ? Sanitize(materialInfo.MaterialName) : "Piping_Material";
                int idMatDesig = id++;
                sw.WriteLine($"#{idMatDesig} = MATERIAL_DESIGNATION('{matName}', #{idProdDef});");

                double r = Math.Max(0.0, Math.Min(1.0, materialInfo != null ? materialInfo.Red : 0.7));
                double g = Math.Max(0.0, Math.Min(1.0, materialInfo != null ? materialInfo.Green : 0.7));
                double b = Math.Max(0.0, Math.Min(1.0, materialInfo != null ? materialInfo.Blue : 0.7));

                int idColor = id++;
                sw.WriteLine($"#{idColor} = COLOUR_RGB('{matName}_Color', {r:F4}, {g:F4}, {b:F4});");

                int idSurfStyleFill = id++;
                sw.WriteLine($"#{idSurfStyleFill} = FILL_AREA_STYLE_COLOUR('', #{idColor});");

                int idFillArea = id++;
                sw.WriteLine($"#{idFillArea} = FILL_AREA_STYLE('', (#{idSurfStyleFill}));");

                int idSurfStyle = id++;
                sw.WriteLine($"#{idSurfStyle} = SURFACE_STYLE_FILL_AREA(#{idFillArea});");

                int idSurfSide = id++;
                sw.WriteLine($"#{idSurfSide} = SURFACE_SIDE_STYLE('', (#{idSurfStyle}));");

                int idSurfUsage = id++;
                sw.WriteLine($"#{idSurfUsage} = SURFACE_STYLE_USAGE(.BOTH., #{idSurfSide});");

                int idStyleAssign = id++;
                sw.WriteLine($"#{idStyleAssign} = PRESENTATION_STYLE_ASSIGNMENT((#{idSurfUsage}));");

                var brepIds = new List<int>();
                var vertexMap = new Dictionary<string, int>(StringComparer.Ordinal);
                var planeMap = new Dictionary<string, int>(StringComparer.Ordinal);
                var processedElementIds = new HashSet<ElementId>();

                foreach (var eid in elementIds)
                {
                    if (!processedElementIds.Add(eid)) continue;

                    Element elem = doc.GetElement(eid);
                    if (elem == null) continue;

                    var solids = ExtractSolids(elem, view);

                    // استخراج هندسه اجزای تو در تو (Nested Family Instances مانند اکچویتور یا شیر فلکه) بدون تکرار
                    if (elem is FamilyInstance fiParent)
                    {
                        try
                        {
                            var subIds = fiParent.GetSubComponentIds();
                            if (subIds != null && subIds.Count > 0)
                            {
                                foreach (var subId in subIds)
                                {
                                    if (processedElementIds.Add(subId))
                                    {
                                        var subElem = doc.GetElement(subId);
                                        if (subElem != null)
                                        {
                                            var subSolids = ExtractSolids(subElem, view);
                                            if (subSolids != null && subSolids.Count > 0)
                                                solids.AddRange(subSolids);
                                        }
                                    }
                                }
                            }
                        }
                        catch { }
                    }

                    foreach (var solid in solids)
                    {
                        var faceIds = new List<int>();

                        foreach (Face face in solid.Faces)
                        {
                            Mesh mesh = null;
                            try { mesh = face.Triangulate(); } catch { }
                            if (mesh == null || mesh.NumTriangles == 0) continue;

                            int numTri = mesh.NumTriangles;
                            var usedTri = new bool[numTri];

                            for (int t = 0; t < numTri; t++)
                            {
                                if (usedTri[t]) continue;

                                MeshTriangle tri1 = mesh.get_Triangle(t);
                                XYZ v0 = tri1.get_Vertex(0) * 304.8;
                                XYZ v1 = tri1.get_Vertex(1) * 304.8;
                                XYZ v2 = tri1.get_Vertex(2) * 304.8;

                                XYZ e1 = v1 - v0;
                                XYZ e2 = v2 - v0;
                                XYZ cross1 = e1.CrossProduct(e2);
                                double len1 = cross1.GetLength();
                                if (len1 < 1e-4) continue;
                                XYZ norm1 = cross1.Normalize();

                                int p0 = GetOrAddPoint(sw, ref id, vertexMap, v0);
                                int p1 = GetOrAddPoint(sw, ref id, vertexMap, v1);
                                int p2 = GetOrAddPoint(sw, ref id, vertexMap, v2);

                                // ادغام دو مثلث هم‌صفحه مجاور به یک چهارضلعی منظم (Quad) جهت کاهش چشمگیر حجم فایل و حذف خطوط مورب زائد
                                bool mergedQuad = false;
                                if (t + 1 < numTri && !usedTri[t + 1])
                                {
                                    MeshTriangle tri2 = mesh.get_Triangle(t + 1);
                                    XYZ w0 = tri2.get_Vertex(0) * 304.8;
                                    XYZ w1 = tri2.get_Vertex(1) * 304.8;
                                    XYZ w2 = tri2.get_Vertex(2) * 304.8;

                                    XYZ we1 = w1 - w0;
                                    XYZ we2 = w2 - w0;
                                    XYZ cross2 = we1.CrossProduct(we2);
                                    double len2 = cross2.GetLength();
                                    if (len2 >= 1e-4)
                                    {
                                        XYZ norm2 = cross2.Normalize();
                                        if (norm1.DotProduct(norm2) > 0.99)
                                        {
                                            int q0 = GetOrAddPoint(sw, ref id, vertexMap, w0);
                                            int q1 = GetOrAddPoint(sw, ref id, vertexMap, w1);
                                            int q2 = GetOrAddPoint(sw, ref id, vertexMap, w2);

                                            int extraPt = -1;
                                            if ((q0 == p1 && q1 == p2) || (q0 == p2 && q1 == p1)) extraPt = q2;
                                            else if ((q1 == p1 && q2 == p2) || (q1 == p2 && q2 == p1)) extraPt = q0;
                                            else if ((q2 == p1 && q0 == p2) || (q2 == p2 && q0 == p1)) extraPt = q1;

                                            if (extraPt != -1 && extraPt != p0 && extraPt != p1 && extraPt != p2)
                                            {
                                                int polyLoop = id++;
                                                sw.WriteLine($"#{polyLoop} = POLY_LOOP('', (#{p0}, #{p1}, #{extraPt}, #{p2}));");

                                                int faceBound = id++;
                                                sw.WriteLine($"#{faceBound} = FACE_OUTER_BOUND('', #{polyLoop}, .T.);");

                                                int planeId = GetOrAddPlane(sw, ref id, planeMap, norm1, v0);

                                                int faceId = id++;
                                                sw.WriteLine($"#{faceId} = FACE_SURFACE('', (#{faceBound}), #{planeId}, .T.);");
                                                faceIds.Add(faceId);

                                                usedTri[t + 1] = true;
                                                mergedQuad = true;
                                            }
                                        }
                                    }
                                }

                                if (!mergedQuad)
                                {
                                    int polyLoop = id++;
                                    sw.WriteLine($"#{polyLoop} = POLY_LOOP('', (#{p0}, #{p1}, #{p2}));");

                                    int faceBound = id++;
                                    sw.WriteLine($"#{faceBound} = FACE_OUTER_BOUND('', #{polyLoop}, .T.);");

                                    int planeId = GetOrAddPlane(sw, ref id, planeMap, norm1, v0);

                                    int faceId = id++;
                                    sw.WriteLine($"#{faceId} = FACE_SURFACE('', (#{faceBound}), #{planeId}, .T.);");
                                    faceIds.Add(faceId);
                                }
                            }
                        }

                        if (faceIds.Count > 0)
                        {
                            int shellId = id++;
                            sw.WriteLine($"#{shellId} = OPEN_SHELL('', ({string.Join(", ", faceIds)}));");

                            int brepId = id++;
                            sw.WriteLine($"#{brepId} = SHELL_BASED_SURFACE_MODEL('', (#{shellId}));");
                            brepIds.Add(brepId);
                        }
                    }
                }

                string itemsStr = brepIds.Count > 0
                    ? $"#{idAxisPlacement}, #{string.Join(", #", brepIds)}"
                    : $"#{idAxisPlacement}";

                int idShapeRep = id++;
                sw.WriteLine($"#{idShapeRep} = MANIFOLD_SURFACE_SHAPE_REPRESENTATION('{prodName}', ({itemsStr}), #{idRepCtx});");

                int idShapeDefRep = id++;
                sw.WriteLine($"#{idShapeDefRep} = SHAPE_DEFINITION_REPRESENTATION(#{idProdShape}, #{idShapeRep});");

                var styledItems = new List<int>();
                foreach (int bId in brepIds)
                {
                    int stId = id++;
                    sw.WriteLine($"#{stId} = STYLED_ITEM('', (#{idStyleAssign}), #{bId});");
                    styledItems.Add(stId);
                }

                if (styledItems.Count > 0)
                {
                    int idMechPres = id++;
                    sw.WriteLine($"#{idMechPres} = MECHANICAL_DESIGN_GEOMETRIC_PRESENTATION_REPRESENTATION('', ({string.Join(", ", styledItems.Select(x => "#" + x))}), #{idRepCtx});");
                }

                sw.WriteLine("ENDSEC;");
                sw.WriteLine("END-ISO-10303-21;");
            }
        }

        private static List<Solid> ExtractSolids(Element elem, Autodesk.Revit.DB.View view)
        {
            var solids = new List<Solid>();
            if (elem == null) return solids;

            GeometryElement geom = null;

            // اولویت ۱: استخراج هندسه با توجه به نمای موقت (بدون مقداردهی همزمان DetailLevel در همان آبجکت)
            if (view != null && view.IsValidObject)
            {
                try
                {
                    var optView = new Options
                    {
                        View = view,
                        ComputeReferences = false,
                        IncludeNonVisibleObjects = false
                    };
                    geom = elem.get_Geometry(optView);
                }
                catch { }
            }

            // اولویت ۲: در صورت عدم وجود نما یا عدم بازگرداندن هندسه، با آبجکت مستقل DetailLevel.Fine استخراج کن
            if (geom == null || !geom.Any())
            {
                try
                {
                    var optFine = new Options
                    {
                        DetailLevel = ViewDetailLevel.Fine,
                        ComputeReferences = false,
                        IncludeNonVisibleObjects = false
                    };
                    geom = elem.get_Geometry(optFine);
                }
                catch { }
            }

            if (geom == null) return solids;

            CollectSolidsFromGeom(geom, Transform.Identity, solids);
            return solids;
        }

        private static void CollectSolidsFromGeom(GeometryElement geom, Transform currentTransform, List<Solid> list)
        {
            if (geom == null) return;

            foreach (GeometryObject obj in geom)
            {
                if (obj is Solid s)
                {
                    if (s.Volume > 1e-6 && s.Faces.Size > 0)
                    {
                        try
                        {
                            if (currentTransform != null && !currentTransform.IsIdentity)
                            {
                                var transformed = SolidUtils.CreateTransformed(s, currentTransform);
                                list.Add(transformed);
                            }
                            else
                            {
                                list.Add(s);
                            }
                        }
                        catch
                        {
                            list.Add(s);
                        }
                    }
                }
                else if (obj is GeometryInstance gi)
                {
                    Transform nextTransform = currentTransform != null ? currentTransform.Multiply(gi.Transform) : gi.Transform;
                    bool gotInstance = false;
                    try
                    {
                        GeometryElement instGeom = gi.GetInstanceGeometry();
                        if (instGeom != null)
                        {
                            int countBefore = list.Count;
                            CollectSolidsFromGeom(instGeom, Transform.Identity, list);
                            if (list.Count > countBefore) gotInstance = true;
                        }
                    }
                    catch { }

                    if (!gotInstance)
                    {
                        try
                        {
                            GeometryElement symGeom = gi.GetSymbolGeometry();
                            if (symGeom != null)
                            {
                                CollectSolidsFromGeom(symGeom, nextTransform, list);
                            }
                        }
                        catch { }
                    }
                }
            }
        }

        private static int GetOrAddPoint(StreamWriter sw, ref int nextId, Dictionary<string, int> map, XYZ pt)
        {
            // جوش دادن رئوس مجاور با تلورانس 0.05 میلی‌متر جهت یکپارچه‌سازی و بستن درزهای پوسته‌های هندسی (Watertight Manifold Shells)
            long rx = (long)Math.Round(pt.X * 20.0);
            long ry = (long)Math.Round(pt.Y * 20.0);
            long rz = (long)Math.Round(pt.Z * 20.0);
            string key = $"{rx}_{ry}_{rz}";

            if (map.TryGetValue(key, out int ptId))
                return ptId;

            ptId = nextId++;
            map[key] = ptId;
            sw.WriteLine($"#{ptId} = CARTESIAN_POINT('', ({pt.X:F3}, {pt.Y:F3}, {pt.Z:F3}));");
            return ptId;
        }

        private static int GetOrAddPlane(StreamWriter sw, ref int nextId, Dictionary<string, int> planeMap, XYZ normal, XYZ ptOnPlane)
        {
            // کلید صفحه‌بندی مشترک بر اساس بردار نرمال و فاصله سطح از مبدا
            long nx = (long)Math.Round(normal.X * 1000.0);
            long ny = (long)Math.Round(normal.Y * 1000.0);
            long nz = (long)Math.Round(normal.Z * 1000.0);
            double dist = normal.DotProduct(ptOnPlane);
            long d = (long)Math.Round(dist * 5.0); // تلورانس 0.2 میلی‌متر برای صفحات هم‌پوشان

            string key = $"{nx}_{ny}_{nz}_{d}";
            if (planeMap.TryGetValue(key, out int planeId))
                return planeId;

            XYZ refDir = Math.Abs(normal.X) < 0.8 && Math.Abs(normal.Y) < 0.8
                ? new XYZ(0, 0, 1)
                : new XYZ(0, 1, 0);

            XYZ uDir = normal.CrossProduct(refDir).Normalize();
            XYZ originOnPlane = normal * dist;

            int ptOrigin = nextId++;
            sw.WriteLine($"#{ptOrigin} = CARTESIAN_POINT('', ({originOnPlane.X:F3}, {originOnPlane.Y:F3}, {originOnPlane.Z:F3}));");

            int wId = nextId++;
            sw.WriteLine($"#{wId} = DIRECTION('', ({normal.X:F6}, {normal.Y:F6}, {normal.Z:F6}));");

            int uId = nextId++;
            sw.WriteLine($"#{uId} = DIRECTION('', ({uDir.X:F6}, {uDir.Y:F6}, {uDir.Z:F6}));");

            int axisId = nextId++;
            sw.WriteLine($"#{axisId} = AXIS2_PLACEMENT_3D('', #{ptOrigin}, #{wId}, #{uId});");

            planeId = nextId++;
            sw.WriteLine($"#{planeId} = PLANE('', #{axisId});");

            planeMap[key] = planeId;
            return planeId;
        }

        private static string Escape(string str)
        {
            if (string.IsNullOrEmpty(str)) return "";
            return str.Replace("'", "''").Replace("\\", "\\\\");
        }

        private static string Sanitize(string str)
        {
            if (string.IsNullOrEmpty(str)) return "PART";
            string clean = Regex.Replace(str, @"[^\w\-]", "_");
            return clean.Trim('_');
        }
    }

    /// <summary>
    /// موتور استخراج لاین‌های لوله‌کشی و خروجی دسته‌ای NWC و IFC و STEP به تفکیک لاین
    /// </summary>
    public static class LineModelExporter
    {
        public static List<LineExportItem> ScanPipingLines(Document doc, ProjectSettings st)
        {
            var result = new List<LineExportItem>();
            if (doc == null) return result;

            if (st == null) st = SettingsStore.Load(doc);

            // ۱. استفاده از موتور تفکیک شبکه لوله‌کشی RevitExtractor برای شناسایی اتصال کامل المان‌ها
            ExtractResult extractResult = null;
            try
            {
                extractResult = RevitExtractor.Extract(doc, st, false);
            }
            catch { }

            var lineMap = new Dictionary<string, LineExportItem>(StringComparer.OrdinalIgnoreCase);

            if (extractResult != null && extractResult.Lines.Count > 0)
            {
                foreach (var pl in extractResult.Lines)
                {
                    string refName = string.IsNullOrWhiteSpace(pl.Reference) ? "UNNAMED_LINE" : pl.Reference;
                    string cleanRef = SanitizeFileName(refName);

                    if (!lineMap.TryGetValue(cleanRef, out var item))
                    {
                        item = new LineExportItem
                        {
                            LineReference = cleanRef,
                            Service = pl.Info != null ? pl.Info.Get("SERVICE") : null,
                            Spec = pl.Info != null ? pl.Info.Get("SPEC") : null
                        };
                        lineMap[cleanRef] = item;
                    }

                    // ۱. المان‌های کامل شناسایی‌شده توسط تحلیل توپولوژیک در ExtractResult.Members
                    if (extractResult.Members != null && extractResult.Members.TryGetValue(pl.Reference, out var memberIds))
                    {
                        foreach (long mid in memberIds)
                        {
                            item.ElementIds.Add(new ElementId(mid));
                        }
                    }

                    // ۲. المان‌های ثبت‌شده در قطعات ایزومتریک
                    if (pl.Items != null)
                    {
                        foreach (var c in pl.Items)
                        {
                            if (c.ElementId != 0)
                            {
                                item.ElementIds.Add(new ElementId(c.ElementId));
                            }
                        }
                    }
                }
            }

            // ۲. جمع‌آوری و تکمیل اطلاعات المان‌ها (لوله‌ها، اتصالات، شیرآلات و تجهیزات)
            var allPipes = new FilteredElementCollector(doc)
                .OfClass(typeof(Pipe))
                .WhereElementIsNotElementType()
                .Cast<Pipe>()
                .ToList();

            var allFittings = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PipeFitting)
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>()
                .ToList();

            var allAccessories = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_PipeAccessory)
                .WhereElementIsNotElementType()
                .Cast<FamilyInstance>()
                .ToList();

            // اطمینان از دسته‌بندی همه لوله‌ها حتی در پروژه‌های بدون اتصالات کامل
            foreach (Pipe p in allPipes)
            {
                bool alreadyInLine = false;
                foreach (var li in lineMap.Values)
                {
                    if (li.ElementIds.Contains(p.Id))
                    {
                        alreadyInLine = true;
                        break;
                    }
                }
                if (alreadyInLine) continue;

                string lineNum = RevitExtractor.ParamText(doc, p, st.LineNumberParam)
                              ?? p.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString()
                              ?? p.MEPSystem?.Name;

                if (string.IsNullOrWhiteSpace(lineNum)) lineNum = "UNASSIGNED_LINE";
                lineNum = SanitizeFileName(lineNum);

                if (!lineMap.TryGetValue(lineNum, out var item))
                {
                    item = new LineExportItem { LineReference = lineNum };
                    lineMap[lineNum] = item;
                }
                item.ElementIds.Add(p.Id);
            }

            // ایجاد دیکشنری نگاشت سریع المان به لاین جهت پیمایش O(1)
            var elementToLine = new Dictionary<ElementId, LineExportItem>();
            foreach (var lineItem in lineMap.Values)
            {
                foreach (var eid in lineItem.ElementIds)
                {
                    elementToLine[eid] = lineItem;
                }
            }

            // تخصیص جامع تمام اتصالات (OST_PipeFitting) و شیرآلات/فلنج‌ها (OST_PipeAccessory) به لاین‌ها
            var remainingFittings = new List<FamilyInstance>();
            foreach (FamilyInstance fi in allFittings.Concat(allAccessories))
            {
                if (elementToLine.ContainsKey(fi.Id))
                    continue;

                string lineNum = RevitExtractor.ParamText(doc, fi, st.LineNumberParam)
                              ?? fi.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString();

                bool assigned = false;
                if (!string.IsNullOrWhiteSpace(lineNum))
                {
                    lineNum = SanitizeFileName(lineNum);
                    if (lineMap.TryGetValue(lineNum, out var item))
                    {
                        item.ElementIds.Add(fi.Id);
                        elementToLine[fi.Id] = item;
                        assigned = true;
                    }
                }

                if (!assigned && fi.Host != null && elementToLine.TryGetValue(fi.Host.Id, out var hostLine))
                {
                    hostLine.ElementIds.Add(fi.Id);
                    elementToLine[fi.Id] = hostLine;
                    assigned = true;
                }

                if (!assigned && fi.SuperComponent != null && elementToLine.TryGetValue(fi.SuperComponent.Id, out var supLine))
                {
                    supLine.ElementIds.Add(fi.Id);
                    elementToLine[fi.Id] = supLine;
                    assigned = true;
                }

                if (!assigned)
                {
                    remainingFittings.Add(fi);
                }
            }

            // انتشار زنجیره‌ای اتصالات (BFS): اتصال تمام زنجیره‌های شیرآلات، فلنج‌ها، گسکت‌ها و فیتینگ‌ها
            bool anyConnectedAdded = true;
            int passCount = 0;
            while (anyConnectedAdded && passCount < 50 && remainingFittings.Count > 0)
            {
                anyConnectedAdded = false;
                passCount++;
                for (int i = remainingFittings.Count - 1; i >= 0; i--)
                {
                    var fi = remainingFittings[i];
                    LineExportItem matchedLine = null;

                    foreach (Connector c in GetElementConnectors(fi))
                    {
                        if (c.IsConnected)
                        {
                            foreach (Connector other in c.AllRefs)
                            {
                                if (other.Owner != null && elementToLine.TryGetValue(other.Owner.Id, out matchedLine))
                                {
                                    break;
                                }
                            }
                        }
                        if (matchedLine != null) break;
                    }

                    if (matchedLine != null)
                    {
                        matchedLine.ElementIds.Add(fi.Id);
                        elementToLine[fi.Id] = matchedLine;
                        remainingFittings.RemoveAt(i);
                        anyConnectedAdded = true;
                    }
                }
            }

            // بررسی مجاورت مکانی (Spatial Proximity کمتر از 25 میلی‌متر) برای شیرآلاتی که بدون اتصال لاجیکال در خط قرار دارند
            if (remainingFittings.Count > 0)
            {
                var connectorPoints = new List<(XYZ Pt, LineExportItem Line)>();
                foreach (var lineItem in lineMap.Values)
                {
                    foreach (var eid in lineItem.ElementIds)
                    {
                        var el = doc.GetElement(eid);
                        if (el == null) continue;
                        foreach (var c in GetElementConnectors(el))
                        {
                            try { connectorPoints.Add((c.Origin, lineItem)); } catch { }
                        }
                    }
                }

                for (int i = remainingFittings.Count - 1; i >= 0; i--)
                {
                    var fi = remainingFittings[i];
                    LineExportItem matchedLine = null;

                    foreach (Connector c in GetElementConnectors(fi))
                    {
                        XYZ pt = c.Origin;
                        foreach (var cp in connectorPoints)
                        {
                            if (pt.DistanceTo(cp.Pt) < 0.082) // 25mm in feet
                            {
                                matchedLine = cp.Line;
                                break;
                            }
                        }
                        if (matchedLine != null) break;
                    }

                    if (matchedLine != null)
                    {
                        matchedLine.ElementIds.Add(fi.Id);
                        elementToLine[fi.Id] = matchedLine;
                        remainingFittings.RemoveAt(i);
                    }
                }
            }

            // الحاق قطعی زیرمجموعه‌ها (Nested SubComponents) شیرآلات و فمیلی‌های مرکب
            foreach (var lineItem in lineMap.Values)
            {
                var extraSubs = new List<ElementId>();
                foreach (var eid in lineItem.ElementIds)
                {
                    if (doc.GetElement(eid) is FamilyInstance fi)
                    {
                        try
                        {
                            var subs = fi.GetSubComponentIds();
                            if (subs != null && subs.Count > 0)
                            {
                                foreach (var subId in subs)
                                {
                                    if (!lineItem.ElementIds.Contains(subId))
                                        extraSubs.Add(subId);
                                }
                            }
                        }
                        catch { }
                    }
                }
                foreach (var subId in extraSubs)
                {
                    lineItem.ElementIds.Add(subId);
                }
            }

            // تحلیل مشخصات تک‌تک لاین‌ها
            foreach (var kvp in lineMap)
            {
                var item = kvp.Value;
                double minD = double.MaxValue;
                double maxD = 0;

                foreach (ElementId id in item.ElementIds)
                {
                    Element elem = doc.GetElement(id);
                    if (elem == null) continue;

                    if (elem is Pipe pipe)
                    {
                        item.PipeCount++;
                        if (string.IsNullOrEmpty(item.SystemName))
                            item.SystemName = pipe.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString()
                                           ?? pipe.MEPSystem?.Name;

                        double dMm = pipe.Diameter * 304.8;
                        if (dMm > 0)
                        {
                            if (dMm < minD) minD = dMm;
                            if (dMm > maxD) maxD = dMm;
                        }
                    }
                    else if (elem is FamilyInstance fi)
                    {
                        BuiltInCategory bic = fi.Category?.BuiltInCategory ?? BuiltInCategory.INVALID;
                        if (bic == BuiltInCategory.OST_PipeFitting) item.FittingCount++;
                        else item.AccessoryCount++;

                        if (string.IsNullOrEmpty(item.SystemName))
                            item.SystemName = fi.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString();

                        foreach (Connector c in GetElementConnectors(fi))
                        {
                            if (c.Domain == Domain.DomainPiping && c.Shape == ConnectorProfileType.Round)
                            {
                                double dMm = c.Radius * 2.0 * 304.8;
                                if (dMm > 0)
                                {
                                    if (dMm < minD) minD = dMm;
                                    if (dMm > maxD) maxD = dMm;
                                }
                            }
                        }
                    }
                }

                item.MinDiameterMm = minD == double.MaxValue ? 0 : minD;
                item.MaxDiameterMm = maxD;

                // استخراج هوشمند کلاس خط (Line Class / Pipe Spec) از پارامترهای لوله، شماره خط یا تیپ لوله
                string explicitSpec = item.Spec;
                string pipeTypeName = "";
                foreach (ElementId id in item.ElementIds)
                {
                    Element elem = doc.GetElement(id);
                    if (elem == null) continue;
                    if (string.IsNullOrWhiteSpace(explicitSpec))
                    {
                        string specParamName = (st != null && st.InfoParams != null && st.InfoParams.ContainsKey("PipeSpec"))
                            ? st.InfoParams["PipeSpec"] : "ISO Pipe Spec";
                        explicitSpec = RevitExtractor.ParamText(doc, elem, specParamName)
                                    ?? RevitExtractor.ParamText(doc, elem, "Pipe Spec")
                                    ?? RevitExtractor.ParamText(doc, elem, "Line Class")
                                    ?? RevitExtractor.ParamText(doc, elem, "Piping Class")
                                    ?? RevitExtractor.ParamText(doc, elem, "کلاس خط")
                                    ?? RevitExtractor.ParamText(doc, elem, "Spec");
                    }
                    if (string.IsNullOrWhiteSpace(pipeTypeName) && elem is Pipe pSample && pSample.PipeType != null)
                    {
                        pipeTypeName = pSample.PipeType.Name;
                    }
                    if (!string.IsNullOrWhiteSpace(explicitSpec) && !string.IsNullOrWhiteSpace(pipeTypeName))
                        break;
                }

                item.LineClass = LineClassColorManager.ExtractLineClass(explicitSpec, item.LineReference, pipeTypeName);
                if (string.IsNullOrWhiteSpace(item.Spec))
                    item.Spec = item.LineClass;
            }

            // ۲.۵ اتصال ساپورت‌های پارامتریک VFR به لاین مربوطه (در صورت تیک بودن گزینه ساپورت‌ها)
            try
            {
                foreach (FamilyInstance supFi in allAccessories)
                {
                    if (!VfrPipeSupport.Revit.RevitFamilyEngine.IsVfrSupportElement(supFi))
                        continue;
                    string supLine = supFi.LookupParameter(VfrPipeSupport.Revit.RevitFamilyEngine.P_PipeLine)?.AsString();
                    if (string.IsNullOrWhiteSpace(supLine)) continue;
                    string cleanSupLine = SanitizeFileName(supLine);
                    if (lineMap.TryGetValue(cleanSupLine, out var ownerLine))
                    {
                        ownerLine.SupportIds.Add(supFi.Id);
                    }
                }
            }
            catch { }

            // ۳. جمع‌آوری عایق‌های لوله متصل به لاین‌ها
            try
            {
                var insulations = new FilteredElementCollector(doc)
                    .OfCategory(BuiltInCategory.OST_PipeInsulations)
                    .WhereElementIsNotElementType()
                    .ToList();

                foreach (Element ins in insulations)
                {
                    Parameter hostParam = ins.get_Parameter(BuiltInParameter.HOST_ID_PARAM);
                    if (hostParam != null)
                    {
                        ElementId hostId = hostParam.AsElementId();
                        foreach (var line in lineMap.Values)
                        {
                            if (line.ElementIds.Contains(hostId))
                            {
                                line.InsulationIds.Add(ins.Id);
                                break;
                            }
                        }
                    }
                }
            }
            catch { }

            return lineMap.Values
                .Where(x => x.TotalCount > 0)
                .OrderBy(x => x.LineReference)
                .ToList();
        }

        private static List<Connector> GetElementConnectors(Element elem)
        {
            var list = new List<Connector>();
            if (elem == null) return list;
            ConnectorManager cm = null;
            if (elem is MEPCurve mc) cm = mc.ConnectorManager;
            else if (elem is FamilyInstance fi) cm = fi.MEPModel?.ConnectorManager;
            if (cm?.Connectors == null) return list;
            foreach (Connector c in cm.Connectors)
            {
                if (c != null && c.Domain != Domain.DomainElectrical && c.Domain != Domain.DomainHvac && c.Domain != Domain.DomainCableTrayConduit)
                    list.Add(c);
            }
            return list;
        }

        public static LineExportResult ExportLines(
            Document doc,
            IList<LineExportItem> selectedLines,
            LineExportConfig config,
            Action<int, int, string> progressCallback = null)
        {
            var result = new LineExportResult
            {
                TotalLines = selectedLines.Count,
                OutputDirectory = config.OutputFolder
            };

            if (string.IsNullOrWhiteSpace(config.OutputFolder) || !Directory.Exists(config.OutputFolder))
            {
                try { Directory.CreateDirectory(config.OutputFolder); }
                catch (Exception ex)
                {
                    result.Errors.Add($"خطا در ساخت پوشه خروجی: {ex.Message}");
                    return result;
                }
            }

            // پیدا کردن تیپ مناسب برای ساخت نمای سه‌بعدی ایزومتریک مستقل
            ViewFamilyType view3DType = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(x => x.ViewFamily == ViewFamily.ThreeDimensional);

            if (view3DType == null)
            {
                result.Errors.Add("تیپ نمای سه‌بعدی (3D View Type) در این پروژه یافت نشد.");
                return result;
            }

            int index = 0;
            foreach (var line in selectedLines)
            {
                index++;
                progressCallback?.Invoke(index, selectedLines.Count, $"در حال آماده‌سازی خط {line.LineReference}...");

                // آماده‌سازی لیست المان‌های لاین (شامل لوله، اتصالات، عایق‌ها و ساپورت‌ها بر اساس تنظیمات)
                var lineElements = new HashSet<ElementId>(line.ElementIds);
                if (config.IncludeInsulation)
                {
                    foreach (var insId in line.InsulationIds) lineElements.Add(insId);
                }
                if (config.IncludeSupports)
                {
                    foreach (var supId in line.SupportIds) lineElements.Add(supId);
                }

                if (lineElements.Count == 0) continue;

                // اطمینان از افزودن زیرمجموعه‌های فمیلی‌های تو در تو (مانند اجزای شیرآلات) به نمای سه‌بعدی
                var allViewElements = new HashSet<ElementId>(lineElements);
                foreach (var eid in lineElements)
                {
                    if (doc.GetElement(eid) is FamilyInstance fi)
                    {
                        try
                        {
                            var subs = fi.GetSubComponentIds();
                            if (subs != null)
                            {
                                foreach (var sid in subs) allViewElements.Add(sid);
                            }
                        }
                        catch { }
                    }
                }

                string lineFolder = config.OutputFolder;
                if (config.SeparateSubfolders)
                {
                    lineFolder = Path.Combine(config.OutputFolder, SanitizeFileName(line.LineReference));
                    if (!Directory.Exists(lineFolder)) Directory.CreateDirectory(lineFolder);
                }

                string baseFileName = SanitizeFileName(line.LineReference);

                // ایجاد نمای سه‌بعدی موقت جهت ایزوله کردن دقیق المان‌های این لاین
                View3D tempView = null;
                PipingSystemMaterialInfo sysMaterial = null;
                var originalMaterials = new Dictionary<ElementId, ElementId>();

                using (var tx = new Transaction(doc, $"Piping ISO: Prepare 3D View for {line.LineReference}"))
                {
                    tx.Start();
                    try
                    {
                        // اعمال متریال و رنگ بر اساس کلاس خط (Line Class / Pipe Spec) یا Piping System جهت خروجی NWC / NWD / IFC / DWG
                        LineExportColorMode effectiveMode = config.ApplyPipingSystemMaterial
                            ? config.ColorMode
                            : LineExportColorMode.None;

                        if (effectiveMode == LineExportColorMode.ByLineClass)
                        {
                            sysMaterial = PipingSystemMaterialHelper.ResolveLineClassMaterial(line, config.LineClassColors);
                            ElementId matId = PipingSystemMaterialHelper.EnsureMaterialExists(doc, sysMaterial, true);
                            if (matId != ElementId.InvalidElementId)
                            {
                                PipingSystemMaterialHelper.ApplyMaterialToElements(doc, allViewElements, matId, originalMaterials);
                            }
                        }
                        else if (effectiveMode == LineExportColorMode.ByPipingSystem)
                        {
                            sysMaterial = PipingSystemMaterialHelper.ResolvePipingSystemMaterial(doc, line);
                            ElementId matId = PipingSystemMaterialHelper.EnsureMaterialExists(doc, sysMaterial, false);
                            if (matId != ElementId.InvalidElementId)
                            {
                                PipingSystemMaterialHelper.ApplyMaterialToElements(doc, allViewElements, matId, originalMaterials);
                            }
                        }

                        tempView = View3D.CreateIsometric(doc, view3DType.Id);
                        tempView.Name = $"_ISO_Export_{SanitizeFileName(line.LineReference)}_{Guid.NewGuid():N}".Substring(0, Math.Min(50, 40));

                        // ایزوله کردن قطعی المان‌های لاین در نمای سه‌بعدی
                        tempView.IsolateElementsTemporary(allViewElements);
                        tempView.ConvertTemporaryHideIsolateToPermanent();

                        if (sysMaterial != null && effectiveMode != LineExportColorMode.None)
                        {
                            PipingSystemMaterialHelper.ApplyViewGraphicColorOverride(doc, tempView, allViewElements, sysMaterial.SystemColor);
                        }

                        // تنظیم گرافیک نما روی Fine برای حداکثر جزییات در IFC و NWC
                        try { tempView.DetailLevel = ViewDetailLevel.Fine; } catch { }
                        try { tempView.DisplayStyle = DisplayStyle.Shading; } catch { }

                        doc.Regenerate();
                        tx.Commit();
                    }
                    catch (Exception ex)
                    {
                        tx.RollBack();
                        result.Errors.Add($"خطا در ساخت نمای ۳بعدی لاین {line.LineReference}: {ex.Message}");
                        continue;
                    }
                }

                if (tempView == null || !tempView.IsValidObject) continue;

                // ۱. خروجی NWC (Navisworks)
                if (config.ExportNwc)
                {
                    progressCallback?.Invoke(index, selectedLines.Count, $"در حال خروجی NWC برای خط {line.LineReference}...");
                    try
                    {
                        var nwcOptions = new NavisworksExportOptions
                        {
                            ExportScope = NavisworksExportScope.View,
                            ViewId = tempView.Id,
                            ExportElementIds = true,
                            ExportParts = false,
                            ConvertElementProperties = true,
                            Coordinates = config.UseSharedCoordinates ? NavisworksCoordinates.Shared : NavisworksCoordinates.Internal
                        };

                        string nwcFileName = baseFileName + ".nwc";
                        doc.Export(lineFolder, nwcFileName, nwcOptions);
                        string fullNwcPath = Path.Combine(lineFolder, nwcFileName);
                        result.GeneratedFiles.Add(fullNwcPath);
                        result.TotalNwcFiles++;
                    }
                    catch (Exception ex)
                    {
                        string note = $"لاین {line.LineReference} (NWC): {ex.Message}";
                        if (ex.Message.Contains("Navisworks") || ex.GetType().Name.Contains("Navisworks"))
                            note += " (لطفاً افزونه رایگان Autodesk Navisworks NWC Export Utility را نصب فرمایید)";
                        result.Warnings.Add(note);
                    }
                }

                // ۲. خروجی IFC (Open BIM با متریال دقیق Piping System)
                if (config.ExportIfc)
                {
                    progressCallback?.Invoke(index, selectedLines.Count, $"در حال خروجی IFC برای خط {line.LineReference}...");
                    try
                    {
                        var ifcOptions = new IFCExportOptions
                        {
                            FilterViewId = tempView.Id,
                            FileVersion = config.IfcVersion,
                            WallAndColumnSplitting = false,
                            ExportBaseQuantities = true
                        };

                        // فعال‌سازی صدور کامل و دقیق المان‌های نمای ایزوله‌شده جاری در خروجی IFC
                        try
                        {
                            var addOptMethod = typeof(IFCExportOptions).GetMethod("AddOption", new[] { typeof(string), typeof(string) });
                            if (addOptMethod != null)
                            {
                                addOptMethod.Invoke(ifcOptions, new object[] { "VisibleElementsOfCurrentView", "true" });
                                addOptMethod.Invoke(ifcOptions, new object[] { "UseActiveViewGeometry", "true" });
                                addOptMethod.Invoke(ifcOptions, new object[] { "ExportInternalRevitPropertySets", "true" });
                                addOptMethod.Invoke(ifcOptions, new object[] { "ExportIFCCommonPropertySets", "true" });
                                addOptMethod.Invoke(ifcOptions, new object[] { "ExportBaseQuantities", "true" });
                                addOptMethod.Invoke(ifcOptions, new object[] { "UseFamilyAndTypeNameForReference", "true" });
                            }
                        }
                        catch { }

                        string ifcFileName = baseFileName + ".ifc";
                        using (var txIfc = new Transaction(doc, "Piping ISO: Export IFC"))
                        {
                            txIfc.Start();
                            doc.Export(lineFolder, ifcFileName, ifcOptions);
                            txIfc.Commit();
                        }
                        string fullIfcPath = Path.Combine(lineFolder, ifcFileName);
                        result.GeneratedFiles.Add(fullIfcPath);
                        result.TotalIfcFiles++;
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"لاین {line.LineReference} (IFC): {ex.Message}");
                    }
                }

                // ۳. خروجی استاندارد STEP (.stp / CAD با متریال و رنگ Piping System)
                if (config.ExportStep)
                {
                    progressCallback?.Invoke(index, selectedLines.Count, $"در حال خروجی STEP (.stp) برای خط {line.LineReference}...");
                    try
                    {
                        if (sysMaterial == null)
                            sysMaterial = PipingSystemMaterialHelper.ResolvePipingSystemMaterial(doc, line);

                        string stepFileName = baseFileName + ".stp";
                        string fullStepPath = Path.Combine(lineFolder, stepFileName);
                        StepExporter.ExportToStep(doc, allViewElements, fullStepPath, line.LineReference, sysMaterial, tempView);
                        result.GeneratedFiles.Add(fullStepPath);
                        result.TotalStepFiles++;
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"لاین {line.LineReference} (STEP): {ex.Message}");
                    }
                }

                var exportViewIds = new List<ElementId> { tempView.Id };

                // ۴. خروجی سالیدهای دقیق ACIS به فرمت SAT با موتور رسمی رویت
                if (config.ExportSat)
                {
                    progressCallback?.Invoke(index, selectedLines.Count, $"در حال خروجی ACIS SAT (موتور رویت) برای خط {line.LineReference}...");
                    try
                    {
                        var satOptions = new SATExportOptions();
                        doc.Export(lineFolder, baseFileName, exportViewIds, satOptions);
                        string fullSatPath = Path.Combine(lineFolder, baseFileName + ".sat");
                        result.GeneratedFiles.Add(fullSatPath);
                        result.TotalSatFiles++;
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"لاین {line.LineReference} (SAT): {ex.Message}");
                    }
                }

                // ۵. خروجی سالیدهای سه‌بعدی ACIS به فرمت 3D DWG با موتور رویت و رنگ متریال Piping System
                if (config.ExportDwg)
                {
                    progressCallback?.Invoke(index, selectedLines.Count, $"در حال خروجی 3D DWG (موتور رویت) برای خط {line.LineReference}...");
                    try
                    {
                        var dwgOptions = new DWGExportOptions
                        {
                            ExportOfSolids = SolidGeometry.ACIS,
                            Colors = ExportColorMode.TrueColor,
                            FileVersion = ACADVersion.R2018,
                            MergedViews = true
                        };
                        doc.Export(lineFolder, baseFileName, exportViewIds, dwgOptions);
                        string fullDwgPath = Path.Combine(lineFolder, baseFileName + ".dwg");
                        result.GeneratedFiles.Add(fullDwgPath);
                        result.TotalDwgFiles++;
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add($"لاین {line.LineReference} (DWG): {ex.Message}");
                    }
                }

                result.SucceededLines++;

                // پاکسازی نمای موقت سه‌بعدی و بازگردانی متریال‌ها به حالت اولیه (در صورت عدم درخواست ذخیره در مدل)
                using (var tx = new Transaction(doc, "Piping ISO: Cleanup Export"))
                {
                    tx.Start();
                    try
                    {
                        if (tempView.IsValidObject) doc.Delete(tempView.Id);

                        if (!config.PersistMaterialInModel && originalMaterials.Count > 0)
                        {
                            PipingSystemMaterialHelper.RestoreElementsMaterial(doc, originalMaterials);
                        }

                        tx.Commit();
                    }
                    catch { tx.RollBack(); }
                }
            }

            // تولید پروفایل رنگ Navisworks Appearance Profiler XML + تجمیع خودکار فایل .NWD در صورت نصب بودن Navisworks
            if (config.ExportNwc)
            {
                var usedClassColors = new Dictionary<string, LineClassRgb>(StringComparer.OrdinalIgnoreCase);
                foreach (var ln in selectedLines)
                {
                    string cls = string.IsNullOrWhiteSpace(ln.LineClass) ? "UNCLASSIFIED" : ln.LineClass.Trim().ToUpperInvariant();
                    usedClassColors[cls] = LineClassColorManager.ResolveColor(cls, config.LineClassColors);
                }

                string xmlProfilePath = Path.Combine(config.OutputFolder, "Navisworks_LineClass_AppearanceProfiler.xml");
                LineClassColorManager.WriteNavisworksAppearanceProfilerXml(xmlProfilePath, usedClassColors);
                result.AppearanceProfilerXmlPath = xmlProfilePath;

                var nwcFiles = result.GeneratedFiles
                    .Where(f => f.EndsWith(".nwc", StringComparison.OrdinalIgnoreCase) && File.Exists(f))
                    .ToList();

                if (config.CompileCombinedNwd && nwcFiles.Count > 0)
                {
                    string projTitle = SanitizeFileName(string.IsNullOrWhiteSpace(doc.Title) ? "PipingModel" : Path.GetFileNameWithoutExtension(doc.Title));
                    string targetNwd = Path.Combine(config.OutputFolder, projTitle + "_ByLineClass.nwd");
                    string nwdMsg;
                    if (LineClassColorManager.TryCompileToNwdWithNavisworks(nwcFiles, targetNwd, out nwdMsg))
                    {
                        result.CompiledNwdPath = targetNwd;
                        result.GeneratedFiles.Add(targetNwd);
                    }
                }
            }

            return result;
        }

        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "LINE";
            string invalid = new string(Path.GetInvalidFileNameChars()) + ":*?\"<>|/\\";
            foreach (char c in invalid) name = name.Replace(c, '_');
            return name.Trim();
        }
    }

    /// <summary>
    /// فرم گرافیکی مدیریت و اکسپورت تکی و دسته‌ای لاین‌ها به فرمت NWC و IFC
    /// </summary>
    public class LineExporterForm : Form
    {
        private readonly Document _doc;
        private readonly ProjectSettings _st;
        private List<LineExportItem> _allLines = new List<LineExportItem>();
        private Dictionary<string, LineClassRgb> _lineClassColors = LineClassColorManager.LoadSavedColors();

        private DataGridView _grid;
        private TextBox _txtSearch;
        private CheckBox _chkNwc;
        private CheckBox _chkCompileNwd;
        private CheckBox _chkIfc;
        private CheckBox _chkStep;
        private CheckBox _chkSat;
        private CheckBox _chkDwg;
        private ComboBox _cmbIfcVersion;
        private ComboBox _cmbColorMode;
        private CheckBox _chkPersistMaterial;
        private CheckBox _chkInsulation;
        private CheckBox _chkSupports;
        private CheckBox _chkSubfolders;
        private TextBox _txtOutputFolder;
        private Button _btnBrowse;
        private Button _btnExport;
        private ProgressBar _progressBar;
        private Label _lblStatus;

        public LineExporterForm(Document doc, ProjectSettings st)
        {
            _doc = doc;
            _st = st ?? SettingsStore.Load(doc);
            InitializeComponent();
            LoadData();
        }

        private void InitializeComponent()
        {
            Text = "Piping ISO - Export Lines to 3D CAD (SAT, DWG), IFC, NWC & STEP";
            Size = new System.Drawing.Size(980, 710);
            MinimumSize = new System.Drawing.Size(860, 580);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9F);
            BackColor = Color.FromArgb(248, 250, 252);
            ForeColor = Color.FromArgb(15, 23, 42);

            // نوار بالایی (Header)
            var pnlHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                BackColor = Color.FromArgb(15, 23, 42),
                Padding = new Padding(20, 10, 20, 10)
            };
            pnlHeader.Paint += (s, e) =>
            {
                using (var p = new Pen(Color.FromArgb(14, 165, 233), 3))
                    e.Graphics.DrawLine(p, 0, pnlHeader.Height - 2, pnlHeader.Width, pnlHeader.Height - 2);
            };
            var lblTitle = new Label
            {
                Text = "خروجی مجزای لاین‌های لوله‌کشی (Export Lines: SAT, DWG, NWC/NWD, IFC & STEP)",
                Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold),
                ForeColor = Color.White,
                AutoSize = true,
                Location = new Point(16, 10)
            };
            var lblSub = new Label
            {
                Text = "استخراج سالیدهای دقیق با موتور نیتیو رویت (ACIS 3D SAT & 3D Solid DWG) به همراه Navisworks (NWC/NWD)، IFC و STEP با رنگ‌بندی بر اساس کلاس خط",
                Font = new Font("Segoe UI", 8.5F),
                ForeColor = Color.FromArgb(148, 163, 184),
                AutoSize = true,
                Location = new Point(18, 36)
            };
            pnlHeader.Controls.AddRange(new Control[] { lblTitle, lblSub });

            // نوار فیلتر و جستجو
            var pnlSearch = new Panel
            {
                Dock = DockStyle.Top,
                Height = 44,
                BackColor = Color.White,
                Padding = new Padding(16, 8, 16, 8)
            };
            var lblSearch = new Label { Text = "جستجو:", AutoSize = true, Location = new Point(16, 12), Font = new Font("Segoe UI Semibold", 8.8F, FontStyle.Bold) };
            _txtSearch = new TextBox { Location = new Point(74, 9), Width = 246 };
            _txtSearch.TextChanged += (s, e) => FilterGrid();

            var btnSelectAll = new Button { Text = "انتخاب همه", Location = new Point(332, 8), Width = 92, Height = 28 };
            VfrBrandingBar.StyleSecondaryButton(btnSelectAll);
            btnSelectAll.Click += (s, e) => SetAllSelection(true);

            var btnDeselectAll = new Button { Text = "عدم انتخاب", Location = new Point(430, 8), Width = 92, Height = 28 };
            VfrBrandingBar.StyleSecondaryButton(btnDeselectAll);
            btnDeselectAll.Click += (s, e) => SetAllSelection(false);

            var btnLineClassColors = new Button
            {
                Text = "■ تنظیم رنگ کلاس خطوط (Line Class Colors - NWC/NWD)",
                Location = new Point(534, 7),
                Width = 352,
                Height = 30
            };
            VfrBrandingBar.StyleModernButton(btnLineClassColors, VfrBrandingBar.AccentBlue, Color.White, true);
            btnLineClassColors.Click += (s, e) => OpenLineClassColorsDialog();

            pnlSearch.Controls.AddRange(new Control[] { lblSearch, _txtSearch, btnSelectAll, btnDeselectAll, btnLineClassColors });

            // جدول لاین‌ها (Grid)
            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.None,
                CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                GridColor = Color.FromArgb(226, 232, 240),
                EnableHeadersVisualStyles = false,
                RowTemplate = { Height = 28 }
            };
            _grid.ColumnHeadersHeight = 32;
            _grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(30, 41, 59),
                ForeColor = Color.White,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                Padding = new Padding(4, 0, 0, 0)
            };
            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                new DataGridViewCheckBoxColumn { Name = "ColSelect", HeaderText = "انتخاب", Width = 52 },
                new DataGridViewTextBoxColumn { Name = "ColLine", HeaderText = "شماره لاین (Line Number)", Width = 205, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "ColClass", HeaderText = "کلاس خط (Line Class)", Width = 115, ReadOnly = false },
                new DataGridViewButtonColumn { Name = "ColColor", HeaderText = "رنگ NWC/NWD", Width = 105, FlatStyle = FlatStyle.Popup },
                new DataGridViewTextBoxColumn { Name = "ColSystem", HeaderText = "سیستم (System)", Width = 150, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "ColPipes", HeaderText = "شاخه لوله", Width = 72, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "ColFittings", HeaderText = "اتصالات", Width = 72, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "ColValves", HeaderText = "شیرآلات", Width = 72, ReadOnly = true },
                new DataGridViewTextBoxColumn { Name = "ColSize", HeaderText = "محدوده سایز", Width = 115, ReadOnly = true }
            });
            _grid.CellFormatting += OnLineGridCellFormatting;
            _grid.CellClick += OnLineGridCellClick;
            _grid.CellEndEdit += OnLineGridCellEndEdit;

            // پنل پایینی تنظیمات و دکمه خروجی
            var pnlBottom = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 185,
                BackColor = Color.White,
                Padding = new Padding(20, 12, 20, 12)
            };

            // سطر اول فرمت‌های خروجی و تنظیمات
            _chkSat = new CheckBox { Text = "3D SAT", Checked = true, AutoSize = true, Location = new Point(20, 12), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = Color.FromArgb(16, 120, 50) };
            _chkDwg = new CheckBox { Text = "3D DWG", Checked = true, AutoSize = true, Location = new Point(105, 12), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold) };
            _chkNwc = new CheckBox { Text = "NWC (Navisworks)", Checked = true, AutoSize = true, Location = new Point(195, 12), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = Color.FromArgb(37, 99, 235) };
            _chkCompileNwd = new CheckBox { Text = "ساخت تجمیعی .NWD", Checked = true, AutoSize = true, Location = new Point(340, 12), Font = new Font("Segoe UI Semibold", 8.8F, FontStyle.Bold), ForeColor = Color.FromArgb(147, 51, 234) };
            _chkIfc = new CheckBox { Text = "IFC", Checked = true, AutoSize = true, Location = new Point(485, 12), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold) };
            _chkStep = new CheckBox { Text = "STEP (.stp)", Checked = false, AutoSize = true, Location = new Point(540, 12), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold) };

            var lblIfcVer = new Label { Text = "IFC:", AutoSize = true, Location = new Point(645, 14) };
            _cmbIfcVersion = new ComboBox { Location = new Point(678, 10), Width = 145, DropDownStyle = ComboBoxStyle.DropDownList };
            _cmbIfcVersion.Items.AddRange(new object[] { "IFC 2x3 (Coordination)", "IFC 4 (Design Transfer)" });
            _cmbIfcVersion.SelectedIndex = 0;

            // سطر دوم حالت رنگ‌بندی (کلاس خط / Piping System) و عایق‌ها
            var lblColMode = new Label
            {
                Text = "رنگ‌بندی خروجی NWC / NWD:",
                AutoSize = true,
                Location = new Point(20, 46),
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(3, 105, 161)
            };
            _cmbColorMode = new ComboBox
            {
                Location = new Point(210, 42),
                Width = 235,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Font = new Font("Segoe UI Semibold", 8.8F, FontStyle.Bold)
            };
            _cmbColorMode.Items.AddRange(new object[]
            {
                "بر اساس کلاس خط (Line Class / Spec)",
                "بر اساس Piping System رویت",
                "بدون تغییر رنگ (رنگ فعلی مدل)"
            });
            _cmbColorMode.SelectedIndex = 0;

            _chkPersistMaterial = new CheckBox { Text = "ذخیره رنگ در رویت", Checked = false, AutoSize = true, Location = new Point(458, 44) };
            _chkInsulation = new CheckBox { Text = "عایق‌ها", Checked = true, AutoSize = true, Location = new Point(595, 44) };
            _chkSupports = new CheckBox { Text = "ساپورت‌ها", Checked = true, AutoSize = true, Location = new Point(668, 44) };
            _chkSubfolders = new CheckBox { Text = "پوشه مجزا هر لاین", Checked = false, AutoSize = true, Location = new Point(752, 44) };

            // سطر سوم مسیر ذخیره
            var lblFolder = new Label { Text = "پوشه ذخیره خروجی:", AutoSize = true, Location = new Point(20, 78) };
            _txtOutputFolder = new TextBox { Location = new Point(135, 75), Width = 560, ReadOnly = true };
            _btnBrowse = new Button { Text = "انتخاب مسیر...", Location = new Point(705, 74), Width = 100, Height = 26 };
            _btnBrowse.Click += (s, e) => BrowseFolder();

            // Progress bar و وضعیت
            _progressBar = new ProgressBar { Location = new Point(20, 114), Width = 675, Height = 14, Visible = false };
            _lblStatus = new Label { Text = "آماده استخراج لاین‌ها.", AutoSize = true, Location = new Point(20, 134), ForeColor = Color.FromArgb(100, 116, 139) };

            _btnExport = new Button
            {
                Text = "» استخراج لاین‌ها",
                Location = new Point(705, 110),
                Width = 190,
                Height = 44,
                Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold)
            };
            VfrBrandingBar.StyleModernButton(_btnExport, VfrBrandingBar.AccentGreen, Color.White, true);
            _btnExport.Click += (s, e) => ExecuteExport();

            pnlBottom.Controls.AddRange(new Control[]
            {
                _chkSat, _chkDwg, _chkNwc, _chkCompileNwd, _chkIfc, _chkStep, lblIfcVer, _cmbIfcVersion,
                lblColMode, _cmbColorMode, _chkPersistMaterial, _chkInsulation, _chkSupports, _chkSubfolders,
                lblFolder, _txtOutputFolder, _btnBrowse,
                _progressBar, _lblStatus, _btnExport
            });

            var sponsorBar = VfrBrandingBar.CreateSponsorFooterBar();

            Controls.Add(_grid);
            Controls.Add(pnlSearch);
            Controls.Add(pnlBottom);
            Controls.Add(sponsorBar);
            Controls.Add(pnlHeader);

            // مسیر پیش‌فرض خروجی (Desktop\Piping_ISO_Exports یا آخرین مسیر ذخیره‌شده)
            string defaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Piping_ISO_Exports");
            _txtOutputFolder.Text = defaultDir;
        }

        private void LoadData()
        {
            _allLines = LineModelExporter.ScanPipingLines(_doc, _st);
            foreach (var l in _allLines)
            {
                string cls = string.IsNullOrWhiteSpace(l.LineClass) ? "UNCLASSIFIED" : l.LineClass.Trim().ToUpperInvariant();
                if (!_lineClassColors.ContainsKey(cls))
                    _lineClassColors[cls] = LineClassColorManager.ResolveColor(cls, _lineClassColors);
            }
            _grid.CellValueChanged += (s, e) =>
            {
                if (e.RowIndex >= 0 && e.ColumnIndex == 0)
                {
                    bool chk = Convert.ToBoolean(_grid.Rows[e.RowIndex].Cells[0].Value);
                    if (_grid.Rows[e.RowIndex].Tag is LineExportItem item)
                        item.IsSelected = chk;
                }
            };
            FilterGrid();
        }

        private void FilterGrid()
        {
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            _grid.Rows.Clear();

            foreach (var line in _allLines)
            {
                if (!string.IsNullOrEmpty(q))
                {
                    bool match = (line.LineReference ?? "").ToLowerInvariant().Contains(q) ||
                                 (line.LineClass ?? "").ToLowerInvariant().Contains(q) ||
                                 (line.SystemName ?? "").ToLowerInvariant().Contains(q);
                    if (!match) continue;
                }

                string cls = string.IsNullOrWhiteSpace(line.LineClass) ? "UNCLASSIFIED" : line.LineClass.Trim().ToUpperInvariant();
                LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, _lineClassColors);

                int rowIdx = _grid.Rows.Add(
                    line.IsSelected,
                    line.LineReference,
                    cls,
                    rgb.ToHex(),
                    line.SystemName ?? "-",
                    line.PipeCount,
                    line.FittingCount,
                    line.AccessoryCount,
                    line.DiameterRangeText
                );
                _grid.Rows[rowIdx].Tag = line;
            }
        }

        private void OnLineGridCellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 3) return;
            if (!(_grid.Rows[e.RowIndex].Tag is LineExportItem line)) return;
            string cls = string.IsNullOrWhiteSpace(line.LineClass) ? "UNCLASSIFIED" : line.LineClass.Trim().ToUpperInvariant();
            LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, _lineClassColors);
            Color bg = Color.FromArgb(rgb.R, rgb.G, rgb.B);
            double lum = 0.299 * rgb.R + 0.587 * rgb.G + 0.114 * rgb.B;
            e.CellStyle.BackColor = bg;
            e.CellStyle.ForeColor = lum > 145 ? Color.Black : Color.White;
            e.CellStyle.SelectionBackColor = bg;
            e.CellStyle.SelectionForeColor = e.CellStyle.ForeColor;
        }

        private void OnLineGridCellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 3) return;
            if (!(_grid.Rows[e.RowIndex].Tag is LineExportItem line)) return;
            string cls = string.IsNullOrWhiteSpace(line.LineClass) ? "UNCLASSIFIED" : line.LineClass.Trim().ToUpperInvariant();
            LineClassRgb cur = LineClassColorManager.ResolveColor(cls, _lineClassColors);

            using (var cd = new ColorDialog { FullOpen = true, Color = Color.FromArgb(cur.R, cur.G, cur.B) })
            {
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    var next = new LineClassRgb(cd.Color.R, cd.Color.G, cd.Color.B);
                    _lineClassColors[cls] = next;
                    LineClassColorManager.SaveColors(_lineClassColors);
                    FilterGrid();
                }
            }
        }

        private void OnLineGridCellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 2) return;
            if (!(_grid.Rows[e.RowIndex].Tag is LineExportItem line)) return;
            string edited = Convert.ToString(_grid.Rows[e.RowIndex].Cells[2].Value ?? "").Trim().ToUpperInvariant();
            if (string.IsNullOrEmpty(edited)) edited = "UNCLASSIFIED";
            line.LineClass = edited;
            if (!_lineClassColors.ContainsKey(edited))
                _lineClassColors[edited] = LineClassColorManager.ResolveColor(edited, _lineClassColors);
            _grid.Rows[e.RowIndex].Cells[3].Value = _lineClassColors[edited].ToHex();
            _grid.InvalidateRow(e.RowIndex);
        }

        private void OpenLineClassColorsDialog()
        {
            var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var l in _allLines)
            {
                string cls = string.IsNullOrWhiteSpace(l.LineClass) ? "UNCLASSIFIED" : l.LineClass.Trim().ToUpperInvariant();
                int c;
                counts.TryGetValue(cls, out c);
                counts[cls] = c + 1;
            }

            using (var dlg = new LineClassColorForm(counts, _lineClassColors, null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _lineClassColors = new Dictionary<string, LineClassRgb>(dlg.ColorMap, StringComparer.OrdinalIgnoreCase);
                    FilterGrid();
                }
            }
        }

        private void SetAllSelection(bool selected)
        {
            foreach (DataGridViewRow row in _grid.Rows)
            {
                row.Cells[0].Value = selected;
                if (row.Tag is LineExportItem item)
                    item.IsSelected = selected;
            }
        }

        private void BrowseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "مسیر ذخیره فایل‌های خروجی NWC، IFC و STEP را انتخاب فرمایید:";
                if (!string.IsNullOrEmpty(_txtOutputFolder.Text) && Directory.Exists(_txtOutputFolder.Text))
                    dlg.SelectedPath = _txtOutputFolder.Text;

                if (dlg.ShowDialog() == DialogResult.OK)
                {
                    _txtOutputFolder.Text = dlg.SelectedPath;
                }
            }
        }

        private void ExecuteExport()
        {
            var selected = _allLines.Where(x => x.IsSelected).ToList();
            if (selected.Count == 0)
            {
                MessageBox.Show("هیچ لاینی برای خروجی انتخاب نشده است.\nلطفاً حداقل یک لاین را تیک بزنید.", "Piping ISO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (!_chkNwc.Checked && !_chkIfc.Checked && !_chkStep.Checked && !_chkSat.Checked && !_chkDwg.Checked)
            {
                MessageBox.Show("لطفاً حداقل یکی از فرمت‌های خروجی (SAT, DWG, NWC, IFC, STEP) را انتخاب فرمایید.", "Piping ISO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string outDir = _txtOutputFolder.Text.Trim();
            if (string.IsNullOrEmpty(outDir))
            {
                MessageBox.Show("لطفاً پوشه ذخیره خروجی را مشخص فرمایید.", "Piping ISO", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            LineExportColorMode colorMode = _cmbColorMode.SelectedIndex == 1
                ? LineExportColorMode.ByPipingSystem
                : (_cmbColorMode.SelectedIndex == 2 ? LineExportColorMode.None : LineExportColorMode.ByLineClass);

            var cfg = new LineExportConfig
            {
                ExportNwc = _chkNwc.Checked,
                CompileCombinedNwd = _chkCompileNwd.Checked,
                ExportIfc = _chkIfc.Checked,
                ExportStep = _chkStep.Checked,
                ExportSat = _chkSat.Checked,
                ExportDwg = _chkDwg.Checked,
                ApplyPipingSystemMaterial = (colorMode != LineExportColorMode.None),
                ColorMode = colorMode,
                LineClassColors = new Dictionary<string, LineClassRgb>(_lineClassColors, StringComparer.OrdinalIgnoreCase),
                PersistMaterialInModel = _chkPersistMaterial.Checked,
                OutputFolder = outDir,
                IfcVersion = _cmbIfcVersion.SelectedIndex == 1 ? IFCVersion.IFC4 : IFCVersion.IFC2x3,
                IncludeInsulation = _chkInsulation.Checked,
                IncludeSupports = _chkSupports.Checked,
                SeparateSubfolders = _chkSubfolders.Checked,
                UseSharedCoordinates = true
            };

            _btnExport.Enabled = false;
            _progressBar.Visible = true;
            _progressBar.Value = 0;
            _progressBar.Maximum = selected.Count;

            Cursor = Cursors.WaitCursor;

            try
            {
                var exportResult = LineModelExporter.ExportLines(_doc, selected, cfg, (idx, total, status) =>
                {
                    _progressBar.Value = Math.Min(idx, total);
                    _lblStatus.Text = $"[{idx} / {total}]  {status}";
                    Application.DoEvents();
                });

                _lblStatus.Text = $"خروجی تکمیل شد: {exportResult.SucceededLines} لاین ({exportResult.TotalSatFiles} SAT, {exportResult.TotalDwgFiles} DWG, {exportResult.TotalNwcFiles} NWC, {exportResult.TotalIfcFiles} IFC, {exportResult.TotalStepFiles} STEP)";

                string colorSummary = cfg.ColorMode == LineExportColorMode.ByLineClass
                    ? "بر اساس کلاس خط (Line Class / Spec) ✓"
                    : (cfg.ColorMode == LineExportColorMode.ByPipingSystem ? "بر اساس Piping System ✓" : "بدون تغییر");

                string msg = $"✅ عملیات استخراج لاین‌ها با موتور رویت و فرمت‌های سه‌بعدی پایان یافت.\n\n" +
                             $"• تعداد لاین‌های پردازش‌شده: {exportResult.SucceededLines} از {selected.Count}\n" +
                             $"• فایل‌های سه‌بعدی 3D ACIS SAT (موتور رویت): {exportResult.TotalSatFiles} عدد\n" +
                             $"• فایل‌های سه‌بعدی 3D Solid DWG: {exportResult.TotalDwgFiles} عدد\n" +
                             $"• فایل‌های Navisworks (NWC): {exportResult.TotalNwcFiles} عدد\n" +
                             (!string.IsNullOrEmpty(exportResult.CompiledNwdPath) ? $"• فایل یکپارچه Navisworks (.NWD): ساخته شد ✓\n" : "") +
                             $"• فایل‌های Open BIM (IFC): {exportResult.TotalIfcFiles} عدد\n" +
                             $"• فایل‌های سه‌بعدی STEP (.stp): {exportResult.TotalStepFiles} عدد\n" +
                             $"• حالت رنگ‌بندی: {colorSummary}\n" +
                             $"• مسیر ذخیره: {outDir}\n";

                if (exportResult.Warnings.Count > 0)
                {
                    msg += $"\n⚠️ نکات و هشدارها:\n" + string.Join("\n", exportResult.Warnings.Take(4));
                }

                var dlgRes = MessageBox.Show(msg + "\n\nآیا مایلید پوشه خروجی باز شود؟", "Piping ISO - Export Completed", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (dlgRes == DialogResult.Yes)
                {
                    try { Process.Start(new ProcessStartInfo { FileName = outDir, UseShellExecute = true }); } catch { }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("خطا در حین فرآیند خروجی: " + ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                _btnExport.Enabled = true;
                _progressBar.Visible = false;
                Cursor = Cursors.Default;
            }
        }
    }

    /// <summary>
    /// دستور فعال‌سازی از ریبون رویت
    /// </summary>
    [Transaction(TransactionMode.Manual)]
    public class ExportNwcIfcCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData data, ref string message, ElementSet elements)
        {
            UIDocument uidoc = data.Application.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null) return Result.Cancelled;
            Document doc = uidoc.Document;

            try
            {
                var st = SettingsStore.Load(doc);
                using (var form = new LineExporterForm(doc, st))
                {
                    form.ShowDialog();
                }
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
