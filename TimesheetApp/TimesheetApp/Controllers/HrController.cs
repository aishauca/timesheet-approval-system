using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TimesheetApp.Data;
using TimesheetApp.Models;

namespace TimesheetApp.Controllers;

// The old GetCurrentHrUserAsync() re-read the role from the database on every
// action so that a stale session could not keep HR access. That rule is kept,
// but moved: OnValidatePrincipal in Program.cs re-checks the database once per
// request and signs the user out if the role no longer matches the cookie.
// The check therefore happens in one place instead of being repeated in three
// actions here — and it now protects every controller, not just this one.
[Authorize(Roles = nameof(Role.HR))]
public class HrController : Controller
{
    private readonly AppDbContext _db;

    public HrController(AppDbContext db)
    {
        _db = db;
    }

    // GET /Hr/Approved — read-only list of all Approved sheets
    public async Task<IActionResult> Approved()
    {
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