using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using VfrPipeSupport.Core.Data;
using VfrPipeSupport.Core.Engine;
using VfrPipeSupport.Core.Models;
using VfrPipeSupport.UI;

using DrawingColor = System.Drawing.Color;
using DrawingFont = System.Drawing.Font;
using DrawingPoint = System.Drawing.Point;
using DrawingRect = System.Drawing.Rectangle;
using DrawingSize = System.Drawing.Size;
using ComboBox = System.Windows.Forms.ComboBox;
using Control = System.Windows.Forms.Control;
using Form = System.Windows.Forms.Form;
using Panel = System.Windows.Forms.Panel;
using TextBox = System.Windows.Forms.TextBox;

namespace VfrPipeSupport.Revit
{
    internal enum QuickBarRequestKind
    {
        None = 0,
        ContinuousPlaceHostPipe = 1,
        ContinuousPlaceLinkedPipe = 2,
        PlaceOnSelectedPipe = 3,
        UpdateSelectedSupports = 4,
        ClearRevitSelection = 5,
        OpenMtoReport = 6,
        OpenFullStudio = 7,
        AutoTagViewSupports = 8,
        AutoSequenceAllSupports = 9,
        OpenAutoBuildFromIfcAtta = 10
    }

    /// <summary>
    /// Singleton controller managing the modeless single-monitor Revit Pipe Support Options Bar,
    /// its ExternalEvent bridge, viewport top-edge docking, and live contextual Modify selection sync.
    /// </summary>
    public static class RevitSupportQuickBarController
    {
        [DllImport("user32.dll")]
        internal static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

        private const uint WM_KEYDOWN = 0x0100;
        private const int VK_ESCAPE = 0x1B;

        private static RevitSupportQuickBarForm _bar;
        private static QuickBarExternalHandler _handler;
        private static ExternalEvent _extEvent;
        private static UIApplication _subscribedUiApp;
        private static bool _idlingAttached;
        private static DateTime _lastIdlePollUtc = DateTime.MinValue;
        private static string _lastSelectionSignature = "";
        private static bool _isBusyInExternalEvent;

        public static void ShowOrFocus(UIApplication uiApp, ElementId initialEditSupportId = null, bool startPickImmediately = false)
        {
            if (uiApp == null) return;

            EnsureExternalEvent();

            if (_bar == null || _bar.IsDisposed)
            {
                string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? ".";
                string cfgPath = Path.Combine(asmDir, "SupportConfig.json");
                _bar = new RevitSupportQuickBarForm(cfgPath, RequestExternalAction, CancelActiveRevitPick);
                _bar.FormClosed += (s, e) =>
                {
                    DetachIdling();
                    _bar = null;
                    _lastSelectionSignature = "";
                };

                IntPtr revitHwnd = uiApp.MainWindowHandle;
                if (revitHwnd != IntPtr.Zero)
                    _bar.Show(new RevitWindowOwner(revitHwnd));
                else
                    _bar.Show();
            }
            else
            {
                if (!_bar.Visible) _bar.Show();
            }

            AttachIdling(uiApp);
            DockBarToActiveViewport(uiApp);

            UIDocument uidoc = uiApp.ActiveUIDocument;
            if (uidoc != null && uidoc.Document != null)
            {
                if (initialEditSupportId != null && initialEditSupportId != ElementId.InvalidElementId)
                {
                    uidoc.Selection.SetElementIds(new List<ElementId> { initialEditSupportId });
                }
                _lastSelectionSignature = ""; // force immediate sync
                SyncSelectionState(uidoc, true);
            }

            if (startPickImmediately && _bar != null && !_bar.IsInModifyMode)
            {
                _bar.StartContinuousPlaceMode(false);
            }
        }

        public static void Shutdown(UIControlledApplication app = null)
        {
            try
            {
                DetachIdling();
                if (_bar != null && !_bar.IsDisposed)
                {
                    _bar.Close();
                    _bar.Dispose();
                }
            }
            catch
            {
            }
            finally
            {
                _bar = null;
            }
        }

        internal static void SendEscapeToRevit()
        {
            try
            {
                if (_subscribedUiApp != null && _subscribedUiApp.MainWindowHandle != IntPtr.Zero)
                {
                    PostMessage(_subscribedUiApp.MainWindowHandle, WM_KEYDOWN, new IntPtr(VK_ESCAPE), IntPtr.Zero);
                }
            }
            catch
            {
            }
        }

        private static void CancelActiveRevitPick()
        {
            SendEscapeToRevit();
        }

        private static void EnsureExternalEvent()
        {
            if (_handler == null || _extEvent == null)
            {
                _handler = new QuickBarExternalHandler();
                _extEvent = ExternalEvent.Create(_handler);
            }
        }

        private static void RequestExternalAction(QuickBarRequestKind kind)
        {
            if (kind == QuickBarRequestKind.None || _handler == null || _extEvent == null)
                return;

            _handler.PendingKind = kind;
            _extEvent.Raise();

            if (_subscribedUiApp != null && _subscribedUiApp.MainWindowHandle != IntPtr.Zero &&
                (kind == QuickBarRequestKind.ContinuousPlaceHostPipe ||
                 kind == QuickBarRequestKind.ContinuousPlaceLinkedPipe))
            {
                SetForegroundWindow(_subscribedUiApp.MainWindowHandle);
            }
        }

        private static void AttachIdling(UIApplication uiApp)
        {
            if (_idlingAttached && _subscribedUiApp == uiApp) return;
            DetachIdling();
            _subscribedUiApp = uiApp;
            _subscribedUiApp.Idling += OnRevitIdling;
            _idlingAttached = true;
        }

        private static void DetachIdling()
        {
            if (_idlingAttached && _subscribedUiApp != null)
            {
                try { _subscribedUiApp.Idling -= OnRevitIdling; } catch { }
            }
            _idlingAttached = false;
        }

        private static void OnRevitIdling(object sender, IdlingEventArgs e)
        {
            if (_bar == null || _bar.IsDisposed || _isBusyInExternalEvent) return;

            DateTime now = DateTime.UtcNow;
            if ((now - _lastIdlePollUtc).TotalMilliseconds < 180) return;
            _lastIdlePollUtc = now;

            UIApplication uiApp = sender as UIApplication;
            if (uiApp == null) return;

            DockBarToActiveViewport(uiApp);

            UIDocument uidoc = uiApp.ActiveUIDocument;
            if (uidoc == null || uidoc.Document == null) return;

            SyncSelectionState(uidoc, false);
        }

        internal static void DockBarToActiveViewport(UIApplication uiApp)
        {
            if (_bar == null || _bar.IsDisposed || !_bar.SnapToViewportTop || uiApp == null)
                return;

            try
            {
                DrawingRect targetRect = ResolveActiveViewportScreenRect(uiApp);
                if (targetRect.Width > 200 && targetRect.Height > 100)
                {
                    _bar.ApplyViewportDockBounds(targetRect);
                }
            }
            catch
            {
            }
        }

        private static DrawingRect ResolveActiveViewportScreenRect(UIApplication uiApp)
        {
            UIDocument uidoc = uiApp.ActiveUIDocument;
            if (uidoc != null && uidoc.ActiveView != null)
            {
                IList<UIView> uivs = uidoc.GetOpenUIViews();
                if (uivs != null)
                {
                    UIView match = null;
                    foreach (UIView u in uivs)
                    {
                        if (u.ViewId == uidoc.ActiveView.Id) { match = u; break; }
                    }
                    if (match == null && uivs.Count > 0) match = uivs[0];
                    if (match != null)
                    {
                        var r = match.GetWindowRectangle();
                        int w = r.Right - r.Left;
                        int h = r.Bottom - r.Top;
                        if (w > 200 && h > 100)
                            return new DrawingRect(r.Left, r.Top, w, h);
                    }
                }
            }

            // Fallback to Revit MainWindowExtents below Ribbon (~172 px)
            var mw = uiApp.MainWindowExtents;
            int mwW = mw.Right - mw.Left;
            int mwH = mw.Bottom - mw.Top;
            if (mwW > 300 && mwH > 200)
                return new DrawingRect(mw.Left + 260, mw.Top + 172, Math.Max(600, mwW - 520), Math.Max(200, mwH - 220));

            return Screen.PrimaryScreen.WorkingArea;
        }

        internal static void SyncSelectionState(UIDocument uidoc, bool force)
        {
            if (_bar == null || _bar.IsDisposed || _bar.IsContinuousPlaceActive || uidoc == null || uidoc.Document == null)
                return;

            try
            {
                Document doc = uidoc.Document;
                ICollection<ElementId> selIds = uidoc.Selection.GetElementIds();

                var selectedSupports = new List<FamilyInstance>();
                Element firstPipeElem = null;

                if (selIds != null && selIds.Count > 0)
                {
                    foreach (ElementId id in selIds)
                    {
                        Element el = doc.GetElement(id);
                        if (el == null) continue;
                        var fi = el as FamilyInstance;
                        if (fi != null && RevitFamilyEngine.IsVfrSupportElement(fi))
                        {
                            selectedSupports.Add(fi);
                        }
                        else if (firstPipeElem == null && UniversalPipeSelectionFilter.IsSupportedPipeElement(el))
                        {
                            firstPipeElem = el;
                        }
                    }
                }

                string sig;
                if (selectedSupports.Count > 0)
                {
                    FamilyInstance primary = selectedSupports[0];
                    string hash = RevitFamilyEngine.ExtractStoredHash(primary);
                    LocationPoint lp = primary.Location as LocationPoint;
                    string locKey = lp != null
                        ? string.Format(CultureInfo.InvariantCulture, "{0:0.#},{1:0.#},{2:0.#}", lp.Point.X * 304.8, lp.Point.Y * 304.8, lp.Point.Z * 304.8)
                        : "";
                    sig = "SUP:" + doc.GetHashCode() + ":" + selectedSupports.Count + ":" + primary.Id + ":" + hash + ":" + locKey;
                }
                else if (firstPipeElem != null)
                {
                    sig = "PIPE:" + doc.GetHashCode() + ":" + firstPipeElem.Id;
                }
                else
                {
                    sig = "NONE:" + doc.GetHashCode();
                }

                if (!force && string.Equals(sig, _lastSelectionSignature, StringComparison.Ordinal))
                    return;

                _lastSelectionSignature = sig;

                if (selectedSupports.Count > 0)
                {
                    var repo = _bar.Repository;
                    SupportBuildRequest req = RevitFamilyEngine.ReadRequestFromInstance(selectedSupports[0], repo);
                    var ids = new List<ElementId>(selectedSupports.Count);
                    foreach (var s in selectedSupports) ids.Add(s.Id);
                    _bar.EnterContextualModifyMode(ids, req);
                }
                else if (firstPipeElem != null)
                {
                    var bridge = new RevitHostBridge(uidoc);
                    string msg;
                    PipeContext pCtx = bridge.ReadCurrentPipe(out msg);
                    _bar.ExitContextualModifyMode(pCtx);
                }
                else
                {
                    _bar.ExitContextualModifyMode(null);
                }
            }
            catch
            {
            }
        }

        private sealed class QuickBarExternalHandler : IExternalEventHandler
        {
            public QuickBarRequestKind PendingKind { get; set; }

            public string GetName()
            {
                return "VFR Pipe Support Quick Options Bar Handler";
            }

            public void Execute(UIApplication uiApp)
            {
                QuickBarRequestKind kind = PendingKind;
                PendingKind = QuickBarRequestKind.None;
                if (kind == QuickBarRequestKind.None || uiApp == null || _bar == null || _bar.IsDisposed)
                    return;

                UIDocument uidoc = uiApp.ActiveUIDocument;
                if (uidoc == null || uidoc.Document == null) return;
                Document doc = uidoc.Document;

                _isBusyInExternalEvent = true;
                try
                {
                    switch (kind)
                    {
                        case QuickBarRequestKind.ContinuousPlaceHostPipe:
                        case QuickBarRequestKind.ContinuousPlaceLinkedPipe:
                            RunContinuousPipePlacement(uiApp, uidoc, kind == QuickBarRequestKind.ContinuousPlaceLinkedPipe);
                            break;

                        case QuickBarRequestKind.PlaceOnSelectedPipe:
                            RunPlaceOnSelectedPipe(uidoc);
                            break;

                        case QuickBarRequestKind.UpdateSelectedSupports:
                            RunUpdateSelectedSupports(uidoc);
                            break;

                        case QuickBarRequestKind.ClearRevitSelection:
                            uidoc.Selection.SetElementIds(new List<ElementId>());
                            _lastSelectionSignature = "";
                            SyncSelectionState(uidoc, true);
                            break;

                        case QuickBarRequestKind.OpenMtoReport:
                            RunOpenMtoReport(uiApp, uidoc);
                            break;

                        case QuickBarRequestKind.OpenFullStudio:
                            RunOpenFullStudio(uiApp, uidoc);
                            break;

                        case QuickBarRequestKind.AutoTagViewSupports:
                            {
                                string tagMsg;
                                RevitSupportTaggingService.AutoTagSupportsInActiveView(uidoc, out tagMsg);
                                _bar.ShowTransientStatus(tagMsg, false);
                            }
                            break;

                        case QuickBarRequestKind.AutoSequenceAllSupports:
                            {
                                string seqMsg;
                                RevitSupportTaggingService.AutoSequenceAllSupports(doc, _bar.MtoLedger, out seqMsg);
                                _lastSelectionSignature = "";
                                SyncSelectionState(uidoc, true);
                                _bar.ShowTransientStatus(seqMsg, false);
                            }
                            break;

                        case QuickBarRequestKind.OpenAutoBuildFromIfcAtta:
                            {
                                _bar.Hide();
                                try
                                {
                                    PipingIso.Revit.RevitIfcAttaSupportCommand.RunInteractiveAutoBuild(uidoc, 0);
                                }
                                finally
                                {
                                    if (_bar != null && !_bar.IsDisposed) _bar.Show();
                                }
                            }
                            break;
                    }
                }
                catch (Exception ex)
                {
                    if (_bar != null && !_bar.IsDisposed)
                        _bar.ShowTransientStatus("Error: " + ex.Message, true);
                }
                finally
                {
                    _isBusyInExternalEvent = false;
                }
            }

            private static void RunContinuousPipePlacement(UIApplication uiApp, UIDocument uidoc, bool linkedPipeMode)
            {
                Document doc = uidoc.Document;
                var bridge = new RevitHostBridge(uidoc);
                var builder = new SupportGeometryBuilder(_bar.Repository);

                // Clear any selected support so we are cleanly in placement mode
                if (_bar.IsInModifyMode)
                {
                    uidoc.Selection.SetElementIds(new List<ElementId>());
                    _bar.ExitContextualModifyMode(null);
                }

                if (uiApp.MainWindowHandle != IntPtr.Zero)
                    SetForegroundWindow(uiApp.MainWindowHandle);

                ExternalPickAction pickAct = linkedPipeMode
                    ? ExternalPickAction.PickLinkedPipe
                    : ExternalPickAction.PickHostPipe;

                try
                {
                    while (_bar != null && !_bar.IsDisposed && _bar.IsContinuousPlaceActive)
                    {
                        string pickMsg;
                        PipeContext picked = bridge.ExecutePendingPick(pickAct, out pickMsg);
                        if (picked == null || _bar == null || _bar.IsDisposed || !_bar.IsContinuousPlaceActive)
                        {
                            break;
                        }

                        SupportBuildRequest req = _bar.PreparePlacementRequestForPipe(picked);
                        if (req == null || req.Standard == null) break;

                        SupportBuildResult res = builder.Build(req, _bar.Config, false);
                        int solidCount;
                        string rfaPath;
                        FamilyInstance inst = RevitFamilyEngine.PlaceOrUpdateSupportFamilyInstance(
                            doc, req, res, ElementId.InvalidElementId, out solidCount, out rfaPath, false);

                        if (inst != null)
                        {
                            _bar.RecordPlacedSupport(req, res, inst.Id);
                            try { uidoc.RefreshActiveView(); } catch { }
                        }
                    }
                }
                finally
                {
                    if (_bar != null && !_bar.IsDisposed)
                        _bar.NotifyContinuousPlaceStopped();
                    _lastSelectionSignature = "";
                    SyncSelectionState(uidoc, true);
                }
            }

            private static void RunPlaceOnSelectedPipe(UIDocument uidoc)
            {
                var bridge = new RevitHostBridge(uidoc);
                string msg;
                PipeContext pCtx = bridge.ReadCurrentPipe(out msg);
                if (pCtx == null)
                {
                    _bar.StartContinuousPlaceMode(false);
                    return;
                }

                var builder = new SupportGeometryBuilder(_bar.Repository);
                SupportBuildRequest req = _bar.PreparePlacementRequestForPipe(pCtx);
                SupportBuildResult res = builder.Build(req, _bar.Config, false);

                int solidCount;
                string rfaPath;
                FamilyInstance inst = RevitFamilyEngine.PlaceOrUpdateSupportFamilyInstance(
                    uidoc.Document, req, res, ElementId.InvalidElementId, out solidCount, out rfaPath, false);

                if (inst != null)
                {
                    _bar.RecordPlacedSupport(req, res, inst.Id);
                    uidoc.Selection.SetElementIds(new List<ElementId> { inst.Id });
                    _lastSelectionSignature = "";
                    SyncSelectionState(uidoc, true);
                }
            }

            private static void RunUpdateSelectedSupports(UIDocument uidoc)
            {
                if (_bar == null || _bar.IsDisposed || !_bar.IsInModifyMode) return;
                Document doc = uidoc.Document;
                IList<ElementId> targetIds = _bar.ModifyingSupportIds;
                if (targetIds == null || targetIds.Count == 0) return;

                var repo = _bar.Repository;
                var builder = new SupportGeometryBuilder(repo);
                int updatedCount = 0;
                string lastTag = "";

                if (targetIds.Count == 1)
                {
                    FamilyInstance fi = doc.GetElement(targetIds[0]) as FamilyInstance;
                    if (fi == null || !RevitFamilyEngine.IsVfrSupportElement(fi)) return;

                    SupportBuildRequest baseReq = RevitFamilyEngine.ReadRequestFromInstance(fi, repo);
                    SupportBuildRequest updatedReq = _bar.ApplyBarEditsOntoExistingRequest(baseReq, true);
                    SupportBuildResult updatedRes = builder.Build(updatedReq, _bar.Config, false);

                    int sc;
                    string rfa;
                    FamilyInstance resInst = RevitFamilyEngine.PlaceOrUpdateSupportFamilyInstance(
                        doc, updatedReq, updatedRes, fi.Id, out sc, out rfa, false);
                    if (resInst != null)
                    {
                        updatedCount = 1;
                        lastTag = updatedRes.SupportTag;
                        _bar.RecordUpdatedSupportInLedger(baseReq, updatedReq, updatedRes);
                    }
                }
                else
                {
                    // Multi-support batch update wrapped in ONE TransactionGroup so a single Ctrl+Z undoes all selected supports!
                    using (var tg = new TransactionGroup(doc, "Modify Selected VFR Pipe Supports"))
                    {
                        tg.Start();
                        foreach (ElementId id in targetIds)
                        {
                            FamilyInstance fi = doc.GetElement(id) as FamilyInstance;
                            if (fi == null || !RevitFamilyEngine.IsVfrSupportElement(fi)) continue;

                            SupportBuildRequest baseReq = RevitFamilyEngine.ReadRequestFromInstance(fi, repo);
                            SupportBuildRequest updatedReq = _bar.ApplyBarEditsOntoExistingRequest(baseReq, false);
                            SupportBuildResult updatedRes = builder.Build(updatedReq, _bar.Config, false);

                            int sc;
                            string rfa;
                            FamilyInstance resInst = RevitFamilyEngine.PlaceOrUpdateSupportFamilyInstance(
                                doc, updatedReq, updatedRes, fi.Id, out sc, out rfa, false);
                            if (resInst != null)
                            {
                                updatedCount++;
                                lastTag = updatedRes.SupportTag;
                                _bar.RecordUpdatedSupportInLedger(baseReq, updatedReq, updatedRes);
                            }
                        }
                        tg.Assimilate();
                    }
                }

                if (updatedCount > 0)
                {
                    _lastSelectionSignature = "";
                    SyncSelectionState(uidoc, true);
                    _bar.ShowTransientStatus(updatedCount == 1
                        ? "Updated [" + lastTag + "] (Ctrl+Z to Undo)"
                        : string.Format("Updated {0} supports (Ctrl+Z to Undo)", updatedCount), false);
                }
            }

            private static void RunOpenMtoReport(UIApplication uiApp, UIDocument uidoc)
            {
                var bridge = new RevitHostBridge(uidoc);
                string activeLine = _bar.CurrentPipeLineName;
                Func<SupportMtoRecord> previewFactory = () => _bar.BuildCurrentMtoPreview();

                using (var dlg = new MtoReportForm(bridge, _bar.MtoLedger, "All Levels", previewFactory, activeLine))
                {
                    IntPtr hwnd = uiApp.MainWindowHandle;
                    if (hwnd != IntPtr.Zero) dlg.ShowDialog(new RevitWindowOwner(hwnd));
                    else dlg.ShowDialog();
                }
            }

            private static void RunOpenFullStudio(UIApplication uiApp, UIDocument uidoc)
            {
                ElementId editId = (_bar.IsInModifyMode && _bar.ModifyingSupportIds.Count > 0)
                    ? _bar.ModifyingSupportIds[0]
                    : ElementId.InvalidElementId;

                SupportBuildRequest initReq = null;
                if (editId != ElementId.InvalidElementId)
                {
                    var fi = uidoc.Document.GetElement(editId) as FamilyInstance;
                    if (fi != null) initReq = RevitFamilyEngine.ReadRequestFromInstance(fi, _bar.Repository);
                }

                // Hide quick bar temporarily while full studio dialog is open so single-monitor screen stays clean
                _bar.Hide();
                try
                {
                    OpenSupportGeneratorCommand.RunFullStudioModal(uiApp, editId, initReq);
                }
                finally
                {
                    if (_bar != null && !_bar.IsDisposed)
                    {
                        _bar.Show();
                        _lastSelectionSignature = "";
                        SyncSelectionState(uidoc, true);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Compact floating 4-View Engineering Schematic popup card toggled from [Preview] on the Quick Bar.
    /// Docked neatly under the top-right corner of the Quick Bar so single-monitor 3D views stay wide open.
    /// </summary>
    internal sealed class RevitMiniSchematicPopup : Form
    {
        private readonly SupportSchematicControl _schematic;
        private readonly Label _lblTitle;
        private bool _dragging;
        private DrawingPoint _dragStart;
        public bool UserMovedManually { get; internal set; }

        public RevitMiniSchematicPopup(Action onCloseClicked)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new DrawingSize(400, 275);
            BackColor = DrawingColor.FromArgb(148, 163, 184);
            Padding = new Padding(1);
            DoubleBuffered = true;

            var inner = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Fill,
                BackColor = DrawingColor.White
            };

            var header = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                BackColor = DrawingColor.FromArgb(30, 41, 59)
            };

            _lblTitle = new Label
            {
                Text = "  4-View Standard Schematic Preview",
                Dock = DockStyle.Fill,
                ForeColor = DrawingColor.White,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new DrawingFont("Segoe UI", 8.0F, FontStyle.Bold),
                Cursor = Cursors.SizeAll
            };

            var btnClose = new Button
            {
                Text = "✕",
                Dock = DockStyle.Right,
                Width = 26,
                FlatStyle = FlatStyle.Flat,
                ForeColor = DrawingColor.White,
                BackColor = DrawingColor.FromArgb(30, 41, 59),
                Font = new DrawingFont("Segoe UI", 7.8F, FontStyle.Bold)
            };
            btnClose.FlatAppearance.BorderSize = 0;
            btnClose.Click += (s, e) => { Hide(); if (onCloseClicked != null) onCloseClicked(); };

            _lblTitle.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left) { _dragging = true; _dragStart = e.Location; }
            };
            _lblTitle.MouseMove += (s, e) =>
            {
                if (_dragging)
                {
                    UserMovedManually = true;
                    Location = new DrawingPoint(Left + e.X - _dragStart.X, Top + e.Y - _dragStart.Y);
                }
            };
            _lblTitle.MouseUp += (s, e) => { _dragging = false; };

            header.Controls.Add(_lblTitle);
            header.Controls.Add(btnClose);

            _schematic = new SupportSchematicControl { Dock = DockStyle.Fill };

            inner.Controls.Add(_schematic);
            inner.Controls.Add(header);
            Controls.Add(inner);
        }

        public void UpdateSchematic(SupportBuildRequest req, SupportBuildResult res)
        {
            if (req == null || res == null || req.Standard == null) return;
            _lblTitle.Text = string.Format(CultureInfo.InvariantCulture,
                "  {0} (Pg.{1}) — {2} | {3}",
                req.Standard.Code, req.Standard.SheetPage, res.SupportTag, req.Pipe != null ? req.Pipe.NpsSize : "");
            _schematic.SetData(req, res);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }
    }

    /// <summary>
    /// Sleek 2-row horizontal Revit Contextual Options Bar (modeled after Revit's native "Modify | Place Pipe" bar)
    /// specifically engineered for single-monitor computers so 93%+ of the 3D viewport remains unobstructed.
    /// </summary>
    internal sealed class RevitSupportQuickBarForm : Form
    {
        private sealed class StdComboItem
        {
            public SupportStandardDef Def;
            public override string ToString()
            {
                return string.Format(CultureInfo.InvariantCulture, "{0} — {1} (Pg.{2})",
                    Def.Code, Def.Description, Def.SheetPage);
            }
        }

        private readonly StandardSupportRepository _repo;
        private readonly SupportGeometryBuilder _builder;
        private readonly SupportConfig _config;
        private readonly SupportMtoLedger _mtoLedger;
        private readonly Action<QuickBarRequestKind> _raiseAction;
        private readonly Action _cancelPick;

        private PipeContext _pipe = new PipeContext();
        private SupportStandardDef _selectedStd;
        private readonly List<ElementId> _modifyingIds = new List<ElementId>();
        private bool _isInModifyMode;
        private bool _isContinuousPlaceActive;
        private bool _isLinkedPlaceMode;
        private bool _snapToViewportTop = true;
        private bool _collapsedSingleRow;
        private bool _suppressEvents;

        // Dragging state
        private bool _draggingBar;
        private DrawingPoint _dragStartPt;

        // Debounce timer for live parameter apply in Modify mode
        private readonly Timer _liveApplyTimer;

        // Row 1 Controls
        private System.Windows.Forms.Panel _row1;
        private System.Windows.Forms.Panel _row2;
        private Label _lblGrip;
        private Label _lblModeBadge;
        private Button _btnPlacePipe;
        private Button _btnPlaceLinked;
        private ComboBox _cmbCategory;
        private ComboBox _cmbStandard;
        private ComboBox _cmbSubType;
        private Button _btnTogglePreview;
        private Button _btnAutoAtta;
        private Button _btnAutoTagView;
        private Button _btnReSequenceTags;
        private Button _btnMto;
        private Button _btnFullUi;
        private Button _btnAbout;
        private Button _btnCollapse;
        private Button _btnClose;

        // Row 2 Controls
        private Label _lblH;
        private NumericUpDown _numH;
        private Label _lblA;
        private NumericUpDown _numA;
        private Label _lblB;
        private NumericUpDown _numB;
        private Label _lblShoe;
        private ComboBox _cmbShoe;
        private NumericUpDown _numRot;
        private Button _btnRot90;
        private NumericUpDown _numRoll;
        private Button _btnRoll90;
        private ComboBox _cmbMember;
        private ComboBox _cmbMatl;
        private CheckBox _chkLongShoe;
        private CheckBox _chkPad;
        private TextBox _txtArea;
        private TextBox _txtSerial;
        private CheckBox _chkAutoInc;
        private Label _lblLiveTag;
        private Button _btnContextAction;
        private Button _btnExitModify;

        private RevitMiniSchematicPopup _previewPopup;
        private readonly ToolTip _tips = new ToolTip();

        private const int ExpandedHeight = 74;
        private const int CollapsedHeight = 39;

        public StandardSupportRepository Repository { get { return _repo; } }
        public SupportConfig Config { get { return _config; } }
        public SupportMtoLedger MtoLedger { get { return _mtoLedger; } }
        public bool IsInModifyMode { get { return _isInModifyMode; } }
        public bool IsContinuousPlaceActive { get { return _isContinuousPlaceActive; } }
        public bool SnapToViewportTop { get { return _snapToViewportTop; } }
        public IList<ElementId> ModifyingSupportIds { get { return _modifyingIds; } }
        public string CurrentPipeLineName { get { return _pipe != null ? (_pipe.PipeName ?? "") : ""; } }

        public RevitSupportQuickBarForm(
            string configPath,
            Action<QuickBarRequestKind> raiseAction,
            Action cancelPick)
        {
            _raiseAction = raiseAction;
            _cancelPick = cancelPick;
            _repo = new StandardSupportRepository();
            _builder = new SupportGeometryBuilder(_repo);
            _config = SupportConfig.LoadOrDefault(configPath);

            string mtoDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "VfrPipeSupport");
            _mtoLedger = new SupportMtoLedger(Path.Combine(mtoDir, "MtoLedger_Revit.txt"));

            _liveApplyTimer = new Timer { Interval = 260 };
            _liveApplyTimer.Tick += (s, e) =>
            {
                _liveApplyTimer.Stop();
                if (_isInModifyMode && _modifyingIds.Count > 0 && _raiseAction != null)
                {
                    _raiseAction(QuickBarRequestKind.UpdateSelectedSupports);
                }
            };

            BuildBarUi();
            PopulateCatalogAndLookups();
            RefreshLiveTagAndPreview(false);

            FormClosing += (s, e) =>
            {
                _liveApplyTimer.Stop();
                if (_isContinuousPlaceActive)
                {
                    _isContinuousPlaceActive = false;
                    if (_cancelPick != null) _cancelPick();
                }
                if (_previewPopup != null && !_previewPopup.IsDisposed)
                {
                    _previewPopup.Close();
                    _previewPopup.Dispose();
                }
            };
        }

        private void BuildBarUi()
        {
            Text = "Piping Tools — Pipe Support Options Bar";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new DrawingSize(1120, ExpandedHeight);
            MinimumSize = new DrawingSize(780, CollapsedHeight);
            BackColor = DrawingColor.FromArgb(241, 245, 249); // Revit clean slate-100 options bar background
            Font = new DrawingFont("Segoe UI", 8.25F, FontStyle.Regular);
            DoubleBuffered = true;

            // ================= ROW 1 (Top Strip: Mode + Pipe Pick + Standard Catalog + Mini Tools) =================
            _row1 = new System.Windows.Forms.Panel
            {
                Location = new DrawingPoint(2, 4),
                Size = new DrawingSize(1116, 31),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = DrawingColor.Transparent
            };

            _lblGrip = new Label
            {
                Text = "⋮⋮",
                Location = new DrawingPoint(2, 3),
                Size = new DrawingSize(18, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = DrawingColor.FromArgb(100, 116, 139),
                Font = new DrawingFont("Segoe UI", 9.5F, FontStyle.Bold),
                Cursor = Cursors.SizeAll
            };
            _tips.SetToolTip(_lblGrip, "Drag to move bar anywhere on screen | Double-click to snap back under Revit Options Bar");
            _lblGrip.MouseDown += OnGripMouseDown;
            _lblGrip.MouseMove += OnGripMouseMove;
            _lblGrip.MouseUp += OnGripMouseUp;
            _lblGrip.DoubleClick += (s, e) =>
            {
                _snapToViewportTop = true;
                if (_previewPopup != null) _previewPopup.UserMovedManually = false;
                ShowTransientStatus("Snapped to top of Revit viewport", false);
            };

            _lblModeBadge = new Label
            {
                Text = "PLACE SUPPORT",
                Location = new DrawingPoint(22, 3),
                Size = new DrawingSize(110, 24),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = DrawingColor.FromArgb(16, 185, 129),
                ForeColor = DrawingColor.White,
                Font = new DrawingFont("Segoe UI", 7.8F, FontStyle.Bold)
            };

            _btnPlacePipe = MakeFlatButton("+ Place on Pipe", 136, 2, 112, 26,
                DrawingColor.FromArgb(21, 128, 61), DrawingColor.White, true);
            _tips.SetToolTip(_btnPlacePipe, "Continuous Pipe Support Placement (like Revit Place Pipe): click pipe after pipe in 3D; press ESC when done.");
            _btnPlacePipe.Click += (s, e) =>
            {
                if (_isContinuousPlaceActive)
                    StopContinuousPlaceMode();
                else
                    StartContinuousPlaceMode(false);
            };

            _btnPlaceLinked = MakeFlatButton("Link", 251, 2, 48, 26,
                DrawingColor.FromArgb(180, 83, 9), DrawingColor.White, true);
            _tips.SetToolTip(_btnPlaceLinked, "Continuous placement on pipes inside Linked Revit (.rvt) models (ESC to stop).");
            _btnPlaceLinked.Click += (s, e) =>
            {
                if (_isContinuousPlaceActive)
                    StopContinuousPlaceMode();
                else
                    StartContinuousPlaceMode(true);
            };

            var lblCat = MakeInlineLabel("Cat:", 314, 6, 28);
            _cmbCategory = new ComboBox
            {
                Location = new DrawingPoint(342, 4),
                Size = new DrawingSize(116, 23),
                DropDownStyle = ComboBoxStyle.DropDownList,
                DropDownWidth = 220
            };
            _cmbCategory.SelectedIndexChanged += (s, e) => { if (!_suppressEvents) PopulateStandardsForCategory(); };

            var lblStd = MakeInlineLabel("Type:", 462, 6, 34);
            _cmbStandard = new ComboBox
            {
                Location = new DrawingPoint(496, 4),
                Size = new DrawingSize(210, 23),
                DropDownStyle = ComboBoxStyle.DropDownList,
                DropDownWidth = 390,
                MaxDropDownItems = 18
            };
            _cmbStandard.SelectedIndexChanged += OnStandardChanged;

            var lblSub = MakeInlineLabel("Sub:", 710, 6, 28);
            _cmbSubType = new ComboBox
            {
                Location = new DrawingPoint(738, 4),
                Size = new DrawingSize(48, 23),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbSubType.SelectedIndexChanged += OnUserParameterEdited;

            // Right-side utility buttons (repositioned dynamically on Resize)
            _btnAutoAtta = MakeFlatButton("⚡ATTA", 686, 2, 56, 26,
                DrawingColor.FromArgb(13, 148, 136), DrawingColor.White, true);
            _tips.SetToolTip(_btnAutoAtta, "ساخت خودکار فمیلی‌های ساپورت در Revit از روی تگ‌های ATTA داخل فایل IFC (خروجی PDMS)");
            _btnAutoAtta.Click += (s, e) =>
            {
                if (_isContinuousPlaceActive) StopContinuousPlaceMode();
                if (_raiseAction != null) _raiseAction(QuickBarRequestKind.OpenAutoBuildFromIfcAtta);
            };

            _btnAutoTagView = MakeFlatButton("Tag", 745, 2, 46, 26,
                DrawingColor.FromArgb(224, 242, 254), DrawingColor.FromArgb(3, 105, 161), true);
            _tips.SetToolTip(_btnAutoTagView, "1-Click Auto-Tag all Pipe Supports in active Plan / Section / 3D View with non-overlapping boxed leaders");
            _btnAutoTagView.Click += (s, e) =>
            {
                if (_isContinuousPlaceActive) StopContinuousPlaceMode();
                if (_raiseAction != null) _raiseAction(QuickBarRequestKind.AutoTagViewSupports);
            };

            _btnReSequenceTags = MakeFlatButton("#Seq", 794, 2, 48, 26,
                DrawingColor.FromArgb(224, 242, 254), DrawingColor.FromArgb(3, 105, 161), true);
            _tips.SetToolTip(_btnReSequenceTags, "Auto-extract Area from Pipe Line & sequentially re-number all placed support tags (001, 002, 003...) along flow order");
            _btnReSequenceTags.Click += (s, e) =>
            {
                if (_isContinuousPlaceActive) StopContinuousPlaceMode();
                if (_raiseAction != null) _raiseAction(QuickBarRequestKind.AutoSequenceAllSupports);
            };

            _btnTogglePreview = MakeFlatButton("Preview", 845, 2, 62, 26,
                DrawingColor.FromArgb(226, 232, 240), DrawingColor.FromArgb(30, 41, 59), true);
            _tips.SetToolTip(_btnTogglePreview, "Show/Hide compact corner 4-View Standard Drawing with dimensions");
            _btnTogglePreview.Click += (s, e) => ToggleMiniSchematic();

            _btnMto = MakeFlatButton("MTO", 910, 2, 48, 26,
                DrawingColor.FromArgb(154, 52, 18), DrawingColor.White, true);
            _tips.SetToolTip(_btnMto, "Open Per-Line Support Material Take-Off (MTO) Report & Excel Export");
            _btnMto.Click += (s, e) =>
            {
                if (_isContinuousPlaceActive) StopContinuousPlaceMode();
                if (_raiseAction != null) _raiseAction(QuickBarRequestKind.OpenMtoReport);
            };

            _btnFullUi = MakeFlatButton("Studio", 961, 2, 54, 26,
                DrawingColor.FromArgb(226, 232, 240), DrawingColor.FromArgb(30, 41, 59), false);
            _tips.SetToolTip(_btnFullUi, "Switch to full 4-View Engineering Window (for dual-monitor or full table overrides)");
            _btnFullUi.Click += (s, e) =>
            {
                if (_isContinuousPlaceActive) StopContinuousPlaceMode();
                if (_raiseAction != null) _raiseAction(QuickBarRequestKind.OpenFullStudio);
            };

            _btnAbout = MakeFlatButton("i", 1018, 2, 24, 26,
                DrawingColor.FromArgb(15, 23, 42), DrawingColor.FromArgb(125, 211, 252), true);
            _tips.SetToolTip(_btnAbout, "Supported by Vista Faraz Bam Co. | Contact Eshaq Sadeghi (Email & LinkedIn)");
            _btnAbout.Click += (s, e) => VfrBrandingBar.ShowAboutSponsorDialog(this);

            _btnCollapse = MakeFlatButton("▲", 1045, 2, 24, 26,
                DrawingColor.FromArgb(226, 232, 240), DrawingColor.FromArgb(51, 65, 85), true);
            _tips.SetToolTip(_btnCollapse, "Collapse / Expand parameter row");
            _btnCollapse.Click += (s, e) => ToggleCollapsedRow();

            _btnClose = MakeFlatButton("×", 1072, 2, 24, 26,
                DrawingColor.FromArgb(254, 226, 226), DrawingColor.FromArgb(185, 28, 28), true);
            _tips.SetToolTip(_btnClose, "Close Pipe Support Options Bar");
            _btnClose.Click += (s, e) => Close();

            _row1.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                _lblGrip, _lblModeBadge, _btnPlacePipe, _btnPlaceLinked,
                lblCat, _cmbCategory, lblStd, _cmbStandard, lblSub, _cmbSubType,
                _btnAutoAtta, _btnAutoTagView, _btnReSequenceTags, _btnTogglePreview, _btnMto, _btnFullUi, _btnAbout, _btnCollapse, _btnClose
            });

            // ================= ROW 2 (Bottom Strip: Live Engineering Parameters, Rotation & Contextual Apply) =================
            _row2 = new System.Windows.Forms.Panel
            {
                Location = new DrawingPoint(2, 39),
                Size = new DrawingSize(1116, 31),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = DrawingColor.FromArgb(226, 232, 240)
            };

            _lblH = MakeInlineLabel("H(mm):", 6, 6, 48);
            _numH = MakeCompactNum(0, 5000, 500, 54, 4, 58);
            _tips.SetToolTip(_numH, "Support Height H in mm (BOP->Base, CL->Base, or Manual H Override when 0=PDF Auto)");

            _lblA = MakeInlineLabel("A:", 116, 6, 18);
            _numA = MakeCompactNum(50, 10000, 600, 134, 4, 54);
            _tips.SetToolTip(_numA, "Frame Span / Cantilever Length A (mm)");

            _lblB = MakeInlineLabel("B:", 192, 6, 18);
            _numB = MakeCompactNum(0, 5000, 200, 210, 4, 50);
            _tips.SetToolTip(_numB, "Overhang / Offset Width B (mm)");

            _lblShoe = MakeInlineLabel("Shoe:", 264, 6, 34);
            _cmbShoe = new ComboBox
            {
                Location = new DrawingPoint(298, 4),
                Size = new DrawingSize(62, 23),
                DropDownStyle = ComboBoxStyle.DropDownList
            };
            _cmbShoe.Items.AddRange(new object[] { "b:100", "c:150", "d:200", "e:250" });
            _cmbShoe.SelectedIndex = 0;
            _cmbShoe.SelectedIndexChanged += OnShoeChanged;

            var lblRot = MakeInlineLabel("Rot°:", 364, 6, 32);
            _numRot = MakeCompactNum(-360, 360, 0, 396, 4, 48);
            _btnRot90 = MakeFlatButton("↻90", 446, 3, 36, 24,
                DrawingColor.White, DrawingColor.FromArgb(30, 41, 59), false);
            _tips.SetToolTip(_btnRot90, "Rotate support +90° around vertical Z axis");
            _btnRot90.Click += (s, e) =>
            {
                decimal next = _numRot.Value + 90M;
                if (next > 180M) next -= 360M;
                _numRot.Value = next;
            };

            var lblRoll = MakeInlineLabel("Roll°:", 486, 6, 34);
            _numRoll = MakeCompactNum(-180, 180, 0, 520, 4, 46);
            _btnRoll90 = MakeFlatButton("⟳90", 568, 3, 36, 24,
                DrawingColor.White, DrawingColor.FromArgb(30, 41, 59), false);
            _tips.SetToolTip(_btnRoll90, "Roll support +90° around 3D pipe centerline");
            _btnRoll90.Click += (s, e) =>
            {
                decimal next = _numRoll.Value + 90M;
                if (next > 180M) next -= 360M;
                _numRoll.Value = next;
            };

            var lblMem = MakeInlineLabel("Mem:", 608, 6, 34);
            _cmbMember = new ComboBox
            {
                Location = new DrawingPoint(642, 4),
                Size = new DrawingSize(64, 23),
                DropDownStyle = ComboBoxStyle.DropDownList,
                DropDownWidth = 220
            };
            _cmbMember.SelectedIndexChanged += OnUserParameterEdited;
            _tips.SetToolTip(_cmbMember, "Structural Profile Override (Auto = P0206 PDF Table, or A3..A25 / C10..C30 / H10..H30)");

            _cmbMatl = new ComboBox
            {
                Location = new DrawingPoint(709, 4),
                Size = new DrawingSize(42, 23),
                DropDownStyle = ComboBoxStyle.DropDownList,
                DropDownWidth = 220
            };
            _cmbMatl.SelectedIndexChanged += OnUserParameterEdited;
            _tips.SetToolTip(_cmbMatl, "Support Material Code (K=CS, X=SS304/316, Y=P11, W=P22, Z=SS321...)");

            _chkLongShoe = new CheckBox
            {
                Text = "L",
                Location = new DrawingPoint(755, 6),
                Size = new DrawingSize(30, 20),
                Font = new DrawingFont("Segoe UI", 8.0F, FontStyle.Bold)
            };
            _tips.SetToolTip(_chkLongShoe, "Longer Shoe (L = 450mm)");
            _chkLongShoe.CheckedChanged += OnUserParameterEdited;

            _chkPad = new CheckBox
            {
                Text = "P",
                Location = new DrawingPoint(785, 6),
                Size = new DrawingSize(30, 20),
                Font = new DrawingFont("Segoe UI", 8.0F, FontStyle.Bold)
            };
            _tips.SetToolTip(_chkPad, "Include 120° Reinforcing Pad (P)");
            _chkPad.CheckedChanged += OnUserParameterEdited;

            var lblArea = MakeInlineLabel("Ar:", 816, 6, 20);
            _txtArea = new TextBox { Location = new DrawingPoint(836, 4), Size = new DrawingSize(34, 22), Text = "100" };
            _txtArea.TextChanged += OnUserParameterEdited;

            var lblSer = MakeInlineLabel("#:", 873, 6, 15);
            _txtSerial = new TextBox { Location = new DrawingPoint(888, 4), Size = new DrawingSize(34, 22), Text = "001" };
            _txtSerial.TextChanged += OnUserParameterEdited;

            _chkAutoInc = new CheckBox
            {
                Text = "+",
                Location = new DrawingPoint(924, 6),
                Size = new DrawingSize(30, 20),
                Checked = true
            };
            _tips.SetToolTip(_chkAutoInc, "Auto-increment Serial Number after each placed support");

            _lblLiveTag = new Label
            {
                Text = "GS6A-6-100-001",
                Location = new DrawingPoint(956, 4),
                Size = new DrawingSize(130, 23),
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = DrawingColor.FromArgb(219, 234, 254),
                ForeColor = DrawingColor.FromArgb(30, 64, 175),
                Font = new DrawingFont("Consolas", 8.5F, FontStyle.Bold)
            };

            _btnContextAction = MakeFlatButton("✔ Apply", 1040, 3, 58, 24,
                DrawingColor.FromArgb(2, 132, 199), DrawingColor.White, true);
            _btnContextAction.Visible = false;
            _btnContextAction.Click += (s, e) =>
            {
                _liveApplyTimer.Stop();
                if (_isInModifyMode)
                {
                    if (_raiseAction != null) _raiseAction(QuickBarRequestKind.UpdateSelectedSupports);
                }
                else
                {
                    if (_raiseAction != null) _raiseAction(QuickBarRequestKind.PlaceOnSelectedPipe);
                }
            };

            _btnExitModify = MakeFlatButton("+New", 1090, 3, 44, 24,
                DrawingColor.FromArgb(21, 128, 61), DrawingColor.White, true);
            _btnExitModify.Visible = false;
            _tips.SetToolTip(_btnExitModify, "Deselect current support and switch back to Place New Support mode");
            _btnExitModify.Click += (s, e) =>
            {
                if (_raiseAction != null) _raiseAction(QuickBarRequestKind.ClearRevitSelection);
            };

            _row2.Controls.AddRange(new System.Windows.Forms.Control[]
            {
                _lblH, _numH, _lblA, _numA, _lblB, _numB,
                _lblShoe, _cmbShoe, lblRot, _numRot, _btnRot90,
                lblRoll, _numRoll, _btnRoll90, lblMem, _cmbMember, _cmbMatl,
                _chkLongShoe, _chkPad, lblArea, _txtArea, lblSer, _txtSerial, _chkAutoInc,
                _lblLiveTag, _btnContextAction, _btnExitModify
            });

            Controls.Add(_row1);
            Controls.Add(_row2);

            Resize += (s, e) => LayoutRightAlignedControls();
            LayoutRightAlignedControls();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;

            // Top contextual Revit accent stripe (Orange = Active 3D Picking, Blue = Modify Selected Support, Emerald = Ready to Place)
            DrawingColor stripe = _isContinuousPlaceActive
                ? DrawingColor.FromArgb(245, 158, 11)
                : (_isInModifyMode ? DrawingColor.FromArgb(2, 132, 199) : DrawingColor.FromArgb(16, 185, 129));

            using (var br = new SolidBrush(stripe))
                g.FillRectangle(br, 0, 0, Width, 3);

            using (var pen = new Pen(DrawingColor.FromArgb(148, 163, 184), 1))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }

        private void LayoutRightAlignedControls()
        {
            if (_row1 == null || _row2 == null) return;

            int r1Right = _row1.Width - 4;
            _btnClose.Left = r1Right - _btnClose.Width;
            _btnCollapse.Left = _btnClose.Left - _btnCollapse.Width - 3;
            _btnAbout.Left = _btnCollapse.Left - _btnAbout.Width - 3;
            _btnFullUi.Left = _btnAbout.Left - _btnFullUi.Width - 3;
            _btnMto.Left = _btnFullUi.Left - _btnMto.Width - 3;
            _btnTogglePreview.Left = _btnMto.Left - _btnTogglePreview.Width - 3;
            _btnReSequenceTags.Left = _btnTogglePreview.Left - _btnReSequenceTags.Width - 3;
            _btnAutoTagView.Left = _btnReSequenceTags.Left - _btnAutoTagView.Width - 3;
            _btnAutoAtta.Left = _btnAutoTagView.Left - _btnAutoAtta.Width - 3;

            // Responsive width for Standard dropdown so narrow single-monitor viewports never clip right-side buttons
            int availBeforePreview = _btnAutoAtta.Left - 6;
            int subW = _cmbSubType.Width;
            int subLblW = 28;
            int stdLeft = _cmbStandard.Left;
            int desiredStdW = Math.Max(120, Math.Min(260, availBeforePreview - stdLeft - subLblW - subW - 8));
            _cmbStandard.Width = desiredStdW;

            Control subLbl = _row1.Controls[8]; // "Sub:"
            subLbl.Left = _cmbStandard.Right + 4;
            _cmbSubType.Left = subLbl.Right;

            // Row 2 right side: LiveTag + optional [Apply] + [+New]
            int r2Right = _row2.Width - 4;
            if (_btnExitModify.Visible)
            {
                _btnExitModify.Left = r2Right - _btnExitModify.Width;
                r2Right = _btnExitModify.Left - 3;
            }
            if (_btnContextAction.Visible)
            {
                _btnContextAction.Left = r2Right - _btnContextAction.Width;
                r2Right = _btnContextAction.Left - 4;
            }

            int minTagLeft = _chkAutoInc.Right + 2;
            int tagW = Math.Max(95, r2Right - minTagLeft);
            _lblLiveTag.Left = minTagLeft;
            _lblLiveTag.Width = tagW;

            SyncMiniPopupLocation();
        }

        public void ApplyViewportDockBounds(DrawingRect viewRect)
        {
            if (!_snapToViewportTop || _draggingBar) return;
            int margin = 5;
            int targetLeft = viewRect.Left + margin;
            int targetTop = viewRect.Top + margin;
            int targetWidth = Math.Max(820, Math.Min(1360, viewRect.Width - margin * 2));
            int targetHeight = _collapsedSingleRow ? CollapsedHeight : ExpandedHeight;

            if (Math.Abs(Left - targetLeft) > 2 || Math.Abs(Top - targetTop) > 2 ||
                Math.Abs(Width - targetWidth) > 3 || Height != targetHeight)
            {
                SetBounds(targetLeft, targetTop, targetWidth, targetHeight);
                SyncMiniPopupLocation();
            }
        }

        private void SyncMiniPopupLocation()
        {
            if (_previewPopup != null && !_previewPopup.IsDisposed && _previewPopup.Visible && !_previewPopup.UserMovedManually)
            {
                _previewPopup.Location = new DrawingPoint(
                    Math.Max(10, Right - _previewPopup.Width),
                    Bottom + 4);
            }
        }

        private void ToggleCollapsedRow()
        {
            _collapsedSingleRow = !_collapsedSingleRow;
            _row2.Visible = !_collapsedSingleRow;
            _btnCollapse.Text = _collapsedSingleRow ? "▼" : "▲";
            Height = _collapsedSingleRow ? CollapsedHeight : ExpandedHeight;
            Invalidate();
            SyncMiniPopupLocation();
        }

        private void ToggleMiniSchematic()
        {
            if (_previewPopup == null || _previewPopup.IsDisposed)
            {
                _previewPopup = new RevitMiniSchematicPopup(() =>
                {
                    _btnTogglePreview.BackColor = DrawingColor.FromArgb(226, 232, 240);
                    _btnTogglePreview.ForeColor = DrawingColor.FromArgb(30, 41, 59);
                });
            }

            if (_previewPopup.Visible)
            {
                _previewPopup.Hide();
                _btnTogglePreview.BackColor = DrawingColor.FromArgb(226, 232, 240);
                _btnTogglePreview.ForeColor = DrawingColor.FromArgb(30, 41, 59);
            }
            else
            {
                _previewPopup.UserMovedManually = false;
                _previewPopup.Show(this);
                SyncMiniPopupLocation();
                _btnTogglePreview.BackColor = DrawingColor.FromArgb(37, 99, 235);
                _btnTogglePreview.ForeColor = DrawingColor.White;
                RefreshLiveTagAndPreview(false);
            }
        }

        private void PopulateCatalogAndLookups()
        {
            _suppressEvents = true;

            _cmbCategory.Items.Clear();
            _cmbCategory.Items.Add("All (119 Types)");
            foreach (SupportCategory cat in Enum.GetValues(typeof(SupportCategory)))
                _cmbCategory.Items.Add(cat);
            _cmbCategory.SelectedIndex = 0;

            _cmbMember.Items.Clear();
            _cmbMember.Items.Add("Auto");
            foreach (var p in StructuralProfileTable.All)
                _cmbMember.Items.Add(p.Symbol + " (" + p.Designation + ")");
            _cmbMember.SelectedIndex = 0;

            _cmbMatl.Items.Clear();
            foreach (var m in MaterialTable.All)
                _cmbMatl.Items.Add(m.Code + " - " + m.PipeMaterial);
            _cmbMatl.SelectedIndex = 0;

            _suppressEvents = false;
            PopulateStandardsForCategory();
        }

        private void PopulateStandardsForCategory()
        {
            string prevCode = _selectedStd != null ? _selectedStd.Code : "GS6";
            SupportCategory? cat = (_cmbCategory.SelectedItem is SupportCategory)
                ? (SupportCategory?)_cmbCategory.SelectedItem
                : null;

            var defs = _repo.Filter(cat, "");
            _suppressEvents = true;
            _cmbStandard.BeginUpdate();
            _cmbStandard.Items.Clear();
            int selectIdx = 0;
            for (int i = 0; i < defs.Count; i++)
            {
                _cmbStandard.Items.Add(new StdComboItem { Def = defs[i] });
                if (string.Equals(defs[i].Code, prevCode, StringComparison.OrdinalIgnoreCase))
                    selectIdx = i;
            }
            _cmbStandard.EndUpdate();
            if (_cmbStandard.Items.Count > 0)
                _cmbStandard.SelectedIndex = selectIdx;
            _suppressEvents = false;

            ApplySelectedStandardDefaults(false);
        }

        private void OnStandardChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            ApplySelectedStandardDefaults(true);
        }

        private void ApplySelectedStandardDefaults(bool triggerModifyIfSelected)
        {
            var item = _cmbStandard.SelectedItem as StdComboItem;
            if (item == null || item.Def == null) return;
            _selectedStd = item.Def;

            _suppressEvents = true;

            _cmbSubType.Items.Clear();
            if (_selectedStd.UsesSubType && _selectedStd.SubTypes != null && _selectedStd.SubTypes.Length > 0)
            {
                foreach (string st in _selectedStd.SubTypes) _cmbSubType.Items.Add(st);
                _cmbSubType.SelectedItem = _selectedStd.DefaultSubType;
                if (_cmbSubType.SelectedIndex < 0) _cmbSubType.SelectedIndex = 0;
                _cmbSubType.Enabled = true;
            }
            else
            {
                _cmbSubType.Items.Add("-");
                _cmbSubType.SelectedIndex = 0;
                _cmbSubType.Enabled = false;
            }

            AutoSyncSubTypeForPipeNps(_pipe != null ? _pipe.NpsSize : "6\"");

            _cmbShoe.Enabled = _selectedStd.UsesShoeHeightCode;
            _chkLongShoe.Enabled = _selectedStd.UsesLongerShoeOption;
            if (!_selectedStd.UsesLongerShoeOption) _chkLongShoe.Checked = false;
            _chkPad.Enabled = _selectedStd.UsesReinfPadOption;
            if (!_selectedStd.UsesReinfPadOption) _chkPad.Checked = false;

            if (_selectedStd.UsesShoeHeightCode)
            {
                _lblH.Text = "ShoeH:";
                _numH.Minimum = 30;
                string hc = GetSelectedShoeCode();
                SetNumSafe(_numH, PipeSizeTable.GetShoeHeightFromCode(hc));
            }
            else if (_selectedStd.UsesHeightH)
            {
                bool fromCl = SupportGeometryBuilder.IsHeightFromPipeCenterline(_selectedStd);
                _lblH.Text = fromCl ? "H(CL):" : "H(BOP):";
                _numH.Minimum = 50;
                double defH = fromCl
                    ? Math.Max(_selectedStd.DefaultH, Math.Ceiling((_pipe != null ? _pipe.PipeOdMm : 168.3) * 0.5 + 150.0))
                    : _selectedStd.DefaultH;
                SetNumSafe(_numH, defH);
            }
            else
            {
                _lblH.Text = "Ovr H:";
                _numH.Minimum = 0;
                SetNumSafe(_numH, 0); // 0 = PDF Standard Table Auto
            }

            _numA.Enabled = _selectedStd.UsesSpanA;
            if (_selectedStd.DefaultA >= 50) SetNumSafe(_numA, _selectedStd.DefaultA);

            _numB.Enabled = _selectedStd.UsesCantileverB;
            if (_selectedStd.DefaultB >= 0) SetNumSafe(_numB, _selectedStd.DefaultB);

            _suppressEvents = false;
            RefreshLiveTagAndPreview(triggerModifyIfSelected);
        }

        private void OnShoeChanged(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            if (_selectedStd != null && _selectedStd.UsesShoeHeightCode)
            {
                _suppressEvents = true;
                SetNumSafe(_numH, PipeSizeTable.GetShoeHeightFromCode(GetSelectedShoeCode()));
                _suppressEvents = false;
            }
            RefreshLiveTagAndPreview(true);
        }

        private void OnUserParameterEdited(object sender, EventArgs e)
        {
            if (_suppressEvents) return;
            RefreshLiveTagAndPreview(true);
        }

        private void RefreshLiveTagAndPreview(bool scheduleLiveModifyIfEditing)
        {
            if (_selectedStd == null) return;
            try
            {
                SupportBuildRequest req = CollectCurrentBarRequest(_pipe);
                SupportBuildResult res = _builder.Build(req, _config, false);
                var mto = SupportMtoEngine.ExtractFromBuild(req, res, "Preview");

                _lblLiveTag.Text = string.Format(CultureInfo.InvariantCulture, "{0} ({1:0.#}kg)",
                    res.SupportTag, mto.TotalSteelWeightKg);
                _tips.SetToolTip(_lblLiveTag, string.Format(CultureInfo.InvariantCulture,
                    "Tag: {0} | Pipe: {1} (NPS {2}, OD {3:0.#}mm) | Est. Steel: {4:0.1} kg",
                    res.SupportTag, req.Pipe.PipeName, req.Pipe.NpsSize, req.Pipe.PipeOdMm, mto.TotalSteelWeightKg));

                if (_previewPopup != null && !_previewPopup.IsDisposed && _previewPopup.Visible)
                {
                    _previewPopup.UpdateSchematic(req, res);
                }

                if (scheduleLiveModifyIfEditing && _isInModifyMode && _modifyingIds.Count > 0)
                {
                    _liveApplyTimer.Stop();
                    _liveApplyTimer.Start();
                }
            }
            catch
            {
            }
        }

        public void StartContinuousPlaceMode(bool linkedModel)
        {
            _isContinuousPlaceActive = true;
            _isLinkedPlaceMode = linkedModel;
            UpdateModeVisuals();
            if (_raiseAction != null)
            {
                _raiseAction(linkedModel
                    ? QuickBarRequestKind.ContinuousPlaceLinkedPipe
                    : QuickBarRequestKind.ContinuousPlaceHostPipe);
            }
        }

        public void StopContinuousPlaceMode()
        {
            if (!_isContinuousPlaceActive) return;
            _isContinuousPlaceActive = false;
            UpdateModeVisuals();
            if (_cancelPick != null) _cancelPick();
        }

        public void NotifyContinuousPlaceStopped()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(NotifyContinuousPlaceStopped));
                return;
            }
            _isContinuousPlaceActive = false;
            UpdateModeVisuals();
        }

        public void EnterContextualModifyMode(IList<ElementId> supportIds, SupportBuildRequest primaryReq)
        {
            if (primaryReq == null || primaryReq.Standard == null) return;
            _liveApplyTimer.Stop();
            _modifyingIds.Clear();
            if (supportIds != null) _modifyingIds.AddRange(supportIds);
            _isInModifyMode = _modifyingIds.Count > 0;

            _suppressEvents = true;
            try
            {
                if (primaryReq.Pipe != null)
                    _pipe = primaryReq.Pipe;

                // Ensure "All" category so target standard is guaranteed visible
                _cmbCategory.SelectedIndex = 0;
                PopulateStandardsImmediateNoEvents(primaryReq.Standard.Code);
                _selectedStd = primaryReq.Standard;

                // Configure SubType & H bounds for this standard
                _cmbSubType.Items.Clear();
                if (_selectedStd.UsesSubType && _selectedStd.SubTypes != null && _selectedStd.SubTypes.Length > 0)
                {
                    foreach (string st in _selectedStd.SubTypes) _cmbSubType.Items.Add(st);
                    if (!string.IsNullOrEmpty(primaryReq.SubType) && _cmbSubType.Items.Contains(primaryReq.SubType))
                        _cmbSubType.SelectedItem = primaryReq.SubType;
                    else
                        _cmbSubType.SelectedIndex = 0;
                    _cmbSubType.Enabled = true;
                }
                else
                {
                    _cmbSubType.Items.Add("-");
                    _cmbSubType.SelectedIndex = 0;
                    _cmbSubType.Enabled = false;
                }

                _cmbShoe.Enabled = _selectedStd.UsesShoeHeightCode;
                SelectShoeCode(primaryReq.ShoeHeightCode);

                _chkLongShoe.Enabled = _selectedStd.UsesLongerShoeOption;
                _chkLongShoe.Checked = primaryReq.LongerShoe;
                _chkPad.Enabled = _selectedStd.UsesReinfPadOption;
                _chkPad.Checked = primaryReq.IncludeReinfPad;

                if (_selectedStd.UsesShoeHeightCode)
                {
                    _lblH.Text = "ShoeH:";
                    _numH.Minimum = 30;
                    double hVal = primaryReq.OverrideHeightH > 0 ? primaryReq.OverrideHeightH : primaryReq.HeightH;
                    SetNumSafe(_numH, hVal);
                }
                else if (_selectedStd.UsesHeightH)
                {
                    bool fromCl = SupportGeometryBuilder.IsHeightFromPipeCenterline(_selectedStd);
                    _lblH.Text = fromCl ? "H(CL):" : "H(BOP):";
                    _numH.Minimum = 50;
                    SetNumSafe(_numH, primaryReq.HeightH);
                }
                else
                {
                    _lblH.Text = "Ovr H:";
                    _numH.Minimum = 0;
                    SetNumSafe(_numH, primaryReq.OverrideHeightH > 0 ? primaryReq.OverrideHeightH : 0);
                }

                _numA.Enabled = _selectedStd.UsesSpanA;
                SetNumSafe(_numA, primaryReq.SpanA);
                _numB.Enabled = _selectedStd.UsesCantileverB;
                SetNumSafe(_numB, primaryReq.OffsetB);

                SetNumSafe(_numRot, primaryReq.RotationDeg);
                SetNumSafe(_numRoll, primaryReq.RollDeg);
                SelectMaterialCode(primaryReq.MaterialCode);
                SelectMemberOverride(primaryReq.OverrideMemberSize);

                if (!string.IsNullOrEmpty(primaryReq.AreaNo)) _txtArea.Text = primaryReq.AreaNo;
                if (!string.IsNullOrEmpty(primaryReq.SerialNo)) _txtSerial.Text = primaryReq.SerialNo;
            }
            finally
            {
                _suppressEvents = false;
            }

            UpdateModeVisuals();
            RefreshLiveTagAndPreview(false);
        }

        public void ExitContextualModifyMode(PipeContext selectedPipeContext)
        {
            _liveApplyTimer.Stop();
            _modifyingIds.Clear();
            _isInModifyMode = false;

            if (selectedPipeContext != null)
            {
                _pipe = selectedPipeContext;
                _suppressEvents = true;
                AutoSyncSubTypeForPipeNps(_pipe.NpsSize);
                SyncAutoAreaAndNextFreeSerialFromPipe(_pipe.PipeName);
                SelectShoeCode(PipeSizeTable.GetShoeHeightCode(_pipe.InsulationThicknessMm));
                SelectMaterialCode(_pipe.MaterialCode);
                if (_selectedStd != null && _selectedStd.UsesShoeHeightCode)
                    SetNumSafe(_numH, PipeSizeTable.GetShoeHeightFromCode(GetSelectedShoeCode()));
                _suppressEvents = false;
            }

            UpdateModeVisuals(selectedPipeContext != null);
            RefreshLiveTagAndPreview(false);
        }

        private void UpdateModeVisuals(bool hasSelectedPipeInPlaceMode = false)
        {
            if (_isContinuousPlaceActive)
            {
                _lblModeBadge.Text = _isLinkedPlaceMode ? "CLICK LINK (ESC)" : "CLICK PIPE (ESC)";
                _lblModeBadge.BackColor = DrawingColor.FromArgb(217, 119, 6);
                _btnPlacePipe.Text = !_isLinkedPlaceMode ? "■ Stop (ESC)" : "+ Place on Pipe";
                _btnPlacePipe.BackColor = !_isLinkedPlaceMode
                    ? DrawingColor.FromArgb(220, 38, 38)
                    : DrawingColor.FromArgb(21, 128, 61);
                _btnPlaceLinked.Text = _isLinkedPlaceMode ? "■ Stop" : "Link";
                _btnContextAction.Visible = false;
                _btnExitModify.Visible = false;
            }
            else if (_isInModifyMode)
            {
                _lblModeBadge.Text = _modifyingIds.Count > 1
                    ? string.Format(CultureInfo.InvariantCulture, "MODIFY ({0})", _modifyingIds.Count)
                    : "MODIFY SUPPORT";
                _lblModeBadge.BackColor = DrawingColor.FromArgb(2, 132, 199);
                _btnPlacePipe.Text = "+ Place New";
                _btnPlacePipe.BackColor = DrawingColor.FromArgb(21, 128, 61);
                _btnPlaceLinked.Text = "Link";
                _btnContextAction.Text = "Apply";
                _btnContextAction.BackColor = DrawingColor.FromArgb(2, 132, 199);
                _btnContextAction.Visible = true;
                _btnExitModify.Visible = true;
            }
            else
            {
                _lblModeBadge.Text = hasSelectedPipeInPlaceMode ? "PIPE SELECTED" : "PLACE SUPPORT";
                _lblModeBadge.BackColor = DrawingColor.FromArgb(16, 185, 129);
                _btnPlacePipe.Text = "+ Place on Pipe";
                _btnPlacePipe.BackColor = DrawingColor.FromArgb(21, 128, 61);
                _btnPlaceLinked.Text = "Link";
                if (hasSelectedPipeInPlaceMode)
                {
                    _btnContextAction.Text = "+ Place";
                    _btnContextAction.BackColor = DrawingColor.FromArgb(21, 128, 61);
                    _btnContextAction.Visible = true;
                }
                else
                {
                    _btnContextAction.Visible = false;
                }
                _btnExitModify.Visible = false;
            }

            LayoutRightAlignedControls();
            Invalidate();
        }

        public SupportBuildRequest PreparePlacementRequestForPipe(PipeContext pickedPipe)
        {
            if (pickedPipe != null)
            {
                _pipe = pickedPipe;
                _suppressEvents = true;
                AutoSyncSubTypeForPipeNps(_pipe.NpsSize);
                if (_chkAutoInc.Checked)
                    SyncAutoAreaAndNextFreeSerialFromPipe(_pipe.PipeName);
                if (_pipe.InsulationThicknessMm > 0)
                {
                    string autoHc = PipeSizeTable.GetShoeHeightCode(_pipe.InsulationThicknessMm);
                    SelectShoeCode(autoHc);
                    if (_selectedStd != null && _selectedStd.UsesShoeHeightCode)
                        SetNumSafe(_numH, PipeSizeTable.GetShoeHeightFromCode(autoHc));
                }
                if (!string.IsNullOrEmpty(_pipe.MaterialCode))
                    SelectMaterialCode(_pipe.MaterialCode);
                if (_selectedStd != null && _selectedStd.UsesHeightH && SupportGeometryBuilder.IsHeightFromPipeCenterline(_selectedStd))
                {
                    double minClH = Math.Ceiling(_pipe.PipeOdMm * 0.5 + 100.0);
                    if ((double)_numH.Value < minClH) SetNumSafe(_numH, minClH);
                }
                _suppressEvents = false;
            }
            return CollectCurrentBarRequest(_pipe);
        }

        public SupportBuildRequest ApplyBarEditsOntoExistingRequest(SupportBuildRequest existingReq, bool applySerialEdit)
        {
            SupportBuildRequest barReq = CollectCurrentBarRequest(existingReq.Pipe);
            existingReq.Standard = barReq.Standard;
            existingReq.SubType = barReq.SubType;
            existingReq.ShoeHeightCode = barReq.ShoeHeightCode;
            existingReq.HeightH = barReq.HeightH;
            existingReq.OverrideHeightH = barReq.OverrideHeightH;
            existingReq.SpanA = barReq.SpanA;
            existingReq.OffsetB = barReq.OffsetB;
            existingReq.RotationDeg = barReq.RotationDeg;
            existingReq.RollDeg = barReq.RollDeg;
            existingReq.OverrideMemberSize = barReq.OverrideMemberSize;
            existingReq.MaterialCode = barReq.MaterialCode;
            if (existingReq.Pipe != null) existingReq.Pipe.MaterialCode = barReq.MaterialCode;
            existingReq.LongerShoe = barReq.LongerShoe;
            existingReq.IncludeReinfPad = barReq.IncludeReinfPad;
            existingReq.AreaNo = barReq.AreaNo;
            if (applySerialEdit)
                existingReq.SerialNo = barReq.SerialNo;
            return existingReq;
        }

        private SupportBuildRequest CollectCurrentBarRequest(PipeContext pipeCtx)
        {
            PipeContext p = pipeCtx ?? _pipe ?? new PipeContext();
            SupportStandardDef def = _selectedStd ?? _repo.GetByCode("GS6");

            string shoeHc = GetSelectedShoeCode();
            string matCode = GetSelectedMaterialCode();
            string memOvr = GetSelectedMemberOverride();

            double rawH = (double)_numH.Value;
            double heightH = def.DefaultH > 0 ? def.DefaultH : 500.0;
            double ovrH = 0.0;

            if (def.UsesShoeHeightCode)
            {
                double codeH = PipeSizeTable.GetShoeHeightFromCode(shoeHc);
                heightH = rawH > 0 ? rawH : codeH;
                if (Math.Abs(heightH - codeH) > 1.0) ovrH = heightH;
            }
            else if (def.UsesHeightH)
            {
                heightH = Math.Max(50.0, rawH);
            }
            else
            {
                if (rawH > 0) ovrH = rawH;
            }

            return new SupportBuildRequest
            {
                Standard = def,
                Pipe = p,
                AreaNo = _txtArea.Text.Trim(),
                SerialNo = _txtSerial.Text.Trim(),
                SubType = (_cmbSubType.Enabled && _cmbSubType.SelectedItem != null) ? _cmbSubType.SelectedItem.ToString() : "",
                ShoeHeightCode = shoeHc,
                MaterialCode = matCode,
                LongerShoe = _chkLongShoe.Checked,
                IncludeReinfPad = _chkPad.Checked,
                HeightH = heightH,
                OverrideHeightH = ovrH,
                SpanA = (double)_numA.Value,
                OffsetB = (double)_numB.Value,
                RotationDeg = (double)_numRot.Value,
                RollDeg = (double)_numRoll.Value,
                OverrideMemberSize = memOvr
            };
        }

        public void RecordPlacedSupport(SupportBuildRequest req, SupportBuildResult res, ElementId placedId)
        {
            _mtoLedger.AddOrReplace(SupportMtoEngine.ExtractFromBuild(req, res, "Created"));
            if (_chkAutoInc.Checked)
            {
                _suppressEvents = true;
                IncrementSerialBox();
                _suppressEvents = false;
            }
            RefreshLiveTagAndPreview(false);
            ShowTransientStatus("Placed [" + res.SupportTag + "] — click next pipe or ESC", false);
        }

        public void RecordUpdatedSupportInLedger(SupportBuildRequest oldReq, SupportBuildRequest newReq, SupportBuildResult newRes)
        {
            string oldTag = SupportCodingEngine.GenerateTag(oldReq);
            if (!string.IsNullOrEmpty(oldTag) && !string.Equals(oldTag, newRes.SupportTag, StringComparison.OrdinalIgnoreCase))
                _mtoLedger.RemoveByTag(oldTag);

            _mtoLedger.AddOrReplace(SupportMtoEngine.ExtractFromBuild(newReq, newRes, "Updated"));
        }

        public SupportMtoRecord BuildCurrentMtoPreview()
        {
            if (_selectedStd == null) return null;
            SupportBuildRequest req = CollectCurrentBarRequest(_pipe);
            SupportBuildResult res = _builder.Build(req, _config, false);
            return SupportMtoEngine.ExtractFromBuild(req, res, "Preview");
        }

        public void ShowTransientStatus(string message, bool isError)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string, bool>(ShowTransientStatus), message, isError);
                return;
            }
            _lblLiveTag.Text = message;
            _lblLiveTag.BackColor = isError
                ? DrawingColor.FromArgb(254, 226, 226)
                : DrawingColor.FromArgb(220, 252, 231);
            _lblLiveTag.ForeColor = isError
                ? DrawingColor.FromArgb(153, 27, 27)
                : DrawingColor.FromArgb(22, 101, 52);
        }

        #region UI & Lookup Helpers

        private void PopulateStandardsImmediateNoEvents(string selectCode)
        {
            var defs = _repo.GetAll();
            _cmbStandard.BeginUpdate();
            _cmbStandard.Items.Clear();
            int idx = 0;
            for (int i = 0; i < defs.Count; i++)
            {
                _cmbStandard.Items.Add(new StdComboItem { Def = defs[i] });
                if (string.Equals(defs[i].Code, selectCode, StringComparison.OrdinalIgnoreCase))
                    idx = i;
            }
            _cmbStandard.EndUpdate();
            if (_cmbStandard.Items.Count > 0)
                _cmbStandard.SelectedIndex = idx;
        }

        private void AutoSyncSubTypeForPipeNps(string nps)
        {
            if (_selectedStd == null || !_cmbSubType.Enabled) return;
            double sz = PipeSizeTable.ParseInches(string.IsNullOrEmpty(nps) ? "6\"" : nps);
            string cur = _cmbSubType.SelectedItem != null ? _cmbSubType.SelectedItem.ToString() : "";
            if (_selectedStd.Code == "GS6")
            {
                string target = sz <= 4.0 ? "A" : (sz <= 24.0 ? (cur == "C" ? "C" : "B") : "D");
                if (_cmbSubType.Items.Contains(target)) _cmbSubType.SelectedItem = target;
            }
            else if (_selectedStd.Code == "AS9")
            {
                string target = sz <= 5.0 ? (cur == "B" ? "B" : "A") : (cur == "D" ? "D" : "C");
                if (_cmbSubType.Items.Contains(target)) _cmbSubType.SelectedItem = target;
            }
        }

        private string GetSelectedShoeCode()
        {
            if (_cmbShoe.SelectedItem == null) return "b";
            return _cmbShoe.SelectedItem.ToString().Substring(0, 1).ToLowerInvariant();
        }

        private void SelectShoeCode(string hc)
        {
            if (string.IsNullOrEmpty(hc)) return;
            for (int i = 0; i < _cmbShoe.Items.Count; i++)
            {
                if (_cmbShoe.Items[i].ToString().StartsWith(hc.Substring(0, 1), StringComparison.OrdinalIgnoreCase))
                {
                    _cmbShoe.SelectedIndex = i;
                    return;
                }
            }
        }

        private string GetSelectedMaterialCode()
        {
            if (_cmbMatl.SelectedItem == null) return "K";
            return _cmbMatl.SelectedItem.ToString().Substring(0, 1).ToUpperInvariant();
        }

        private void SelectMaterialCode(string mc)
        {
            if (string.IsNullOrEmpty(mc)) return;
            for (int i = 0; i < _cmbMatl.Items.Count; i++)
            {
                if (_cmbMatl.Items[i].ToString().StartsWith(mc.Substring(0, 1) + " ", StringComparison.OrdinalIgnoreCase))
                {
                    _cmbMatl.SelectedIndex = i;
                    return;
                }
            }
        }

        private string GetSelectedMemberOverride()
        {
            if (_cmbMember.SelectedIndex <= 0 || _cmbMember.SelectedItem == null) return "";
            return _cmbMember.SelectedItem.ToString().Split(' ')[0];
        }

        private void SelectMemberOverride(string mem)
        {
            if (string.IsNullOrEmpty(mem))
            {
                _cmbMember.SelectedIndex = 0;
                return;
            }
            for (int i = 1; i < _cmbMember.Items.Count; i++)
            {
                if (_cmbMember.Items[i].ToString().StartsWith(mem + " ", StringComparison.OrdinalIgnoreCase))
                {
                    _cmbMember.SelectedIndex = i;
                    return;
                }
            }
            _cmbMember.SelectedIndex = 0;
        }

        private void IncrementSerialBox()
        {
            var existingTags = new List<string>();
            if (_mtoLedger != null && _mtoLedger.Records != null)
            {
                foreach (var r in _mtoLedger.Records)
                    if (r != null && !string.IsNullOrEmpty(r.SupportTag))
                        existingTags.Add(r.SupportTag);
            }
            int w = Math.Max(3, _txtSerial.Text.Trim().Length);
            string nextSer = SupportCodingEngine.FindNextAvailableSerial(existingTags, _txtArea.Text.Trim(), w);

            int curN, nextN;
            if (int.TryParse(_txtSerial.Text.Trim(), out curN) &&
                int.TryParse(nextSer, out nextN) &&
                curN >= nextN)
            {
                nextSer = (curN + 1).ToString(CultureInfo.InvariantCulture).PadLeft(w, '0');
            }
            _txtSerial.Text = nextSer;
        }

        private void SyncAutoAreaAndNextFreeSerialFromPipe(string pipeName)
        {
            if (!string.IsNullOrEmpty(pipeName))
            {
                string autoArea = SupportCodingEngine.ExtractAreaFromPipeName(pipeName, _txtArea.Text.Trim());
                if (!string.IsNullOrEmpty(autoArea))
                    _txtArea.Text = autoArea;
            }

            var existingTags = new List<string>();
            if (_mtoLedger != null && _mtoLedger.Records != null)
            {
                foreach (var r in _mtoLedger.Records)
                    if (r != null && !string.IsNullOrEmpty(r.SupportTag))
                        existingTags.Add(r.SupportTag);
            }
            int w = Math.Max(3, _txtSerial.Text.Trim().Length);
            _txtSerial.Text = SupportCodingEngine.FindNextAvailableSerial(existingTags, _txtArea.Text.Trim(), w);
        }

        private static void SetNumSafe(NumericUpDown num, double val)
        {
            decimal d = (decimal)Math.Round(val, 1);
            if (d < num.Minimum) d = num.Minimum;
            if (d > num.Maximum) d = num.Maximum;
            num.Value = d;
        }

        private static Label MakeInlineLabel(string text, int x, int y, int w)
        {
            return new Label
            {
                Text = text,
                Location = new DrawingPoint(x, y),
                Size = new DrawingSize(w, 18),
                TextAlign = ContentAlignment.MiddleRight,
                ForeColor = DrawingColor.FromArgb(51, 65, 85),
                Font = new DrawingFont("Segoe UI", 8.0F, FontStyle.Bold)
            };
        }

        private NumericUpDown MakeCompactNum(decimal min, decimal max, decimal val, int x, int y, int w)
        {
            var n = new NumericUpDown
            {
                Location = new DrawingPoint(x, y),
                Size = new DrawingSize(w, 22),
                Minimum = min,
                Maximum = max,
                Value = val,
                DecimalPlaces = 0,
                Font = new DrawingFont("Segoe UI", 8.25F)
            };
            n.ValueChanged += OnUserParameterEdited;
            return n;
        }

        private static Button MakeFlatButton(string text, int x, int y, int w, int h,
            DrawingColor bg, DrawingColor fg, bool bold)
        {
            var b = new Button
            {
                Text = text,
                Location = new DrawingPoint(x, y),
                Size = new DrawingSize(w, h),
                BackColor = bg,
                ForeColor = fg,
                FlatStyle = FlatStyle.Flat,
                Font = new DrawingFont("Segoe UI", 8.0F, bold ? FontStyle.Bold : FontStyle.Regular),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = DrawingColor.FromArgb(203, 213, 225);
            b.FlatAppearance.BorderSize = 1;
            return b;
        }

        private void OnGripMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                _draggingBar = true;
                _dragStartPt = e.Location;
            }
        }

        private void OnGripMouseMove(object sender, MouseEventArgs e)
        {
            if (_draggingBar)
            {
                _snapToViewportTop = false;
                Location = new DrawingPoint(Left + e.X - _dragStartPt.X, Top + e.Y - _dragStartPt.Y);
                SyncMiniPopupLocation();
            }
        }

        private void OnGripMouseUp(object sender, MouseEventArgs e)
        {
            _draggingBar = false;
        }

        #endregion
    }
}
