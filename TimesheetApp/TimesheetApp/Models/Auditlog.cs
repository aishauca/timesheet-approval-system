namespace TimesheetApp.Models;

public class AuditLog
{
    public int Id { get; set; }

    public int TimesheetId { get; set; }
    public Timesheet Timesheet { get; set; } = null!;

    public int ActorUserId { get; set; }
    public AppUser Actor { get; set; } = null!;

    public AuditAction Action { get; set; }
    public string? Comment { get; set; }
    public DateTime TimestampUtc { get; set; }
}