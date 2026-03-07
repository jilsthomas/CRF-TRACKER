

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class Credential
    {
        [Key, Column(Order = 0)]
        [StringLength(6)]
        public string EmpCode { get; set; } = string.Empty;

        [Key, Column(Order = 1)]
        [StringLength(50)]
        public string Role { get; set; } = string.Empty;

        [Key, Column(Order = 2)]
        [StringLength(100)]
        public string Department { get; set; } = string.Empty;

        [NotMapped]
        public virtual EmpMaster? Emp { get; set; }
    }
}