using System;
using System.Collections.Generic;

namespace PipingIso.Core;

public class TitleRow
{
    public string Label { get; set; }
    public string Field { get; set; }
    public string Text { get; set; }
    public bool Visible { get; set; } = true;
    public bool HideEmpty { get; set; } = false;
}

public class RevisionEntry
{
    public string Rev { get; set; } = "";
    public string Date { get; set; } = "";
    public string Description { get; set; } = "";
    public string DrawBy { get; set; } = "";
    public string DesgBy { get; set; } = "";
    public string ChkdBy { get; set; } = "";
    public string ApprBy { get; set; } = "";
    public string AuthBy { get; set; } = "";
    public string By { get; set; } = "";
}

public class RefDocEntry
{
    public string DocNo { get; set; } = "";
    public string Title { get; set; } = "";
}

public class TitleBlockConfig
{
    public string Company { get; set; } = "";
    public string Client { get; set; } = "";
    public string ClientLogoPath { get; set; } = "";
    public string Consultant { get; set; } = "Vista Faraz Rayvarz\nProject Management and Engineering Co.";
    public string ConsultantLogoPath { get; set; } = "";
    public string ProjectTitle { get; set; } = "";
    public string DrawingSubTitle { get; set; } = "";
    public string DrawingTitle { get; set; } = "";
    public string DocumentNo { get; set; } = "";
    public string JobNumber { get; set; } = "";
    public string CurrentRev { get; set; } = "";

    public string TestPressure { get; set; } = "";
    public string TestFluid { get; set; } = "";
    public string Radiography { get; set; } = "";
    public string PaintCode { get; set; } = "";
    public string SteamTracing { get; set; } = "";
    public string StressAnalysis { get; set; } = "";

    public double WidthMm { get; set; } = 87.0;

    public List<TitleRow> Rows { get; set; } = DefaultRows();
    public List<RefDocEntry> RefDocs { get; set; } = new();
    public List<RevisionEntry> Revisions { get; set; } = new();

    public static readonly string[] FieldNames =
    {
        "LINE", "PROJECT", "DATE", "SCALE", "SHEET", "SERVICE", "PIPESPEC", "PRESSURE", "TEMPERATURE",
        "PIDNO", "INSULATIONSPEC", "INSULATIONTHK", "FROMNOZZLE", "TONOZZLE",
        "CLIENT", "CONSULTANT", "PROJECTTITLE", "DRAWINGTITLE", "DOCUMENTNO", "JOBNUMBER", "REV", "TEXT"
    };

    public static List<TitleRow> DefaultRows() => new()
    {
        new TitleRow { Label = "SERVICE", Field = "SERVICE", Visible = false, HideEmpty = true },
        new TitleRow { Label = "PIPE SPEC", Field = "PIPESPEC", Visible = false, HideEmpty = true },
    };

    public void SanitizeLegacyDefaults()
    {
        if (WidthMm < 70.0 || WidthMm > 200.0) WidthMm = 87.0;
        if (string.Equals(Company?.Trim(), "Iran Glass Wool Complex", StringComparison.OrdinalIgnoreCase)) Company = "";
        if (string.Equals(Client?.Trim(), "Iran Glass Wool Co.", StringComparison.OrdinalIgnoreCase)) Client = "";
        if (ProjectTitle != null && ProjectTitle.IndexOf("Iran Glass Wool", StringComparison.OrdinalIgnoreCase) >= 0) ProjectTitle = "";
        if (string.Equals(DrawingSubTitle?.Trim(), "General Service (Outdoor Area)", StringComparison.OrdinalIgnoreCase)) DrawingSubTitle = "";
        if (string.Equals(DrawingTitle?.Trim(), "Piping Isometric Drawing", StringComparison.OrdinalIgnoreCase)) DrawingTitle = "";
        if (string.Equals(DocumentNo?.Trim(), "P0206-000000-VFR-DRW-PD-009", StringComparison.OrdinalIgnoreCase)) DocumentNo = "";
        if (string.Equals(JobNumber?.Trim(), "006-56-417", StringComparison.OrdinalIgnoreCase)) JobNumber = "";
        if (string.Equals(CurrentRev?.Trim(), "02", StringComparison.OrdinalIgnoreCase)) CurrentRev = "";
        if (string.Equals(TestPressure?.Trim(), "90", StringComparison.OrdinalIgnoreCase)) TestPressure = "";
        if (string.Equals(TestFluid?.Trim(), "WATER", StringComparison.OrdinalIgnoreCase)) TestFluid = "";
        if (string.Equals(Radiography?.Trim(), "10% RT", StringComparison.OrdinalIgnoreCase)) Radiography = "";
        if (string.Equals(PaintCode?.Trim(), "N/A", StringComparison.OrdinalIgnoreCase)) PaintCode = "";
        if (string.Equals(SteamTracing?.Trim(), "N/A", StringComparison.OrdinalIgnoreCase)) SteamTracing = "";
        if (string.Equals(StressAnalysis?.Trim(), "N/A", StringComparison.OrdinalIgnoreCase)) StressAnalysis = "";

        if (string.IsNullOrWhiteSpace(Consultant))
            Consultant = "Vista Faraz Rayvarz\nProject Management and Engineering Co.";

        if (Rows != null)
        {
            foreach (var r in Rows)
            {
                if (r == null) continue;
                string f = (r.Field ?? "").Trim().ToUpperInvariant();
                if (f is "LINE" or "PROJECT" or "DATE" or "SCALE" or "SHEET")
                    r.Visible = false;
            }
        }

        RefDocs?.RemoveAll(d => d != null && (
            string.Equals(d.DocNo?.Trim(), "P0206-000000-VFR-DRW-PD-010", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(d.DocNo?.Trim(), "P0206-000000-VFR-MDL-PM-003", StringComparison.OrdinalIgnoreCase)));

        Revisions?.RemoveAll(r => r != null && (
            (r.Date == "28/09/2024" && r.DrawBy == "M.S.G") ||
            (r.Date == "02/03/2026" && r.DrawBy == "N.B") ||
            (r.Date == "11/07/2026" && r.DrawBy == "E.S")));
    }

    public static TitleBlockConfig Default() => new();
}