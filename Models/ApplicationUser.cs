using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string? EmpName { get; set; }
        public string? Department { get; set; }
        public string? EmpRole { get; set; }
        public string? FullEmpCode { get; set; }
        public string? CustomRole { get; set; }

        [NotMapped]
        public virtual EmpMaster? EmpMaster { get; set; }

    }
}