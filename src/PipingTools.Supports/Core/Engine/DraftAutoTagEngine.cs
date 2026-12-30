using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using VfrPipeSupport.Core.Data;

namespace VfrPipeSupport.Core.Engine
{
    public enum DraftTagTargetKind
    {
        Pipe = 0,
        Equipment = 1,
        Valve = 2
    }

    public enum DraftLeaderStyle
    {
        AngledHorizontal = 0,
        HorizontalAngled = 1,
        Straight = 2,
        NoLeaderInline = 3
    }

    public enum DraftTerminatorStyle
    {
        Arrow = 0,
        Dot = 1,
        Slash = 2,
        None = 3
    }

    public enum DraftPipeTagFormat
    {
        LineNameOnly = 0,
        SizeLineAndSpec = 1,
        LineAndBopElevation = 2,
        LineAndClElevation = 3,
        CustomFormula = 4
    }

    public enum DraftEquipTagFormat
    {
        EquipNameOnly = 0,
        EquipNameAndDescription = 1,
        EquipNameAndCoords = 2,
        CustomFormula = 3
    }

    public enum DraftValveTagFormat
    {
        ValveNameOnly = 0,
        ValveNameAndSize = 1,
        ValveSpecAndSize = 2,
        CustomFormula = 3
    }

    public sealed class DraftViewInfo
    {
        public string ViewRef { get; set; }
        public string ViewName { get; set; }
        public string Title { get; set; }
        public double ScaleDenom { get; set; }
        public string LookDirection { get; set; }
        public double PaperWidthMm { get; set; }
        public double PaperHeightMm { get; set; }
        public bool HasLimits { get; set; }
        public double MinE { get; set; }
        public double MinN { get; set; }
        public double MinU { get; set; }
        public double MaxE { get; set; }
        public double MaxN { get; set; }
        public double MaxU { get; set; }

        public DraftViewInfo()
        {
            ViewRef = "";
            ViewName = "/VIEW-1";
            Title = "";
            ScaleDenom = 50.0;
            LookDirection = "D";
            PaperWidthMm = 500.0;
            PaperHeightMm = 400.0;
        }

        public override string ToString()
        {
            string t = string.IsNullOrEmpty(Title) ? "" : (" (" + Title + ")");
            return string.Format(CultureInfo.InvariantCulture, "{0}{1}  [1:{2:0} | Dir {3}]",
                ViewName, t, ScaleDenom > 0 ? ScaleDenom : 50, LookDirection);
        }
    }

    public sealed class DraftTaggableItem
    {
        public bool Selected { get; set; }
        public DraftTagTargetKind Kind { get; set; }
        /// <summary>Exact DBREF or PDMS name to attach GLAB ON (e.g. BRAN/TUBI component ref, EQUI ref, or VALV ref).</summary>
        public string AttachDesignRef { get; set; }
        public string DisplayName { get; set; }
        public string OwnerPipeName { get; set; }
        public string LineClass { get; set; }
        public double NominalBoreMm { get; set; }
        public string NpsText { get; set; }
        public double PipeOdMm { get; set; }
        public double WorldE { get; set; }
        public double WorldN { get; set; }
        public double WorldU { get; set; }
        public string Description { get; set; }
        public string SprefName { get; set; }

        // Computed 2D relative offset (mm on sheet) & formatted preview text
        public double OffsetDxMm { get; set; }
        public double OffsetDyMm { get; set; }
        public string PreviewTagText { get; set; }

        public DraftTaggableItem()
        {
            Selected = true;
            AttachDesignRef = "";
            DisplayName = "";
            OwnerPipeName = "";
            LineClass = "";
            NpsText = "";
            Description = "";
            SprefName = "";
            PreviewTagText = "";
        }

        public string CategoryLabel
        {
            get
            {
                if (Kind == DraftTagTargetKind.Equipment) return "Equipment (تجهیز)";
                if (Kind == DraftTagTargetKind.Valve) return "Valve (شیرآلات)";
                return "Pipe (لوله)";
            }
        }
    }

    public sealed class DraftTagSettings
    {
        public bool IncludePipes { get; set; }
        public bool IncludeEquipment { get; set; }
        public bool IncludeValves { get; set; }

        public DraftPipeTagFormat PipeFormat { get; set; }
        public DraftEquipTagFormat EquipFormat { get; set; }
        public DraftValveTagFormat ValveFormat { get; set; }

        public string CustomPipeFormula { get; set; }
        public string CustomEquipFormula { get; set; }
        public string CustomValveFormula { get; set; }

        public double PipeTextHeightMm { get; set; }
        public double EquipTextHeightMm { get; set; }
        public double ValveTextHeightMm { get; set; }

        public bool BoxPipeTags { get; set; }
        public bool BoxEquipTags { get; set; }
        public bool BoxValveTags { get; set; }
        public bool BlankBackground { get; set; }

        public DraftLeaderStyle LeaderStyle { get; set; }
        public DraftTerminatorStyle Terminator { get; set; }
        public double LeaderAngleDeg { get; set; }
        public double BaseLeaderLengthMm { get; set; }
        public bool ReplaceExistingCategoryLayer { get; set; }

        public DraftTagSettings()
        {
            IncludePipes = true;
            IncludeEquipment = true;
            IncludeValves = true;

            PipeFormat = DraftPipeTagFormat.LineNameOnly;
            EquipFormat = DraftEquipTagFormat.EquipNameOnly;
            ValveFormat = DraftValveTagFormat.ValveNameAndSize;

            CustomPipeFormula = "#NAME(C2:)";
            CustomEquipFormula = "#NAME(C2:)#/#DESC";
            CustomValveFormula = "#NAME(C2:)";

            PipeTextHeightMm = 2.5;
            EquipTextHeightMm = 3.2;
            ValveTextHeightMm = 2.2;

            BoxPipeTags = false;
            BoxEquipTags = true;
            BoxValveTags = true;
            BlankBackground = true;

            LeaderStyle = DraftLeaderStyle.AngledHorizontal;
            Terminator = DraftTerminatorStyle.Arrow;
            LeaderAngleDeg = 45.0;
            BaseLeaderLengthMm = 14.0;
            ReplaceExistingCategoryLayer = true;
        }
    }

    /// <summary>
    /// Smart Collision-Free 2D Auto-Tagging &amp; Native GLAB Macro Engine for AVEVA PDMS 12.1 SP4 DRAFT &amp; AVEVA E3D 2.10/3.1 DRAW.
    /// Automatically formats, lays out without overlap, and generates associative intelligent labels for Pipes, Equipment, and Valves.
    /// </summary>
    public static class DraftAutoTagEngine
    {
        private struct Rect2D
        {
            public double MinX, MinY, MaxX, MaxY;

            public Rect2D(double minX, double minY, double maxX, double maxY)
            {
                MinX = minX;
                MinY = minY;
                MaxX = maxX;
                MaxY = maxY;
            }

            public bool Intersects(Rect2D other, double margin)
            {
                return !(MaxX + margin < other.MinX ||
                         MinX - margin > other.MaxX ||
                         MaxY + margin < other.MinY ||
                         MinY - margin > other.MaxY);
            }
        }

        private static readonly double[] CandidateAnglesDeg = new[]
        {
            45.0, 135.0, -45.0, -135.0,
            30.0, 150.0, -30.0, -150.0,
            60.0, 120.0, -60.0, -120.0,
            18.0, 162.0, 75.0, -75.0
        };

        private static readonly double[] CandidateRadiusMults = new[] { 1.0, 1.55, 2.15, 2.85, 3.6 };

        public static string FormatItemTag(DraftTaggableItem item, DraftTagSettings cfg)
        {
            if (item == null) return "";
            if (cfg == null) cfg = new DraftTagSettings();

            string cleanName = CleanShortName(item.DisplayName);
            string pipeLine = !string.IsNullOrEmpty(item.OwnerPipeName) ? CleanShortName(item.OwnerPipeName) : cleanName;
            string nps = ResolveNpsLabel(item);

            if (item.Kind == DraftTagTargetKind.Pipe)
            {
                double od = item.PipeOdMm > 5.0
                    ? item.PipeOdMm
                    : (item.NominalBoreMm > 1.0 ? PipeSizeTable.FromBoreMm(item.NominalBoreMm).OdMm : 114.3);
                double bopM = (item.WorldU - od * 0.5) / 1000.0;
                double clM = item.WorldU / 1000.0;

                switch (cfg.PipeFormat)
                {
                    case DraftPipeTagFormat.SizeLineAndSpec:
                        {
                            string specPart = !string.IsNullOrEmpty(item.LineClass) && item.LineClass != "UNCLASSIFIED"
                                ? (" [" + item.LineClass + "]")
                                : "";
                            if (!string.IsNullOrEmpty(nps) && !pipeLine.StartsWith(nps, StringComparison.OrdinalIgnoreCase))
                                return nps + "-" + pipeLine + specPart;
                            return pipeLine + specPart;
                        }
                    case DraftPipeTagFormat.LineAndBopElevation:
                        return string.Format(CultureInfo.InvariantCulture, "{0}#/BOP EL. {1:+0.000;-0.000;0.000}", pipeLine, bopM);

                    case DraftPipeTagFormat.LineAndClElevation:
                        return string.Format(CultureInfo.InvariantCulture, "{0}#/CL EL. {1:+0.000;-0.000;0.000}", pipeLine, clM);

                    case DraftPipeTagFormat.CustomFormula:
                        return string.IsNullOrEmpty(cfg.CustomPipeFormula) ? pipeLine : ExpandCustomTokens(cfg.CustomPipeFormula, item, pipeLine, nps);

                    default:
                        return pipeLine;
                }
            }

            if (item.Kind == DraftTagTargetKind.Equipment)
            {
                switch (cfg.EquipFormat)
                {
                    case DraftEquipTagFormat.EquipNameAndDescription:
                        if (!string.IsNullOrEmpty(item.Description))
                            return cleanName + "#/" + Truncate(item.Description.Trim(), 34);
                        return cleanName;

                    case DraftEquipTagFormat.EquipNameAndCoords:
                        return string.Format(CultureInfo.InvariantCulture, "{0}#/E {1:0} / N {2:0}",
                            cleanName, item.WorldE, item.WorldN);

                    case DraftEquipTagFormat.CustomFormula:
                        return string.IsNullOrEmpty(cfg.CustomEquipFormula) ? cleanName : ExpandCustomTokens(cfg.CustomEquipFormula, item, cleanName, nps);

                    default:
                        return cleanName;
                }
            }

            // Valve / Instrument
            string valveLabel = DeriveReadableValveTag(item, cleanName);
            switch (cfg.ValveFormat)
            {
                case DraftValveTagFormat.ValveNameOnly:
                    return valveLabel;

                case DraftValveTagFormat.ValveSpecAndSize:
                    {
                        string sp = CleanShortName(item.SprefName);
                        if (string.IsNullOrEmpty(sp)) sp = valveLabel;
                        return !string.IsNullOrEmpty(nps) ? (sp + " (" + nps + ")") : sp;
                    }
                case DraftValveTagFormat.CustomFormula:
                    return string.IsNullOrEmpty(cfg.CustomValveFormula) ? valveLabel : ExpandCustomTokens(cfg.CustomValveFormula, item, valveLabel, nps);

                default: // ValveNameAndSize
                    return !string.IsNullOrEmpty(nps) ? (valveLabel + " (" + nps + ")") : valveLabel;
            }
        }

        private static string DeriveReadableValveTag(DraftTaggableItem item, string cleanName)
        {
            // Named valve (e.g. /XV-101, /HV-204A) -> use exact tag name
            if (!string.IsNullOrEmpty(cleanName) &&
                !cleanName.StartsWith("VALV ", StringComparison.OrdinalIgnoreCase) &&
                !cleanName.StartsWith("=", StringComparison.Ordinal))
            {
                return cleanName;
            }

            // Unnamed catalog valve -> extract concise valve code from SPREF or DESC (e.g. "/A1P/GV150:100" -> "GV150")
            if (!string.IsNullOrEmpty(item.Description))
            {
                string d = Truncate(item.Description.Trim(), 20);
                if (!string.IsNullOrEmpty(d)) return d;
            }
            if (!string.IsNullOrEmpty(item.SprefName))
            {
                string sp = item.SprefName.Trim().TrimStart('/');
                int slash = sp.LastIndexOf('/');
                if (slash >= 0 && slash + 1 < sp.Length) sp = sp.Substring(slash + 1);
                int colon = sp.IndexOf(':');
                if (colon > 0) sp = sp.Substring(0, colon);
                if (!string.IsNullOrEmpty(sp)) return "VALV-" + sp;
            }
            return "VALV";
        }

        private static string ExpandCustomTokens(string formula, DraftTaggableItem item, string defaultName, string nps)
        {
            // Keep native AVEVA intelligent hash expressions (#NAME, #POS, etc.) intact unless user used {TOKEN} placeholders
            string res = formula.Trim();
            res = res.Replace("{NAME}", defaultName)
                     .Replace("{LINE}", !string.IsNullOrEmpty(item.OwnerPipeName) ? CleanShortName(item.OwnerPipeName) : defaultName)
                     .Replace("{SIZE}", nps ?? "")
                     .Replace("{SPEC}", item.LineClass ?? "")
                     .Replace("{DESC}", item.Description ?? "");
            return Truncate(res, 118);
        }

        /// <summary>
        /// Projects 3D elements onto the Draft/Draw View 2D coordinate plane and assigns collision-free
        /// relative sheet offsets (OffsetDxMm, OffsetDyMm) so Pipe, Equipment, and Valve tags do not overlap.
        /// </summary>
        public static void ComputeNonOverlappingLayout(
            IList<DraftTaggableItem> items,
            DraftViewInfo view,
            DraftTagSettings settings)
        {
            if (items == null || items.Count == 0) return;
            if (view == null) view = new DraftViewInfo();
            if (settings == null) settings = new DraftTagSettings();

            double scale = view.ScaleDenom > 0.1 ? view.ScaleDenom : 50.0;
            var occupied = new List<Rect2D>(items.Count * 2);

            // Reserve small anchor keep-out boxes around every visible item's 2D projected point so labels don't cover valve symbols
            var projectedPts = new double[items.Count][];
            for (int i = 0; i < items.Count; i++)
            {
                DraftTaggableItem it = items[i];
                it.PreviewTagText = FormatItemTag(it, settings);

                double px, py;
                ProjectWorldToView2DMm(it.WorldE, it.WorldN, it.WorldU, view.LookDirection, scale, out px, out py);
                projectedPts[i] = new[] { px, py };

                double rKeep = it.Kind == DraftTagTargetKind.Equipment ? 5.0 : 2.2;
                occupied.Add(new Rect2D(px - rKeep, py - rKeep, px + rKeep, py + rKeep));
            }

            // Place Equipment tags first (largest visual priority), then Valves, then Pipes
            var order = new List<int>(items.Count);
            for (int i = 0; i < items.Count; i++) if (items[i].Selected && items[i].Kind == DraftTagTargetKind.Equipment) order.Add(i);
            for (int i = 0; i < items.Count; i++) if (items[i].Selected && items[i].Kind == DraftTagTargetKind.Valve) order.Add(i);
            for (int i = 0; i < items.Count; i++) if (items[i].Selected && items[i].Kind == DraftTagTargetKind.Pipe) order.Add(i);

            foreach (int idx in order)
            {
                DraftTaggableItem it = items[idx];
                double ax = projectedPts[idx][0];
                double ay = projectedPts[idx][1];

                double ch = GetTextHeightForKind(it.Kind, settings);
                double boxW, boxH;
                EstimateTagBoxSizeMm(it.PreviewTagText, ch, IsBoxedForKind(it.Kind, settings), out boxW, out boxH);

                if (settings.LeaderStyle == DraftLeaderStyle.NoLeaderInline && it.Kind == DraftTagTargetKind.Pipe)
                {
                    it.OffsetDxMm = 0.0;
                    it.OffsetDyMm = ch * 0.85;
                    occupied.Add(new Rect2D(ax - boxW * 0.5, ay + it.OffsetDyMm - boxH * 0.5, ax + boxW * 0.5, ay + it.OffsetDyMm + boxH * 0.5));
                    continue;
                }

                double baseR = Math.Max(6.0, settings.BaseLeaderLengthMm);
                if (it.Kind == DraftTagTargetKind.Equipment) baseR *= 1.25;

                double bestDx = baseR * 0.75;
                double bestDy = baseR * 0.75;
                Rect2D bestRect = MakeCandidateRect(ax, ay, bestDx, bestDy, boxW, boxH);
                bool placedClean = false;

                for (int ri = 0; ri < CandidateRadiusMults.Length && !placedClean; ri++)
                {
                    double rad = baseR * CandidateRadiusMults[ri];
                    for (int ai = 0; ai < CandidateAnglesDeg.Length; ai++)
                    {
                        // Offset starting angle slightly by index so neighboring parallel pipes stagger neatly in a staircase!
                        double angDeg = CandidateAnglesDeg[(ai + (idx % 4)) % CandidateAnglesDeg.Length];
                        double angRad = angDeg * Math.PI / 180.0;
                        double dx = Math.Round(rad * Math.Cos(angRad), 1);
                        double dy = Math.Round(rad * Math.Sin(angRad), 1);

                        Rect2D cand = MakeCandidateRect(ax, ay, dx, dy, boxW, boxH);
                        bool hit = false;
                        for (int oi = 0; oi < occupied.Count; oi++)
                        {
                            if (oi == idx) continue; // allow leaving own anchor point
                            if (cand.Intersects(occupied[oi], 1.2))
                            {
                                hit = true;
                                break;
                            }
                        }

                        if (!hit)
                        {
                            bestDx = dx;
                            bestDy = dy;
                            bestRect = cand;
                            placedClean = true;
                            break;
                        }
                    }
                }

                it.OffsetDxMm = bestDx;
                it.OffsetDyMm = bestDy;
                occupied.Add(bestRect);
            }
        }

        private static Rect2D MakeCandidateRect(double ax, double ay, double dx, double dy, double boxW, double boxH)
        {
            double cx = ax + dx + (dx >= 0 ? boxW * 0.5 : -boxW * 0.5);
            double cy = ay + dy;
            return new Rect2D(cx - boxW * 0.5, cy - boxH * 0.5, cx + boxW * 0.5, cy + boxH * 0.5);
        }

        private static void EstimateTagBoxSizeMm(string btex, double charHeightMm, bool boxed, out double widthMm, out double heightMm)
        {
            string[] lines = (btex ?? "").Split(new[] { "#/" }, StringSplitOptions.None);
            int maxChars = 4;
            foreach (string l in lines)
            {
                if (l.Length > maxChars) maxChars = l.Length;
            }
            double pad = boxed ? 2.6 : 1.0;
            widthMm = maxChars * (charHeightMm * 0.72) + pad * 2.0;
            heightMm = lines.Length * (charHeightMm * 1.38) + pad * 1.4;
        }

        private static void ProjectWorldToView2DMm(
            double e, double n, double u,
            string lookDir, double scaleDenom,
            out double vx, out double vy)
        {
            string d = (lookDir ?? "D").Trim().ToUpperInvariant();
            double wx, wy;
            if (d.StartsWith("U"))
            {
                wx = e; wy = -n;
            }
            else if (d.StartsWith("N"))
            {
                // Looking North: horizontal = East (+E), vertical = Up (+U)
                wx = e; wy = u;
            }
            else if (d.StartsWith("S"))
            {
                // Looking South: horizontal = West (-E), vertical = Up (+U)
                wx = -e; wy = u;
            }
            else if (d.StartsWith("E"))
            {
                // Looking East: horizontal = South (-N), vertical = Up (+U)
                wx = -n; wy = u;
            }
            else if (d.StartsWith("W"))
            {
                // Looking West: horizontal = North (+N), vertical = Up (+U)
                wx = n; wy = u;
            }
            else
            {
                // Default Plan Looking Down ("D"): horizontal = East (+E), vertical = North (+N)
                wx = e; wy = n;
            }

            vx = wx / scaleDenom;
            vy = wy / scaleDenom;
        }

        /// <summary>
        /// Generates a native AVEVA PDMS 12.1 SP4 DRAFT / AVEVA E3D 2.10 &amp; 3.1 DRAW macro (.mac)
        /// creating associative General Labels (GLAB) organized into dedicated Pipe, Equipment, and Valve layers.
        /// </summary>
        public static string GenerateDraftTagMacro(
            DraftViewInfo view,
            IList<DraftTaggableItem> items,
            DraftTagSettings settings,
            bool isE3dDraw)
        {
            if (settings == null) settings = new DraftTagSettings();
            var sb = new StringBuilder(16384);

            string viewNav = (view != null && !string.IsNullOrEmpty(view.ViewRef))
                ? view.ViewRef
                : (view != null && !string.IsNullOrEmpty(view.ViewName) ? view.ViewName : "VIEW");

            sb.AppendLine("$* ==========================================================================");
            sb.AppendFormat("$* PipingTools Smart Auto-Tagger ({0})\r\n", isE3dDraw ? "AVEVA E3D DRAW" : "AVEVA PDMS DRAFT");
            sb.AppendLine("$* Supported by Vista Faraz Bam Co. | Pipes, Equipment & Valves GLAB Engine");
            sb.AppendLine("$* ==========================================================================");
            sb.AppendLine("ONERROR CONTINUE");
            sb.AppendLine("!savedDraftCe = !!CE");

            // Ensure we are in PADD / Drawing DB (not switched into DESI)
            sb.AppendLine("DO !sw FROM 1 TO 4");
            sb.AppendLine("  !dbt = DBTYPE");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("    BREAK");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  IF (!dbt EQ 'PADD') THEN");
            sb.AppendLine("    BREAK");
            sb.AppendLine("  ENDIF");
            sb.AppendLine("  SWITCH");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("    BREAK");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("ENDDO");

            sb.AppendFormat("{0}\r\n", viewNav);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  VIEW");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("!targetView = !!CE");
            sb.AppendLine("!viewFullName = !targetView.NAME");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  !viewFullName = ''");
            sb.AppendLine("ENDHANDLE");

            var pipes = new List<DraftTaggableItem>();
            var equips = new List<DraftTaggableItem>();
            var valves = new List<DraftTaggableItem>();

            if (items != null)
            {
                foreach (var it in items)
                {
                    if (it == null || !it.Selected || string.IsNullOrEmpty(it.AttachDesignRef)) continue;
                    if (it.Kind == DraftTagTargetKind.Pipe && settings.IncludePipes) pipes.Add(it);
                    else if (it.Kind == DraftTagTargetKind.Equipment && settings.IncludeEquipment) equips.Add(it);
                    else if (it.Kind == DraftTagTargetKind.Valve && settings.IncludeValves) valves.Add(it);
                }
            }

            if (pipes.Count > 0)
                EmitCategoryLayerAndLabels(sb, "VFR-TAG-PIPES", pipes, DraftTagTargetKind.Pipe, settings);
            if (equips.Count > 0)
                EmitCategoryLayerAndLabels(sb, "VFR-TAG-EQUIP", equips, DraftTagTargetKind.Equipment, settings);
            if (valves.Count > 0)
                EmitCategoryLayerAndLabels(sb, "VFR-TAG-VALVES", valves, DraftTagTargetKind.Valve, settings);

            sb.AppendLine("$!targetView");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("REFRESH");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("$!savedDraftCe");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");

            return sb.ToString();
        }

        private static void EmitCategoryLayerAndLabels(
            StringBuilder sb,
            string layerSuffix,
            List<DraftTaggableItem> bucket,
            DraftTagTargetKind kind,
            DraftTagSettings settings)
        {
            double chei = GetTextHeightForKind(kind, settings);
            bool boxed = IsBoxedForKind(kind, settings);

            sb.AppendLine();
            sb.AppendFormat("$* --- Layer: {0} ({1} tags) ---\r\n", layerSuffix, bucket.Count);
            sb.AppendLine("$!targetView");
            sb.AppendLine("!vfrLayerRef = object DBREF()");
            sb.AppendLine("VAR !existingLays COLLECT ALL LAYE FOR CE");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  !existingLays = object ARRAY()");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("DO !ly VALUES !existingLays");
            sb.AppendLine("  !lyd = !ly.DBREF()");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("    SKIP");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  !lyNm = ''");
            sb.AppendLine("  !lyNm = !lyd.NAME.UPCASE()");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendFormat("  IF (!lyNm.MATCH('{0}') GT 0) THEN\r\n", layerSuffix.ToUpperInvariant());
            sb.AppendLine("    !vfrLayerRef = !lyd");
            sb.AppendLine("    BREAK");
            sb.AppendLine("  ENDIF");
            sb.AppendLine("ENDDO");

            if (settings.ReplaceExistingCategoryLayer)
            {
                sb.AppendLine("IF (!vfrLayerRef NEQ NULREF) THEN");
                sb.AppendLine("  $!vfrLayerRef");
                sb.AppendLine("  DELETE LAYE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !vfrLayerRef = object DBREF()");
                sb.AppendLine("  $!targetView");
                sb.AppendLine("ENDIF");
            }

            sb.AppendLine("IF (!vfrLayerRef EQ NULREF) THEN");
            sb.AppendLine("  $!targetView");
            sb.AppendFormat("  IF (!viewFullName.LENGTH() GT 1) THEN\r\n");
            sb.AppendFormat("    !newLayName = !viewFullName + '/{0}'\r\n", layerSuffix);
            sb.AppendLine("    NEW LAYE $!newLayName");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      NEW LAYE");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("  ELSE");
            sb.AppendLine("    NEW LAYE");
            sb.AppendLine("  ENDIF");
            sb.AppendLine("  PURP 'TAGG'");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  LVIS TRUE");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  !vfrLayerRef = !!CE");
            sb.AppendLine("ENDIF");

            sb.AppendLine("$!vfrLayerRef");

            foreach (var it in bucket)
            {
                string btex = string.IsNullOrEmpty(it.PreviewTagText) ? FormatItemTag(it, settings) : it.PreviewTagText;
                string safeBtex = EscapePmlSingleQuote(Truncate(btex, 118));
                string desRef = it.AttachDesignRef.Trim();

                sb.AppendLine("$!vfrLayerRef");
                sb.AppendFormat("NEW GLAB\r\n");
                sb.AppendFormat("ON {0}\r\n", desRef);
                sb.AppendLine("HANDLE ANY");
                sb.AppendFormat("  DDNM {0}\r\n", desRef);
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    DELETE GLAB");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDHANDLE");

                sb.AppendLine("IF (!!CE.TYPE EQ 'GLAB') THEN");
                sb.AppendFormat("  BTEX '{0}'\r\n", safeBtex);
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendFormat(CultureInfo.InvariantCulture, "  CHEI {0:0.##}\r\n", chei);
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendFormat("  LFRA {0}\r\n", boxed ? "TRUE" : "FALSE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendFormat("  BLNK {0}\r\n", settings.BlankBackground ? "TRUE" : "FALSE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");

                bool inlineNoLeader = (settings.LeaderStyle == DraftLeaderStyle.NoLeaderInline);
                if (inlineNoLeader)
                {
                    sb.AppendLine("  LLEADER FALSE");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("  ENDHANDLE");
                }
                else
                {
                    sb.AppendLine("  LLEADER TRUE");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("  ENDHANDLE");
                    EmitLeaderShapeAndTerminator(sb, "  ", settings, it.OffsetDxMm);
                }

                // Set relative offset mode (OSET TRUE) and place at computed collision-free (dx, dy) in sheet mm!
                sb.AppendLine("  OSET TRUE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendFormat(CultureInfo.InvariantCulture, "  XYPOS X {0:0.#} Y {1:0.#}\r\n", it.OffsetDxMm, it.OffsetDyMm);
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendFormat("  JUST {0}\r\n", it.OffsetDxMm >= 0 ? "LEFT" : "RIGHT");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");
            }
        }

        private static void EmitLeaderShapeAndTerminator(StringBuilder sb, string ind, DraftTagSettings settings, double dx)
        {
            double ang = Math.Max(15.0, Math.Min(85.0, Math.Abs(settings.LeaderAngleDeg)));
            if (settings.LeaderStyle == DraftLeaderStyle.Straight)
            {
                sb.AppendFormat("{0}LSHAPE STRAIGHT\r\n", ind);
            }
            else if (settings.LeaderStyle == DraftLeaderStyle.HorizontalAngled)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0}LEAD HORIZONTAL {1:0} DEG\r\n", ind, ang);
            }
            else
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "{0}LEAD {1:0} DEG HORIZONTAL\r\n", ind, ang);
            }
            sb.AppendFormat("{0}HANDLE ANY\r\n{0}  LSHAPE STRAIGHT\r\n{0}  HANDLE ANY\r\n{0}  ENDHANDLE\r\n{0}ENDHANDLE\r\n", ind);

            string term = "ARROW";
            if (settings.Terminator == DraftTerminatorStyle.Dot) term = "DOT";
            else if (settings.Terminator == DraftTerminatorStyle.Slash) term = "OBLIQUE";
            else if (settings.Terminator == DraftTerminatorStyle.None) term = "NONE";

            sb.AppendFormat("{0}LTER {1}\r\n{0}HANDLE ANY\r\n{0}ENDHANDLE\r\n", ind, term);
        }

        /// <summary>
        /// Generates a PML macro to clear VFR auto-generated tag layers on the target VIEW.
        /// </summary>
        public static string GenerateClearViewTagsMacro(string viewRefOrName)
        {
            string nav = string.IsNullOrEmpty(viewRefOrName) ? "VIEW" : viewRefOrName;
            var sb = new StringBuilder();
            sb.AppendLine("ONERROR CONTINUE");
            sb.AppendFormat("{0}\r\n", nav);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  VIEW");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("!vRef = !!CE");
            sb.AppendLine("VAR !lays COLLECT ALL LAYE FOR CE");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  !lays = object ARRAY()");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("DO !l VALUES !lays");
            sb.AppendLine("  !ld = !l.DBREF()");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("    SKIP");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  !ln = ''");
            sb.AppendLine("  !ln = !ld.NAME.UPCASE()");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  IF (!ln.MATCH('VFR-TAG-') GT 0) THEN");
            sb.AppendLine("    $!ld");
            sb.AppendLine("    DELETE LAYE");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("  ENDIF");
            sb.AppendLine("ENDDO");
            sb.AppendLine("$!vRef");
            sb.AppendLine("REFRESH");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            return sb.ToString();
        }

        /// <summary>
        /// Generates an interactive Pick-on-Sheet &amp; Place-with-Cursor macro for PDMS DRAFT &amp; E3D DRAW:
        /// User clicks any Pipe, Equipment, or Valve directly on the 2D drawing view, then clicks where to drop the tag!
        /// </summary>
        public static string GenerateInteractivePickAndTagMacro(string viewRefOrName, DraftTagSettings settings)
        {
            if (settings == null) settings = new DraftTagSettings();
            string nav = string.IsNullOrEmpty(viewRefOrName) ? "VIEW" : viewRefOrName;
            var sb = new StringBuilder();
            sb.AppendLine("ONERROR CONTINUE");
            sb.AppendFormat("{0}\r\n", nav);
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  VIEW");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("!vRef = !!CE");
            sb.AppendLine("!vName = !vRef.NAME");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  !vName = ''");
            sb.AppendLine("ENDHANDLE");

            // Ensure VFR-TAG-INTERACTIVE layer under active VIEW
            sb.AppendLine("!pickLay = object DBREF()");
            sb.AppendLine("VAR !lays COLLECT ALL LAYE FOR CE");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("  !lays = object ARRAY()");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("DO !l VALUES !lays");
            sb.AppendLine("  !ld = !l.DBREF()");
            sb.AppendLine("  HANDLE ANY");
            sb.AppendLine("    SKIP");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  IF (!ld.NAME.UPCASE().MATCH('VFR-TAG-PICK') GT 0) THEN");
            sb.AppendLine("    !pickLay = !ld");
            sb.AppendLine("    BREAK");
            sb.AppendLine("  ENDIF");
            sb.AppendLine("ENDDO");
            sb.AppendLine("IF (!pickLay EQ NULREF) THEN");
            sb.AppendLine("  IF (!vName.LENGTH() GT 1) THEN");
            sb.AppendLine("    !nm = !vName + '/VFR-TAG-PICK'");
            sb.AppendLine("    NEW LAYE $!nm");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      NEW LAYE");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("  ELSE");
            sb.AppendLine("    NEW LAYE");
            sb.AppendLine("  ENDIF");
            sb.AppendLine("  PURP 'TAGG'");
            sb.AppendLine("  !pickLay = !!CE");
            sb.AppendLine("ENDIF");
            sb.AppendLine("$!pickLay");

            // Interactive loop: pick Design element on 2D sheet (ESC exits cleanly on (61,528))
            sb.AppendLine("DO !iter FROM 1 TO 50");
            sb.AppendLine("  PROMPT LOAD ESCAPE |Click Pipe, Equipment, or Valve on Drawing View to Tag (ESC to finish)...|");
            sb.AppendLine("  VAR !pickedRef REF OF ID DESEL @");
            sb.AppendLine("  HANDLE (61,528)");
            sb.AppendLine("    PROMPT DISMISS");
            sb.AppendLine("    BREAK");
            sb.AppendLine("  ELSEHANDLE ANY");
            sb.AppendLine("    PROMPT DISMISS");
            sb.AppendLine("    BREAK");
            sb.AppendLine("  ENDHANDLE");

            // Switch back from DESI to PADD (exact official AVEVA dralabelsfast pattern)
            sb.AppendLine("  DO !sw FROM 1 TO 4");
            sb.AppendLine("    !dbt = DBTYPE");
            sb.AppendLine("    IF (!dbt EQ 'PADD') THEN");
            sb.AppendLine("      BREAK");
            sb.AppendLine("    ENDIF");
            sb.AppendLine("    SWITCH");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      BREAK");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("  ENDDO");

            // Classify picked 3D element (VALV/INST vs EQUI vs PIPE/BRAN)
            sb.AppendLine("  !pd = !pickedRef.DBREF()");
            sb.AppendLine("  !attachEl = !pd");
            sb.AppendLine("  !kind = 'PIPE'");
            sb.AppendLine("  !tagTxt = !pd.NAME.AFTER('/')");
            sb.AppendLine("  !cur = !pd");
            sb.AppendLine("  DO !up FROM 1 TO 6");
            sb.AppendLine("    !tp = !cur.TYPE.UPCASE()");
            sb.AppendLine("    IF (!tp EQ 'VALV' OR !tp EQ 'INST' OR !tp EQ 'FILT') THEN");
            sb.AppendLine("      !kind = 'VALV'");
            sb.AppendLine("      !attachEl = !cur");
            sb.AppendLine("      !vn = !cur.NAME.AFTER('/')");
            sb.AppendLine("      IF (!vn.LENGTH() EQ 0 OR !vn.MATCH('=') GT 0) THEN");
            sb.AppendLine("        !vn = 'VALV'");
            sb.AppendLine("      ENDIF");
            sb.AppendLine("      !vb = ''");
            sb.AppendLine("      !vb = !cur.ABORE.STRING()");
            sb.AppendLine("      HANDLE ANY");
            sb.AppendLine("      ENDHANDLE");
            sb.AppendLine("      !tagTxt = !vn + ' (' + !vb + ')'");
            sb.AppendLine("      BREAK");
            sb.AppendLine("    ELSEIF (!tp EQ 'EQUI') THEN");
            sb.AppendLine("      !kind = 'EQUI'");
            sb.AppendLine("      !attachEl = !cur");
            sb.AppendLine("      !tagTxt = !cur.NAME.AFTER('/')");
            sb.AppendLine("      BREAK");
            sb.AppendLine("    ELSEIF (!tp EQ 'PIPE') THEN");
            sb.AppendLine("      !kind = 'PIPE'");
            sb.AppendLine("      !tagTxt = !cur.NAME.AFTER('/')");
            sb.AppendLine("      BREAK");
            sb.AppendLine("    ENDIF");
            sb.AppendLine("    !cur = !cur.OWNER");
            sb.AppendLine("    HANDLE ANY");
            sb.AppendLine("      BREAK");
            sb.AppendLine("    ENDHANDLE");
            sb.AppendLine("  ENDDO");

            sb.AppendLine("  $!pickLay");
            sb.AppendLine("  !attStr = !attachEl.REF.STRING()");
            sb.AppendLine("  NEW GLAB");
            sb.AppendLine("  ON $!attStr");
            sb.AppendLine("  BTEX '$!tagTxt'");
            sb.AppendFormat(CultureInfo.InvariantCulture, "  IF (!kind EQ 'EQUI') THEN\r\n    CHEI {0:0.##}\r\n    LFRA {1}\r\n  ELSEIF (!kind EQ 'VALV') THEN\r\n    CHEI {2:0.##}\r\n    LFRA {3}\r\n  ELSE\r\n    CHEI {4:0.##}\r\n    LFRA {5}\r\n  ENDIF\r\n",
                settings.EquipTextHeightMm, settings.BoxEquipTags ? "TRUE" : "FALSE",
                settings.ValveTextHeightMm, settings.BoxValveTags ? "TRUE" : "FALSE",
                settings.PipeTextHeightMm, settings.BoxPipeTags ? "TRUE" : "FALSE");
            sb.AppendFormat("  BLNK {0}\r\n", settings.BlankBackground ? "TRUE" : "FALSE");
            sb.AppendLine("  LLEADER TRUE");
            EmitLeaderShapeAndTerminator(sb, "  ", settings, 14.0);
            sb.AppendLine("  PROMPT LOAD ESCAPE |Click Sheet Position to place Tag label (ESC to keep default)...|");
            sb.AppendLine("  AT @");
            sb.AppendLine("  HANDLE (61,528)");
            sb.AppendLine("  ENDHANDLE");
            sb.AppendLine("  PROMPT DISMISS");
            sb.AppendLine("ENDDO");
            sb.AppendLine("REFRESH");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            return sb.ToString();
        }

        private static double GetTextHeightForKind(DraftTagTargetKind kind, DraftTagSettings s)
        {
            if (kind == DraftTagTargetKind.Equipment) return Math.Max(1.5, s.EquipTextHeightMm);
            if (kind == DraftTagTargetKind.Valve) return Math.Max(1.5, s.ValveTextHeightMm);
            return Math.Max(1.5, s.PipeTextHeightMm);
        }

        private static bool IsBoxedForKind(DraftTagTargetKind kind, DraftTagSettings s)
        {
            if (kind == DraftTagTargetKind.Equipment) return s.BoxEquipTags;
            if (kind == DraftTagTargetKind.Valve) return s.BoxValveTags;
            return s.BoxPipeTags;
        }

        private static string ResolveNpsLabel(DraftTaggableItem item)
        {
            if (!string.IsNullOrEmpty(item.NpsText)) return item.NpsText;
            if (item.NominalBoreMm > 1.0)
                return PipeSizeTable.FromBoreMm(item.NominalBoreMm).Nps;
            return "";
        }

        private static string CleanShortName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.StartsWith("/")) s = s.Substring(1);
            return s;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s) || s.Length <= maxLen) return s ?? "";
            return s.Substring(0, maxLen);
        }

        private static string EscapePmlSingleQuote(string s)
        {
            return (s ?? "").Replace("'", "''");
        }
    }
}
