
namespace AIEdutrack.Models;

public class Test
{
    public int Id { get; set; }

    public int TeacherId { get; set; }

    // Classroom association
    public int? ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";

    public string Difficulty { get; set; } = "";

    public int QuestionCount { get; set; }

    public int DurationMinutes { get; set; } = 10;

    // Total quiz duration in seconds
    public int DurationSeconds { get; set; } = 600;

    public int QuestionDurationSeconds { get; set; } = 20;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Question> Questions { get; set; }
        = new List<Question>();
}
