using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimesheetApp.Auth;
using TimesheetApp.Data;
using TimesheetApp.Models;
using TimesheetApp.Models.ViewModels;

namespace TimesheetApp.Controllers;

// Every role owns a timesheet, including supervisors and HR, so this is
// [Authorize] with no role filter: signed in is the only requirement.
// Ownership is still enforced per-query below — the attribute answers
// "may you be here at all", the queries answer "is this row yours".
[Authorize]
public class TimesheetController : Controller
{
    private readonly AppDbContext _db;

    public TimesheetController(AppDbContext db)
    {
        _db = db;
    }

    // ---------- guards ----------

    private int? CurrentUserId => User.GetUserId();

    /// Loads a timesheet ONLY if it belongs to the current user AND is Draft.
    /// Returns null for any violation — callers turn null into 404/redirect.
    private async Task<Timesheet?> GetOwnedDraftSheetAsync(int timesheetId)
    {
        if (CurrentUserId is not int userId) return null;

        return await _db.Timesheets
            .Include(t => t.Entries)
            .FirstOrDefaultAsync(t =>
                t.Id == timesheetId &&
                t.UserId == userId &&
                t.Status == TimesheetStatus.Draft);
    }

    // ---------- actions ----------

    // GET /Timesheet/My — current month's sheet, auto-created on first visit
    public async Task<IActionResult> My()
    {
        if (CurrentUserId is not int userId)
            return RedirectToAction("Login", "Account");

        var today = DateOnly.FromDateTime(DateTime.Today);

        var sheet = await _db.Timesheets
            .Include(t => t.Entries.OrderBy(e => e.WorkDate))
            .FirstOrDefaultAsync(t =>
                t.UserId == userId && t.Year == today.Year && t.Month == today.Month);

        if (sheet is null)
        {
            sheet = new Timesheet { UserId = userId, Year = today.Year, Month = today.Month };
            _db.Timesheets.Add(sheet);
            await _db.SaveChangesAsync(); // unique index is the backstop against double-create
        }

        return View(sheet);
    }

    // POST /Timesheet/AddEntry
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddEntry(TimeEntryInput input)
    {
        var sheet = await GetOwnedDraftSheetAsync(input.TimesheetId);
        if (sheet is null) return NotFound();

        if (input.WorkDate.Year != sheet.Year || input.WorkDate.Month != sheet.Month)
            ModelState.AddModelError(nameof(input.WorkDate),
                $"Date must be within {sheet.Year}-{sheet.Month:00}.");

        if (sheet.Entries.Any(e => e.WorkDate == input.WorkDate))
            ModelState.AddModelError(nameof(input.WorkDate),
                "An entry for this date already exists. Edit it instead.");

        if (!ModelState.IsValid)
        {
            TempData["Error"] = FirstModelError();
            return RedirectToAction(nameof(My));
        }

        sheet.Entries.Add(new TimeEntry
        {
            WorkDate = input.WorkDate,
            StartTime = input.StartTime,
            EndTime = input.EndTime,
            LunchMinutes = input.LunchMinutes
        });
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(My));
    }

    // GET /Timesheet/EditEntry/5
    public async Task<IActionResult> EditEntry(int id)
    {
        var entry = await FindOwnedDraftEntryAsync(id);
        if (entry is null) return NotFound();

        var input = new TimeEntryInput
        {
            Id = entry.Id,
            TimesheetId = entry.TimesheetId,
            WorkDate = entry.WorkDate,
            StartTime = entry.StartTime,
            EndTime = entry.EndTime,
            LunchMinutes = entry.LunchMinutes
        };
        return View(input);
    }

    // POST /Timesheet/EditEntry
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditEntry(TimeEntryInput input)
    {
        var entry = await FindOwnedDraftEntryAsync(input.Id);
        if (entry is null) return NotFound();

        if (input.WorkDate != entry.WorkDate &&
            await _db.TimeEntries.AnyAsync(e =>
                e.TimesheetId == entry.TimesheetId && e.WorkDate == input.WorkDate))
            ModelState.AddModelError(nameof(input.WorkDate),
                "An entry for this date already exists.");

        if (!ModelState.IsValid) return View(input);

        entry.WorkDate = input.WorkDate;
        entry.StartTime = input.StartTime;
        entry.EndTime = input.EndTime;
        entry.LunchMinutes = input.LunchMinutes;
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(My));
    }

    // POST /Timesheet/DeleteEntry
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteEntry(int id)
    {
        var entry = await FindOwnedDraftEntryAsync(id);
        if (entry is null) return NotFound();

        _db.TimeEntries.Remove(entry);
        await _db.SaveChangesAsync();

        return RedirectToAction(nameof(My));
    }

    // POST /Timesheet/Submit
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Submit(int id)
    {
        var sheet = await GetOwnedDraftSheetAsync(id);
        if (sheet is null) return NotFound();

        if (sheet.Entries.Count == 0)
        {
            TempData["Error"] = "Cannot submit an empty timesheet.";
            return RedirectToAction(nameof(My));
        }

        sheet.Status = TimesheetStatus.Submitted;
        _db.AuditLogs.Add(new AuditLog
        {
            TimesheetId = sheet.Id,
            ActorUserId = sheet.UserId,
            Action = AuditAction.Submitted,
            Comment = null,
            TimestampUtc = DateTime.UtcNow
        });
        await _db.SaveChangesAsync(); // one SaveChanges = one transaction: status + audit commit together or not at all

        return RedirectToAction(nameof(My));
    }

    // ---------- private helpers ----------

    private async Task<TimeEntry?> FindOwnedDraftEntryAsync(int entryId)
    {
        if (CurrentUserId is not int userId) return null;

        return await _db.TimeEntries
            .Include(e => e.Timesheet)
            .FirstOrDefaultAsync(e =>
                e.Id == entryId &&
                e.Timesheet.UserId == userId &&
                e.Timesheet.Status == TimesheetStatus.Draft);
    }

    private string FirstModelError() =>
        ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage;
}