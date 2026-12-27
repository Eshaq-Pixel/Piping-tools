using System;
using System.Collections.Generic;

namespace VfrPipeSupport.Core.Models
{
    public enum MtoItemCategory
    {
        StructuralProfile,
        SteelPlate,
        PipeTrunnion,
        Hardware,
        Concrete
    }

    /// <summary>
    /// Single material line item belonging to a pipe support on a specific pipe line.
    /// </summary>
    public class SupportMtoItem
    {
        public string LineNumber { get; set; }
        public string PipeNps { get; set; }
        public string SupportTag { get; set; }
        public string StandardCode { get; set; }
        public string MaterialCode { get; set; }
        public MtoItemCategory Category { get; set; }
        public string ItemCode { get; set; }        // e.g. A5, C10, H15, PL-9, PIPE-4", UBOLT, ANCHOR-M16
        public string Specification { get; set; }   // e.g. L 50 x 50 x 6, PL 160x160x9mm, 4" STD Pipe
        public string Role { get; set; }
        public int Quantity { get; set; }
        public double LengthMm { get; set; }        // Cut length per piece (mm); 0 for unit hardware
        public double UnitWeightKg { get; set; }    // kg/m for linear items, kg/pc for plates/hardware
        public double TotalWeightKg { get; set; }

        public double TotalLengthM
        {
            get { return (Quantity * LengthMm) / 1000.0; }
        }

        public SupportMtoItem()
        {
            Quantity = 1;
            LineNumber = "";
            PipeNps = "";
            SupportTag = "";
            StandardCode = "";
            MaterialCode = "K";
            ItemCode = "";
            Specification = "";
            Role = "";
        }
    }

    /// <summary>
    /// Complete MTO record for one placed/scanned pipe support.
    /// </summary>
    public class SupportMtoRecord
    {
        public string LineNumber { get; set; }
        public string PipeNps { get; set; }
        public string SupportTag { get; set; }
        public string StandardCode { get; set; }
        public string MaterialCode { get; set; }
        public string ZoneName { get; set; }
        public string Source { get; set; } // "Created" | "Model Scan" | "Preview"
        public DateTime Timestamp { get; set; }
        public List<SupportMtoItem> Items { get; set; }

        public double TotalSteelWeightKg
        {
            get
            {
                double sum = 0;
                foreach (var it in Items)
                    if (it.Category != MtoItemCategory.Concrete) sum += it.TotalWeightKg;
                return sum;
            }
        }

        public double TotalConcreteWeightKg
        {
            get
            {
                double sum = 0;
                foreach (var it in Items)
                    if (it.Category == MtoItemCategory.Concrete) sum += it.TotalWeightKg;
                return sum;
            }
        }

        public double TotalProfileLengthM
        {
            get
            {
                double sum = 0;
                foreach (var it in Items)
                    if (it.Category == MtoItemCategory.StructuralProfile) sum += it.TotalLengthM;
                return sum;
            }
        }

        public double TotalPipeLengthM
        {
            get
            {
                double sum = 0;
                foreach (var it in Items)
                    if (it.Category == MtoItemCategory.PipeTrunnion) sum += it.TotalLengthM;
                return sum;
            }
        }

        public SupportMtoRecord()
        {
            LineNumber = "";
            PipeNps = "";
            SupportTag = "";
            StandardCode = "";
            MaterialCode = "K";
            ZoneName = "";
            Source = "Created";
            Timestamp = DateTime.Now;
            Items = new List<SupportMtoItem>();
        }
    }

    /// <summary>
    /// Consolidated MTO row grouped by (LineNumber, Category, ItemCode, Specification, MaterialCode).
    /// </summary>
    public class LineMtoSummaryRow
    {
        public string LineNumber { get; set; }
        public MtoItemCategory Category { get; set; }
        public string ItemCode { get; set; }
        public string Specification { get; set; }
        public string MaterialCode { get; set; }
        public int TotalPieces { get; set; }
        public double TotalLengthM { get; set; }
        public double TotalWeightKg { get; set; }
    }

    /// <summary>
    /// Per-Line executive roll-up row (one line per Pipe Line Number).
    /// </summary>
    public class LineTotalSummaryRow
    {
        public string LineNumber { get; set; }
        public int SupportCount { get; set; }
        public double StructuralProfileM { get; set; }
        public double TrunnionPipeM { get; set; }
        public int PlatePieces { get; set; }
        public int HardwarePieces { get; set; }
        public double SteelWeightKg { get; set; }
        public double ConcreteWeightKg { get; set; }
    }
}
