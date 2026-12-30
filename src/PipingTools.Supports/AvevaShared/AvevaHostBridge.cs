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
    public class AvevaHostBridge : IHostBridge, ISupportEditHost, INwdLineClassHost
    {
        private bool _liveTrackingEnabled;
        private bool _isInternalBusy;
        private bool _pendingEditSupportPick;
        private StandardSupportRepository _pendingEditRepo;
        private string _lastCreatedStruRef = "";
        private string _lastCreatedAttaRef = "";
        private Vector3D _lastCreatedPivot = new Vector3D(0, 0, 0);
        private string _lastTrackedRef = "";
        private System.Windows.Forms.Timer _ceDebounceTimer;

        public event Action<PipeContext, string> ActivePipeChanged;
        public event Action<SupportBuildRequest, string> ExistingSupportLoadedForEdit;

        public string LastCreatedSupportRef
        {
            get { return _lastCreatedStruRef; }
        }

        public string LastCreatedAttaRef
        {
            get { return _lastCreatedAttaRef; }
        }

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
                {
                    if (_ceDebounceTimer == null)
                    {
                        _ceDebounceTimer = new System.Windows.Forms.Timer { Interval = 180 };
                        _ceDebounceTimer.Tick += OnDebouncedCeTimerTick;
                    }
                    CurrentElement.CurrentElementChanged += OnPdmsCurrentElementChanged;
                }
                else
                {
                    CurrentElement.CurrentElementChanged -= OnPdmsCurrentElementChanged;
                    if (_ceDebounceTimer != null) _ceDebounceTimer.Stop();
                }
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
                        // IMPORTANT: Exclude ATTA so clicking or deleting a support ATTA in PDMS Design Explorer
                        // never triggers auto-follow macro execution mid-delete!
                        return tn.Contains("PIPE") || tn.Contains("BRAN") || tn.Contains("TUB") ||
                               tn.Contains("ELBO") || tn.Contains("BEND") || tn.Contains("TEE") ||
                               tn.Contains("REDU") || tn.Contains("VALV") || tn.Contains("FLAN") ||
                               tn.Contains("INST") || tn.Contains("GASK") ||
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
                // CRITICAL FIX for PDMS (2,115) "=0/0" error on ATTA/element delete:
                // When PDMS deletes an ATTA/element, CurrentElement briefly transitions through =0/0 (IsNull == true)
                // while PDMS's own %PDMSUI% delete macro is still running END/NEXT/LAST!
                // NEVER execute any PML macro when Element is null, IsNull, or =0/0!
                if (e == null || e.Element == null || e.Element.IsNull)
                {
                    if (_ceDebounceTimer != null) _ceDebounceTimer.Stop();
                    return;
                }

                string refKey = e.Element.ToString();
                if (string.IsNullOrEmpty(refKey) || refKey == "=0/0" || refKey.StartsWith("=0/", StringComparison.Ordinal))
                {
                    if (_ceDebounceTimer != null) _ceDebounceTimer.Stop();
                    return;
                }

                if (string.Equals(refKey, _lastTrackedRef, StringComparison.OrdinalIgnoreCase))
                    return;
                _lastTrackedRef = refKey;

                if (!IsLikelyPipingElement(e.Element))
                    return;

                // Debounce macro execution on WinForms message loop so PDMS's internal UI macro completes 100% first
                if (_ceDebounceTimer != null)
                {
                    _ceDebounceTimer.Stop();
                    _ceDebounceTimer.Start();
                }
            }
            catch
            {
            }
        }

        private void OnDebouncedCeTimerTick(object sender, EventArgs e)
        {
            if (_ceDebounceTimer != null) _ceDebounceTimer.Stop();
            if (!_liveTrackingEnabled || _isInternalBusy) return;
            try
            {
                if (CurrentElement.Element == null || CurrentElement.Element.IsNull)
                    return;
                if (!IsLikelyPipingElement(CurrentElement.Element))
                    return;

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
                sb.AppendLine("IF (!ce.type EQ 'TUBI' OR !refStr EQ '=0/0') THEN");
                sb.AppendLine("  !refStr = !ce.owner.ref.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !refStr = ''");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");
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

            string rawRef = Get(dict, "REF");
            if (rawRef == "=0/0" || rawRef.StartsWith("=0/", StringComparison.Ordinal))
                rawRef = Get(dict, "BRAN");

            var ctx = new PipeContext
            {
                RefNo = rawRef,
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
            _pendingEditSupportPick = false;
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_pick3d.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!!edgCntrl.remove('vfrSupportPickPos')");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!!edgCntrl.remove('vfrSupportPickEdit')");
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

            if (_pendingEditSupportPick)
            {
                _pendingEditSupportPick = false;
                var dict = ParseKeyValues(File.ReadAllLines(dataFilePath));
                string pickedRef = Get(dict, "REF");
                if (string.IsNullOrEmpty(pickedRef)) pickedRef = Get(dict, "NAME");

                string editMsg;
                SupportBuildRequest editReq = ReadSupportFromTargetElement(
                    pickedRef,
                    _pendingEditRepo ?? new StandardSupportRepository(),
                    true,
                    out editMsg);
                if (ExistingSupportLoadedForEdit != null)
                    ExistingSupportLoadedForEdit(editReq, editMsg);
                return;
            }

            string msg;
            PipeContext ctx = ParsePipeContextFromFile(dataFilePath, out msg);
            if (ctx != null)
            {
                msg = "3D PICKED: " + msg;
                if (ActivePipeChanged != null)
                    ActivePipeChanged(ctx, msg);
            }
        }

        public SupportBuildRequest TryReadSelectedSupportForEdit(StandardSupportRepository repo, out string statusMessage)
        {
            return ReadSupportFromTargetElement("", repo ?? new StandardSupportRepository(), false, out statusMessage);
        }

        public void StartInteractiveSupportEditPick(StandardSupportRepository repo, out string statusMessage)
        {
            _pendingEditRepo = repo ?? new StandardSupportRepository();
            _pendingEditSupportPick = true;
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_pick_edit.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!!edgCntrl.remove('vfrSupportPickPos')");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!!edgCntrl.remove('vfrSupportPickEdit')");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!packet = object EDGPACKET()");
                sb.AppendLine("!packet.definePosition('VFR Support EDIT: Click ANY part of an existing Support in 3D View (ESC to cancel)')");
                sb.AppendLine("!packet.description = 'vfrSupportPickEdit'");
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
                statusMessage = "3D Support Edit Pick ACTIVE in " + HostName + " — click ANY part of a placed Support in the 3D viewport!";
            }
            catch (Exception ex)
            {
                _pendingEditSupportPick = false;
                statusMessage = "Could not start 3D support edit pick: " + ex.Message;
            }
        }

        public void CancelSupportEditPick()
        {
            _pendingEditSupportPick = false;
            try
            {
                _isInternalBusy = true;
                try
                {
                    Command cmd = Command.CreateCommand("!!edgCntrl.remove('vfrSupportPickEdit')");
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

        /// <summary>
        /// Safely deletes either a selected Isodraft ATTA on a pipe OR a selected VFR Pipe Support STRU (and its linked ATTA),
        /// immediately stepping !!CE back to the owning BRAN / ZONE so PDMS NEVER hits =0/0 ("(2,115) END/NEXT/LAST illegal for =0/0").
        /// </summary>
        public bool DeleteSelectedSupportOrAtta(out string deletedTag, out string statusMessage)
        {
            deletedTag = "";
            statusMessage = "";
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_safe_del.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_safe_del.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendLine("!cur = !!CE");
                sb.AppendLine("!curType = ''");
                sb.AppendLine("!curType = !cur.type");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !curType = ''");
                sb.AppendLine("ENDHANDLE");

                // Case 1: User selected an ATTA directly on a Pipe Branch -> delete ATTA cleanly & step CE to owning BRAN
                sb.AppendLine("IF (!curType EQ 'ATTA') THEN");
                sb.AppendLine("  !bOwn = !cur.owner");
                sb.AppendLine("  !st = ''");
                sb.AppendLine("  !st = !cur.stex");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !st = !cur.name");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  REM CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DELETE ATTA");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  $!bOwn");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !out.append('RESULT=ATTA')");
                sb.AppendLine("  !out.append('TAG=' + !st)");
                sb.AppendLine("ELSE");
                // Case 2: Climb up to owning VFR Support STRU -> delete linked ATTA (if any) + delete STRU & step CE to ZONE
                sb.AppendLine("  !foundStru = FALSE");
                sb.AppendLine("  !struEl = !cur");
                sb.AppendLine("  DO !step FROM 1 TO 8");
                sb.AppendLine("    !ct = ''");
                sb.AppendLine("    !ct = !cur.type");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      BREAK");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!ct EQ 'STRU') THEN");
                sb.AppendLine("      !struEl = !cur");
                sb.AppendLine("      !foundStru = TRUE");
                sb.AppendLine("      BREAK");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("    IF (!ct EQ 'ZONE' OR !ct EQ 'SITE' OR !ct EQ 'WORL') THEN");
                sb.AppendLine("      BREAK");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("    !cur = !cur.owner");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      BREAK");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDDO");

                sb.AppendLine("  IF (!foundStru) THEN");
                sb.AppendLine("    $!struEl");
                sb.AppendLine("    !sPurp = ''");
                sb.AppendLine("    !sPurp = !struEl.purpose.string().upcase()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !sDesc = ''");
                sb.AppendLine("    !sDesc = !struEl.description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!sPurp NEQ 'SUPP' AND !sDesc.match('|') EQ 0) THEN");
                sb.AppendLine("      !out.append('RESULT=NOT_SUPP')");
                sb.AppendLine("    ELSE");
                sb.AppendLine("      !sName = !struEl.name");
                sb.AppendLine("      !zOwn = !struEl.owner");
                sb.AppendLine("      !out.append('RESULT=STRU')");
                sb.AppendLine("      !out.append('NAME=' + !sName)");
                sb.AppendLine("      !out.append('DESC=' + !sDesc)");
                sb.AppendLine("      REM CE");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      DELETE STRU");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      $!zOwn");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ELSE");
                sb.AppendLine("    !out.append('RESULT=NONE')");
                sb.AppendLine("    !out.append('TYPE=' + !curType)");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ENDIF");

                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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
                    statusMessage = "Delete command did not return status from " + HostName + ".";
                    return false;
                }

                var d = ParseKeyValues(File.ReadAllLines(outPath));
                string resKind = Get(d, "RESULT");
                if (resKind == "ATTA")
                {
                    deletedTag = Get(d, "TAG");
                    statusMessage = "Deleted support pipe attachment (ATTA" + (!string.IsNullOrEmpty(deletedTag) ? " '" + deletedTag + "'" : "") + ") cleanly without =0/0 error.";
                    return true;
                }
                if (resKind == "STRU")
                {
                    string sName = Get(d, "NAME").TrimStart('/');
                    string sDesc = Get(d, "DESC");
                    deletedTag = sName;
                    string pipeName = "";
                    if (!string.IsNullOrEmpty(sDesc) && sDesc.IndexOf('|') >= 0)
                    {
                        string[] dp = sDesc.Split('|');
                        if (dp.Length >= 1 && !string.IsNullOrEmpty(dp[0].Trim())) deletedTag = dp[0].Trim();
                        if (dp.Length >= 4) pipeName = dp[3].Trim();
                    }

                    // Also remove linked ATTA on host pipe if present
                    if (!string.IsNullOrEmpty(pipeName) && pipeName.StartsWith("/") && !string.IsNullOrEmpty(deletedTag))
                    {
                        DeleteLinkedAttaByTag(pipeName, deletedTag);
                    }

                    statusMessage = "Deleted support [" + deletedTag + "] (and its linked pipe ATTA) cleanly.";
                    return true;
                }

                statusMessage = "Select a Support (STRU/member) or Support Attachment (ATTA) in PDMS first to delete it.";
                return false;
            }
            catch (Exception ex)
            {
                statusMessage = "Safe delete error: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Repairs all existing legacy ATTA elements with SPREF = Nulref (=0/0) across the MDB (or selected PIPE/SITE)
        /// by assigning their exact catalog SPREF &amp; LSTU from their owning Branch's Line Class (PSPE, e.g. /A1O/SGPCATA:125) and bore,
        /// so PDMS native Delete / Modify / Isodraft work without any =0/0 error.
        /// </summary>
        public bool RepairNullSprefAttas(out string statusMessage)
        {
            statusMessage = "";
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_repair_attas.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_repair_attas.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendLine("!fixedCount = 0");
                sb.AppendLine("!checkedCount = 0");
                sb.AppendLine("VAR !allAttas COLLECT ALL ATTA");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !allAttas = object ARRAY()");
                sb.AppendLine("ENDHANDLE");

                sb.AppendLine("DO !a VALUES !allAttas");
                sb.AppendLine("  !ad = !a.DBREF()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !checkedCount = !checkedCount + 1");
                sb.AppendLine("  !sp = object DBREF()");
                sb.AppendLine("  !sp = !ad.SPREF");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !sp = object DBREF()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!sp NEQ NULREF) THEN");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !br = !ad.OWNER");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!br EQ NULREF OR !br.TYPE NEQ 'BRAN') THEN");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !branSpec = !br.PSPE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !branSpec = object DBREF()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!branSpec EQ NULREF) THEN");
                sb.AppendLine("    !branSpec = !br.OWNER.PSPE");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !branSpec = object DBREF()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !segBore = 100");
                sb.AppendLine("  !segBore = !br.HBORE.REAL()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !segBore = 100");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  $!ad");
                sb.Append(PdmsCommandGenerator.BuildAttaCatalogSelectBlock("  ", "!branSpec", "!segBore", ""));
                sb.AppendLine("  IF (!branSpec NEQ NULREF) THEN");
                sb.AppendLine("    SEL LSTU WITH SPEC $!branSpec");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SEL LSTU");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  IF (!!CE.SPREF NEQ NULREF) THEN");
                sb.AppendLine("    !fixedCount = !fixedCount + 1");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ENDDO");

                sb.AppendLine("$!savedCe");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!out.append('CHECKED=' + !checkedCount.STRING())");
                sb.AppendLine("!out.append('FIXED=' + !fixedCount.STRING())");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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

                if (File.Exists(outPath))
                {
                    var d = ParseKeyValues(File.ReadAllLines(outPath));
                    string chk = Get(d, "CHECKED");
                    string fxd = Get(d, "FIXED");
                    statusMessage = string.Format("تعمیر کاتالوگ ATTA انجام شد: از {0} اتچمنت بررسی‌شده، {1} اتچمنت فاقد کاتالوگ (Spref Nulref) به SPREF کلاس خط و سایز لوله متصل شدند و اکنون به راحتی قابل ویرایش و حذف هستند.",
                        string.IsNullOrEmpty(chk) ? "0" : chk, string.IsNullOrEmpty(fxd) ? "0" : fxd);
                    return true;
                }

                statusMessage = "فرمان تعمیر ATTA اجرا شد.";
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در تعمیر SPREF اتچمنت‌ها: " + ex.Message;
                return false;
            }
        }

        private void DeleteLinkedAttaByTag(string pipeName, string supportTag)
        {
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_del_linked_atta.mac");
                string safeTag = supportTag.Replace("'", "''");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendFormat("{0}\r\n", pipeName);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ELSEHANDLE NONE");
                sb.AppendLine("  VAR !attas COLLECT ALL ATTA FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !attas = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !a VALUES !attas");
                sb.AppendLine("    !ad = !a.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !st = ''");
                sb.AppendLine("    !st = !ad.stex");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendFormat("    IF (!st EQ '{0}') THEN\r\n", safeTag);
                sb.AppendLine("      !bOwn = !ad.owner");
                sb.AppendLine("      $!ad");
                sb.AppendLine("      REM CE");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      DELETE ATTA");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      $!bOwn");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDDO");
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
            }
            catch
            {
            }
        }

        /// <summary>
        /// Displays or clears floating 3D Support Tag Callouts (AID NUMBER 9877) above all placed pipe supports in PDMS / E3D.
        /// </summary>
        public bool Set3DSupportTagsVisible(bool visible, string targetZone, out string statusMessage)
        {
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_3d_tags.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("AID CLEAR ALL 9877");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                if (!visible)
                {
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
                    statusMessage = "Cleared 3D Support Tag callouts in " + HostName + ".";
                    return true;
                }

                string rawZone = (targetZone ?? "").Trim();
                bool allZones = string.IsNullOrEmpty(rawZone) ||
                                string.Equals(rawZone, "(All Zones)", StringComparison.OrdinalIgnoreCase);
                string zoneScope = allZones ? "" : (rawZone.StartsWith("/") ? rawZone : "/" + rawZone);

                sb.AppendLine("!savedCe = !!CE");
                sb.AppendLine("!strus = object ARRAY()");
                if (!allZones)
                {
                    sb.AppendFormat("{0}\r\n", zoneScope);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  VAR !strus COLLECT ALL STRU WITH (PURP EQ SUPP)");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !strus = object ARRAY()");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  VAR !strus COLLECT ALL STRU FOR CE");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !strus = object ARRAY()");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("ENDHANDLE");
                }
                else
                {
                    sb.AppendLine("VAR !strus COLLECT ALL STRU WITH (PURP EQ SUPP)");
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  VAR !strus COLLECT ALL STRU");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !strus = object ARRAY()");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("ENDHANDLE");
                }

                sb.AppendLine("DO !s VALUES !strus");
                sb.AppendLine("  !sd = !s.dbref()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sPurp = ''");
                sb.AppendLine("  !sPurp = !sd.purpose.string().upcase()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sDesc = ''");
                sb.AppendLine("  !sDesc = !sd.description");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!sPurp NEQ 'SUPP' AND !sDesc.match('|') EQ 0) THEN");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !sp = !sd.position.wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !lbl = !sd.name.after('/')");
                sb.AppendLine("  IF (!sDesc.match('|') GT 0) THEN");
                sb.AppendLine("    !lbl = !sDesc.before('|').trim()");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !lbl = !lbl.replace('''', '')");
                sb.AppendLine("  !eS = !sp.east.string()");
                sb.AppendLine("  !nS = !sp.north.string()");
                sb.AppendLine("  !u1S = !sp.up.string()");
                sb.AppendLine("  !u2S = (!sp.up + 300).string()");
                sb.AppendLine("  AID LINE NUMBER 9877 E $!eS N $!nS U $!u1S TO E $!eS N $!nS U $!u2S");
                sb.AppendLine("  AID TEXT NUMBER 9877 '$!lbl' AT E $!eS N $!nS U $!u2S");
                sb.AppendLine("ENDDO");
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

                statusMessage = "Displayed 3D Support Tag callouts above all supports in " + (allZones ? "MDB" : zoneScope) + ".";
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "3D tag display error: " + ex.Message;
                return false;
            }
        }

        #region INwdLineClassHost (Color Pipes by Line Class / PSPEC & Export Colored RVM / NWD)

        public List<string> GetAvailablePipingSites()
        {
            var sites = new List<string>();
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_sites.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_sites.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!arr = object ARRAY()");
                sb.AppendLine("VAR !sList COLLECT ALL SITE");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !sList = object ARRAY()");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("DO !s VALUES !sList");
                sb.AppendLine("  !sd = !s.dbref()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sn = !sd.name");
                sb.AppendLine("  IF (!sn.length() GT 1) THEN");
                sb.AppendLine("    !arr.append(!sn)");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ENDDO");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !arr)");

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

                if (File.Exists(outPath))
                {
                    foreach (string line in File.ReadAllLines(outPath))
                    {
                        string t = line.Trim();
                        if (t.StartsWith("/") && !sites.Contains(t))
                            sites.Add(t);
                    }
                }
            }
            catch
            {
            }
            return sites;
        }

        public List<PdmsScopeItem> GetAvailableSitesAndZones()
        {
            var items = new List<PdmsScopeItem>();
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_sites_zones.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_sites_zones.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!saved = !!CE");
                sb.AppendLine("!arr = object ARRAY()");
                sb.AppendLine("VAR !sList COLLECT ALL SITE");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !sList = object ARRAY()");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("DO !s VALUES !sList");
                sb.AppendLine("  !sd = !s.dbref()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sn = ''");
                sb.AppendLine("  !sn = !sd.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!sn.length() LE 1) THEN");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !arr.append('SITE~' + !sn + '~' + !sn)");
                sb.AppendLine("  $!sd");
                sb.AppendLine("  VAR !zList COLLECT ALL ZONE FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !zList = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !z VALUES !zList");
                sb.AppendLine("    !zd = !z.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !zn = ''");
                sb.AppendLine("    !zn = !zd.name");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!zn.length() GT 1 AND !zn.substring(1, 1) EQ '/') THEN");
                sb.AppendLine("      !arr.append('ZONE~' + !sn + '~' + !zn)");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDDO");
                sb.AppendLine("ENDDO");
                sb.AppendLine("$!saved");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !arr)");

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

                if (File.Exists(outPath))
                {
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (string raw in File.ReadAllLines(outPath))
                    {
                        string t = raw.Trim();
                        if (string.IsNullOrEmpty(t)) continue;
                        string[] tk = t.Split('~');
                        if (tk.Length < 3) continue;
                        string kind = tk[0].Trim().ToUpperInvariant();
                        string siteNm = tk[1].Trim();
                        string elNm = tk[2].Trim();
                        if (!elNm.StartsWith("/")) continue;
                        string dedup = kind + "|" + elNm;
                        if (seen.Contains(dedup)) continue;
                        seen.Add(dedup);

                        items.Add(new PdmsScopeItem
                        {
                            Kind = kind,
                            SiteName = siteNm,
                            PdmsExpr = elNm,
                            DisplayText = kind == "ZONE"
                                ? ("    [ZONE] " + elNm)
                                : ("[SITE] " + elNm)
                        });
                    }
                }
            }
            catch
            {
            }

            if (items.Count == 0)
            {
                foreach (string s in GetAvailablePipingSites())
                {
                    items.Add(new PdmsScopeItem
                    {
                        Kind = "SITE",
                        SiteName = s,
                        PdmsExpr = s,
                        DisplayText = "[SITE] " + s
                    });
                }
            }

            return items;
        }

        public string GetActiveCeScopeExpression(out string displayLabel)
        {
            displayLabel = "";
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_ce_scope.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_ce_scope.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendLine("!cur = !!CE");
                sb.AppendLine("DO !i FROM 1 TO 6");
                sb.AppendLine("  !tp = ''");
                sb.AppendLine("  !tp = !cur.type.upcase()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!tp EQ 'WORL' OR !tp EQ 'WORLD' OR !tp EQ '') THEN");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  IF (!tp EQ 'SITE' OR !tp EQ 'ZONE' OR !tp EQ 'PIPE') THEN");
                sb.AppendLine("    !nm = !cur.name");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !nm = ''");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !rf = !cur.ref.string()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !rf = ''");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !out.append('TYPE=' + !tp)");
                sb.AppendLine("    !out.append('NAME=' + !nm)");
                sb.AppendLine("    !out.append('REF=' + !rf)");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !cur = !cur.owner");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDDO");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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

                if (File.Exists(outPath))
                {
                    var d = ParseKeyValues(File.ReadAllLines(outPath));
                    string tp = Get(d, "TYPE");
                    string nm = Get(d, "NAME");
                    string rf = Get(d, "REF");
                    if (!string.IsNullOrEmpty(nm) && !nm.StartsWith("="))
                    {
                        string expr = nm.StartsWith("/") ? nm : ("/" + nm);
                        displayLabel = tp + " " + expr;
                        return expr;
                    }
                    if (!string.IsNullOrEmpty(rf) && rf != "=0/0")
                    {
                        displayLabel = tp + " " + rf;
                        return rf;
                    }
                }
            }
            catch
            {
            }
            return "";
        }

        public List<ScannedPipeLineClassItem> ScanPipingLineClasses(string siteScope, out string statusMessage)
        {
            var list = new List<ScannedPipeLineClassItem>();
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_pipe_classes.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_pipe_classes.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                string cleanSite = (siteScope ?? "").Trim();
                bool allSites = string.IsNullOrEmpty(cleanSite) || cleanSite.StartsWith("(");
                if (!allSites && !cleanSite.StartsWith("/") && !cleanSite.StartsWith("="))
                    cleanSite = "/" + cleanSite;

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendLine("!pipes = object ARRAY()");
                if (!allSites)
                {
                    sb.AppendFormat("{0}\r\n", cleanSite);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  !pipes = object ARRAY()");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  IF (!!CE.type EQ 'PIPE') THEN");
                    sb.AppendLine("    !pipes.append(!!CE.ref.string())");
                    sb.AppendLine("  ELSE");
                    sb.AppendLine("    VAR !pipes COLLECT ALL PIPE FOR CE");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      !pipes = object ARRAY()");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("  ENDIF");
                    sb.AppendLine("ENDHANDLE");
                }
                else
                {
                    sb.AppendLine("VAR !pipes COLLECT ALL PIPE");
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  !pipes = object ARRAY()");
                    sb.AppendLine("ENDHANDLE");
                }

                sb.AppendLine("DO !p VALUES !pipes");
                sb.AppendLine("  !pd = !p.dbref()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !pRef = !pd.ref.string()");
                sb.AppendLine("  !pName = !pd.name");
                sb.AppendLine("  !pSpec = ''");
                sb.AppendLine("  !pSpec = !pd.pspec.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !pSpec = ''");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!pSpec.length() EQ 0) THEN");
                sb.AppendLine("    !pSpec = !pd.members[1].pspec.name");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pSpec = ''");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !out.append(!pRef + '~' + !pName + '~' + !pSpec)");
                sb.AppendLine("ENDDO");
                sb.AppendLine("$!savedCe");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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

                var uniqueClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(outPath))
                {
                    foreach (string rawLine in File.ReadAllLines(outPath))
                    {
                        string l = rawLine.Trim();
                        if (string.IsNullOrEmpty(l)) continue;
                        string[] tk = l.Split('~');
                        if (tk.Length < 2) continue;
                        string pRef = tk[0].Trim();
                        string pName = tk[1].Trim();
                        string pSpec = tk.Length >= 3 ? tk[2].Trim() : "";
                        string cls = LineClassColorManager.ExtractLineClass(pSpec, pName, "");
                        uniqueClasses.Add(cls);

                        list.Add(new ScannedPipeLineClassItem
                        {
                            PipeRef = pRef,
                            PipeName = pName,
                            RawPspec = pSpec,
                            LineClass = cls
                        });
                    }
                }

                statusMessage = string.Format("اسکن تکمیل شد: {0} خط لوله در {1} کلاس خط (PSPEC / Line Class) شناسایی شد.",
                    list.Count, uniqueClasses.Count);
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در اسکن کلاس خطوط از PDMS: " + ex.Message;
            }
            return list;
        }

        private void AppendAvevaColorRulesScript(
            StringBuilder sb,
            IList<ScannedPipeLineClassItem> pipes,
            IDictionary<string, LineClassRgb> classColors,
            bool forRvmExport)
        {
            var classToPdmsCol = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var classToRawPspecs = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var usedColNumbers = new HashSet<int>();

            foreach (var p in pipes)
            {
                string cls = string.IsNullOrEmpty(p.LineClass) ? "UNCLASSIFIED" : p.LineClass;
                if (!classToPdmsCol.ContainsKey(cls))
                {
                    LineClassRgb rgb = LineClassColorManager.ResolveColor(cls, classColors);
                    PdmsStandardColour stdCol = LineClassColorManager.MapRgbToPdmsReviewColour(rgb);
                    int colNum = stdCol.Number;
                    classToPdmsCol[cls] = colNum;
                    usedColNumbers.Add(colNum);
                }
                if (!string.IsNullOrEmpty(p.RawPspec) && p.RawPspec.StartsWith("/"))
                {
                    List<string> rawList;
                    if (!classToRawPspecs.TryGetValue(cls, out rawList))
                    {
                        rawList = new List<string>();
                        classToRawPspecs[cls] = rawList;
                    }
                    if (!rawList.Contains(p.RawPspec))
                        rawList.Add(p.RawPspec);
                }
            }

            if (forRvmExport)
            {
                // Official AVEVA PDMS 12.1 SP4 Review Export AutoColour commands (from PDMSUI\intf\review\mexpmain)
                sb.AppendLine("export autocolour on");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("export autocolour reset");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                foreach (var kv in classToPdmsCol)
                {
                    List<string> pspecs;
                    if (classToRawPspecs.TryGetValue(kv.Key, out pspecs))
                    {
                        foreach (string ps in pspecs)
                        {
                            string safePs = ps.Replace("'", "");
                            sb.AppendFormat(CultureInfo.InvariantCulture,
                                "export autocolour ALL ( PIPE BRAN ) WITH ( NAME OF PSPE EQ '{0}' ) colour {1}\r\n", safePs, kv.Value);
                            sb.AppendLine("HANDLE ANY");
                            sb.AppendLine("ENDHANDLE");
                        }
                    }
                }
                return;
            }

            // Live 3D View AutoColour + Enhance in PDMS Design
            sb.AppendLine("AUTOCOLOUR ON");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("AUTOCOLOUR RESET");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");

            foreach (var kv in classToPdmsCol)
            {
                List<string> pspecs;
                if (classToRawPspecs.TryGetValue(kv.Key, out pspecs))
                {
                    foreach (string ps in pspecs)
                    {
                        string safePs = ps.Replace("'", "");
                        sb.AppendFormat(CultureInfo.InvariantCulture,
                            "AUTOCOLOUR ALL ( PIPE BRAN ) WITH ( NAME OF PSPE EQ '{0}' ) COLOUR {1} TRANSLUCENCY 0 EDGES OFF\r\n", safePs, kv.Value);
                        sb.AppendLine("HANDLE ANY");
                        sb.AppendLine("ENDHANDLE");
                    }
                }
            }

            foreach (var p in pipes)
            {
                string nav = !string.IsNullOrEmpty(p.PipeRef) && p.PipeRef != "=0/0" ? p.PipeRef : p.PipeName;
                if (string.IsNullOrEmpty(nav)) continue;
                int colNum;
                if (!classToPdmsCol.TryGetValue(p.LineClass ?? "UNCLASSIFIED", out colNum)) continue;
                sb.AppendFormat(CultureInfo.InvariantCulture, "ENHANCE {0} COLOUR {1}\r\n", nav, colNum);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
            }

            sb.AppendLine("AUTOCOLOUR ON");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
            sb.AppendLine("REPR UPDATE");
            sb.AppendLine("HANDLE ANY");
            sb.AppendLine("ENDHANDLE");
        }

        public bool ApplyLineClassColorsIn3DView(
            IList<ScannedPipeLineClassItem> pipes,
            IDictionary<string, LineClassRgb> classColors,
            out string statusMessage)
        {
            if (pipes == null || pipes.Count == 0)
            {
                statusMessage = "هیچ خط لوله‌ای برای رنگ‌آمیزی یافت نشد.";
                return false;
            }
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_apply_linecolors.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                AppendAvevaColorRulesScript(sb, pipes, classColors, false);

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

                statusMessage = string.Format("رنگ‌بندی بر اساس کلاس خط (استاندارد Review Colour 1..50) روی {0} خط لوله در نمای سه‌بعدی {1} اعمال شد.",
                    pipes.Count, HostName);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در اعمال رنگ کلاس خط: " + ex.Message;
                return false;
            }
        }

        public bool ExportColoredRvmAndNwd(
            string siteScope,
            string targetRvmOrNwdPath,
            IList<ScannedPipeLineClassItem> pipes,
            IDictionary<string, LineClassRgb> classColors,
            out string statusMessage)
        {
            try
            {
                string outDir = Path.GetDirectoryName(targetRvmOrNwdPath) ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                if (!Directory.Exists(outDir)) Directory.CreateDirectory(outDir);

                bool requestedNwd = targetRvmOrNwdPath.EndsWith(".nwd", StringComparison.OrdinalIgnoreCase);
                string finalRvmPath = requestedNwd
                    ? Path.ChangeExtension(targetRvmOrNwdPath, ".rvm")
                    : targetRvmOrNwdPath;
                string finalNwdPath = requestedNwd
                    ? targetRvmOrNwdPath
                    : Path.ChangeExtension(targetRvmOrNwdPath, ".nwd");

                // Stage to clean space-free Windows path (exact format used by PDMSUI\intf\review\mexpmain: NO leading '/' and NO 'OVER'!)
                string stageDir = @"C:\Users\Public\PipingToolsStage";
                try { if (!Directory.Exists(stageDir)) Directory.CreateDirectory(stageDir); }
                catch { stageDir = Path.GetTempPath().TrimEnd('\\', '/'); }

                string stageRvm = Path.Combine(stageDir, "vfr_lineclass_export.rvm");
                if (File.Exists(stageRvm)) File.Delete(stageRvm);

                string cleanSite = (siteScope ?? "").Trim();
                bool allSites = string.IsNullOrEmpty(cleanSite) || cleanSite.StartsWith("(");
                List<string> sitesToExport = new List<string>();
                if (!allSites)
                {
                    sitesToExport.Add(cleanSite.StartsWith("/") ? cleanSite : "/" + cleanSite);
                }
                else
                {
                    sitesToExport.AddRange(GetAvailablePipingSites());
                }

                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_export_rvm.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("repre tube on");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("repre lev pipe 6");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                // Exact AVEVA PDMS 12.1 SP4 official Review Export driver & sequence (PDMSUI\intf\review\mexpmain + DRIVER-CONFIG)
                sb.AppendLine("export system /expdri.so");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("export file \"{0}\"\r\n", stageRvm);
                sb.AppendLine("export encoding utfeight");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("export filenote 'PipingTools Line-Class Colored Review Model - Supported by Vista Faraz Bam Co.'");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("export holes on");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                if (pipes != null && pipes.Count > 0)
                    AppendAvevaColorRulesScript(sb, pipes, classColors, true);

                sb.AppendLine("export repr on");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                if (sitesToExport.Count > 0)
                {
                    foreach (string st in sitesToExport)
                    {
                        sb.AppendFormat("export {0}\r\n", st);
                        sb.AppendLine("HANDLE ANY");
                        sb.AppendLine("ENDHANDLE");
                    }
                }
                else
                {
                    sb.AppendLine("export ALL SITE");
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ENDHANDLE");
                }
                sb.AppendLine("export finish");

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

                if (!File.Exists(stageRvm) || new FileInfo(stageRvm).Length == 0)
                {
                    statusMessage = "فایل RVM تولید نشد (لطفاً Command Window نرم‌افزار PDMS را بررسی کنید و مطمئن شوید SITE انتخابی دارای المان سه‌بعدی لوله‌کشی است).";
                    return false;
                }

                // Ensure pipes are scanned if caller passed empty list
                if (pipes == null || pipes.Count == 0)
                {
                    string scanMsg;
                    pipes = ScanPipingLineClasses(siteScope, out scanMsg);
                }

                // Directly stamp Line Class colour indices onto EVERY PIPE, BRAN, and child component CNTB (ELBO, FLAN, TEE, VALV, REDU, TUBI)
                // AND write full 24-bit RGB COLR chunks right before END: so Navisworks (.rvm / .nwd) displays 100% vivid colors!
                PdmsRvmColorStats colStats = PdmsRvmIfcEngine.ApplyLineClassColorsToRvmFile(stageRvm, pipes, classColors);

                File.Copy(stageRvm, finalRvmPath, true);
                try { File.Delete(stageRvm); } catch { }

                // Write Navisworks Appearance Profiler XML alongside RVM/NWD
                string xmlPath = Path.Combine(outDir, "Navisworks_LineClass_AppearanceProfiler.xml");
                LineClassColorManager.WriteNavisworksAppearanceProfilerXml(xmlPath, classColors);

                // Attempt automatic compilation into .NWD if Autodesk Navisworks is installed
                string nwdNote;
                bool compiledNwd = LineClassColorManager.TryCompileToNwdWithNavisworks(new[] { finalRvmPath }, finalNwdPath, out nwdNote);

                statusMessage = compiledNwd
                    ? string.Format("فایل رنگی RVM و فایل نهایی Navisworks (.NWD) با اعمال مستقیم رنگ RGB روی {0} المان در {1} کلاس خط با موفقیت ساخته شدند:\r\n• NWD: {2}\r\n• RVM: {3}",
                        colStats.ColoredContainers, colStats.DistinctClassesColored, finalNwdPath, finalRvmPath)
                    : string.Format("فایل سه‌بعدی رنگی RVM با تزریق مستقیم رنگ RGB روی {0} المان ({1} خط لوله در {2} کلاس خط) با موفقیت ساخته شد:\r\n• RVM: {3}\r\n\r\nفایل RVM را مستقیماً در Navisworks باز کنید؛ تمام رنگ‌های کلاس خط در جدول COLR و تمام اتصالات اعمال شده است.",
                        colStats.ColoredContainers, colStats.MatchedPipes, colStats.DistinctClassesColored, finalRvmPath);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در خروجی RVM / NWD: " + ex.Message;
                return false;
            }
        }

        public bool ExportPipingIfc(
            string siteOrCeScope,
            string targetIfcPath,
            IList<ScannedPipeLineClassItem> pipes,
            IDictionary<string, LineClassRgb> classColors,
            PdmsIfcExportOptions options,
            out PdmsIfcExportStats stats,
            out string statusMessage)
        {
            stats = new PdmsIfcExportStats();
            try
            {
                if (options == null) options = new PdmsIfcExportOptions();

                string stageDir = @"C:\Users\Public\PipingToolsStage";
                try { if (!Directory.Exists(stageDir)) Directory.CreateDirectory(stageDir); }
                catch { stageDir = Path.GetTempPath().TrimEnd('\\', '/'); }

                string stageRvm = Path.Combine(stageDir, "vfr_ifc_stage.rvm");
                if (File.Exists(stageRvm)) File.Delete(stageRvm);

                string cleanScope = (siteOrCeScope ?? "").Trim();
                bool allSites = string.IsNullOrEmpty(cleanScope) || cleanScope.StartsWith("(");
                var scopesToExport = new List<string>();
                if (!allSites)
                {
                    if (!cleanScope.StartsWith("/") && !cleanScope.StartsWith("="))
                        cleanScope = "/" + cleanScope;
                    scopesToExport.Add(cleanScope);
                }
                else
                {
                    scopesToExport.AddRange(GetAvailablePipingSites());
                }

                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_export_ifc_stage.mac");
                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("repre tube on");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("repre lev pipe 6");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine(options.IncludeInsulation ? "repre insu on transl 25" : "repre insu off");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                sb.AppendLine("export system /expdri.so");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("export file \"{0}\"\r\n", stageRvm);
                sb.AppendLine("export encoding utfeight");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("export holes on");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("export repr on");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");

                if (scopesToExport.Count > 0)
                {
                    foreach (string sc in scopesToExport)
                    {
                        sb.AppendFormat("export {0}\r\n", sc);
                        sb.AppendLine("HANDLE ANY");
                        sb.AppendLine("ENDHANDLE");
                    }
                }
                else
                {
                    sb.AppendLine("export ALL SITE");
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ENDHANDLE");
                }
                sb.AppendLine("export finish");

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

                if (!File.Exists(stageRvm) || new FileInfo(stageRvm).Length == 0)
                {
                    statusMessage = "استخراج هندسه سه‌بعدی از PDMS ناموفق بود. مطمئن شوید محدوده انتخابی دارای لوله‌کشی سه‌بعدی است.";
                    return false;
                }

                if (pipes == null || pipes.Count == 0)
                {
                    string scanMsg;
                    pipes = ScanPipingLineClasses(siteOrCeScope, out scanMsg);
                }

                // Automatically scan all PDMS Pipe Support ATTA tags in this scope and embed them into the IFC
                // so Autodesk Revit can 1-click auto-build all Parametric Pipe Support Families directly from the IFC!
                if (options.IncludeAttaSupportMarkers && (options.SupportAttas == null || options.SupportAttas.Count == 0))
                {
                    string attaScanMsg;
                    options.SupportAttas = ScanPipeAttasForAutoSupport(siteOrCeScope, "", out attaScanMsg);
                }

                stats = PdmsRvmIfcEngine.ConvertRvmToIfcFile(stageRvm, targetIfcPath, pipes, classColors, options);
                try { File.Delete(stageRvm); } catch { }

                if (stats.ExportedElements == 0)
                {
                    statusMessage = "هیچ المان سه‌بعدی لوله‌کشی در محدوده انتخابی برای تبدیل به IFC یافت نشد.";
                    return false;
                }

                string schemaLabel = options.UseIfc4 ? "IFC4 Reference View" : "IFC2x3 Coordination View 2.0";
                string coordSummary = options.CoordinateMode == IfcCoordinateMode.PdmsWorldOriginal
                    ? "مختصات خام PDMS World (بدون جابه‌جایی)"
                    : (options.CoordinateMode == IfcCoordinateMode.UtmSharedCoordinates
                        ? string.Format(CultureInfo.InvariantCulture,
                            "UTM / Shared Coordinates (Zone {0}) — IfcSite/MapConversion: E={1:0.#}, N={2:0.#}, EL={3:0.#}mm",
                            options.UtmZone ?? "39N", stats.UtmSitePlacementEMm, stats.UtmSitePlacementNMm, stats.UtmSitePlacementZMm)
                        : string.Format(CultureInfo.InvariantCulture,
                            "تبدیل به Revit (0,0) — مبدا PDMS: E={0:0.#}, N={1:0.#}, EL={2:0.#}mm -> تراز پایه رویت: {3:0.#}mm (زاویه {4:0.##}°)",
                            stats.AppliedOriginEMm, stats.AppliedOriginNMm, stats.AppliedOriginZMm,
                            stats.TargetRevitBaseElMm, stats.PlanRotationDeg));
                statusMessage = string.Format(
                    "مدل سه‌بعدی استاندارد {0} خطوط لوله با موفقیت تولید شد:\r\n" +
                    "• مختصات و تراز: {7}\r\n" +
                    "• تعداد خطوط لوله (IfcSystem): {1} لاین\r\n" +
                    "• تعداد المان‌های BIM (لوله، زانویی، فلنج، سه‌راهی، شیرآلات): {2} المان\r\n" +
                    "• تعداد مارکرهای ATTA ساپورت درج‌شده برای ساخت خودکار در Revit: {8} عدد\r\n" +
                    "• احجام تحلیلی دقیق (Analytical Cylinders/Boxes): {3} عدد\r\n" +
                    "• احجام منحنی و چندوجهی (Elbows / Reducers / Valves Brep): {4} عدد\r\n" +
                    "• تعداد فایل IFC خروجی: {5}\r\n" +
                    "• مسیر ذخیره: {6}",
                    schemaLabel,
                    stats.ExportedPipes,
                    stats.ExportedElements,
                    stats.AnalyticalSolids,
                    stats.BrepSolids,
                    stats.OutputFiles.Count,
                    options.SeparateFilePerLine ? (Path.GetDirectoryName(targetIfcPath) ?? targetIfcPath) : targetIfcPath,
                    coordSummary,
                    stats.ExportedAttaMarkers);
                return true;
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در تولید فایل IFC از PDMS: " + ex.Message;
                return false;
            }
        }

        /// <summary>
        /// Scans all Pipe Support Attachments (ATTA) inside the selected PDMS/E3D scope (SITE, ZONE, PIPE, or MDB),
        /// reading STEX, Name, Description, Pipe/Branch, PSPEC, Bore, exact 3D World Position, and exact Pipe Axis Direction
        /// for 1-click Auto-Build Supports in PDMS/E3D AND embedding into IFC for Revit Auto-Support Generation.
        /// </summary>
        public List<ScannedAttaSupportItem> ScanPipeAttasForAutoSupport(
            string scopeExpr,
            string targetSupportZone,
            out string statusMessage)
        {
            var results = new List<ScannedAttaSupportItem>();
            statusMessage = "";
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_scan_attas.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_scan_attas.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                string cleanScope = (scopeExpr ?? "").Trim();
                bool allScope = string.IsNullOrEmpty(cleanScope) || cleanScope.StartsWith("(");
                if (!allScope && !cleanScope.StartsWith("/") && !cleanScope.StartsWith("="))
                    cleanScope = "/" + cleanScope;

                string cleanSupZone = (targetSupportZone ?? "").Trim();
                if (!string.IsNullOrEmpty(cleanSupZone) && !cleanSupZone.StartsWith("/") && !cleanSupZone.StartsWith("="))
                    cleanSupZone = "/" + cleanSupZone;

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!saved = !!CE");
                sb.AppendLine("!out = object ARRAY()");

                // 1. Collect existing Support STRUs (pos + standard code) in targetSupportZone so combined supports (e.g. RF7F + GS6B at same point) are NOT blocked
                sb.AppendLine("!existingPos = object ARRAY()");
                if (!string.IsNullOrEmpty(cleanSupZone))
                {
                    sb.AppendFormat("{0}\r\n", cleanSupZone);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  VAR !sRefs COLLECT ALL STRU FOR CE");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !sRefs = object ARRAY()");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("  DO !sr VALUES !sRefs");
                    sb.AppendLine("    !sd = !sr.DBREF()");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      SKIP");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    !sDesc = ''");
                    sb.AppendLine("    !sDesc = !sd.DESC");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    !sp = !sd.POSITION.WRT(WORLD)");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      SKIP");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    !out.append('EXSTRU~' + !sd.NAME + '~' + !sDesc + '~' + !sp.EAST.STRING() + '~' + !sp.NORTH.STRING() + '~' + !sp.UP.STRING())");
                    sb.AppendLine("  ENDDO");
                    sb.AppendLine("ENDHANDLE");
                }

                // 2. Collect all ATTA elements in the requested piping scope
                sb.AppendLine("!attas = object ARRAY()");
                if (!allScope)
                {
                    sb.AppendFormat("{0}\r\n", cleanScope);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  !attas = object ARRAY()");
                    sb.AppendLine("ELSEHANDLE NONE");
                    sb.AppendLine("  IF (!!CE.TYPE EQ 'ATTA') THEN");
                    sb.AppendLine("    !attas.append(!!CE.REF.STRING())");
                    sb.AppendLine("  ELSE");
                    sb.AppendLine("    VAR !attas COLLECT ALL ATTA FOR CE");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      !attas = object ARRAY()");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("  ENDIF");
                    sb.AppendLine("ENDHANDLE");
                }
                else
                {
                    sb.AppendLine("VAR !attas COLLECT ALL ATTA");
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("  !attas = object ARRAY()");
                    sb.AppendLine("ENDHANDLE");
                }

                sb.AppendLine("DO !a VALUES !attas");
                sb.AppendLine("  !ad = !a.DBREF()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !aRef = !ad.REF.STRING()");
                sb.AppendLine("  !aName = ''");
                sb.AppendLine("  !aName = !ad.NAME");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !aStex = ''");
                sb.AppendLine("  !aStex = !ad.STEX");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !aDesc = ''");
                sb.AppendLine("  !aDesc = !ad.DESC");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !br = !ad.OWNER");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !br = object DBREF()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !brName = ''");
                sb.AppendLine("  !piName = ''");
                sb.AppendLine("  !pSpec = ''");
                sb.AppendLine("  !bore = 100");
                sb.AppendLine("  !insu = 0");
                sb.AppendLine("  IF (!br NEQ NULREF) THEN");
                sb.AppendLine("    !brName = !br.NAME");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !pi = !br.OWNER");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pi = object DBREF()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!pi NEQ NULREF) THEN");
                sb.AppendLine("      !piName = !pi.NAME");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !pSpec = !pi.PSPE.NAME");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("    IF (!pSpec.LENGTH() EQ 0) THEN");
                sb.AppendLine("      !pSpec = !br.PSPE.NAME");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("    !bore = !br.HBORE.REAL()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !bore = 100");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !ab = !ad.ABORE.REAL()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !ab = 0");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!ab GT 5) THEN");
                sb.AppendLine("    !bore = !ab");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !pos = !ad.POSITION.WRT(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !dx = 1");
                sb.AppendLine("  !dy = 0");
                sb.AppendLine("  !dz = 0");
                sb.AppendLine("  !ldir = !ad.LDIR.WRT(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !ldir = !ad.P2.DIRECTION.WRT(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !ldir = object DIRECTION('E')");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !dx = !ldir.EAST");
                sb.AppendLine("  !dy = !ldir.NORTH");
                sb.AppendLine("  !dz = !ldir.UP");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !dx = 1");
                sb.AppendLine("    !dy = 0");
                sb.AppendLine("    !dz = 0");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !line = !aRef + '~' + !aName + '~' + !aStex + '~' + !aDesc + '~' + !piName + '~' + !brName + '~' + !pSpec + '~' + !bore.STRING() + '~' + !pos.EAST.STRING() + '~' + !pos.NORTH.STRING() + '~' + !pos.UP.STRING() + '~' + !dx.STRING() + '~' + !dy.STRING() + '~' + !dz.STRING() + '~0'");
                sb.AppendLine("  !out.append(!line)");
                sb.AppendLine("ENDDO");

                sb.AppendLine("$!saved");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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

                if (File.Exists(outPath))
                {
                    var existingStrus = new List<KeyValuePair<string, Vector3D>>();
                    foreach (string raw in File.ReadAllLines(outPath))
                    {
                        string ln = raw.Trim();
                        if (string.IsNullOrEmpty(ln)) continue;
                        string[] tk = ln.Split('~');

                        if (tk[0] == "EXSTRU" && tk.Length >= 6)
                        {
                            string sName = tk[1].Trim().TrimStart('/');
                            string sDesc = tk[2].Trim();
                            string keyStr = (sName + " " + sDesc).ToUpperInvariant();
                            var sp = new Vector3D(
                                ParseDistanceMm(tk[3], 0.0),
                                ParseDistanceMm(tk[4], 0.0),
                                ParseDistanceMm(tk[5], 0.0));
                            existingStrus.Add(new KeyValuePair<string, Vector3D>(keyStr, sp));
                            continue;
                        }

                        if (tk.Length < 15) continue;

                        double bore = ParseDistanceMm(tk[7], 100.0);
                        PipeSizeInfo sz = PipeSizeTable.FromBoreMm(bore);
                        string pSpec = tk[6].Trim();
                        string pipeNm = tk[4].Trim();
                        var posMm = new Vector3D(
                            ParseDistanceMm(tk[8], 0.0),
                            ParseDistanceMm(tk[9], 0.0),
                            ParseDistanceMm(tk[10], 0.0));
                        var dirVec = new Vector3D(
                            ParseDouble(tk[11], 1.0),
                            ParseDouble(tk[12], 0.0),
                            ParseDouble(tk[13], 0.0));
                        if (dirVec.Length < 1e-4) dirVec = new Vector3D(1, 0, 0);
                        else dirVec = dirVec.Normalize();

                        string stex = tk[2].Trim();
                        string stexUpper = stex.ToUpperInvariant();
                        string codePrefix = stexUpper.Split(new[] { '-', ' ', '_' }, StringSplitOptions.RemoveEmptyEntries).Length > 0
                            ? stexUpper.Split(new[] { '-', ' ', '_' }, StringSplitOptions.RemoveEmptyEntries)[0]
                            : "";

                        // Check if a support with the SAME standard code already sits within 800mm vertically / 150mm horizontally of this ATTA
                        bool alreadyExists = false;
                        for (int ei = 0; ei < existingStrus.Count; ei++)
                        {
                            Vector3D ep = existingStrus[ei].Value;
                            double dxy = Math.Sqrt((ep.X - posMm.X) * (ep.X - posMm.X) + (ep.Y - posMm.Y) * (ep.Y - posMm.Y));
                            double dz = Math.Abs(ep.Z - posMm.Z);
                            if (dxy <= 150.0 && dz <= 800.0)
                            {
                                if (string.IsNullOrEmpty(codePrefix) || existingStrus[ei].Key.IndexOf(codePrefix, StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    alreadyExists = true;
                                    break;
                                }
                            }
                        }

                        var item = new ScannedAttaSupportItem
                        {
                            AttaRef = tk[0].Trim(),
                            AttaName = tk[1].Trim(),
                            Stex = stex,
                            Description = tk[3].Trim(),
                            PipeName = pipeNm,
                            BranchName = tk[5].Trim(),
                            LineClass = LineClassColorManager.ExtractLineClass(pSpec, pipeNm, ""),
                            NominalBoreMm = bore,
                            NpsSize = sz.Nps,
                            PipeOdMm = sz.OdMm,
                            PositionMm = posMm,
                            PipeDir = dirVec,
                            AlreadyHasSupport = alreadyExists
                        };
                        results.Add(item);
                    }
                }

                statusMessage = string.Format("اسکن ATTA تکمیل شد: {0} اتچمنت ساپورت در محدوده انتخابی شناسایی شد.", results.Count);
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در اسکن ATTAهای PDMS: " + ex.Message;
            }
            return results;
        }

        private static double ParseDistanceMm(string s, double defVal)
        {
            if (string.IsNullOrEmpty(s)) return defVal;
            string raw = s.Trim();
            bool isInch = (raw.IndexOf("inch", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           raw.EndsWith("in", StringComparison.OrdinalIgnoreCase) ||
                           raw.EndsWith("\"")) &&
                          raw.IndexOf("mm", StringComparison.OrdinalIgnoreCase) < 0;
            double v = ParseDouble(raw, double.NaN);
            if (double.IsNaN(v)) return defVal;
            return isInch ? (v * 25.4) : v;
        }

        /// <summary>
        /// Scans structural steel beams (SCTN / GENSEC), slabs/decks (PANE / FLOOR / SLAB), structural boxes,
        /// AND imported STEP/CAD geometry (POHE / EXTR / GENPRI + flat horizontal POLO faces inside merged STEP POHEs)
        /// strictly WITHIN the 3D spatial box around the scanned ATTAs (fast PDMS spatial index query!),
        /// excluding PIPE/BRAN and PURP='SUPP' elements.
        /// </summary>
        public List<ScannedStructureSurface> ScanStructureSurfacesForAutoHeight(
            double minXMm, double maxXMm, double minYMm, double maxYMm, double minZMm, double maxZMm,
            out string statusMessage)
        {
            var surfaces = new List<ScannedStructureSurface>();
            statusMessage = "";
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_scan_struct.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_scan_struct.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                bool hasBounds = (maxXMm > minXMm) && (maxYMm > minYMm);
                string withinClause = "";
                if (hasBounds)
                {
                    double bx1 = Math.Floor(minXMm - 3000.0);
                    double bx2 = Math.Ceiling(maxXMm + 3000.0);
                    double by1 = Math.Floor(minYMm - 3000.0);
                    double by2 = Math.Ceiling(maxYMm + 3000.0);
                    double bz1 = Math.Floor(minZMm - 10000.0);
                    double bz2 = Math.Ceiling(maxZMm + 6000.0);
                    withinClause = string.Format(CultureInfo.InvariantCulture,
                        " WITHIN E {0:0} N {1:0} U {2:0} TO E {3:0} N {4:0} U {5:0}",
                        bx1, by1, bz1, bx2, by2, bz2);
                }

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!saved = !!CE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendFormat("!pipeMinZ = {0:0}\r\n", hasBounds ? minZMm : -99999999.0);
                sb.AppendFormat("!pipeMaxZ = {0:0}\r\n", hasBounds ? maxZMm : 99999999.0);

                // Collect structural steel, civil slabs/floors, AND imported STEP/CAD solids (POHE / EXTR / GENPRI)
                string[] typesToCollect = new[] { "SCTN", "GENSEC", "PANE", "FLOOR", "SLAB", "BOX", "EXTR", "POHE", "GENPRI" };
                for (int ti = 0; ti < typesToCollect.Length; ti++)
                {
                    string tp = typesToCollect[ti];
                    sb.AppendFormat("VAR !c{0} COLLECT ALL {1}{2}\r\n", ti, tp, withinClause);
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendFormat("  !c{0} = object ARRAY()\r\n", ti);
                    sb.AppendLine("ENDHANDLE");
                    sb.AppendFormat("DO !el VALUES !c{0}\r\n", ti);
                    sb.AppendLine("  !d = !el.DBREF()");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    SKIP");
                    sb.AppendLine("  ENDHANDLE");

                    // Skip piping elements (PIPE / BRAN) and pipe supports (PURP = SUPP)
                    sb.AppendLine("  !skipEl = FALSE");
                    sb.AppendLine("  !cur = !d");
                    sb.AppendLine("  DO !lvl FROM 1 TO 5");
                    sb.AppendLine("    !ct = ''");
                    sb.AppendLine("    !ct = !cur.TYPE");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    IF (!ct EQ 'PIPE' OR !ct EQ 'BRAN') THEN");
                    sb.AppendLine("      !skipEl = TRUE");
                    sb.AppendLine("      BREAK");
                    sb.AppendLine("    ENDIF");
                    sb.AppendLine("    !prp = ''");
                    sb.AppendLine("    !prp = !cur.PURP.STRING().UPCASE()");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    IF (!prp EQ 'SUPP') THEN");
                    sb.AppendLine("      !skipEl = TRUE");
                    sb.AppendLine("      BREAK");
                    sb.AppendLine("    ENDIF");
                    sb.AppendLine("    !cnm = ''");
                    sb.AppendLine("    !cnm = !cur.NAME.UPCASE()");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("    IF (!cnm.MATCH('PIPE-SUPPORT') GT 0 OR !cnm.MATCH('PIPE_SUPPORT') GT 0) THEN");
                    sb.AppendLine("      !skipEl = TRUE");
                    sb.AppendLine("      BREAK");
                    sb.AppendLine("    ENDIF");
                    sb.AppendLine("    !cur = !cur.OWNER");
                    sb.AppendLine("    HANDLE ANY");
                    sb.AppendLine("      BREAK");
                    sb.AppendLine("    ENDHANDLE");
                    sb.AppendLine("  ENDDO");
                    sb.AppendLine("  IF (!skipEl) THEN");
                    sb.AppendLine("    SKIP");
                    sb.AppendLine("  ENDIF");

                    sb.AppendLine("  !nm = ''");
                    sb.AppendLine("  !nm = !d.NAME");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("  ENDHANDLE");
                    sb.AppendLine("  !gotBox = FALSE");
                    sb.AppendLine("  !wv = !d.WVOLUME");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("    !gotBox = FALSE");
                    sb.AppendLine("  ELSEHANDLE NONE");
                    sb.AppendLine("    IF (!wv.SIZE() GE 6) THEN");
                    sb.AppendFormat("      !out.append('{0}~' + !nm + '~' + !wv[1].STRING() + '~' + !wv[2].STRING() + '~' + !wv[3].STRING() + '~' + !wv[4].STRING() + '~' + !wv[5].STRING() + '~' + !wv[6].STRING())\r\n", tp);
                    sb.AppendLine("      !gotBox = TRUE");

                    // CRITICAL FOR MERGED STEP MODELS (POHE):
                    // If a single imported STEP POHE contains BOTH a lower concrete deck AND tall columns/upper roof
                    // (its WVOLUME straddles the pipe elevations!), inspect its flat horizontal POLO faces so we capture
                    // the exact Top-Of-Concrete deck / beam surfaces inside the merged STEP polyhedron!
                    if (tp == "POHE")
                    {
                        sb.AppendLine("      !wz1 = !wv[3].REAL()");
                        sb.AppendLine("      !wz2 = !wv[6].REAL()");
                        sb.AppendLine("      !wDx = (!wv[4].REAL() - !wv[1].REAL()).ABS()");
                        sb.AppendLine("      !wDy = (!wv[5].REAL() - !wv[2].REAL()).ABS()");
                        sb.AppendLine("      HANDLE ANY");
                        sb.AppendLine("        !wz1 = 0");
                        sb.AppendLine("        !wz2 = 0");
                        sb.AppendLine("        !wDx = 0");
                        sb.AppendLine("        !wDy = 0");
                        sb.AppendLine("      ENDHANDLE");
                        // Only inspect POLO faces on large structural decks/buildings (>= 2.5m span), skipping dense curved pump meshes!
                        sb.AppendLine("      IF (!wz1 LT (!pipeMaxZ - 100) AND !wz2 GT (!pipeMinZ + 200) AND (!wDx GT 2500 OR !wDy GT 2500)) THEN");
                        sb.AppendLine("        VAR !polos COLLECT ALL POLO FOR $!d");
                        sb.AppendLine("        HANDLE ANY");
                        sb.AppendLine("          !polos = object ARRAY()");
                        sb.AppendLine("        ENDHANDLE");
                        sb.AppendLine("        !pLim = !polos.SIZE()");
                        sb.AppendLine("        IF (!pLim LE 600) THEN");
                        sb.AppendLine("          IF (!pLim GT 350) THEN");
                        sb.AppendLine("            !pLim = 350");
                        sb.AppendLine("          ENDIF");
                        sb.AppendLine("          DO !pi FROM 1 TO !pLim");
                        sb.AppendLine("            !pd = !polos[!pi].DBREF()");
                        sb.AppendLine("            HANDLE ANY");
                        sb.AppendLine("              SKIP");
                        sb.AppendLine("            ENDHANDLE");
                        sb.AppendLine("            !pw = !pd.WVOLUME");
                        sb.AppendLine("            HANDLE ANY");
                        sb.AppendLine("              SKIP");
                        sb.AppendLine("            ENDHANDLE");
                        sb.AppendLine("            IF (!pw.SIZE() GE 6) THEN");
                        sb.AppendLine("              !pDz = (!pw[6].REAL() - !pw[3].REAL()).ABS()");
                        sb.AppendLine("              !pDx = (!pw[4].REAL() - !pw[1].REAL()).ABS()");
                        sb.AppendLine("              !pDy = (!pw[5].REAL() - !pw[2].REAL()).ABS()");
                        sb.AppendLine("              HANDLE ANY");
                        sb.AppendLine("                SKIP");
                        sb.AppendLine("              ENDHANDLE");
                        sb.AppendLine("              IF (!pDz LT 25 AND (!pDx GT 250 OR !pDy GT 250) AND !pDx GT 80 AND !pDy GT 80) THEN");
                        sb.AppendLine("                !out.append('STEP_FACE~' + !nm + '~' + !pw[1].STRING() + '~' + !pw[2].STRING() + '~' + !pw[3].STRING() + '~' + !pw[4].STRING() + '~' + !pw[5].STRING() + '~' + !pw[6].STRING())");
                        sb.AppendLine("              ENDIF");
                        sb.AppendLine("            ENDIF");
                        sb.AppendLine("          ENDDO");
                        sb.AppendLine("        ENDIF");
                        sb.AppendLine("      ENDIF");
                    }

                    sb.AppendLine("    ENDIF");
                    sb.AppendLine("  ENDHANDLE");

                    if (tp == "SCTN" || tp == "GENSEC")
                    {
                        sb.AppendLine("  IF (NOT !gotBox) THEN");
                        sb.AppendLine("    !ps = !d.POSS.WRT(WORLD)");
                        sb.AppendLine("    !pe = !d.POSE.WRT(WORLD)");
                        sb.AppendLine("    HANDLE ANY");
                        sb.AppendLine("    ELSEHANDLE NONE");
                        sb.AppendFormat("      !out.append('LINE_{0}~' + !nm + '~' + !ps.EAST.STRING() + '~' + !ps.NORTH.STRING() + '~' + !ps.UP.STRING() + '~' + !pe.EAST.STRING() + '~' + !pe.NORTH.STRING() + '~' + !pe.UP.STRING())\r\n", tp);
                        sb.AppendLine("    ENDHANDLE");
                        sb.AppendLine("  ENDIF");
                    }
                    sb.AppendLine("ENDDO");
                }

                sb.AppendLine("$!saved");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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

                if (File.Exists(outPath))
                {
                    foreach (string raw in File.ReadAllLines(outPath))
                    {
                        string ln = raw.Trim();
                        if (string.IsNullOrEmpty(ln)) continue;
                        string[] tk = ln.Split('~');
                        if (tk.Length < 8) continue;

                        string tp = tk[0].Trim();
                        string nm = tk[1].Trim();
                        double x1 = ParseDistanceMm(tk[2], double.NaN);
                        double y1 = ParseDistanceMm(tk[3], double.NaN);
                        double z1 = ParseDistanceMm(tk[4], double.NaN);
                        double x2 = ParseDistanceMm(tk[5], double.NaN);
                        double y2 = ParseDistanceMm(tk[6], double.NaN);
                        double z2 = ParseDistanceMm(tk[7], double.NaN);
                        if (double.IsNaN(x1) || double.IsNaN(y1) || double.IsNaN(z1) ||
                            double.IsNaN(x2) || double.IsNaN(y2) || double.IsNaN(z2))
                            continue;

                        double pad = tp.StartsWith("LINE_", StringComparison.Ordinal) ? 100.0 : 0.0;
                        surfaces.Add(new ScannedStructureSurface
                        {
                            ElementType = tp.Replace("LINE_", ""),
                            Name = string.IsNullOrEmpty(nm) ? tp.Replace("LINE_", "") : nm,
                            MinXMm = Math.Min(x1, x2) - pad,
                            MaxXMm = Math.Max(x1, x2) + pad,
                            MinYMm = Math.Min(y1, y2) - pad,
                            MaxYMm = Math.Max(y1, y2) + pad,
                            MinZMm = Math.Min(z1, z2) - pad,
                            MaxZMm = Math.Max(z1, z2) + pad
                        });
                    }
                }

                statusMessage = string.Format("{0} سطح سازه‌ای/STEP در محدوده لوله‌ها برای محاسبه هوشمند طول پایه شناسایی شد.", surfaces.Count);
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در اسکن سازه‌ها: " + ex.Message;
            }
            return surfaces;
        }

        #endregion

        private SupportBuildRequest ReadSupportFromTargetElement(
            string targetNavExpr,
            StandardSupportRepository repo,
            bool selectFoundStruInPdms,
            out string statusMessage)
        {
            statusMessage = "";
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_edit_read.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_edit_read.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendLine("!out = object ARRAY()");
                if (!string.IsNullOrEmpty(targetNavExpr))
                {
                    sb.AppendFormat("{0}\r\n", targetNavExpr.Trim());
                    sb.AppendLine("HANDLE ANY");
                    sb.AppendLine("ENDHANDLE");
                }
                sb.AppendLine("!startEl = !!CE");
                sb.AppendLine("!cur = !startEl");
                sb.AppendLine("!foundStru = FALSE");
                sb.AppendLine("!struEl = !startEl");
                sb.AppendLine("!attaRefFromClick = ''");
                sb.AppendLine("!attaStex = ''");
                sb.AppendLine("IF (!cur.type EQ 'ATTA') THEN");
                sb.AppendLine("  !attaRefFromClick = !cur.ref.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !attaStex = !cur.stex");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !attaStex = ''");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");

                // Climb owner hierarchy (VERT -> LOOP -> EXTR -> SUBS -> STRU, or SCTN -> FRMW -> STRU)
                sb.AppendLine("DO !step FROM 1 TO 8");
                sb.AppendLine("  !ct = ''");
                sb.AppendLine("  !ct = !cur.type");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!ct EQ 'STRU') THEN");
                sb.AppendLine("    !struEl = !cur");
                sb.AppendLine("    !foundStru = TRUE");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  IF (!ct EQ 'ZONE' OR !ct EQ 'SITE' OR !ct EQ 'WORL') THEN");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !cur = !cur.owner");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDDO");

                // If user clicked the Isodraft ATTA on the pipe, jump to matching '/<STEX>' STRU
                sb.AppendLine("IF (NOT !foundStru AND !attaStex.length() GT 1) THEN");
                sb.AppendLine("  !candStruName = '/' + !attaStex");
                sb.AppendLine("  $!candStruName");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ELSEHANDLE NONE");
                sb.AppendLine("    IF (!!CE.type EQ 'STRU') THEN");
                sb.AppendLine("      !struEl = !!CE");
                sb.AppendLine("      !foundStru = TRUE");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");

                sb.AppendLine("IF (!foundStru) THEN");
                sb.AppendLine("  $!struEl");
                sb.AppendLine("  !sPurp = ''");
                sb.AppendLine("  !sPurp = !struEl.purpose.string().upcase()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !sDesc = ''");
                sb.AppendLine("  !sDesc = !struEl.description");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");

                sb.AppendLine("  VAR !frms COLLECT ALL FRMW FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !frms = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !fDesc = ''");
                sb.AppendLine("  DO !fm VALUES !frms");
                sb.AppendLine("    !fd = !fm.dbref().description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !fd = ''");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!fd.match('VFR1|') GT 0) THEN");
                sb.AppendLine("      !fDesc = !fd");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDDO");

                sb.AppendLine("  VAR !subsList COLLECT ALL SUBS FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !subsList = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !subDesc = ''");
                sb.AppendLine("  DO !sbEl VALUES !subsList");
                sb.AppendLine("    !sd = !sbEl.dbref().description");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !sd = ''");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!sd.match('VFR2|') GT 0) THEN");
                sb.AppendLine("      !subDesc = !sd");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDDO");

                sb.AppendLine("  IF (!sPurp NEQ 'SUPP' AND !sDesc.match('|') EQ 0 AND !fDesc.length() EQ 0) THEN");
                sb.AppendLine("    !foundStru = FALSE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("ENDIF");

                sb.AppendLine("IF (!foundStru) THEN");
                sb.AppendLine("  $!struEl");
                sb.AppendLine("  !out.append('FOUND=TRUE')");
                sb.AppendLine("  !sRefStr = ''");
                sb.AppendLine("  !sRefStr = !struEl.ref.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !out.append('STRU_REF=' + !sRefStr)");
                sb.AppendLine("  !out.append('STRU_NAME=' + !struEl.name)");
                sb.AppendLine("  !zName = ''");
                sb.AppendLine("  !zName = !struEl.owner.name");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !out.append('ZONE=' + !zName)");
                sb.AppendLine("  !out.append('STRU_DESC=' + !sDesc)");
                sb.AppendLine("  !out.append('FRM_DESC=' + !fDesc)");
                sb.AppendLine("  !out.append('SUB_DESC=' + !subDesc)");
                sb.AppendLine("  !out.append('ATTA_REF=' + !attaRefFromClick)");

                sb.AppendLine("  !sPos = object POSITION()");
                sb.AppendLine("  !hasXf = FALSE");
                sb.AppendLine("  !sPos = !struEl.position.wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ELSEHANDLE NONE");
                sb.AppendLine("    !hasXf = TRUE");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !out.append('HAS_XF=' + !hasXf.string())");
                sb.AppendLine("  !out.append('SE=' + !sPos.east.string())");
                sb.AppendLine("  !out.append('SN=' + !sPos.north.string())");
                sb.AppendLine("  !out.append('SU=' + !sPos.up.string())");

                sb.AppendLine("  !xDir = object DIRECTION('E')");
                sb.AppendLine("  !xDir = !struEl.orientation.xdir().wrt(WORLD)");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !out.append('SXE=' + !xDir.east.string())");
                sb.AppendLine("  !out.append('SXN=' + !xDir.north.string())");
                sb.AppendLine("  !out.append('SXU=' + !xDir.up.string())");

                // Emit vertical Z samples of child primitives for legacy support HeightH recovery
                sb.AppendLine("  IF (!fDesc.length() EQ 0) THEN");
                sb.AppendLine("    VAR !pBoxes COLLECT ALL BOX FOR CE");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pBoxes = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    DO !pb VALUES !pBoxes");
                sb.AppendLine("      !bd = !pb.dbref()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !bp = !bd.position.wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !out.append('BOXU~' + !bp.up.string() + '~' + !bd.zlen.string())");
                sb.AppendLine("    ENDDO");

                sb.AppendLine("    VAR !pCyls COLLECT ALL CYLI FOR CE");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pCyls = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    DO !pc VALUES !pCyls");
                sb.AppendLine("      !cd = !pc.dbref()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !cp = !cd.position.wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !out.append('CYLU~' + !cp.up.string() + '~' + !cd.height.string())");
                sb.AppendLine("    ENDDO");

                sb.AppendLine("    VAR !pSecs COLLECT ALL SCTN FOR CE");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pSecs = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    DO !ps VALUES !pSecs");
                sb.AppendLine("      !sd2 = !ps.dbref()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !ps1 = !sd2.poss.wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !ps2 = !sd2.pose.wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !out.append('SECU~' + !ps1.up.string() + '~' + !ps2.up.string())");
                sb.AppendLine("    ENDDO");

                sb.AppendLine("    VAR !pExts COLLECT ALL EXTR FOR CE");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pExts = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    DO !pe VALUES !pExts");
                sb.AppendLine("      !ed = !pe.dbref()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !ep = !ed.position.wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !ez = !ed.orientation.zdir().wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        !ez = object DIRECTION('U')");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !out.append('EXTU~' + !ep.up.string() + '~' + !ed.height.string() + '~' + !ez.up.string())");
                sb.AppendLine("    ENDDO");
                sb.AppendLine("  ENDIF");

                if (!selectFoundStruInPdms)
                {
                    sb.AppendLine("  $!savedCe");
                    sb.AppendLine("  HANDLE ANY");
                    sb.AppendLine("  ENDHANDLE");
                }
                sb.AppendLine("ELSE");
                sb.AppendLine("  !out.append('FOUND=FALSE')");
                sb.AppendLine("  !out.append('START_TYPE=' + !startEl.type)");
                sb.AppendLine("  !out.append('START_NAME=' + !startEl.name)");
                sb.AppendLine("  $!savedCe");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");

                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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
                    statusMessage = "Could not query selected element from " + HostName + ".";
                    return null;
                }

                string[] rawLines = File.ReadAllLines(outPath);
                var dict = ParseKeyValues(rawLines);
                if (!string.Equals(Get(dict, "FOUND"), "TRUE", StringComparison.OrdinalIgnoreCase))
                {
                    statusMessage = string.Format("Selected element [{0}] {1} is not a VFR Pipe Support.",
                        Get(dict, "START_TYPE"), Get(dict, "START_NAME"));
                    return null;
                }

                string struRef = Get(dict, "STRU_REF");
                string struName = Get(dict, "STRU_NAME");
                string zoneName = Get(dict, "ZONE");
                string struDesc = Get(dict, "STRU_DESC");
                string frmDesc = Get(dict, "FRM_DESC");
                string subDesc = Get(dict, "SUB_DESC");
                string attaRef = Get(dict, "ATTA_REF");
                bool hasXf = string.Equals(Get(dict, "HAS_XF"), "TRUE", StringComparison.OrdinalIgnoreCase);

                Vector3D liveStruPos = new Vector3D(
                    ParseDouble(Get(dict, "SE"), 0),
                    ParseDouble(Get(dict, "SN"), 0),
                    ParseDouble(Get(dict, "SU"), 3000));
                Vector3D liveStruAxisX = new Vector3D(
                    ParseDouble(Get(dict, "SXE"), 1),
                    ParseDouble(Get(dict, "SXN"), 0),
                    ParseDouble(Get(dict, "SXU"), 0));

                double? minPrimU = null;
                double? maxPrimU = null;
                Action<double> includeU = uVal =>
                {
                    if (!minPrimU.HasValue || uVal < minPrimU.Value) minPrimU = uVal;
                    if (!maxPrimU.HasValue || uVal > maxPrimU.Value) maxPrimU = uVal;
                };
                foreach (string rl in rawLines)
                {
                    if (rl.StartsWith("BOXU~") || rl.StartsWith("CYLU~"))
                    {
                        string[] tk = rl.Split('~');
                        if (tk.Length >= 3)
                        {
                            double cu = ParseDouble(tk[1], 0);
                            double hz = Math.Abs(ParseDouble(tk[2], 0)) * 0.5;
                            includeU(cu - hz);
                            includeU(cu + hz);
                        }
                    }
                    else if (rl.StartsWith("SECU~"))
                    {
                        string[] tk = rl.Split('~');
                        if (tk.Length >= 3)
                        {
                            includeU(ParseDouble(tk[1], 0));
                            includeU(ParseDouble(tk[2], 0));
                        }
                    }
                    else if (rl.StartsWith("EXTU~"))
                    {
                        string[] tk = rl.Split('~');
                        if (tk.Length >= 4)
                        {
                            double u0 = ParseDouble(tk[1], 0);
                            double h = ParseDouble(tk[2], 0);
                            double dz = ParseDouble(tk[3], 0);
                            includeU(u0);
                            includeU(u0 + h * dz);
                        }
                    }
                }

                // For legacy supports without VFR2 metadata, resolve exact host pipe centerline & ATTA from pipe name in STRU.DESC
                Vector3D? legacyPipePos = null;
                Vector3D? legacyPipeDir = null;
                string legacyPipeRef = "";
                double? legacyInsu = null;

                bool hasVfr2 = !string.IsNullOrEmpty(subDesc) && subDesc.StartsWith("VFR2|", StringComparison.OrdinalIgnoreCase);
                if (!hasVfr2 && !string.IsNullOrEmpty(struDesc) && struDesc.IndexOf('|') >= 0)
                {
                    string[] dp = struDesc.Split('|');
                    string legTag = dp.Length >= 1 ? dp[0].Trim() : struName.TrimStart('/');
                    string legPipeName = dp.Length >= 4 ? dp[3].Trim() : "";
                    if (!string.IsNullOrEmpty(legPipeName) && legPipeName.StartsWith("/"))
                    {
                        string foundAtta;
                        QueryLegacyHostPipeGeometry(legPipeName, legTag, liveStruPos,
                            out foundAtta, out legacyPipePos, out legacyPipeDir, out legacyPipeRef, out legacyInsu);
                        if (string.IsNullOrEmpty(attaRef) && !string.IsNullOrEmpty(foundAtta))
                            attaRef = foundAtta;
                    }
                }

                SupportBuildRequest req = PdmsCommandGenerator.ReconstructRequestFromPdmsData(
                    repo,
                    struRef,
                    struName,
                    zoneName,
                    struDesc,
                    frmDesc,
                    subDesc,
                    liveStruPos,
                    liveStruAxisX,
                    hasXf,
                    attaRef,
                    legacyPipePos,
                    legacyPipeDir,
                    legacyPipeRef,
                    legacyInsu,
                    minPrimU,
                    maxPrimU);

                if (req == null)
                {
                    statusMessage = "Could not recognize VFR standard code on STRU " + struName + ".";
                    return null;
                }

                _lastCreatedStruRef = req.ReplaceExistingStruRef;
                _lastCreatedAttaRef = req.ReplaceExistingAttaRef;
                _lastCreatedPivot = req.Pipe.Position;

                statusMessage = string.Format(CultureInfo.InvariantCulture,
                    "EDIT MODE: Loaded existing support [{0}] ({1}, H={2:0}mm) on {3} (NPS {4}). Modify parameters and click 'Update Support in Model'.",
                    req.ReplaceExistingTag, req.Standard.Code, req.HeightH, req.Pipe.PipeName, req.Pipe.NpsSize);
                return req;
            }
            catch (Exception ex)
            {
                statusMessage = "Error reading existing support: " + ex.Message;
                return null;
            }
        }

        private void QueryLegacyHostPipeGeometry(
            string pipeName,
            string supportTag,
            Vector3D struCenter,
            out string foundAttaRef,
            out Vector3D? bestPipePos,
            out Vector3D? bestPipeDir,
            out string pipeRefNo,
            out double? pipeInsuMm)
        {
            foundAttaRef = "";
            bestPipePos = null;
            bestPipeDir = null;
            pipeRefNo = "";
            pipeInsuMm = null;

            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_ps_leg_pipe.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_ps_leg_pipe.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");
                string safeTag = (supportTag ?? "").Replace("'", "''");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!savedCe = !!CE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendFormat("{0}\r\n", pipeName.Trim());
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !out.append('OK=FALSE')");
                sb.AppendLine("ELSEHANDLE NONE");
                sb.AppendLine("  !pEl = !!CE");
                sb.AppendLine("  !out.append('OK=TRUE')");
                sb.AppendLine("  !bRef = !pEl");
                sb.AppendLine("  IF (!pEl.type EQ 'PIPE') THEN");
                sb.AppendLine("    !bRef = !pEl.members[1]");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !bRef = !pEl");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !out.append('PREF=' + !bRef.ref.string())");
                sb.AppendLine("  !itxStr = '0'");
                sb.AppendLine("  !itxStr = !bRef.itx.string()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !itxStr = '0'");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !out.append('INSU=' + !itxStr)");

                // 1. Check for exact Isodraft ATTA matching supportTag
                sb.AppendLine("  VAR !attas COLLECT ALL ATTA FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !attas = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !at VALUES !attas");
                sb.AppendLine("    !ad = !at.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !st = ''");
                sb.AppendLine("    !st = !ad.stex");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendFormat("    IF (!st EQ '{0}') THEN\r\n", safeTag);
                sb.AppendLine("      !ap = !ad.position.wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !adir = !ad.pdir[2].wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        !adir = !ad.ldir.wrt(WORLD)");
                sb.AppendLine("        HANDLE ANY");
                sb.AppendLine("          !adir = !ad.owner.hdir.wrt(WORLD)");
                sb.AppendLine("          HANDLE ANY");
                sb.AppendLine("            !adir = object DIRECTION('E')");
                sb.AppendLine("          ENDHANDLE");
                sb.AppendLine("        ENDHANDLE");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !out.append('AREF=' + !ad.ref.string())");
                sb.AppendLine("      !out.append('AE=' + !ap.east.string())");
                sb.AppendLine("      !out.append('AN=' + !ap.north.string())");
                sb.AppendLine("      !out.append('AU=' + !ap.up.string())");
                sb.AppendLine("      !out.append('ADE=' + !adir.east.string())");
                sb.AppendLine("      !out.append('ADN=' + !adir.north.string())");
                sb.AppendLine("      !out.append('ADU=' + !adir.up.string())");
                sb.AppendLine("      !out.append('ABRAN=' + !ad.owner.ref.string())");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDDO");

                // 2. Also emit branch centerline segments as fallback when no ATTA exists
                sb.AppendLine("  VAR !brans COLLECT ALL BRAN FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !brans = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!pEl.type EQ 'BRAN') THEN");
                sb.AppendLine("    !brans.append(!pEl)");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  DO !br VALUES !brans");
                sb.AppendLine("    !bd = !br.dbref()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !bd = !br");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !hp = !bd.hpos.wrt(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !tp = !bd.tpos.wrt(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !prevP = !hp");
                sb.AppendLine("    !mems = !bd.members");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !mems = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    DO !mm VALUES !mems");
                sb.AppendLine("      !mp = !mm.position.wrt(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !out.append('SEG~' + !bd.ref.string() + '~' + !prevP.east.string() + '~' + !prevP.north.string() + '~' + !prevP.up.string() + '~' + !mp.east.string() + '~' + !mp.north.string() + '~' + !mp.up.string())");
                sb.AppendLine("      !prevP = !mp");
                sb.AppendLine("    ENDDO");
                sb.AppendLine("    !out.append('SEG~' + !bd.ref.string() + '~' + !prevP.east.string() + '~' + !prevP.north.string() + '~' + !prevP.up.string() + '~' + !tp.east.string() + '~' + !tp.north.string() + '~' + !tp.up.string())");
                sb.AppendLine("  ENDDO");
                sb.AppendLine("ENDHANDLE");

                sb.AppendLine("$!savedCe");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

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

                if (!File.Exists(outPath)) return;
                string[] lines = File.ReadAllLines(outPath);
                var d = ParseKeyValues(lines);
                if (!string.Equals(Get(d, "OK"), "TRUE", StringComparison.OrdinalIgnoreCase)) return;

                pipeRefNo = Get(d, "PREF");
                pipeInsuMm = Math.Max(0.0, ParseDouble(Get(d, "INSU"), 0.0));

                string aRef = Get(d, "AREF");
                if (!string.IsNullOrEmpty(aRef))
                {
                    foundAttaRef = aRef;
                    bestPipePos = new Vector3D(
                        ParseDouble(Get(d, "AE"), struCenter.X),
                        ParseDouble(Get(d, "AN"), struCenter.Y),
                        ParseDouble(Get(d, "AU"), struCenter.Z));
                    Vector3D ad = new Vector3D(
                        ParseDouble(Get(d, "ADE"), 1),
                        ParseDouble(Get(d, "ADN"), 0),
                        ParseDouble(Get(d, "ADU"), 0));
                    if (ad.Length > 1e-6) bestPipeDir = ad.Normalize();
                    string ab = Get(d, "ABRAN");
                    if (!string.IsNullOrEmpty(ab)) pipeRefNo = ab;
                    return;
                }

                // Fallback: project struCenter onto nearest 3D branch centerline segment
                double bestDist = double.MaxValue;
                foreach (string rl in lines)
                {
                    if (!rl.StartsWith("SEG~")) continue;
                    string[] tk = rl.Split('~');
                    if (tk.Length < 8) continue;
                    Vector3D p0 = new Vector3D(ParseDouble(tk[2], 0), ParseDouble(tk[3], 0), ParseDouble(tk[4], 0));
                    Vector3D p1 = new Vector3D(ParseDouble(tk[5], 0), ParseDouble(tk[6], 0), ParseDouble(tk[7], 0));
                    Vector3D seg = p1 - p0;
                    double segLen = seg.Length;
                    if (segLen < 1.0) continue;
                    Vector3D segDir = seg * (1.0 / segLen);
                    double t = Vector3D.Dot(struCenter - p0, segDir);
                    if (t < 0.0) t = 0.0;
                    else if (t > segLen) t = segLen;
                    Vector3D proj = p0 + (segDir * t);
                    double dist = (struCenter - proj).Length;
                    if (dist < bestDist)
                    {
                        bestDist = dist;
                        bestPipePos = proj;
                        bestPipeDir = segDir;
                        if (!string.IsNullOrEmpty(tk[1])) pipeRefNo = tk[1];
                    }
                }
            }
            catch
            {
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

                _lastCreatedAttaRef = "";
                var fullScript = new StringBuilder(script ?? "");
                fullScript.AppendLine();
                fullScript.AppendLine("AID CLEAR ALL 9876");
                fullScript.AppendLine("HANDLE ANY");
                fullScript.AppendLine("ENDHANDLE");
                fullScript.AppendLine("!vfrRefArr = object ARRAY()");
                fullScript.AppendLine("!vfrStruOut = ''");
                fullScript.AppendLine("!vfrStruOut = !newStruRef.ref.string()");
                fullScript.AppendLine("HANDLE ANY");
                fullScript.AppendLine("  !vfrStruOut = !newStruRef.string()");
                fullScript.AppendLine("  HANDLE ANY");
                fullScript.AppendLine("  ENDHANDLE");
                fullScript.AppendLine("ENDHANDLE");
                fullScript.AppendLine("!vfrRefArr.append('STRU=' + !vfrStruOut)");
                fullScript.AppendLine("!vfrRefArr.append('ATTA=' + !newAttaRefStr)");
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
                    string ar = Get(d, "ATTA");
                    if (!string.IsNullOrEmpty(ar)) _lastCreatedAttaRef = ar;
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
