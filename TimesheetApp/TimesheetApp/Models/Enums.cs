namespace TimesheetApp.Models;

public enum Role
{
    Employee = 0,
    Supervisor = 1,
    HR = 2
}

public enum TimesheetStatus
{
    Draft = 0,
    Submitted = 1,
    Approved = 2
}

public enum AuditAction
{
    Submitted = 0,
    Approved = 1,
    Rejected = 2
}