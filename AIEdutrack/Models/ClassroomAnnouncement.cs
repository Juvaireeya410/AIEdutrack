using System.ComponentModel.DataAnnotations;

namespace AIEdutrack.Models;

public class ClassroomAnnouncement
{
    public int Id { get; set; }

    public int ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }

    public int TeacherId { get; set; }

    [Required]
    [StringLength(150)]
    public string Title { get; set; } = "";

    [Required]
    [StringLength(2000)]
    public string Message { get; set; } = "";

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;
}