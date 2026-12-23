using System.ComponentModel.DataAnnotations;

namespace AIEdutrack.Models
{
    public class ClassroomMaterial
    {
        public int Id { get; set; }

        public int ClassroomId { get; set; }
        public Classroom? Classroom { get; set; }

        [Required]
        [StringLength(150)]
        public string Title { get; set; } = "";

        [StringLength(1000)]
        public string Description { get; set; } = "";

        [Required]
        [StringLength(500)]
        public string FilePath { get; set; } = "";

        [Required]
        [StringLength(255)]
        public string OriginalFileName { get; set; } = "";

        public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    }

}

