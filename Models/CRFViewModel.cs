




using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class CRFViewModel
    {
        public CRF CRF { get; set; } = null!;
        public string CreatedByName { get; set; } = string.Empty;
        public string CreatedByEmpCode { get; set; } // Add this property
        public string? DeptHeadName { get; set; }
        public string? TeamLeadName { get; set; }

        // Add these two properties
        public string? DeveloperName { get; set; }
        public string? TesterName { get; set; }

        public bool IsDirectDepartmentHeadAction { get; set; }

        // Add these properties for delayed status
        public bool IsDevelopmentDelayed { get; set; }
        public bool IsOverallDelayed { get; set; }
        public int? DevelopmentDelayedDays { get; set; }
        public int? OverallDelayedDays { get; set; }

        public bool IsCreatedByCurrentUser { get; set; }

        // **NEW: Add properties to check if action buttons should be shown**
        public bool IsActionableByCTO { get; set; }
        public bool IsActionableByDeptHead { get; set; }
    }
}
