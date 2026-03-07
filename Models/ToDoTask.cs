using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CRFTracker.Models
{
    public class ToDoTask
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public int ToDoListId { get; set; }

        [Required]
        [StringLength(500)]
        public string Description { get; set; } = string.Empty;

        [Required]
        [StringLength(20)]
        public string Status { get; set; } = "Pending";

        public DateTime? TargetDate { get; set; }

        public DateTime? CompletedAt { get; set; }

        public bool IsHidden { get; set; } = false;

        [Required]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        [ForeignKey("ToDoListId")]
        public virtual ToDoList? ToDoList { get; set; }
    }
}