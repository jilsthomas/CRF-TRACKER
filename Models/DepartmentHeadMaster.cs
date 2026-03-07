using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    [Table("department_head_master")]
    public class DepartmentHeadMaster
    {
        [Key]
        [Column("DEPARTMENT")]
        [StringLength(100)]
        public string Department { get; set; } = string.Empty;

        [Required]
        [StringLength(6)]
        [Column("REPORTING_EMP_CODE")]
        public string ReportingEmpCode { get; set; } = string.Empty;

        [NotMapped]
        public virtual EmpMaster? Emp { get; set; }
    }
}