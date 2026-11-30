using System.IO;
using System.Text.Json;
using System.Windows.Media.Imaging;
using PinNote.Models;

namespace PinNote.Services;

public sealed class StorageService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".webp", ".gif", ".tif", ".tiff"
    };

    private readonly string _appDataDir;
    private readonly string _imagesDir;
    private readonly string _notesFilePath;

    public StorageService()
    {
        _appDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PinNote");
        _imagesDir = Path.Combine(_appDataDir, "images");
        _notesFilePath = Path.Combine(_appDataDir, "notes.json");

        Directory.CreateDirectory(_imagesDir);
    }

    public static bool IsSupportedImageFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        return SupportedExtensions.Contains(Path.GetExtension(path));
    }

    public string SaveImageFromFile(string sourcePath, string noteId)
    {
        string ext = Path.GetExtension(sourcePath);
        if (string.IsNullOrWhiteSpace(ext))
            ext = ".png";

        string fileName = $"{noteId}{ext.ToLowerInvariant()}";
        string destPath = Path.Combine(_imagesDir, fileName);

        // Copy original file directly to preserve 100% of original image quality.
        if (!string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(destPath), StringComparison.OrdinalIgnoreCase))
        {
            File.Copy(sourcePath, destPath, overwrite: true);
        }

        return fileName;
    }

    public string SaveImageFromClipboard(BitmapSource source, string noteId)
    {
        string fileName = $"{noteId}.png";
        string destPath = Path.Combine(_imagesDir, fileName);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source));

        using var stream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None);
        encoder.Save(stream);

        return fileName;
    }

    public BitmapSource? LoadBitmap(string? imageFileName)
    {
        if (string.IsNullOrWhiteSpace(imageFileName))
            return null;

        string fullPath = Path.Combine(_imagesDir, imageFileName);
        if (!File.Exists(fullPath))
            return null;

        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.UriSource = new Uri(fullPath, UriKind.Absolute);
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }

    public void DeleteImage(string? imageFileName)
    {
        if (string.IsNullOrWhiteSpace(imageFileName))
            return;

        string fullPath = Path.Combine(_imagesDir, imageFileName);
        try
        {
            if (File.Exists(fullPath))
                File.Delete(fullPath);
        }
        catch
        {
            // Ignore cleanup errors if file is momentarily busy.
        }
    }

    public List<NoteItem> LoadNotes()
    {
        if (!File.Exists(_notesFilePath))
            return [];

        try
        {
            string json = File.ReadAllText(_notesFilePath);
            return JsonSerializer.Deserialize<List<NoteItem>>(json, JsonOptions) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public void SaveNotes(IEnumerable<NoteItem> notes)
    {
        Directory.CreateDirectory(_appDataDir);
        string json = JsonSerializer.Serialize(notes, JsonOptions);
        File.WriteAllText(_notesFilePath, json);
    }
}
