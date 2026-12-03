using System.IO;
using System.Media;
using System.Text.Json;
using System.Windows.Threading;
using PinNote.Models;

namespace PinNote.Services;

public sealed class ReminderService : IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _remindersPath;
    private readonly List<ReminderItem> _reminders;
    private readonly DispatcherTimer _timer;

    public event Action<string, string>? ReminderNotification;
    public event Action? RemindersChanged;

    public IReadOnlyList<ReminderItem> Reminders => _reminders;

    public ReminderService()
    {
        string appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PinNote");
        Directory.CreateDirectory(appDataDir);
        _remindersPath = Path.Combine(appDataDir, "reminders.json");
        _reminders = Load();

        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };
        _timer.Tick += (_, _) => CheckDueReminders();
        _timer.Start();
    }

    public void AddReminders(IEnumerable<ReminderItem> items)
    {
        _reminders.AddRange(items);
        SortReminders();
        Save();
        RemindersChanged?.Invoke();
        CheckDueReminders();
    }

    public void ToggleCompleted(ReminderItem item)
    {
        item.IsCompleted = !item.IsCompleted;
        Save();
        RemindersChanged?.Invoke();
    }

    public void DeleteReminder(ReminderItem item)
    {
        if (_reminders.Remove(item))
        {
            Save();
            RemindersChanged?.Invoke();
        }
    }

    public void CheckStartupReminders()
    {
        DateTime now = DateTime.Now;
        List<ReminderItem> todayOrSoon = _reminders
            .Where(r => !r.IsCompleted && r.EventTime >= now.AddHours(-2) && r.EventTime <= now.AddHours(24))
            .OrderBy(r => r.EventTime)
            .ToList();

        if (todayOrSoon.Count > 0)
        {
            ReminderItem first = todayOrSoon[0];
            string extra = todayOrSoon.Count > 1 ? $" (+{todayOrSoon.Count - 1} lịch khác)" : "";
            string loc = string.IsNullOrWhiteSpace(first.Location) ? "" : $" tại {first.Location}";
            ReminderNotification?.Invoke(
                "Lịch nhắc hôm nay",
                $"{first.Title} lúc {first.EventTime:HH:mm dd/MM}{loc}{extra}");
        }
    }

    public int CheckDueReminders()
    {
        DateTime now = DateTime.Now;
        int fired = 0;

        foreach (ReminderItem item in _reminders)
        {
            if (item.IsCompleted || item.HasNotified)
                continue;

            DateTime triggerTime = item.EventTime.AddMinutes(-item.RemindBeforeMinutes);
            if (now >= triggerTime)
            {
                item.HasNotified = true;
                fired++;

                string loc = string.IsNullOrWhiteSpace(item.Location) ? "" : $" • {item.Location}";
                string body = $"{item.Title}\nThời gian: {item.EventTime:HH:mm dd/MM/yyyy}{loc}";
                if (!string.IsNullOrWhiteSpace(item.Details))
                    body += $"\n{item.Details}";

                SystemSounds.Asterisk.Play();
                ReminderNotification?.Invoke("Nhắc nhở từ PinNote", body);
            }
        }

        if (fired > 0)
        {
            Save();
            RemindersChanged?.Invoke();
        }

        return fired;
    }

    private void SortReminders()
    {
        _reminders.Sort((a, b) => a.EventTime.CompareTo(b.EventTime));
    }

    private List<ReminderItem> Load()
    {
        if (!File.Exists(_remindersPath))
            return [];

        try
        {
            string json = File.ReadAllText(_remindersPath);
            List<ReminderItem> items = JsonSerializer.Deserialize<List<ReminderItem>>(json, JsonOptions) ?? [];
            items.Sort((a, b) => a.EventTime.CompareTo(b.EventTime));
            return items;
        }
        catch
        {
            return [];
        }
    }

    private void Save()
    {
        string json = JsonSerializer.Serialize(_reminders, JsonOptions);
        File.WriteAllText(_remindersPath, json);
    }

    public void Dispose()
    {
        _timer.Stop();
    }
}
