using System.Collections.Generic;
using PipingIso.Core;

namespace PipingIso.Revit
{
    /// A note shown in the Manager "Validation" tab (and optionally selectable in Revit).
    public class ValidationIssue
    {
        public string Severity { get; set; } = "Info";   // Info / Warning / Error
        public string Message { get; set; } = "";
        public List<long> Ids { get; set; } = new List<long>();
    }

    /// Result of reading the Revit model: pipe lines, element ids per line, and notes.
    public class ExtractResult
    {
        public List<PipeLine> Lines { get; set; } = new List<PipeLine>();
        /// Line reference -> ids of the Revit elements that belong to it.
        public Dictionary<string, List<long>> Members { get; } = new Dictionary<string, List<long>>();
        public List<ValidationIssue> Issues { get; } = new List<ValidationIssue>();
        public List<string> Warnings { get; } = new List<string>();
    }
}
