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

        // One account per email address. This is the key an external identity
        // provider matches on, so a duplicate would make sign-in ambiguous.
        modelBuilder.Entity<AppUser>()
            .HasIndex(u => u.Email)
            .IsUnique();

        // One local account per Entra directory account.
        //
        // The filter is not optional. SQL Server treats NULL = NULL as equal
        // for unique index purposes, so a plain unique index would allow only
        // ONE row with a NULL EntraObjectId — and the demo users all have NULL.
        // Filtering to non-null rows enforces uniqueness only where it means
        // something.
        modelBuilder.Entity<AppUser>()
            .HasIndex(u => u.EntraObjectId)
            .IsUnique()
            .HasFilter("[EntraObjectId] IS NOT NULL");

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
        // Ids 1-3 are the demo users reachable from the development role switcher.
        // Id 4 is a real directory account, used to test SSO end to end: the
        // email must match exactly what Entra returns for that person.
        modelBuilder.Entity<AppUser>().HasData(
            new AppUser { Id = 1, Name = "Erlan (Supervisor)", Email = "erlan.demo@ucentralasia.org", Role = Role.Supervisor, SupervisorId = null },
            new AppUser { Id = 2, Name = "Aigerim (Employee)", Email = "aigerim.demo@ucentralasia.org", Role = Role.Employee, SupervisorId = 1 },
            new AppUser { Id = 3, Name = "Nazgul (HR)", Email = "nazgul.demo@ucentralasia.org", Role = Role.HR, SupervisorId = null },
            new AppUser { Id = 4, Name = "Aisha Toichieva", Email = "aisha.toichieva@ucentralasia.org", Role = Role.Employee, SupervisorId = 1 },

            // Id 5 exists so SSO has something to resolve to in the test
            // tenant. Its email must match the directory account's UPN exactly,
            // otherwise ExternalSignInService returns "not_provisioned" —
            // which would be correct behaviour, just not what we want to demo.
            new AppUser { Id = 5, Name = "Timesheet Test (SSO)", Email = "timesheet.test@aishatoichievagmail.onmicrosoft.com", Role = Role.Employee, SupervisorId = 1 }
        );
    }
}