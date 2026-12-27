using System;

namespace VfrPipeSupport.Core.Models
{
    /// <summary>
    /// Represents the active piping element properties read from PDMS 12.1 SP4 or AVEVA E3D.
    /// </summary>
    public class PipeContext
    {
        public string RefNo { get; set; }
        public string ElementType { get; set; }
        public string ElementName { get; set; }
        public string BranchName { get; set; }
        public string PipeName { get; set; }
        public string PipeSpec { get; set; }
        public string InsulationSpec { get; set; }

        /// <summary>Nominal pipe bore in mm (from ABOR / LBOR / PBOR).</summary>
        public double NominalBoreMm { get; set; }

        /// <summary>Nominal Pipe Size string in inches (e.g. "2\"", "6\"", "1-1/2\"").</summary>
        public string NpsSize { get; set; }

        /// <summary>Pipe outer diameter in mm.</summary>
        public double PipeOdMm { get; set; }

        /// <summary>Insulation thickness in mm (0 if bare pipe).</summary>
        public double InsulationThicknessMm { get; set; }

        /// <summary>Pipe centerline world position in mm (E, N, U).</summary>
        public Vector3D Position { get; set; }

        /// <summary>Pipe centerline unit direction vector in world coordinates.</summary>
        public Vector3D Direction { get; set; }

        /// <summary>Detected material code from Page 4 (K, Y, W, X, Z, L, N, O).</summary>
        public string MaterialCode { get; set; }

        /// <summary>True when pipe direction is predominantly vertical (|dz| > 0.7).</summary>
        public bool IsVertical
        {
            get { return Math.Abs(Direction.Z) > 0.707; }
        }

        /// <summary>True when a non-vertical pipe has a measurable slope (> 0.5 deg).</summary>
        public bool IsSloped
        {
            get { return !IsVertical && Math.Abs(Direction.Z) > 0.0087; }
        }

        /// <summary>Horizontal plan azimuth angle in degrees clockwise from Plant North (0=N, 90=E, 180=S, 270=W).</summary>
        public double PlanAzimuthDeg
        {
            get
            {
                Vector3D d = Direction.Normalize();
                if (Math.Sqrt(d.X * d.X + d.Y * d.Y) < 1e-6) return 0.0;
                double deg = Math.Atan2(d.X, d.Y) * 180.0 / Math.PI;
                if (deg < 0) deg += 360.0;
                return deg;
            }
        }

        /// <summary>Pipe slope angle from horizontal in degrees (-90 to +90).</summary>
        public double SlopeDeg
        {
            get
            {
                Vector3D d = Direction.Normalize();
                double z = Math.Max(-1.0, Math.Min(1.0, d.Z));
                return Math.Asin(z) * 180.0 / Math.PI;
            }
        }

        /// <summary>True when picked element is an elbow or bend.</summary>
        public bool IsElbow
        {
            get
            {
                if (string.IsNullOrEmpty(ElementType)) return false;
                string t = ElementType.ToUpperInvariant();
                return t == "ELBO" || t == "BEND";
            }
        }

        /// <summary>Bottom of Pipe (BOP) elevation in mm.</summary>
        public double BopElevationMm
        {
            get { return Position.Z - (PipeOdMm * 0.5); }
        }

        /// <summary>Bottom of Insulation (BOI) elevation in mm.</summary>
        public double BoiElevationMm
        {
            get { return Position.Z - (PipeOdMm * 0.5) - InsulationThicknessMm; }
        }

        public PipeContext()
        {
            RefNo = "";
            ElementType = "TUBI";
            ElementName = "";
            BranchName = "";
            PipeName = "/LINE-100-6-K";
            PipeSpec = "/A150";
            InsulationSpec = "";
            NominalBoreMm = 150.0;
            NpsSize = "6\"";
            PipeOdMm = 168.3;
            InsulationThicknessMm = 0.0;
            Position = new Vector3D(0, 0, 3000);
            Direction = new Vector3D(1, 0, 0);
            MaterialCode = "K";
        }
    }
}
