using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class EmpMaster
    {
        [Column("EMP_CODE")]
        public string EmpCode { get; set; } = string.Empty;

        [Column("EMP_NAME")]
        public string EmpName { get; set; } = string.Empty;

        [Column("EMP_PASS")]
        public string EmpPass { get; set; } = string.Empty;

        [Column("EMP_ROLE")]
        public string EmpRole { get; set; } = string.Empty;

        [Column("MAILID")]
        public string? MailId { get; set; }

        [Column("DEPARTMENT")]
        public string? Department { get; set; }

        [Column("EMP_TYPE")]
        public string? EmpType { get; set; }

        [Column("GENDER")]
        public string? Gender { get; set; }

        [Column("MARITAL_STATUS")]
        public string? MaritalStatus { get; set; }

        [Column("PINCODE")]
        public string? Pincode { get; set; }

        [Column("FATHER_NAME")]
        public string? FatherName { get; set; }

        [Column("ADDRESS")]
        public string? Address { get; set; }

        [Column("JOIN_DATE")]
        public DateTime? JoinDate { get; set; }

        [Column("POST")]
        public string? Post { get; set; }

        [Column("GRADE")]
        public string? Grade { get; set; }

        [Column("CATEGORY")]
        public string? Category { get; set; }

        [Column("BRANCH_ID")]
        public int? BranchId { get; set; }

        [Column("BRANCH")]
        public string? Branch { get; set; }

        [Column("BRANCH_DISTRICT")]
        public string? BranchDistrict { get; set; }

        [Column("AREA_ID")]
        public int? AreaId { get; set; }

        [Column("AREA_NAME")]
        public string? AreaName { get; set; }

        [Column("REGION")]
        public string? Region { get; set; }

        [Column("STATE_ID")]
        public int? StateId { get; set; }

        [Column("STATE")]
        public string? State { get; set; }

        [Column("STATUS")]
        public string? Status { get; set; }

        [Column("POS_POC")]
        public string? PosPoc { get; set; }

        [Column("LOCALBODY_NAME")]
        public string? LocalbodyName { get; set; }

        [Column("PHONE")]
        public string? Phone { get; set; }

        [Column("QUALIFICATION")]
        public string? Qualification { get; set; }

        [Column("EXPERIENCE")]
        public string? Experience { get; set; }

        [Column("NATIVE_STATE")]
        public string? NativeState { get; set; }

        [Column("RESIGN_ENTER_DT")]
        public DateTime? ResignEnterDt { get; set; }

        [Column("RELIEVING_DATE")]
        public DateTime? RelievingDate { get; set; }

        [Column("DISCONTINUE_DATE")]
        public DateTime? DiscontinueDate { get; set; }

        [Column("failed_login_attempts")]
        public int FailedLoginAttempts { get; set; }

        [Column("lockout_end_time")]
        public DateTime? LockoutEndTime { get; set; }
    }
}