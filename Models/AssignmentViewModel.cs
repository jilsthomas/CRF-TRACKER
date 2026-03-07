



namespace CRFTracker.Models
{
    public class AssignmentViewModel
    {
        public object Assignment { get; set; } = null!;
        public CRF CRF { get; set; } = null!;
        public string CreatedByName { get; set; } = string.Empty;
        public string? DeptHeadName { get; set; }
        public string? TeamLeadName { get; set; }

        // This will be set by the controller
        public int BugCount { get; set; } = 0;

        // Helper property to check if bug reporting is allowed
        public bool CanReportBugs => CRF?.Status?.Name == "Development Completed" ||
                                    CRF?.Status?.Name == "Bugs Fixed" ||
                                    CRF?.Status?.Name == "UAT Pending";

        // Helper property to check if CRF is historical (completed)
        public bool IsHistorical => CRF?.Status?.Name == "UAT Completed" ||
                                   CRF?.Status?.Name == "Ready to Release" ||
                                   CRF?.Status?.Name == "Live and Closed";

        public bool IsCreatedByCurrentUser { get; set; }
        public bool IsAssigned { get; set; }

    }
}