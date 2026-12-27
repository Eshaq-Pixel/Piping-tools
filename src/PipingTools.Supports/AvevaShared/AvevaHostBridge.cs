using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;
using VfrPipeSupport.UI;

#if AVEVA_E3D
using Aveva.Core.Utilities.CommandLine;
using Aveva.Core.Database;
#else
using Aveva.Pdms.Utilities.CommandLine;
using Aveva.Pdms.Shared;
#endif

namespace VfrPipeSupport.Aveva
{
    /// <summary>
    /// Live host bridge connecting VfrPipeSupport UI directly to AVEVA PDMS 12.1 SP4 or AVEVA E3D 2.10/3.1.
    /// Features: live CurrentElementChanged auto-sync, type-safe PML2 bore/OD/direction reader,
    /// native EDG 3D point-on-pipe interactive picker, live 3D Aid crosshair preview, and last-support nudge.
    /// </summary>
    public class AvevaHostBridge : IHostBridge
    {
        private bool _liveTrackingEnabled;
        private bool _isInternalBusy;
        private string _lastCreatedStruRef = "";
        private string _lastCreatedAttaRef = "";
        private Vector3D _lastCreatedPivot = new Vector3D(0, 0, 0);
        private string _lastTrackedRef = "";

        public event Action<PipeContext, string> ActivePipeChanged;

        public string HostName
        {
            get
            {
#if AVEVA_E3D
                return "AVEVA E3D (PMLNet)";
#else
                return "AVEVA PDMS 12.1 SP4 (PMLNet)";
#endif
            }
        }

        public bool IsE3d
        {
            get
            {
#if AVEVA_E3D
                return true;
#else
                return false;
#endif
            }
        }

        public bool IsConnected
        {
            get { return true; }
        }

        public bool SupportsInteractive3DPick
        {
            get { return true; }
        }

        public void SetLiveTracking(bool enabled)
        {
            if (_liveTrackingEnabled == enabled) return;
            _liveTrackingEnabled = enabled;
            try
            {
#if !AVEVA_E3D
                if (enabled)
                    CurrentElement.CurrentElementChanged += OnPdmsCurrentElementChanged;
                else
                    CurrentElement.CurrentElementChanged -= OnPdmsCurrentElementChanged;
#endif
            }
            catch
            {
            }
        }

#if !AVEVA_E3D
        private static bool IsLikelyPipingElement(object dbElem)
        {
            if (dbElem == null) return false;
            try
            {
                // Fast zero-I/O in-memory check via Aveva.Pdms.Database.DbElement.ElementType
                // Avoids running any PML macro when clicking steel structure, equipment, supports, or orbiting!
                var prop = dbElem.GetType().GetProperty("ElementType");
                if (prop != null)
                {
                    object et = prop.GetValue(dbElem, null);
                    if (et != null)
                    {
                        string tn = et.ToString().ToUpperInvariant();
                        return tn.Contains("PIPE") || tn.Contains("BRAN") || tn.Contains("TUB") ||
                               tn.Contains("ELBO") || tn.Contains("BEND") || tn.Contains("TEE") ||
                               tn.Contains("REDU") || tn.Contains("VALV") || tn.Contains("FLAN") ||
                               tn.Contains("ATTA") || tn.Contains("INST") || tn.Contains("GASK") ||
                               tn.Contains("OLET") || tn.Contains("CAP") || tn.Contains("FILT") ||
                               tn.Contains("PCOM") || tn.Contains("WELD") || tn.Contains("COUP") ||
                               tn.Contains("UNIO") || tn.Contains("TRAP") || tn.Contains("VENT");
                    }
                }
            }
            catch
            {
            }
            return true;
        }

        private void OnPdmsCurrentElementChanged(object sender, CurrentElementChangedEventArgs e)
        {
            if (!_liveTrackingEnabled || _isInternalBusy) return;
            try
            {
                if (e != null && e.Element != null && !e.Element.IsNull)
                {
                    string refKey = e.Element.ToString();
                    if (string.Equals(refKey, _lastTrackedRef, StringComparison.OrdinalIgnoreCase))
                        return;
                    _lastTrackedRef = refKey;

                    if (!IsLikelyPipingElement(e.Element))
                        return;
                }

                string msg;
                PipeContext ctx = ReadCurrentPipe(out msg);
                if (ctx != null && ActivePipeChanged != null)
                {
                    ActivePipeChanged(ctx, msg);
                }
            }
            catch
            {
            }
        }
#endif

        public PipeContext ReadCurrentPipe(out string statusMessage)
        {
            statusMessage = "";
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_ce_read.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_ce_read.mac");
                if (File.Exists(outPath)) File.Delete(outPath);

                string pmlOutPath = outPath.Replace("\\", "/");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!lines = object ARRAY()");
                sb.AppendLine("!ce = !!CE");
                sb.AppendLine("!refStr = ''");
                sb.AppendLine("!refStr = !ce.ref.string()");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!lines.Append('REF=' + !refStr)");
                sb.AppendLine("!lines.Append('TYPE=' + !ce.type)");
                sb.AppendLine("!lines.Append('NAME=' + !ce.name)");

                // Resolve PIPE, BRAN, and active branch member cleanly
                sb.AppendLine("!pName = ''");
                sb.AppendLine("!bName = ''");
                sb.AppendLine("!pSpec = ''");
                sb.AppendLine("!iSpec = ''");
                sb.AppendLine("!pipeRef = !ce");
                sb.AppendLine("!branRef = !ce");
                sb.AppendLine("!isPiping = FALSE");

                sb.AppendLine("IF (!ce.type EQ 'PIPE') THEN");
                sb.AppendLine("  !isPiping = TRUE");
                sb.AppendLine("  !pipeRef = !ce");
                sb.AppendLine("  !pName = !ce.name");
                sb.AppendLine("  !branRef = !ce.members[1]");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !branRef = !ce");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !bName = !branRef.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ELSEIF (!ce.type EQ 'BRAN') THEN");
                sb.AppendLine("  !isPiping = TRUE");
                sb.AppendLine("  !branRef = !ce");
                sb.AppendLine("  !bName = !ce.name");
                sb.AppendLine("  !pipeRef = !ce.owner");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !pName = !pipeRef.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ELSE");
                sb.AppendLine("  !ownType = ''");
                sb.AppendLine("  !ownType = !ce.owner.type");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!ownType EQ 'BRAN') THEN");
                sb.AppendLine("    !isPiping = TRUE");
                sb.AppendLine("    !branRef = !ce.owner");
                sb.AppendLine("    !bName = !branRef.name");
                sb.AppendLine("    !pipeRef = !branRef.owner");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !pName = !pipeRef.name");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ELSE");
                sb.AppendLine("    !pName = !ce.name");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ENDIF");

                sb.AppendLine("!lines.Append('ISPIPING=' + !isPiping.string())");

                // Resolve PSPEC & ISPEC from PIPE or BRAN
                sb.AppendLine("!pSpec = !branRef.pspec.name");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !pSpec = !pipeRef.pspec.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDHANDLE");

                sb.AppendLine("!iSpec = !branRef.ispec.name");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !iSpec = !pipeRef.ispec.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDHANDLE");

                sb.AppendLine("!lines.Append('PIPE=' + !pName)");
                sb.AppendLine("!lines.Append('BRAN=' + !bName)");
                sb.AppendLine("!lines.Append('PSPEC=' + !pSpec)");
                sb.AppendLine("!lines.Append('ISPEC=' + !iSpec)");

                // Bore (type-safe STRING + REAL extraction — NEVER pre-assign 0mm to a BORE variable in PML2!)
                sb.AppendLine("!bUnit = ''");
                sb.AppendLine("VAR !bUnit UNITS BORE");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !bUnit = ''");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!lines.Append('BORE_UNIT=' + !bUnit)");

                sb.AppendLine("!boreStr = ''");
                sb.AppendLine("IF (!ce.type EQ 'PIPE' OR !ce.type EQ 'BRAN') THEN");
                sb.AppendLine("  !boreStr = !branRef.hbore.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !boreStr = !branRef.tbore.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !boreStr = !branRef.members[1].abore.string()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ELSE");
                sb.AppendLine("  !boreStr = !ce.abore.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !boreStr = !ce.lbore.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !boreStr = !ce.ppbore[1].string()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        !boreStr = !ce.pbore[1].string()");
                sb.AppendLine("        HANDLE ANY");
                sb.AppendLine("          !boreStr = !branRef.hbore.string()");
                sb.AppendLine("          HANDLE ANY");
                sb.AppendLine("            !boreStr = !branRef.tbore.string()");
                sb.AppendLine("            HANDLE ANY");
                sb.AppendLine("            ENDHANDLE");
                sb.AppendLine("          ENDHANDLE");
                sb.AppendLine("        ENDHANDLE");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");
                sb.AppendLine("!lines.Append('BORE_RAW=' + !boreStr)");

                // Actual pipe OD string (type-safe .string())
                sb.AppendLine("!odStr = ''");
                sb.AppendLine("!odStr = !ce.lpod.string()");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !odStr = !ce.apod.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !odStr = !ce.ppod[1].string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !odStr = !ce.pod[1].string()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!lines.Append('OD_RAW=' + !odStr)");

                // Insulation thickness string (type-safe .string())
                sb.AppendLine("!insuStr = '0'");
                sb.AppendLine("!insuStr = !ce.insuthickness.string()");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !insuStr = !ce.itx.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !insuStr = !branRef.itx.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !insuStr = '0'");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!lines.Append('INSU=' + !insuStr)");

                // World Position (E, N, U) — handles PIPE, BRAN (hpos/tpos midpoint), and branch components
                sb.AppendLine("!pos = object POSITION()");
                sb.AppendLine("IF (!ce.type EQ 'PIPE' OR !ce.type EQ 'BRAN') THEN");
                sb.AppendLine("  !hp = !branRef.hpos.wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !hp = !ce.position.wrt(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !pos = !hp");
                sb.AppendLine("  !tp = !branRef.tpos.wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ELSEHANDLE NONE");
                sb.AppendLine("    !pos.east = (!hp.east + !tp.east) / 2");
                sb.AppendLine("    !pos.north = (!hp.north + !tp.north) / 2");
                sb.AppendLine("    !pos.up = (!hp.up + !tp.up) / 2");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ELSE");
                sb.AppendLine("  !pos = !ce.position.wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !pos = !branRef.hpos.wrt(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");
                sb.AppendLine("!lines.Append('E=' + !pos.east.string())");
                sb.AppendLine("!lines.Append('N=' + !pos.north.string())");
                sb.AppendLine("!lines.Append('U=' + !pos.up.string())");

                // True 3D Pipe Direction in World coordinates (handles PIPE, BRAN, TUBI, ELBO, FLAN, VALV, ATTA, etc.)
                sb.AppendLine("!dir = object DIRECTION('E')");
                sb.AppendLine("!gotDir = FALSE");
                sb.AppendLine("IF (!ce.type EQ 'PIPE' OR !ce.type EQ 'BRAN') THEN");
                sb.AppendLine("  !dir = !branRef.hdir.wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ELSEHANDLE NONE");
                sb.AppendLine("    !gotDir = TRUE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (NOT !gotDir) THEN");
                sb.AppendLine("    !dir = !branRef.hpos.wrt(WORLD).direction(!branRef.tpos.wrt(WORLD))");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ELSEHANDLE NONE");
                sb.AppendLine("      !gotDir = TRUE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ELSE");
                sb.AppendLine("  !lv = !ce.leave");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !lv = 2");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !dir = !ce.pdir[!lv].wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !dir = !ce.pdir[2].wrt(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !dir = !ce.pdir[1].wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        !dir = !ce.ldir.wrt(WORLD)");
                sb.AppendLine("        HANDLE ANY");
                sb.AppendLine("          !dir = !ce.adir.wrt(WORLD)");
                sb.AppendLine("          HANDLE ANY");
                sb.AppendLine("            !dir = !ce.orientation.zdir().wrt(WORLD)");
                sb.AppendLine("            HANDLE ANY");
                sb.AppendLine("              !dir = !branRef.hdir.wrt(WORLD)");
                sb.AppendLine("              HANDLE ANY");
                sb.AppendLine("              ENDHANDLE");
                sb.AppendLine("            ENDHANDLE");
                sb.AppendLine("          ENDHANDLE");
                sb.AppendLine("        ENDHANDLE");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");
                sb.AppendLine("!lines.Append('DE=' + !dir.east.string())");
                sb.AppendLine("!lines.Append('DN=' + !dir.north.string())");
                sb.AppendLine("!lines.Append('DU=' + !dir.up.string())");

                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOutPath);
                sb.AppendLine("!f.WriteFile('OVERWRITE', !lines)");

                _isInternalBusy = true;
                try
                {
                    File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                    RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }

                if (!File.Exists(outPath))
                {
                    statusMessage = "Failed to read CE attributes from AVEVA session.";
                    return null;
                }

                return ParsePipeContextFromFile(outPath, out statusMessage);
            }
            catch (Exception ex)
            {
                statusMessage = "Error reading CE: " + ex.Message;
                return null;
            }
        }

        private PipeContext ParsePipeContextFromFile(string outPath, out string statusMessage)
        {
            var dict = ParseKeyValues(File.ReadAllLines(outPath));
            string ceType = Get(dict, "TYPE");
            bool isPiping = string.Equals(Get(dict, "ISPIPING"), "TRUE", StringComparison.OrdinalIgnoreCase);

            string pipeName = Get(dict, "PIPE");
            string boreRaw = Get(dict, "BORE_RAW");
            string boreUnit = Get(dict, "BORE_UNIT").ToUpperInvariant();
            bool boreIsInch = boreUnit.Contains("IN") || boreRaw.IndexOf("in", StringComparison.OrdinalIgnoreCase) >= 0 || boreRaw.Contains("\"");
            double boreNumeric = ParseDouble(boreRaw, 0.0);
            double odMm = ParseDouble(Get(dict, "OD_RAW"), 0.0);
            if (odMm > 0 && Get(dict, "OD_RAW").IndexOf("in", StringComparison.OrdinalIgnoreCase) >= 0)
                odMm *= 25.4;

            if (!isPiping && boreNumeric <= 0 && string.IsNullOrEmpty(boreRaw))
            {
                statusMessage = string.Format("Current Element [{0}] {1} is not a Piping element. Click a Pipe, Branch, Elbow, or Tube in PDMS.",
                    ceType, Get(dict, "NAME"));
                return null;
            }

            var sizeInfo = PipeSizeTable.FromAvevaBore(boreRaw, boreNumeric, odMm, pipeName, boreIsInch);
            double finalOd = (odMm >= 18.0 && Math.Abs(odMm - sizeInfo.OdMm) <= 25.0) ? Math.Round(odMm, 1) : sizeInfo.OdMm;

            Vector3D pickedPos = new Vector3D(
                ParseDouble(Get(dict, "E"), 0),
                ParseDouble(Get(dict, "N"), 0),
                ParseDouble(Get(dict, "U"), 3000));
            Vector3D pipeDir = new Vector3D(
                ParseDouble(Get(dict, "DE"), 1),
                ParseDouble(Get(dict, "DN"), 0),
                ParseDouble(Get(dict, "DU"), 0)).Normalize();

            // Project 3D surface click (which sits on pipe OD or insulation surface) orthogonally onto exact Pipe Centerline!
            bool snappedToCl = false;
            string leStr = Get(dict, "LE");
            if (!string.IsNullOrEmpty(leStr))
            {
                Vector3D leaveAnchor = new Vector3D(
                    ParseDouble(leStr, pickedPos.X),
                    ParseDouble(Get(dict, "LN"), pickedPos.Y),
                    ParseDouble(Get(dict, "LU"), pickedPos.Z));
                double tL = Vector3D.Dot(pickedPos - leaveAnchor, pipeDir);
                Vector3D projL = leaveAnchor + (pipeDir * tL);
                double distL = (pickedPos - projL).Length;

                Vector3D bestProj = projL;
                Vector3D bestDir = pipeDir;
                double bestDist = distL;

                string aeStr = Get(dict, "AE");
                if (!string.IsNullOrEmpty(aeStr))
                {
                    Vector3D arrAnchor = new Vector3D(
                        ParseDouble(aeStr, pickedPos.X),
                        ParseDouble(Get(dict, "AN"), pickedPos.Y),
                        ParseDouble(Get(dict, "AU"), pickedPos.Z));
                    Vector3D arrDir = new Vector3D(
                        ParseDouble(Get(dict, "ADE"), -pipeDir.X),
                        ParseDouble(Get(dict, "ADN"), -pipeDir.Y),
                        ParseDouble(Get(dict, "ADU"), -pipeDir.Z)).Normalize();
                    double tA = Vector3D.Dot(pickedPos - arrAnchor, arrDir);
                    Vector3D projA = arrAnchor + (arrDir * tA);
                    double distA = (pickedPos - projA).Length;
                    if (distA < bestDist - 1.0 && tA >= -5.0)
                    {
                        bestProj = projA;
                        bestDir = (arrDir * -1.0).Normalize();
                        bestDist = distA;
                    }
                }

                double maxSnapRadius = Math.Max(finalOd * 3.0, 500.0);
                if (bestDist <= maxSnapRadius)
                {
                    pickedPos = bestProj;
                    pipeDir = bestDir;
                    snappedToCl = true;
                }
            }

            var ctx = new PipeContext
            {
                RefNo = Get(dict, "REF"),
                ElementType = ceType,
                ElementName = Get(dict, "NAME"),
                PipeName = pipeName,
                BranchName = Get(dict, "BRAN"),
                PipeSpec = Get(dict, "PSPEC"),
                InsulationSpec = Get(dict, "ISPEC"),
                NominalBoreMm = sizeInfo.DnMm,
                NpsSize = sizeInfo.Nps,
                PipeOdMm = finalOd,
                InsulationThicknessMm = Math.Max(0, ParseDouble(Get(dict, "INSU"), 0.0)),
                Position = pickedPos,
                Direction = pipeDir
            };
            ctx.MaterialCode = MaterialTable.GuessFromPipeSpec(ctx.PipeSpec + " " + ctx.PipeName);

            statusMessage = string.Format(CultureInfo.InvariantCulture,
                "Read [{0}] {1} | NPS {2} (OD {3:0.#}mm) | Az {4:0.#} deg | Slp {5:0.#} deg | Insu {6:0}mm | Matl {7}{8}",
                ctx.ElementType, ctx.PipeName, ctx.NpsSize, ctx.PipeOdMm,
                ctx.PlanAzimuthDeg, ctx.SlopeDeg, ctx.InsulationThicknessMm, ctx.MaterialCode,
                snappedToCl ? " [CL Snapped]" : "");
            return ctx;
        }

        /// <summary>
        /// Activates native PDMS/E3D 3D interactive position picker (EDGPACKET) so user clicks exact point on a pipe in 3D view.
        /// </summary>
        public void StartInteractive3DPointPick(out string statusMessage)
        {
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_pick3d.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!!edgCntrl.remove('vfrSupportPickPos')");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!packet = object EDGPACKET()");
                sb.AppendLine("!packet.definePosition('VFR Support: Click EXACT placement point on Pipe (ESC to cancel)')");
                sb.AppendLine("!packet.description = 'vfrSupportPickPos'");
                sb.AppendLine("!packet.priority = 2");
                sb.AppendLine("!packet.remove = true");
                sb.AppendLine("!packet.action = '!!vfrsupportpickcb(!this.return[1])'");
                sb.AppendLine("!!edgCntrl.add(!packet)");

                _isInternalBusy = true;
                try
                {
                    File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                    RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }
                statusMessage = "3D Pick Mode ACTIVE in PDMS — click the exact point on any Pipe in the 3D viewport!";
            }
            catch (Exception ex)
            {
                statusMessage = "Could not start 3D pick mode: " + ex.Message;
            }
        }

        /// <summary>
        /// Invoked by SupportAppLauncher.OnPointPicked from PML callback !!vfrsupportpickcb.
        /// </summary>
        public void HandlePickedPointFile(string dataFilePath)
        {
            if (string.IsNullOrEmpty(dataFilePath) || !File.Exists(dataFilePath)) return;
            string msg;
            PipeContext ctx = ParsePipeContextFromFile(dataFilePath, out msg);
            if (ctx != null)
            {
                msg = "3D PICKED: " + msg;
                if (ActivePipeChanged != null)
                    ActivePipeChanged(ctx, msg);
            }
        }

        /// <summary>
        /// Draws a temporary 3D Aid crosshair + drop-line to ELEV "F" + tag text in PDMS/E3D 3D View (Aid #9876).
        /// </summary>
        public void ShowPlacementAid(Vector3D position, Vector3D pipeDirection, double dropHeightH, bool fromCenterline, double pipeOdMm, string label)
        {
            try
            {
                Vector3D dir = pipeDirection.Length > 1e-6 ? pipeDirection.Normalize() : new Vector3D(1, 0, 0);
                Vector3D worldUp = new Vector3D(0, 0, 1);
                Vector3D trans = Vector3D.Cross(worldUp, dir);
                if (trans.Length < 1e-4) trans = new Vector3D(0, 1, 0);
                trans = trans.Normalize();

                double arm = Math.Max(200.0, pipeOdMm * 1.4);
                double pipeR = Math.Max(10.0, pipeOdMm * 0.5);
                double elevE = fromCenterline ? position.Z : (position.Z - pipeR);
                double elevF = elevE - Math.Max(50.0, dropHeightH);

                Vector3D pX1 = position - dir * arm;
                Vector3D pX2 = position + dir * arm;
                Vector3D pY1 = position - trans * arm;
                Vector3D pY2 = position + trans * arm;
                Vector3D pTop = new Vector3D(position.X, position.Y, elevE);
                Vector3D pBot = new Vector3D(position.X, position.Y, elevF);
                Vector3D pBase1 = pBot - trans * (arm * 0.6);
                Vector3D pBase2 = pBot + trans * (arm * 0.6);
                Vector3D pTxt = position + worldUp * (pipeR + 120.0);

                string safeLabel = (label ?? "VFR-SUPPORT").Replace("'", "");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_aid.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("AID CLEAR ALL 9876");
                sb.AppendFormat("AID LINE NUMBER 9876 {0} TO {1}\r\n", pX1.ToPdmsPosition(), pX2.ToPdmsPosition());
                sb.AppendFormat("AID LINE NUMBER 9876 {0} TO {1}\r\n", pY1.ToPdmsPosition(), pY2.ToPdmsPosition());
                sb.AppendFormat("AID LINE NUMBER 9876 {0} TO {1}\r\n", pTop.ToPdmsPosition(), pBot.ToPdmsPosition());
                sb.AppendFormat("AID LINE NUMBER 9876 {0} TO {1}\r\n", pBase1.ToPdmsPosition(), pBase2.ToPdmsPosition());
                sb.AppendFormat("AID TEXT NUMBER 9876 '{0} (H={1:0}mm)' AT {2}\r\n", safeLabel, dropHeightH, pTxt.ToPdmsPosition());

                _isInternalBusy = true;
                try
                {
                    File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                    RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }
            }
            catch
            {
            }
        }

        public void ClearPlacementAid()
        {
            try
            {
                _isInternalBusy = true;
                try
                {
                    Command cmd = Command.CreateCommand("AID CLEAR ALL 9876");
                    cmd.RunInPdms();
                }
                finally
                {
                    _isInternalBusy = false;
                }
            }
            catch
            {
            }
        }

        public bool MoveLastCreatedSupport(Vector3D deltaMm, out string statusMessage)
        {
            if (string.IsNullOrEmpty(_lastCreatedStruRef))
            {
                statusMessage = "No support has been created yet in this session to move.";
                return false;
            }
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_move_last.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendFormat("{0}\r\n", _lastCreatedStruRef);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ELSEHANDLE NONE");
                sb.AppendFormat(CultureInfo.InvariantCulture, "  BY E {0:0.##}mm N {1:0.##}mm U {2:0.##}mm WRT WORLD\r\n", deltaMm.X, deltaMm.Y, deltaMm.Z);
                sb.AppendLine("ENDHANDLE");
                if (!string.IsNullOrEmpty(_lastCreatedAttaRef))
                {
                    sb.AppendFormat("{0}\r\n", _lastCreatedAttaRef);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendFormat(CultureInfo.InvariantCulture, "  BY E {0:0.##}mm N {1:0.##}mm U {2:0.##}mm WRT WORLD\r\n", deltaMm.X, deltaMm.Y, deltaMm.Z);
                    sb.AppendLine("ENDHANDLE");
                }
                sb.AppendLine("$!savedCe");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                _isInternalBusy = true;
                try
                {
                    File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                    RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }
                _lastCreatedPivot = _lastCreatedPivot + deltaMm;
                statusMessage = string.Format(CultureInfo.InvariantCulture,
                    "Moved last created support ({0}) by E={1:0.#} N={2:0.#} U={3:0.#} mm.",
                    _lastCreatedStruRef, deltaMm.X, deltaMm.Y, deltaMm.Z);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "Move error: " + ex.Message;
                return false;
            }
        }

        public bool RotateLastCreatedSupport(double deltaYawDeg, out string statusMessage)
        {
            if (string.IsNullOrEmpty(_lastCreatedStruRef))
            {
                statusMessage = "No recently created support STRU reference recorded in this session.";
                return false;
            }
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_rot_last.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendFormat("{0}\r\n", _lastCreatedStruRef);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ELSEHANDLE NONE");
                // Positive deltaYawDeg is CW from Plant North (looking down -U), which equals -deltaYawDeg right-hand about U
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "  ROTATE THROUGH {0} WRT WORLD ABOUT U WRT WORLD BY {1:0.##}\r\n",
                    _lastCreatedPivot.ToPdmsPosition(), -deltaYawDeg);
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("$!savedCe");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                _isInternalBusy = true;
                try
                {
                    File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                    RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }
                statusMessage = string.Format(CultureInfo.InvariantCulture,
                    "Rotated last created support ({0}) by {1:+0.#;-0.#;0}° around pipe placement point.",
                    _lastCreatedStruRef, deltaYawDeg);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "Rotate error: " + ex.Message;
                return false;
            }
        }

        public bool SetFastOrbitDisplayMode(bool fastMode, out string statusMessage)
        {
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_repr_speed.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                if (fastMode)
                {
                    // Dramatic OpenGL facet reduction in PDMS 12.1 SP4 & E3D for buttery-smooth 3D rotation
                    sb.AppendLine("REPR HOLES OFF");
                    sb.AppendLine("REPR OBST OFF");
                    sb.AppendLine("REPR INSU OFF");
                    sb.AppendLine("REPR PPOINTS OFF");
                    sb.AppendLine("REPR PNOD OFF");
                    sb.AppendLine("REPR SNOD OFF");
                    sb.AppendLine("REPR PROF ON");
                    sb.AppendLine("REPR TUBE ON");
                    sb.AppendLine("REPR DARCS 18");
                    sb.AppendLine("REPR LEVEL PIPE 3");
                    sb.AppendLine("REPR LEVEL NOZZ 3");
                    sb.AppendLine("REPR LEVEL EQUI 3");
                    sb.AppendLine("REPR LEVEL STRU 3");
                    sb.AppendLine("REPR UPDATE");
                }
                else
                {
                    sb.AppendLine("REPR HOLES ON");
                    sb.AppendLine("REPR INSU ON");
                    sb.AppendLine("REPR PROF ON");
                    sb.AppendLine("REPR TUBE ON");
                    sb.AppendLine("REPR DARCS 8");
                    sb.AppendLine("REPR LEVEL PIPE 6");
                    sb.AppendLine("REPR LEVEL NOZZ 6");
                    sb.AppendLine("REPR LEVEL EQUI 6");
                    sb.AppendLine("REPR LEVEL STRU 6");
                    sb.AppendLine("REPR UPDATE");
                }

                _isInternalBusy = true;
                try
                {
                    File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                    RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }

                statusMessage = fastMode
                    ? "Fast 3D Orbit Mode ENABLED (Holes/Insu/Obst/PPoints OFF, Arc Tolerance 18°, Level 3) — 3D rotation is now much smoother."
                    : "Full Detail 3D Mode RESTORED (Holes/Insu ON, Arc Tolerance 8°, Level 6).";
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "Graphics representation update error: " + ex.Message;
                return false;
            }
        }

        public List<string> GetAvailableZones()
        {
            var zones = new List<string>();
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_zones.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_zones.mac");
                if (File.Exists(outPath)) File.Delete(outPath);

                string pmlOutPath = outPath.Replace("\\", "/");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!names = object ARRAY()");
                sb.AppendLine("VAR !zList COLLECT ALL ZONE");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !zList = object ARRAY()");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("DO !z VALUES !zList");
                sb.AppendLine("  !dbref = !z.dbref()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !zn = !dbref.name");
                sb.AppendLine("  IF (!zn.length() GT 1) THEN");
                sb.AppendLine("    !names.append(!zn)");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ENDDO");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOutPath);
                sb.AppendLine("!f.writefile('OVERWRITE', !names)");

                File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                RunMacroFile(macPath);

                if (File.Exists(outPath))
                {
                    foreach (string line in File.ReadAllLines(outPath))
                    {
                        string t = line.Trim();
                        if (t.StartsWith("/") && !zones.Contains(t))
                            zones.Add(t);
                    }
                }
            }
            catch
            {
                // Non-fatal
            }
            return zones;
        }

        public PipeContext PickPipeInteractive(System.Windows.Forms.Form ownerForm, out string statusMessage)
        {
            return ReadCurrentPipe(out statusMessage);
        }

        public bool ExecuteBuild(SupportBuildRequest request, SupportBuildResult result, out string statusMessage)
        {
            if (request != null && request.Pipe != null)
                _lastCreatedPivot = request.Pipe.Position;
            return ExecuteScript(result != null ? result.GeneratedScript : "", out statusMessage);
        }

        /// <summary>
        /// Scans all live pipe support STRU elements in the target ZONE (or entire MDB when targetZone is empty / "(All Zones)")
        /// inside PDMS 12.1 SP4 / E3D and extracts their real structural members (SCTN/GENSEC/EXTR), plates (BOX), pipes (CYLI),
        /// and hardware (CTOR) for per-line MTO. Preserves CE and uses '~' delimiter so '|' inside member DESC never corrupts fields.
        /// </summary>
        public List<SupportMtoRecord> ScanModelSupportsForMto(string targetZone, out string statusMessage)
        {
            var records = new List<SupportMtoRecord>();
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_mto_scan.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_mto_scan.mac");
                if (File.Exists(outPath)) File.Delete(outPath);

                string pmlOut = outPath.Replace("\\", "/");
                string rawScope = (targetZone ?? "").Trim();
                bool scanAllZones = string.IsNullOrEmpty(rawScope) ||
                    string.Equals(rawScope, "(All Zones)", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rawScope, "ALL", StringComparison.OrdinalIgnoreCase);
                string zoneScope = scanAllZones ? "" : (rawScope.StartsWith("/") ? rawScope : "/" + rawScope);

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendLine("!strus = object ARRAY()");
                if (!scanAllZones)
                {
                    sb.AppendFormat("{0}\r\n", zoneScope);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  !strus = object ARRAY()");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  VAR !strus COLLECT ALL STRU FOR CE");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !strus = object ARRAY()");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("ENDHANDLE");
                }
                else
                {
                    // PDMS 12.1 SP4 WORD attribute syntax: PURP EQ SUPP (no quotes); fallback to ALL STRU filtered by DESC/PURP below
                    sb.AppendLine("VAR !strus COLLECT ALL STRU WITH (PURP EQ SUPP)");
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  VAR !strus COLLECT ALL STRU");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !strus = object ARRAY()");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("ENDHANDLE");
                }

                sb.AppendLine("DO !s VALUES !strus");
                sb.AppendLine("  $!s");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sd = !!CE");
                sb.AppendLine("  !sName = !sd.name");
                sb.AppendLine("  !sZone = ''");
                sb.AppendLine("  !sZone = !sd.owner.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sDesc = ''");
                sb.AppendLine("  !sDesc = !sd.description");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sPurp = ''");
                sb.AppendLine("  !sPurp = !sd.purpose.string().upcase()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                // Only include actual pipe supports (PURP=SUPP or VFR DESC containing '|')
                sb.AppendLine("  IF (!sPurp NEQ 'SUPP' AND !sDesc.match('|') EQ 0) THEN");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !sDescClean = !sDesc.replace('~', '-')");
                sb.AppendLine("  !out.append('STRU~' + !sName + '~' + !sZone + '~' + !sDescClean)");

                // Collect SCTN (PDMS 12.1 SP4 & E3D)
                sb.AppendLine("  VAR !secs COLLECT ALL SCTN FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !secs = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !m VALUES !secs");
                sb.AppendLine("    !md = !m.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mDesc = ''");
                sb.AppendLine("    !mDesc = !md.description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mSpref = ''");
                sb.AppendLine("    !mSpref = !md.spref.name");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mLen = '100'");
                sb.AppendLine("    !mLen = !md.cutl.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !mLen = !md.poss.distance(!md.pose).string()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        !mLen = '100'");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mText = (!mDesc + ' ' + !mSpref).replace('~', '-')");
                sb.AppendLine("    !out.append('ITEM~SCTN~' + !mText + '~' + !mLen + '~0~0')");
                sb.AppendLine("  ENDDO");

                if (IsE3d)
                {
                    // Collect GENSEC (E3D only — avoids PDMS 12.1 SP4 unknown element type error)
                    sb.AppendLine("  VAR !gsecs COLLECT ALL GENSEC FOR CE");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !gsecs = object ARRAY()");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("  DO !m VALUES !gsecs");
                    sb.AppendLine("    !md = !m.dbref()");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      SKIP");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    !mDesc = ''");
                    sb.AppendLine("    !mDesc = !md.description");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    !mSpref = ''");
                    sb.AppendLine("    !mSpref = !md.spref.name");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    !mLen = '100'");
                    sb.AppendLine("    !mLen = !md.cutl.string()");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      !mLen = '100'");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    !mText = (!mDesc + ' ' + !mSpref).replace('~', '-')");
                    sb.AppendLine("    !out.append('ITEM~GENSEC~' + !mText + '~' + !mLen + '~0~0')");
                    sb.AppendLine("  ENDDO");
                }

                // Collect EXTR (Real 3D Extruded Profiles & Contoured Plates/Clamps)
                sb.AppendLine("  VAR !extrs COLLECT ALL EXTR FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !extrs = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !m VALUES !extrs");
                sb.AppendLine("    !md = !m.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mDesc = ''");
                sb.AppendLine("    !mDesc = !md.description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mH = '100'");
                sb.AppendLine("    !mH = !md.height.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !mH = '100'");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mText = !mDesc.replace('~', '-')");
                sb.AppendLine("    !out.append('ITEM~EXTR~' + !mText + '~' + !mH + '~0~0')");
                sb.AppendLine("  ENDDO");

                // Collect BOX (Plates & Concrete)
                sb.AppendLine("  VAR !boxes COLLECT ALL BOX FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !boxes = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !m VALUES !boxes");
                sb.AppendLine("    !md = !m.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mDesc = ''");
                sb.AppendLine("    !mDesc = !md.description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !bx = '0'");
                sb.AppendLine("    !bx = !md.xlen.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !by = '0'");
                sb.AppendLine("    !by = !md.ylen.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !bz = '0'");
                sb.AppendLine("    !bz = !md.zlen.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mText = !mDesc.replace('~', '-')");
                sb.AppendLine("    !out.append('ITEM~BOX~' + !mText + '~' + !bx + '~' + !by + '~' + !bz)");
                sb.AppendLine("  ENDDO");

                // Collect CYLI (Trunnion Pipes, Bolts, Springs)
                sb.AppendLine("  VAR !cyls COLLECT ALL CYLI FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !cyls = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !m VALUES !cyls");
                sb.AppendLine("    !md = !m.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mDesc = ''");
                sb.AppendLine("    !mDesc = !md.description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !cd = '0'");
                sb.AppendLine("    !cd = !md.diameter.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !ch = '0'");
                sb.AppendLine("    !ch = !md.height.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mText = !mDesc.replace('~', '-')");
                sb.AppendLine("    !out.append('ITEM~CYLI~' + !mText + '~' + !cd + '~' + !ch + '~0')");
                sb.AppendLine("  ENDDO");

                // Collect CTOR (U-Bolts, U-Bands, Clamps, Pads)
                sb.AppendLine("  VAR !ctors COLLECT ALL CTOR FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !ctors = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !m VALUES !ctors");
                sb.AppendLine("    !md = !m.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mDesc = ''");
                sb.AppendLine("    !mDesc = !md.description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !r1 = '0'");
                sb.AppendLine("    !r1 = !md.rinside.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !r2 = '0'");
                sb.AppendLine("    !r2 = !md.routside.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !an = '180'");
                sb.AppendLine("    !an = !md.angle.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !mText = !mDesc.replace('~', '-')");
                sb.AppendLine("    !out.append('ITEM~CTOR~' + !mText + '~' + !r1 + '~' + !r2 + '~' + !an)");
                sb.AppendLine("  ENDDO");

                sb.AppendLine("ENDDO");
                sb.AppendLine("$!savedCe");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

                File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);

                _isInternalBusy = true;
                try
                {
                    RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }

                if (!File.Exists(outPath))
                {
                    statusMessage = "No MTO scan output returned from " + HostName + ". Ensure you are in Design and not inside an active modal prompt.";
                    return records;
                }

                SupportMtoRecord current = null;
                foreach (string rawLine in File.ReadAllLines(outPath))
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    string[] parts = line.Split('~');
                    if (parts[0] == "STRU" && parts.Length >= 3)
                    {
                        string sName = parts[1].TrimStart('/');
                        string sZone = parts.Length >= 3 ? parts[2].Trim() : zoneScope;
                        string sDesc = parts.Length >= 4 ? parts[3].Trim() : "";

                        current = new SupportMtoRecord
                        {
                            SupportTag = sName,
                            ZoneName = !string.IsNullOrEmpty(sZone) ? sZone : zoneScope,
                            Source = "Live Model Scan",
                            LineNumber = "(UNASSIGNED-LINE)"
                        };
                        // DESC format: "TAG | STDCODE | NPS 6" | /LINE-NAME"
                        if (!string.IsNullOrEmpty(sDesc))
                        {
                            string[] dParts = sDesc.Split('|');
                            if (dParts.Length >= 1 && !string.IsNullOrEmpty(dParts[0].Trim()))
                                current.SupportTag = dParts[0].Trim();
                            if (dParts.Length >= 2) current.StandardCode = dParts[1].Trim();
                            if (dParts.Length >= 3) current.PipeNps = dParts[2].Replace("NPS", "").Trim();
                            if (dParts.Length >= 4 && !string.IsNullOrEmpty(dParts[3].Trim()))
                                current.LineNumber = dParts[3].Trim();
                        }
                        records.Add(current);
                    }
                    else if (parts[0] == "ITEM" && current != null && parts.Length >= 6)
                    {
                        string pType = parts[1];
                        string desc = parts[2];
                        double v1 = ParseDouble(parts[3], 0);
                        double v2 = ParseDouble(parts[4], 0);
                        double v3 = ParseDouble(parts[5], 0);
                        var it = SupportMtoEngine.FromScannedPrimitive(current, pType, desc, v1, v2, v3);
                        if (it != null) current.Items.Add(it);
                    }
                }

                // Drop non-VFR empty STRU containers that have 0 material items
                records.RemoveAll(r => r.Items.Count == 0);

                statusMessage = string.Format("Live Scan: {0} active pipe support(s) found in {1} ({2}). Deleted supports removed.",
                    records.Count, HostName, scanAllZones ? "All Zones (MDB)" : zoneScope);
            }
            catch (Exception ex)
            {
                statusMessage = "Model scan error: " + ex.Message;
            }
            return records;
        }

        public bool ExecuteScript(string script, out string statusMessage)
        {
            try
            {
                string lastRefPath = Path.Combine(Path.GetTempPath(), "vfr_ps_last_created.txt");
                if (File.Exists(lastRefPath)) File.Delete(lastRefPath);
                string pmlRefPath = lastRefPath.Replace("\\", "/");

                // Append lightweight capture of created STRU ref + clear preview Aid marker
                var fullScript = new StringBuilder(script ?? "");
                fullScript.AppendLine();
                fullScript.AppendLine("AID CLEAR ALL 9876");
                fullScript.AppendLine("HANDLE ANY");
                fullScript.AppendLine("ENDHANDLE");
                fullScript.AppendLine("!vfrRefArr = object ARRAY()");
                fullScript.AppendLine("!vfrRefArr.append('STRU=' + !newStruRef.string())");
                fullScript.AppendLine("HANDLE ANY");
                fullScript.AppendLine("ENDHANDLE");
                fullScript.AppendFormat("!vfrRefFile = object FILE('{0}')\r\n", pmlRefPath);
                fullScript.AppendLine("!vfrRefFile.writefile('OVERWRITE', !vfrRefArr)");

                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_build.mac");
                File.WriteAllText(macPath, fullScript.ToString(), Encoding.ASCII);

                bool ok;
                _isInternalBusy = true;
                try
                {
                    ok = RunMacroFile(macPath);
                }
                finally
                {
                    _isInternalBusy = false;
                }

                if (File.Exists(lastRefPath))
                {
                    var d = ParseKeyValues(File.ReadAllLines(lastRefPath));
                    string sr = Get(d, "STRU");
                    if (!string.IsNullOrEmpty(sr)) _lastCreatedStruRef = sr;
                }

                statusMessage = ok
                    ? "Support built successfully in " + HostName + "."
                    : "Macro executed with warnings — check AVEVA Command Window.";
                return ok;
            }
            catch (Exception ex)
            {
                statusMessage = "Execution error: " + ex.Message;
                return false;
            }
        }

        private static bool RunMacroFile(string macPath)
        {
            string escaped = macPath.Replace("\\", "/");
            Command cmd = Command.CreateCommand("$M \"" + escaped + "\"");
            return cmd.RunInPdms();
        }

        private static Dictionary<string, string> ParseKeyValues(string[] lines)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in lines)
            {
                int eq = line.IndexOf('=');
                if (eq > 0)
                {
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    dict[k] = v;
                }
            }
            return dict;
        }

        private static string Get(Dictionary<string, string> d, string key)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : "";
        }

        private static double ParseDouble(string s, double fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            // Handle AVEVA PDMS scientific notation (e.g. "-0.6123EX-16") and unit suffixes (mm, in, inch, ")
            string clean = s.Trim()
                .Replace("EX+", "E+").Replace("EX-", "E-").Replace("EX", "E")
                .Replace("ex+", "e+").Replace("ex-", "e-").Replace("ex", "e")
                .Replace("inches", "").Replace("inch", "").Replace("mm", "").Replace("MM", "")
                .Replace("in", "").Replace("IN", "").Replace("\"", "").Trim();
            double val;
            if (double.TryParse(clean, NumberStyles.Any, CultureInfo.InvariantCulture, out val))
                return val;
            return fallback;
        }
    }
}
