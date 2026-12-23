namespace AIEdutrack.Models;

public class LiveQuizSession
{
    public int Id { get; set; }

    public int TestId { get; set; }

    public string GamePin { get; set; } = "";

    public bool IsActive { get; set; } = true;

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    public DateTime? EndedAt { get; set; }
}