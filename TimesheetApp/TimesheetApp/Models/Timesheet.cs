namespace TimesheetApp.Models;

public class Timesheet
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public AppUser User { get; set; } = null!;

    public int Year { get; set; }
    public int Month { get; set; }

    public TimesheetStatus Status { get; set; } = TimesheetStatus.Draft;

    public List<TimeEntry> Entries { get; set; } = new();
    public List<AuditLog> AuditLogs { get; set; } = new();
}