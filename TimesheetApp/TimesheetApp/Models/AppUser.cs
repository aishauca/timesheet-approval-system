using System.ComponentModel.DataAnnotations;

namespace TimesheetApp.Models;

public class AppUser
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Work email. Required from now on because it is the only stable,
    /// human-readable key an external identity provider can hand us.
    /// Stored lower-case; uniqueness is enforced by a database index.
    /// </summary>
    [Required, MaxLength(256), EmailAddress]
    public string Email { get; set; } = string.Empty;

    /// <summary>
    /// Entra's "oid" claim — an immutable GUID identifying this person in the
    /// directory. Null until their first SSO sign-in, and null forever for
    /// demo accounts that have no directory entry.
    ///
    /// Stored because email addresses change (surname change, department move)
    /// and oid does not. Email is matched once, then this becomes the key.
    /// </summary>
    [MaxLength(64)]
    public string? EntraObjectId { get; set; }

    public Role Role { get; set; }

    public int? SupervisorId { get; set; }
    public AppUser? Supervisor { get; set; }

    public List<Timesheet> Timesheets { get; set; } = new();
}
