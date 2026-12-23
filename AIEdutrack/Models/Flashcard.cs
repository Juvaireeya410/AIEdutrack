namespace AIEdutrack.Models;

public class Flashcard
{
    public int Id { get; set; }

    public int StudentId { get; set; }

    public string Subject { get; set; } = "";

    public string Topic { get; set; } = "";

    public string Front { get; set; } = "";

    public string Back { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}