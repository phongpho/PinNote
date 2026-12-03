using System.Windows;
using System.Windows.Interop;
using PinNote.Interop;
using PinNote.Services;
using PinNote.Views;

namespace PinNote;

public partial class App : System.Windows.Application
{
    private const int HotkeyId = 0x1001;

    private Mutex? _instanceMutex;
    private StorageService? _storage;
    private SettingsService? _settingsService;
    private AiService? _aiService;
    private ReminderService? _reminderService;
    private NoteManager? _manager;
    private TrayService? _tray;
    private ManagerWindow? _managerWindow;
    private HwndSource? _hotkeySource;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _instanceMutex = new Mutex(initiallyOwned: true, "PinNote_SingleInstance_Mutex", out bool createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        _storage = new StorageService();
        _settingsService = new SettingsService();
        _aiService = new AiService(_settingsService);
        _reminderService = new ReminderService();
        _manager = new NoteManager(_storage, _aiService, _reminderService);
        _tray = new TrayService(_manager, _reminderService, ShowManagerWindow, ExitApplication);

        RegisterGlobalHotkey();
        _manager.RestoreOrCreateInitial();
        _reminderService.CheckStartupReminders();

        bool startMinimized = e.Args.Any(arg =>
            string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase));
        if (!startMinimized)
        {
            ShowManagerWindow();
        }
    }

    private void ShowManagerWindow()
    {
        if (_manager is null || _settingsService is null || _aiService is null || _reminderService is null)
            return;

        if (_managerWindow is null)
        {
            _managerWindow = new ManagerWindow(_manager, _settingsService, _aiService, _reminderService, ExitApplication);
        }

        _managerWindow.RefreshList();
        _managerWindow.RefreshReminders();
        if (!_managerWindow.IsVisible)
            _managerWindow.Show();

        if (_managerWindow.WindowState == WindowState.Minimized)
            _managerWindow.WindowState = WindowState.Normal;

        _managerWindow.Activate();
    }

    private void RegisterGlobalHotkey()
    {
        var parameters = new HwndSourceParameters("PinNoteHotkeySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };

        _hotkeySource = new HwndSource(parameters);
        _hotkeySource.AddHook(HotkeyWndProc);

        Win32Interop.RegisterHotKey(
            _hotkeySource.Handle,
            HotkeyId,
            Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT | Win32Interop.MOD_NOREPEAT,
            Win32Interop.VK_N);
    }

    private IntPtr HotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            _manager?.CreateNoteFromClipboard();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void ExitApplication()
    {
        _manager?.FlushSave();
        _managerWindow?.ForceClose();
        _managerWindow = null;

        if (_hotkeySource is not null)
        {
            Win32Interop.UnregisterHotKey(_hotkeySource.Handle, HotkeyId);
            _hotkeySource.Dispose();
            _hotkeySource = null;
        }

        _reminderService?.Dispose();
        _reminderService = null;

        _tray?.Dispose();
        _tray = null;

        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        _instanceMutex = null;

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _manager?.FlushSave();
        _reminderService?.Dispose();
        _tray?.Dispose();
        _hotkeySource?.Dispose();
        base.OnExit(e);
    }
}
