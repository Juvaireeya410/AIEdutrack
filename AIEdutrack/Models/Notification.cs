using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AIEdutrack.Models
{
    public class Notification
    {
        public int Id { get; set; }

        public int StudentId { get; set; }

        [ForeignKey(nameof(StudentId))]
        public Student? Student { get; set; }

        [Required]
        [MaxLength(150)]
        public string Title { get; set; } = "";

        [Required]
        [MaxLength(1000)]
        public string Message { get; set; } = "";

        [MaxLength(50)]
        public string Type { get; set; } = "";

        public int? RelatedId { get; set; }

        [MaxLength(500)]
        public string? Link { get; set; }

        public bool IsRead { get; set; } = false;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}