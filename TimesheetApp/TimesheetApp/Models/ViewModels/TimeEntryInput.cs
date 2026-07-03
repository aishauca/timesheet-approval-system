using System.ComponentModel.DataAnnotations;

namespace TimesheetApp.Models.ViewModels;

public class TimeEntryInput : IValidatableObject
{
    public int Id { get; set; }                 // 0 = new entry, >0 = editing
    public int TimesheetId { get; set; }

    [Required]
    public DateOnly WorkDate { get; set; }

    [Required]
    public TimeOnly StartTime { get; set; }

    [Required]
    public TimeOnly EndTime { get; set; }

    [Range(0, 480, ErrorMessage = "Lunch must be between 0 and 480 minutes.")]
    public int LunchMinutes { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (EndTime <= StartTime)
            yield return new ValidationResult(
                "End time must be after start time.", new[] { nameof(EndTime) });

        var workedMinutes = (EndTime - StartTime).TotalMinutes - LunchMinutes;
        if (workedMinutes <= 0)
            yield return new ValidationResult(
                "Lunch cannot consume the whole workday.", new[] { nameof(LunchMinutes) });
    }
}