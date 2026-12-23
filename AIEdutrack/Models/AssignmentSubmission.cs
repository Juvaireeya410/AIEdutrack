
using System.ComponentModel.DataAnnotations;

namespace AIEdutrack.Models;

public class AssignmentSubmission
{
    public int Id { get; set; }

    public int AssignmentId { get; set; }
    public ClassroomAssignment? Assignment { get; set; }

    public int StudentId { get; set; }
    public Student? Student { get; set; }

    [Required]
    [StringLength(500)]
    public string FilePath { get; set; } = "";

    [Required]
    [StringLength(255)]
    public string OriginalFileName { get; set; } = "";

    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
}
