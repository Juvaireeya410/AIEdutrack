namespace AIEdutrack.Models;

public class Lecture
{
    public int Id { get; set; }

    public int TeacherId { get; set; }

    public string Title { get; set; } = "";

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}