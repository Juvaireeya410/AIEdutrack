
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AIEdutrack.Models;

public class StudyTask
{
    public int Id { get; set; }

    [Required]
    [StringLength(150)]
    public string Title { get; set; } = "";

    [StringLength(100)]
    public string Subject { get; set; } = "";

    [StringLength(1000)]
    public string? Description { get; set; }

    public DateTime StudyDate { get; set; }

    public TimeSpan? StartTime { get; set; }

    [Range(1, 1440)]
    public int DurationMinutes { get; set; } = 30;

    public bool IsCompleted { get; set; } = false;

    public DateTime? ReminderAt { get; set; }

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;

    public int StudentId { get; set; }

    [ForeignKey(nameof(StudentId))]
    public Student? Student { get; set; }
}
