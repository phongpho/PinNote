namespace PinNote.Models;

public sealed class ReminderItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public DateTime EventTime { get; set; }
    public string Location { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public int RemindBeforeMinutes { get; set; } = 30;
    public bool IsCompleted { get; set; }
    public bool HasNotified { get; set; }
    public string? SourceNoteId { get; set; }
}
