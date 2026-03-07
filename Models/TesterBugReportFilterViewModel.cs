using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace CRFTracker.Models
{
    public class TesterBugReportFilterViewModel
    {
        [Display(Name = "Start Date")]
        [DataType(DataType.Date)]
        public DateTime? StartDate { get; set; }

        [Display(Name = "End Date")]
        [DataType(DataType.Date)]
        public DateTime? EndDate { get; set; }

        [Display(Name = "CRF")]
        public int? CRFId { get; set; }

        [Display(Name = "Severity")]
        public string? Severity { get; set; }

        [Display(Name = "Status")]
        public string? Status { get; set; }

        [Display(Name = "Found During UAT")]
        public bool? FoundDuringUAT { get; set; }

        [Display(Name = "Report Type")]
        [Required(ErrorMessage = "Report type is required")]
        public string ReportType { get; set; } = "All"; // All, UATOnly, NonUATOnly

        // For dropdowns
        public List<string> Severities { get; set; } = new List<string> { "Low", "Medium", "High", "Critical" };
        public List<string> Statuses { get; set; } = new List<string> { "Open", "Fixed", "Closed", "Rejected" };
        public List<string> ReportTypes { get; set; } = new List<string> { "All", "UAT Only", "Non-UAT Only" };
        public List<CRFDropdownItem> CRFs { get; set; } = new List<CRFDropdownItem>();
    }

    public class CRFDropdownItem
    {
        public int CRFId { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public class TesterBugReportItemViewModel
    {
        public int BugId { get; set; }
        public string BugTitle { get; set; } = string.Empty;
        public string BugDescription { get; set; } = string.Empty;
        public string Severity { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime ReportedAt { get; set; }
        public string ReportedBy { get; set; } = string.Empty;
        public string FixedBy { get; set; } = string.Empty;
        public DateTime? FixedAt { get; set; }
        public bool FoundDuringUAT { get; set; }
        public int CRFId { get; set; }
        public string CRFName { get; set; } = string.Empty;
        public string CRFType { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public int AttachmentCount { get; set; }
    }
}