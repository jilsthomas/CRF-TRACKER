using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class ToDoList
    {
        [Key]
        [Column("Id")]
        public int Id { get; set; }

        [Required]
        [Column("CRFId")]
        public int CRFId { get; set; }

        [Required]
        [StringLength(6)]
        [Column("EmpCode")]
        public string EmpCode { get; set; } = string.Empty;

        [Required]
        [StringLength(100)]
        [Column("Title")]
        public string Title { get; set; } = string.Empty;

        [Column("TargetDate")]
        public DateTime? TargetDate { get; set; }

        [Required]
        [Column("IsHidden")]
        public bool IsHidden { get; set; }

        [Required]
        [Column("CreatedAt")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("CRFId")]
        public virtual CRF? CRF { get; set; }

        [NotMapped]
        public virtual EmpMaster? CreatedBy { get; set; }

        public virtual ICollection<ToDoTask> ToDoTasks { get; set; } = new List<ToDoTask>();
    }
}