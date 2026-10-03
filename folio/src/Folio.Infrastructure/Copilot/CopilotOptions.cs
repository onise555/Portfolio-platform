namespace Folio.Infrastructure.Copilot;

/// <summary>
/// The <c>Copilot</c> section. The digest is due once a week; the job checks on an interval and
/// writes it once, on or after the hour given, in UTC - the owner's quiet hours and channel
/// decide when and where it is actually delivered.
/// </summary>
public sealed class CopilotOptions
{
    public bool DigestEnabled { get; set; } = true;
    public DayOfWeek DigestDay { get; set; } = DayOfWeek.Monday;
    public int DigestHourUtc { get; set; } = 7;
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromHours(1);
    public TimeSpan StartDelay { get; set; } = TimeSpan.FromMinutes(2);
}
