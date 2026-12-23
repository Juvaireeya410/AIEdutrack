
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
namespace AIEdutrack.Models;

public class Classroom
{
    public int Id { get; set; }

    [Required]
    [StringLength(100)]
    public string Name { get; set; } = "";

    [Required]
    [StringLength(100)]
    public string Subject { get; set; } = "";

    public int TeacherId { get; set; }

    [ForeignKey(nameof(TeacherId))]
    public Teacher? Teacher { get; set; }

    [Required]
    [StringLength(10)]
    public string ClassCode { get; set; } = "";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
