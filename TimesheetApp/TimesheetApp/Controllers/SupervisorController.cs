using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimesheetApp.Auth;
using TimesheetApp.Data;
using TimesheetApp.Models;

namespace TimesheetApp.Controllers;

// Previously this controller checked only "are these sheets mine to approve",
// never "are you a Supervisor". An Employee reaching /Supervisor/Queue simply
// got an empty list — not a leak, but an inconsistent guard compared with
// HrController. The role gate is now explicit and matches HR's.
[Authorize(Roles = nameof(Role.Supervisor))]
public class SupervisorController : Controller
{
    private readonly AppDbContext _db;

    public SupervisorController(AppDbContext db)
    {
        _db = db;
    }

    private int? CurrentUserId => User.GetUserId();

    public async Task<IActionResult> Queue()
    {
        if (CurrentUserId is not int userId)
            return RedirectToAction("Login", "Account");

        var sheets = await _db.Timesheets
            .Include(t => t.User)
            .Include(t => t.Entries)
            .Where(t => t.Status == TimesheetStatus.Submitted
                     && t.User.SupervisorId == userId)
            .OrderBy(t => t.Year).ThenBy(t => t.Month)
            .ToListAsync();

        return View(sheets);
    }

    public async Task<IActionResult> Review(int id)
    {
        if (CurrentUserId is not int userId) return NotFound();

        var sheet = await GetSubordinateSubmittedSheetAsync(id, userId);
        if (sheet is null) return NotFound();

        return View(sheet);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        if (CurrentUserId is not int userId) return NotFound();

        var sheet = await GetSubordinateSubmittedSheetAsync(id, userId);
        if (sheet is null) return NotFound();

        sheet.Status = TimesheetStatus.Approved;
        _db.AuditLogs.Add(new AuditLog
        {
            TimesheetId = sheet.Id,
            ActorUserId = userId,
            Action = AuditAction.Approved,
            Comment = null,
            TimestampUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(Queue));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id, string? reason)
    {
        if (CurrentUserId is not int userId) return NotFound();

        var sheet = await GetSubordinateSubmittedSheetAsync(id, userId);
        if (sheet is null) return NotFound();

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "A rejection reason is required.";
            return RedirectToAction(nameof(Review), new { id });
        }

        sheet.Status = TimesheetStatus.Draft;
        _db.AuditLogs.Add(new AuditLog
        {
            TimesheetId = sheet.Id,
            ActorUserId = userId,
            Action = AuditAction.Rejected,
            Comment = reason.Trim(),
            TimestampUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(Queue));
    }

    private async Task<Timesheet?> GetSubordinateSubmittedSheetAsync(int sheetId, int supervisorId)
    {
        return await _db.Timesheets
            .Include(t => t.User)
            .Include(t => t.Entries.OrderBy(e => e.WorkDate))
            .FirstOrDefaultAsync(t =>
                t.Id == sheetId &&
                t.Status == TimesheetStatus.Submitted &&
                t.User.SupervisorId == supervisorId);
    }
}