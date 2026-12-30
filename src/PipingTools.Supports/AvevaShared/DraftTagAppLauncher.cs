using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.UI;

#if AVEVA_E3D
using Aveva.Core.PMLNet;
using Aveva.Core.Utilities.CommandLine;
#else
using Aveva.PDMS.PMLNet;
using Aveva.Pdms.Utilities.CommandLine;
#endif

namespace VfrPipeSupport.Aveva
{
    /// <summary>
    /// PMLNet entry point callable directly inside AVEVA PDMS 12.1 SP4 DRAFT &amp; AVEVA E3D 2.10 / 3.1 DRAW:
    ///   call !!vfrtag()
    /// Opens the Smart Auto-Tagging Workbench for Pipes, Equipment, and Valves on active 2D Drawing Views.
    /// </summary>
    [PMLNetCallable()]
    public class DraftTagAppLauncher
    {
        private static DraftAutoTagForm _activeForm;

        [PMLNetCallable()]
        public DraftTagAppLauncher()
        {
        }

        [PMLNetCallable()]
        public void Assign(DraftTagAppLauncher that)
        {
        }

        [PMLNetCallable()]
        public void ShowForm()
        {
            try
            {
                if (_activeForm != null && !_activeForm.IsDisposed)
                {
                    if (_activeForm.WindowState == FormWindowState.Minimized)
                        _activeForm.WindowState = FormWindowState.Normal;
                    _activeForm.BringToFront();
                    _activeForm.Focus();
                    return;
                }

                var bridge = new AvevaDraftTagBridge();
                _activeForm = new DraftAutoTagForm(bridge);
                _activeForm.FormClosed += (s, e) => { _activeForm = null; };
                _activeForm.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to open PDMS Draft / E3D Draw Auto-Tagger:\r\n" + ex.Message,
                    "PipingTools Draft/Draw Auto-Tagger", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    /// <summary>
    /// Live AVEVA PDMS 12.1 SP4 DRAFT &amp; AVEVA E3D 2.10 / 3.1 DRAW host bridge for scanning 2D Drawing Views
    /// (Drawlist IDLN roots + VIEW 3D LIMITS / FIND IN VIEW visibility) and placing associative GLAB tags.
    /// </summary>
    public class AvevaDraftTagBridge : IDraftTagHost
    {
        public string HostName
        {
            get
            {
#if AVEVA_E3D
                return "AVEVA E3D DRAW (PMLNet)";
#else
                return "AVEVA PDMS 12.1 SP4 DRAFT (PMLNet)";
#endif
            }
        }

        public bool IsE3dDraw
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

        public List<DraftViewInfo> GetCurrentSheetViews(out string statusMessage)
        {
            var list = new List<DraftViewInfo>();
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_dra_views.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_dra_views.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!saved = !!CE");
                sb.AppendLine("!out = object ARRAY()");

                // Ensure PADD database context
                sb.AppendLine("DO !sw FROM 1 TO 4");
                sb.AppendLine("  IF (DBTYPE EQ 'PADD') THEN");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  SWITCH");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDDO");

                // Find active VIEW or owning SHEE / DRWG
                sb.AppendLine("!activeViewRef = ''");
                sb.AppendLine("!cur = !!CE");
                sb.AppendLine("!sheeEl = object DBREF()");
                sb.AppendLine("DO !up FROM 1 TO 8");
                sb.AppendLine("  !tp = ''");
                sb.AppendLine("  !tp = !cur.TYPE.UPCASE()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  IF (!tp EQ 'VIEW' AND !activeViewRef.LENGTH() EQ 0) THEN");
                sb.AppendLine("    !activeViewRef = !cur.REF.STRING()");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  IF (!tp EQ 'SHEE' OR !tp EQ 'DRWG') THEN");
                sb.AppendLine("    !sheeEl = !cur");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !cur = !cur.OWNER");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    BREAK");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDDO");

                sb.AppendLine("!views = object ARRAY()");
                sb.AppendLine("IF (!sheeEl NEQ NULREF) THEN");
                sb.AppendLine("  $!sheeEl");
                sb.AppendLine("  VAR !views COLLECT ALL VIEW FOR CE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !views = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ELSE");
                sb.AppendLine("  VAR !views COLLECT ALL VIEW");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !views = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDIF");

                sb.AppendLine("DO !v VALUES !views");
                sb.AppendLine("  !vd = !v.DBREF()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  $!vd");
                sb.AppendLine("  !vRef = !vd.REF.STRING()");
                sb.AppendLine("  !vNm = !vd.NAME");
                sb.AppendLine("  !vTitl = ''");
                sb.AppendLine("  !vTitl = !vd.TITL");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !vs = '0.02'");
                sb.AppendLine("  !vs = !vd.VSCALE.STRING()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !vDir = 'D'");
                sb.AppendLine("  VAR !vDir DIR");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !vDir = 'D'");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  !isAct = '0'");
                sb.AppendLine("  IF (!vRef EQ !activeViewRef) THEN");
                sb.AppendLine("    !isAct = '1'");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  !out.append(!isAct + '~' + !vRef + '~' + !vNm + '~' + !vTitl + '~' + !vs + '~' + !vDir)");
                sb.AppendLine("ENDDO");

                sb.AppendLine("$!saved");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

                File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                RunMacro(macPath);

                if (File.Exists(outPath))
                {
                    foreach (string raw in File.ReadAllLines(outPath))
                    {
                        string ln = raw.Trim();
                        if (string.IsNullOrEmpty(ln)) continue;
                        string[] tk = ln.Split('~');
                        if (tk.Length < 6) continue;

                        double vs = ParseNum(tk[4], 0.02);
                        double denom = (vs > 0.0 && vs < 1.0) ? Math.Round(1.0 / vs) : (vs >= 1.0 ? vs : 50.0);

                        var vi = new DraftViewInfo
                        {
                            ViewRef = tk[1].Trim(),
                            ViewName = string.IsNullOrEmpty(tk[2].Trim()) ? tk[1].Trim() : tk[2].Trim(),
                            Title = tk[3].Trim(),
                            ScaleDenom = denom,
                            LookDirection = ParseLookDirToken(tk[5])
                        };

                        if (tk[0] == "1")
                            list.Insert(0, vi);
                        else
                            list.Add(vi);
                    }
                }

                statusMessage = list.Count > 0
                    ? string.Format("{0} ویو در نقشه فعلی شناسایی شد.", list.Count)
                    : "هیچ VIEW فعالی یافت نشد — ابتدا در محیط Draft / Draw یک Sheet یا View را باز و انتخاب کنید.";
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در خواندن لیست VIEWها: " + ex.Message;
            }
            return list;
        }

        public List<DraftTaggableItem> ScanViewTaggableElements(DraftViewInfo view, out string statusMessage)
        {
            var items = new List<DraftTaggableItem>();
            try
            {
                string outPath = Path.Combine(Path.GetTempPath(), "vfr_dra_scan_items.txt");
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_dra_scan_items.mac");
                if (File.Exists(outPath)) File.Delete(outPath);
                string pmlOut = outPath.Replace("\\", "/");

                string viewNav = (view != null && !string.IsNullOrEmpty(view.ViewRef))
                    ? view.ViewRef
                    : (view != null && !string.IsNullOrEmpty(view.ViewName) ? view.ViewName : "VIEW");

                var sb = new StringBuilder();
                sb.AppendLine("ONERROR CONTINUE");
                sb.AppendLine("!saved = !!CE");
                sb.AppendLine("!out = object ARRAY()");
                sb.AppendFormat("{0}\r\n", viewNav);
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  VIEW");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("!vRef = !!CE");

                // 1. Collect Design root elements referenced by the View's Drawlist (IDLN -> ADDE.DDNM)
                sb.AppendLine("!roots = object ARRAY()");
                sb.AppendLine("!idlnRef = !vRef.IDLN");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("  !idlnRef = object DBREF()");
                sb.AppendLine("ENDHANDLE");
                sb.AppendLine("IF (!idlnRef NEQ NULREF) THEN");
                sb.AppendLine("  VAR !addes COLLECT ALL ADDE FOR $!idlnRef");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !addes = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !ad VALUES !addes");
                sb.AppendLine("    !dd = !ad.DBREF().DDNM");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!dd NEQ NULREF) THEN");
                sb.AppendLine("      !roots.append(!dd)");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDDO");
                sb.AppendLine("ENDIF");

                // Fallback if Drawlist is empty or uses sub-lists: collect all Piping/Equip ZONEs in MDB
                sb.AppendLine("IF (!roots.SIZE() EQ 0) THEN");
                sb.AppendLine("  VAR !zList COLLECT ALL ZONE");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !zList = object ARRAY()");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("  DO !z VALUES !zList");
                sb.AppendLine("    !zd = !z.DBREF()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !roots.append(!zd)");
                sb.AppendLine("  ENDDO");
                sb.AppendLine("ENDIF");

                // Read optional 3D LIMITS box of the VIEW to filter elements spatially
                sb.AppendLine("!hasLim = FALSE");
                sb.AppendLine("!minE = -99999999");
                sb.AppendLine("!minN = -99999999");
                sb.AppendLine("!minU = -99999999");
                sb.AppendLine("!maxE = 99999999");
                sb.AppendLine("!maxN = 99999999");
                sb.AppendLine("!maxU = 99999999");
                sb.AppendLine("!limBox = !vRef.LIMITS");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ELSEHANDLE NONE");
                sb.AppendLine("  !minE = !limBox[1].REAL()");
                sb.AppendLine("  !maxE = !limBox[2].REAL()");
                sb.AppendLine("  !minN = !limBox[3].REAL()");
                sb.AppendLine("  !maxN = !limBox[4].REAL()");
                sb.AppendLine("  !minU = !limBox[5].REAL()");
                sb.AppendLine("  !maxU = !limBox[6].REAL()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    !hasLim = FALSE");
                sb.AppendLine("  ELSEHANDLE NONE");
                sb.AppendLine("    IF (!maxE GT !minE) THEN");
                sb.AppendLine("      !hasLim = TRUE");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("  ENDHANDLE");
                sb.AppendLine("ENDHANDLE");

                // 2. Scan Pipes (BRAN), Valves (VALV / INST), and Equipment (EQUI) across collected roots
                sb.AppendLine("DO !rt VALUES !roots");
                sb.AppendLine("  !rtType = ''");
                sb.AppendLine("  !rtType = !rt.TYPE.UPCASE()");
                sb.AppendLine("  HANDLE ANY");
                sb.AppendLine("    SKIP");
                sb.AppendLine("  ENDHANDLE");

                // --- A) PIPES & VALVES ---
                sb.AppendLine("  !brans = object ARRAY()");
                sb.AppendLine("  IF (!rtType EQ 'BRAN') THEN");
                sb.AppendLine("    !brans.append(!rt.REF.STRING())");
                sb.AppendLine("  ELSE");
                sb.AppendLine("    VAR !brans COLLECT ALL BRAN FOR $!rt");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !brans = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");

                sb.AppendLine("  DO !b VALUES !brans");
                sb.AppendLine("    !bd = !b.DBREF()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !hp = !bd.HPOS.WRT(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !tp = !bd.TPOS.WRT(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !tp = !hp");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !me = (!hp.EAST + !tp.EAST) * 0.5");
                sb.AppendLine("    !mn = (!hp.NORTH + !tp.NORTH) * 0.5");
                sb.AppendLine("    !mu = (!hp.UP + !tp.UP) * 0.5");

                // Use middle member position & ref if branch has members so GLAB ON attaches right on visible geometry!
                sb.AppendLine("    !attRef = !bd.REF.STRING()");
                sb.AppendLine("    !mems = !bd.MEMBERS");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !mems = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!mems.SIZE() GT 0) THEN");
                sb.AppendLine("      !midIdx = ((!mems.SIZE() + 1) / 2).INT()");
                sb.AppendLine("      IF (!midIdx LT 1) THEN");
                sb.AppendLine("        !midIdx = 1");
                sb.AppendLine("      ENDIF");
                sb.AppendLine("      !midEl = !mems[!midIdx]");
                sb.AppendLine("      !mp = !midEl.POSITION.WRT(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ELSEHANDLE NONE");
                sb.AppendLine("        !me = !mp.EAST");
                sb.AppendLine("        !mn = !mp.NORTH");
                sb.AppendLine("        !mu = !mp.UP");
                sb.AppendLine("        !attRef = !midEl.REF.STRING()");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDIF");

                sb.AppendLine("    IF (!hasLim) THEN");
                sb.AppendLine("      IF (!me LT !minE OR !me GT !maxE OR !mn LT !minN OR !mn GT !maxN OR !mu LT !minU OR !mu GT !maxU) THEN");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDIF");
                sb.AppendLine("    ENDIF");

                sb.AppendLine("    !pName = !bd.OWNER.NAME");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pName = !bd.NAME");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !pSpec = ''");
                sb.AppendLine("    !pSpec = !bd.PSPE.NAME");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !pSpec = !bd.OWNER.PSPE.NAME");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        !pSpec = ''");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !bor = '100'");
                sb.AppendLine("    !bor = !bd.HBORE.STRING()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !out.append('PIPE~' + !attRef + '~' + !pName + '~' + !pSpec + '~' + !bor + '~' + !me.STRING() + '~' + !mn.STRING() + '~' + !mu.STRING() + '~~')");

                // Scan Valves & Instruments inside this branch
                sb.AppendLine("    VAR !valvs COLLECT ALL (VALV INST) FOR $!bd");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !valvs = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    DO !vl VALUES !valvs");
                sb.AppendLine("      !vd = !vl.DBREF()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !vp = !vd.POSITION.WRT(WORLD)");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      IF (!hasLim) THEN");
                sb.AppendLine("        IF (!vp.EAST LT !minE OR !vp.EAST GT !maxE OR !vp.NORTH LT !minN OR !vp.NORTH GT !maxN OR !vp.UP LT !minU OR !vp.UP GT !maxU) THEN");
                sb.AppendLine("          SKIP");
                sb.AppendLine("        ENDIF");
                sb.AppendLine("      ENDIF");
                sb.AppendLine("      !vn = !vd.NAME");
                sb.AppendLine("      !vb = !bor");
                sb.AppendLine("      !vb = !vd.ABORE.STRING()");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !vsp = ''");
                sb.AppendLine("      !vsp = !vd.SPREF.NAME");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !vdesc = ''");
                sb.AppendLine("      !vdesc = !vd.DETAIL.RTEXT");
                sb.AppendLine("      HANDLE ANY");
                sb.AppendLine("      ENDHANDLE");
                sb.AppendLine("      !out.append('VALV~' + !vd.REF.STRING() + '~' + !vn + '~' + !pSpec + '~' + !vb + '~' + !vp.EAST.STRING() + '~' + !vp.NORTH.STRING() + '~' + !vp.UP.STRING() + '~' + !vdesc + '~' + !vsp)");
                sb.AppendLine("    ENDDO");
                sb.AppendLine("  ENDDO");

                // --- B) EQUIPMENT ---
                sb.AppendLine("  !eqs = object ARRAY()");
                sb.AppendLine("  IF (!rtType EQ 'EQUI') THEN");
                sb.AppendLine("    !eqs.append(!rt.REF.STRING())");
                sb.AppendLine("  ELSE");
                sb.AppendLine("    VAR !eqs COLLECT ALL EQUI FOR $!rt");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      !eqs = object ARRAY()");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("  ENDIF");
                sb.AppendLine("  DO !eq VALUES !eqs");
                sb.AppendLine("    !ed = !eq.DBREF()");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !ep = !ed.POSITION.WRT(WORLD)");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("      SKIP");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    IF (!hasLim) THEN");
                sb.AppendLine("      IF (!ep.EAST LT !minE OR !ep.EAST GT !maxE OR !ep.NORTH LT !minN OR !ep.NORTH GT !maxN OR !ep.UP LT !minU OR !ep.UP GT !maxU) THEN");
                sb.AppendLine("        SKIP");
                sb.AppendLine("      ENDIF");
                sb.AppendLine("    ENDIF");
                sb.AppendLine("    !en = !ed.NAME");
                sb.AppendLine("    !edesc = ''");
                sb.AppendLine("    !edesc = !ed.DESCRIPTION");
                sb.AppendLine("    HANDLE ANY");
                sb.AppendLine("    ENDHANDLE");
                sb.AppendLine("    !out.append('EQUI~' + !ed.REF.STRING() + '~' + !en + '~~0~' + !ep.EAST.STRING() + '~' + !ep.NORTH.STRING() + '~' + !ep.UP.STRING() + '~' + !edesc.REPLACE('~', ' ') + '~')");
                sb.AppendLine("  ENDDO");

                sb.AppendLine("ENDDO");

                sb.AppendLine("$!saved");
                sb.AppendLine("HANDLE ANY");
                sb.AppendLine("ENDHANDLE");
                sb.AppendFormat("!f = object FILE('{0}')\r\n", pmlOut);
                sb.AppendLine("!f.writefile('OVERWRITE', !out)");

                File.WriteAllText(macPath, sb.ToString(), Encoding.ASCII);
                RunMacro(macPath);

                // Deduplicate Pipes (1 clean tag per PIPE line in the view), Equipment, and Valves
                var seenPipes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var seenRefs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int cPipe = 0, cEq = 0, cValv = 0;

                if (File.Exists(outPath))
                {
                    foreach (string raw in File.ReadAllLines(outPath))
                    {
                        string ln = raw.Trim();
                        if (string.IsNullOrEmpty(ln)) continue;
                        string[] tk = ln.Split('~');
                        if (tk.Length < 8) continue;

                        string kindStr = tk[0].Trim();
                        string attRef = tk[1].Trim();
                        string nm = tk[2].Trim();
                        string rawSpec = tk[3].Trim();
                        string rawBore = tk[4].Trim();
                        double we = ParseNum(tk[5], 0);
                        double wn = ParseNum(tk[6], 0);
                        double wu = ParseNum(tk[7], 0);
                        string desc = tk.Length >= 9 ? tk[8].Trim() : "";
                        string spref = tk.Length >= 10 ? tk[9].Trim() : "";

                        if (string.IsNullOrEmpty(attRef) || attRef == "=0/0") continue;

                        if (kindStr == "PIPE")
                        {
                            string pKey = string.IsNullOrEmpty(nm) ? attRef : nm;
                            if (!seenPipes.Add(pKey)) continue;

                            PipeSizeInfo sz = PipeSizeTable.FromAvevaBore(rawBore, ParseNum(rawBore, 100), 0, nm, false);
                            items.Add(new DraftTaggableItem
                            {
                                Selected = true,
                                Kind = DraftTagTargetKind.Pipe,
                                AttachDesignRef = attRef,
                                DisplayName = nm,
                                OwnerPipeName = nm,
                                LineClass = LineClassColorManager.ExtractLineClass(rawSpec, nm, ""),
                                NominalBoreMm = sz.DnMm,
                                NpsText = sz.Nps,
                                PipeOdMm = sz.OdMm,
                                WorldE = we,
                                WorldN = wn,
                                WorldU = wu
                            });
                            cPipe++;
                        }
                        else if (kindStr == "EQUI")
                        {
                            if (!seenRefs.Add(attRef)) continue;
                            items.Add(new DraftTaggableItem
                            {
                                Selected = true,
                                Kind = DraftTagTargetKind.Equipment,
                                AttachDesignRef = attRef,
                                DisplayName = string.IsNullOrEmpty(nm) ? attRef : nm,
                                WorldE = we,
                                WorldN = wn,
                                WorldU = wu,
                                Description = desc
                            });
                            cEq++;
                        }
                        else if (kindStr == "VALV")
                        {
                            if (!seenRefs.Add(attRef)) continue;
                            PipeSizeInfo sz = PipeSizeTable.FromAvevaBore(rawBore, ParseNum(rawBore, 100), 0, nm, false);
                            items.Add(new DraftTaggableItem
                            {
                                Selected = true,
                                Kind = DraftTagTargetKind.Valve,
                                AttachDesignRef = attRef,
                                DisplayName = string.IsNullOrEmpty(nm) ? "VALV" : nm,
                                LineClass = LineClassColorManager.ExtractLineClass(rawSpec, "", ""),
                                NominalBoreMm = sz.DnMm,
                                NpsText = sz.Nps,
                                PipeOdMm = sz.OdMm,
                                WorldE = we,
                                WorldN = wn,
                                WorldU = wu,
                                Description = desc,
                                SprefName = spref
                            });
                            cValv++;
                        }
                    }
                }

                statusMessage = string.Format("اسکن ویو {0} تکمیل شد: {1} خط لوله، {2} تجهیز و {3} شیرآلات/ابزاردقیق شناسایی شد.",
                    view != null ? view.ViewName : "", cPipe, cEq, cValv);
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در اسکن المان‌های ویو: " + ex.Message;
            }
            return items;
        }

        public bool ExecuteDraftMacro(string macroText, out string statusMessage)
        {
            try
            {
                string macPath = Path.Combine(Path.GetTempPath(), "vfr_dra_apply_tags.mac");
                File.WriteAllText(macPath, macroText ?? "", Encoding.ASCII);
                bool ok = RunMacro(macPath);
                statusMessage = ok
                    ? "فرمان تگ‌گذاری در " + HostName + " با موفقیت اجرا شد."
                    : "ماکرو با هشدار اجرا شد — لطفاً Command Window را بررسی کنید.";
                return ok;
            }
            catch (Exception ex)
            {
                statusMessage = "خطا در اجرای ماکروی Draft/Draw: " + ex.Message;
                return false;
            }
        }

        private static bool RunMacro(string macPath)
        {
            string escaped = macPath.Replace("\\", "/");
            Command cmd = Command.CreateCommand("$M \"" + escaped + "\"");
            return cmd.RunInPdms();
        }

        private static string ParseLookDirToken(string raw)
        {
            string u = (raw ?? "D").Trim().ToUpperInvariant();
            if (u.Contains("NORTH") || u == "N") return "N";
            if (u.Contains("SOUTH") || u == "S") return "S";
            if (u.Contains("EAST") || u == "E") return "E";
            if (u.Contains("WEST") || u == "W") return "W";
            if (u.Contains("UP") || u == "U") return "U";
            return "D";
        }

        private static double ParseNum(string s, double fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            string clean = s.Trim()
                .Replace("EX+", "E+").Replace("EX-", "E-").Replace("EX", "E")
                .Replace("mm", "").Replace("MM", "").Replace("in", "").Replace("\"", "").Trim();
            double v;
            if (double.TryParse(clean, NumberStyles.Any, CultureInfo.InvariantCulture, out v))
                return v;
            return fallback;
        }
    }
}
