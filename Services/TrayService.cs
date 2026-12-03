using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;

namespace PinNote.Services;

public sealed class TrayService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly Icon _trayIcon;
    private readonly NoteManager _manager;
    private readonly ToolStripMenuItem _startupItem;
    private readonly Action _openManagerAction;
    private readonly Action _exitAction;

    public TrayService(NoteManager manager, ReminderService reminderService, Action openManagerAction, Action exitAction)
    {
        _manager = manager;
        _openManagerAction = openManagerAction;
        _exitAction = exitAction;
        _trayIcon = CreateTrayIcon();

        var menu = new ContextMenuStrip();

        var openManagerItem = new ToolStripMenuItem("Open Note Manager")
        {
            Font = new Font(SystemFonts.MenuFont ?? SystemFonts.DefaultFont, FontStyle.Bold)
        };
        openManagerItem.Click += (_, _) => _openManagerAction();

        var newFromClipboardItem = new ToolStripMenuItem("New Note from Clipboard (Ctrl+Alt+N)");
        newFromClipboardItem.Click += (_, _) => _manager.CreateNoteFromClipboard();

        var newFromFileItem = new ToolStripMenuItem("New Note from Image File...");
        newFromFileItem.Click += (_, _) => OpenImageFileDialog();

        var newTextItem = new ToolStripMenuItem("New Text Note");
        newTextItem.Click += (_, _) => _manager.CreateTextNote();

        var newEmptyItem = new ToolStripMenuItem("New Empty Drop Note");
        newEmptyItem.Click += (_, _) => _manager.CreateEmptyNote();

        var toggleVisibleItem = new ToolStripMenuItem("Show / Hide All Notes");
        toggleVisibleItem.Click += (_, _) => _manager.ToggleAllVisibility();

        _startupItem = new ToolStripMenuItem("Start with Windows")
        {
            Checked = StartupService.IsAutoStartEnabled(),
            CheckOnClick = true
        };
        _startupItem.Click += (_, _) => StartupService.SetAutoStart(_startupItem.Checked);

        var exitItem = new ToolStripMenuItem("Exit");
        exitItem.Click += (_, _) => _exitAction();

        menu.Items.Add(openManagerItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(newFromClipboardItem);
        menu.Items.Add(newFromFileItem);
        menu.Items.Add(newTextItem);
        menu.Items.Add(newEmptyItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(toggleVisibleItem);
        menu.Items.Add(_startupItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "PinNote — Click to open Note Manager",
            ContextMenuStrip = menu,
            Visible = true
        };

        // Left-click or double-click opens the Note Manager instead of creating duplicate notes.
        _notifyIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                _openManagerAction();
        };
        _notifyIcon.DoubleClick += (_, _) => _openManagerAction();

        _manager.NotifyMessage += message =>
            _notifyIcon.ShowBalloonTip(2500, "PinNote", message, ToolTipIcon.Info);

        reminderService.ReminderNotification += (title, body) =>
            _notifyIcon.ShowBalloonTip(5000, title, body, ToolTipIcon.Info);
    }

    private void OpenImageFileDialog()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Chọn ảnh để tạo Note",
            Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.gif;*.tif;*.tiff|All Files|*.*",
            Multiselect = true
        };

        if (dialog.ShowDialog() == true)
        {
            foreach (string file in dialog.FileNames)
            {
                _manager.CreateNoteFromFile(file);
            }
        }
    }

    private static Icon CreateTrayIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(37, 99, 235));
        g.FillRoundedRectangle(bgBrush, 2, 2, 28, 28, 6);

        using var noteBrush = new SolidBrush(Color.White);
        g.FillRectangle(noteBrush, 8, 8, 16, 16);

        using var pinBrush = new SolidBrush(Color.FromArgb(239, 68, 68));
        g.FillEllipse(pinBrush, 13, 5, 6, 6);

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }

    public void Dispose()
    {
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _trayIcon.Dispose();
    }
}

internal static class GraphicsExtensions
{
    public static void FillRoundedRectangle(this Graphics g, Brush brush, int x, int y, int width, int height, int radius)
    {
        using var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + width - d, y, d, d, 270, 90);
        path.AddArc(x + width - d, y + height - d, d, d, 0, 90);
        path.AddArc(x, y + height - d, d, d, 90, 90);
        path.CloseFigure();
        g.FillPath(brush, path);
    }
}
