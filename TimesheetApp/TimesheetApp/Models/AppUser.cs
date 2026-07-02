namespace TimesheetApp.Models;

public class AppUser
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public Role Role { get; set; }

    public int? SupervisorId { get; set; }
    public AppUser? Supervisor { get; set; }

    public List<Timesheet> Timesheets { get; set; } = new();
}