namespace AIEdutrack.Models;

public class StudentProgress
{
    public int Id { get; set; }

    public int StudentId { get; set; }

    public int TestsTaken { get; set; }

    public int TotalQuestions { get; set; }

    public int CorrectAnswers { get; set; }

    public double AverageScore { get; set; }

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}