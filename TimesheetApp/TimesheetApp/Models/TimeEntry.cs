namespace TimesheetApp.Models;

public class TimeEntry
{
    public int Id { get; set; }

    public int TimesheetId { get; set; }
    public Timesheet Timesheet { get; set; } = null!;

    public DateOnly WorkDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int LunchMinutes { get; set; }

    public double HoursWorked =>
        ((EndTime - StartTime).TotalMinutes - LunchMinutes) / 60.0;
}