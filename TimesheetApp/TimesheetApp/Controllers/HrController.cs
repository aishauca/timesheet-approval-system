using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimesheetApp.Data;
using TimesheetApp.Models;

namespace TimesheetApp.Controllers;

public class HrController : Controller
{
    private readonly AppDbContext _db;

    public HrController(AppDbContext db)
    {
        _db = db;
    }

    // Role gate: session id -> DB user -> must be HR. Role comes from the DB, never from session.
    private async Task<AppUser?> GetCurrentHrUserAsync()
    {
        var userId = HttpContext.Session.GetInt32("UserId");
        if (userId is null) return null;

        var user = await _db.Users.FindAsync(userId.Value);
        return user?.Role == Role.HR ? user : null;
    }

    // GET /Hr/Approved — read-only list of all Approved sheets
    public async Task<IActionResult> Approved()
    {
        if (await GetCurrentHrUserAsync() is null) return NotFound();

        var sheets = await _db.Timesheets
            .Include(t => t.User)
            .Include(t => t.Entries)
            .Where(t => t.Status == TimesheetStatus.Approved)
            .OrderBy(t => t.User.Name).ThenBy(t => t.Year).ThenBy(t => t.Month)
            .ToListAsync();

        return View(sheets);
    }

    // GET /Hr/Detail/5 — entries + full audit history
    public async Task<IActionResult> Detail(int id)
    {
        if (await GetCurrentHrUserAsync() is null) return NotFound();

        var sheet = await _db.Timesheets
            .Include(t => t.User)
            .Include(t => t.Entries.OrderBy(e => e.WorkDate))
            .Include(t => t.AuditLogs.OrderBy(a => a.TimestampUtc))
                .ThenInclude(a => a.Actor)
            .FirstOrDefaultAsync(t => t.Id == id && t.Status == TimesheetStatus.Approved);

        if (sheet is null) return NotFound();

        return View(sheet);
    }

    // GET /Hr/Download/5 — CSV export of one approved sheet
    public async Task<IActionResult> Download(int id)
    {
        if (await GetCurrentHrUserAsync() is null) return NotFound();

        var sheet = await _db.Timesheets
            .Include(t => t.User)
            .Include(t => t.Entries.OrderBy(e => e.WorkDate))
            .FirstOrDefaultAsync(t => t.Id == id && t.Status == TimesheetStatus.Approved);

        if (sheet is null) return NotFound();

        var sb = new StringBuilder();
        sb.AppendLine("WorkDate,Start,End,LunchMinutes,HoursWorked");
        foreach (var e in sheet.Entries)
        {
            sb.AppendLine(string.Join(",",
                e.WorkDate.ToString("yyyy-MM-dd"),
                e.StartTime.ToString("HH\\:mm"),
                e.EndTime.ToString("HH\\:mm"),
                e.LunchMinutes.ToString(CultureInfo.InvariantCulture),
                e.HoursWorked.ToString("0.##", CultureInfo.InvariantCulture)));
        }
        sb.AppendLine();
        sb.AppendLine($"Total,,,,{sheet.Entries.Sum(x => x.HoursWorked).ToString("0.##", CultureInfo.InvariantCulture)}");

        var fileName = $"timesheet-{sheet.User.Name.Replace(' ', '_')}-{sheet.Year}-{sheet.Month:00}.csv";
        return File(Encoding.UTF8.GetBytes(sb.ToString()), "text/csv", fileName);
    }
}