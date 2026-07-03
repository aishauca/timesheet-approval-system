using Microsoft.EntityFrameworkCore;
using TimesheetApp.Models;

namespace TimesheetApp.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<Timesheet> Timesheets => Set<Timesheet>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // One timesheet per user per month — enforced by the database itself
        modelBuilder.Entity<Timesheet>()
            .HasIndex(t => new { t.UserId, t.Year, t.Month })
            .IsUnique();

        // One entry per day per timesheet
        modelBuilder.Entity<TimeEntry>()
            .HasIndex(e => new { e.TimesheetId, e.WorkDate })
            .IsUnique();

        // Self-reference: deleting a supervisor must not delete subordinates
        modelBuilder.Entity<AppUser>()
            .HasOne(u => u.Supervisor)
            .WithMany()
            .HasForeignKey(u => u.SupervisorId)
            .OnDelete(DeleteBehavior.Restrict);

        // AuditLog → Actor: explicit pairing (naming convention can't infer it)
        // Restrict: audit history is immutable — nothing may cascade-delete it
        modelBuilder.Entity<AuditLog>()
            .HasOne(a => a.Actor)
            .WithMany()
            .HasForeignKey(a => a.ActorUserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AuditLog>()
            .HasOne(a => a.Timesheet)
            .WithMany(t => t.AuditLogs)
            .HasForeignKey(a => a.TimesheetId)
            .OnDelete(DeleteBehavior.Restrict);

        // Seed: fixed reference users. Explicit Ids required by HasData,
        // and required anyway for the self-referencing SupervisorId.
        modelBuilder.Entity<AppUser>().HasData(
            new AppUser { Id = 1, Name = "Erlan (Supervisor)", Role = Role.Supervisor, SupervisorId = null },
            new AppUser { Id = 2, Name = "Aigerim (Employee)", Role = Role.Employee, SupervisorId = 1 },
            new AppUser { Id = 3, Name = "Nazgul (HR)", Role = Role.HR, SupervisorId = null }
        );
    }
}