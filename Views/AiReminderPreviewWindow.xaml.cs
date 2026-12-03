using System.Globalization;
using System.Windows;
using PinNote.Models;

namespace PinNote.Views;

public partial class AiReminderPreviewWindow : Window
{
    private static readonly (int Minutes, string Label)[] LeadOptions =
    [
        (0, "Đúng giờ"),
        (15, "Trước 15 phút"),
        (30, "Trước 30 phút"),
        (60, "Trước 1 giờ"),
        (1440, "Trước 1 ngày")
    ];

    private readonly List<EditableReminderRow> _rows;

    public List<ReminderItem> SelectedReminders { get; private set; } = [];
    public bool AlsoCreateTextNote { get; private set; }

    public AiReminderPreviewWindow(IEnumerable<ReminderItem> extracted)
    {
        InitializeComponent();

        List<string> labels = LeadOptions.Select(x => x.Label).ToList();
        _rows = extracted.Select(item =>
        {
            int idx = Array.FindIndex(LeadOptions, x => x.Minutes == item.RemindBeforeMinutes);
            return new EditableReminderRow
            {
                IsSelected = true,
                Title = item.Title,
                EventTimeText = item.EventTime.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
                Location = item.Location,
                Details = item.Details,
                SourceNoteId = item.SourceNoteId,
                LeadTimeOptions = labels,
                SelectedLeadIndex = idx >= 0 ? idx : 2
            };
        }).ToList();

        EventsListControl.ItemsSource = _rows;
        CountInfoText.Text = $"Tìm thấy {_rows.Count} sự kiện";
    }

    private List<ReminderItem> BuildSelectedItems()
    {
        var result = new List<ReminderItem>();
        foreach (EditableReminderRow row in _rows)
        {
            if (!row.IsSelected || string.IsNullOrWhiteSpace(row.Title))
                continue;

            if (!DateTime.TryParseExact(
                    row.EventTimeText.Trim(),
                    ["dd/MM/yyyy HH:mm", "d/M/yyyy H:mm", "yyyy-MM-dd HH:mm", "dd/MM/yyyy"],
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeLocal,
                    out DateTime dt))
            {
                dt = DateTime.Today.AddDays(1).AddHours(8);
            }

            int lead = row.SelectedLeadIndex >= 0 && row.SelectedLeadIndex < LeadOptions.Length
                ? LeadOptions[row.SelectedLeadIndex].Minutes
                : 30;

            result.Add(new ReminderItem
            {
                Title = row.Title.Trim(),
                EventTime = dt,
                Location = row.Location.Trim(),
                Details = row.Details.Trim(),
                RemindBeforeMinutes = lead,
                SourceNoteId = row.SourceNoteId
            });
        }

        return result;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        SelectedReminders = BuildSelectedItems();
        AlsoCreateTextNote = false;
        DialogResult = true;
        Close();
    }

    private void SaveAndPinNote_Click(object sender, RoutedEventArgs e)
    {
        SelectedReminders = BuildSelectedItems();
        AlsoCreateTextNote = true;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private sealed class EditableReminderRow
    {
        public bool IsSelected { get; set; }
        public string Title { get; set; } = string.Empty;
        public string EventTimeText { get; set; } = string.Empty;
        public string Location { get; set; } = string.Empty;
        public string Details { get; set; } = string.Empty;
        public string? SourceNoteId { get; set; }
        public List<string> LeadTimeOptions { get; init; } = [];
        public int SelectedLeadIndex { get; set; }
    }
}
