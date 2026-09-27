using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Photo.Desktop.Controls;
using Photo.Desktop.Infrastructure;
using Photo.Desktop.Views.Dialogs;

namespace Photo.Desktop.Services;

/// <summary>Opens modal dialogs and native pickers on the active window.</summary>
public static class Dialogs
{
    static readonly Dictionary<Window, DialogHost> Hosts = new();

    public static void Register(Window window, DialogHost host)
    {
        Hosts[window] = host;
        window.Closed += (_, _) => Hosts.Remove(window);
    }

    public static Window? ActiveWindow
    {
        get
        {
            var active = Hosts.Keys.FirstOrDefault(w => w.IsActive);
            if (active is not null) return active;
            return (global::Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow
                   ?? Hosts.Keys.FirstOrDefault();
        }
    }

    static DialogHost? HostFor(Window? window)
    {
        if (window is not null && Hosts.TryGetValue(window, out var host)) return host;
        return ActiveWindow is { } w && Hosts.TryGetValue(w, out var fallback) ? fallback : null;
    }

    public static async Task<object?> Show(ModalDialog dialog, Window? owner = null)
    {
        var host = HostFor(owner);
        if (host is null) return null;
        return await host.Show(dialog);
    }

    public static async Task<MessageBoxResult> MessageBox(MessageBoxOptions options, Window? owner = null)
    {
        var result = await Show(new MessageBoxDialog(options), owner);
        return result as MessageBoxResult ?? new MessageBoxResult(MessageBoxButton.Cancel, "", false);
    }

    public static async Task<bool> Confirm(string title, string message, string? okText = null, bool warning = false, Window? owner = null) =>
        (await MessageBox(new MessageBoxOptions { Title = title, Message = message, OkText = okText, WarningOk = warning }, owner)).IsOk;

    public static async Task Alert(string title, string message, Window? owner = null) =>
        await MessageBox(new MessageBoxOptions { Title = title, Message = message, CancelText = "" }, owner);

    public static async Task<string?> Prompt(string title, string text, string? placeholder = null, string? okText = null,
        bool validateFileName = false, string? extension = null, bool multiLine = false, Window? owner = null)
    {
        var result = await MessageBox(new MessageBoxOptions
        {
            Title = title,
            ShowInput = true,
            InputText = text,
            InputPlaceholder = placeholder,
            OkText = okText,
            ValidateFileName = validateFileName,
            InputExtension = extension,
            MultiLine = multiLine,
        }, owner);
        return result.IsOk ? result.Input : null;
    }

    // ---------------------------------------------------------------------------------
    // Native pickers
    // ---------------------------------------------------------------------------------

    public static async Task<string?> PickFolder(string title, Window? owner = null)
    {
        var window = owner ?? ActiveWindow;
        if (window is null) return null;
        var folders = await window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count == 1 ? folders[0].TryGetLocalPath() : null;
    }

    public static async Task<string?> PickFile(string title, IReadOnlyList<FilePickerFileType>? filters = null, Window? owner = null)
    {
        var window = owner ?? ActiveWindow;
        if (window is null) return null;
        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = filters });
        return files.Count == 1 ? files[0].TryGetLocalPath() : null;
    }

    public static async Task<string?> SaveFile(string title, string suggestedName, IReadOnlyList<FilePickerFileType>? filters = null, Window? owner = null)
    {
        var window = owner ?? ActiveWindow;
        if (window is null) return null;
        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            FileTypeChoices = filters,
        });
        return file?.TryGetLocalPath();
    }
}

public enum ToastKind { Info, Success, Warning, Error }

public sealed partial class ToastItem : ObservableObject
{
    public required string Message { get; init; }
    public required ToastKind Kind { get; init; }
    public string Icon => Kind switch { ToastKind.Success => "ok", ToastKind.Warning => "error", ToastKind.Error => "error", _ => "information" };
    public bool IsError => Kind == ToastKind.Error;
    public bool IsWarning => Kind == ToastKind.Warning;
    public bool IsSuccess => Kind == ToastKind.Success;
}

/// <summary>Transient notifications in the bottom-right corner (toast.ts).</summary>
public static class Toast
{
    public static ObservableCollection<ToastItem> Items { get; } = [];

    public static void Info(string message) => Show(message, ToastKind.Info);
    public static void Success(string message) => Show(message, ToastKind.Success);
    public static void Warning(string message) => Show(message, ToastKind.Warning);
    public static void Error(string message) => Show(message, ToastKind.Error);

    public static void Show(string message, ToastKind kind)
    {
        if (string.IsNullOrWhiteSpace(message)) return;
        Dispatcher.UIThread.Post(() =>
        {
            var item = new ToastItem { Message = message.Trim(), Kind = kind };
            if (Items.Count >= 3) Items.RemoveAt(0);
            Items.Add(item);
            var duration = kind switch { ToastKind.Success => 1600, ToastKind.Warning => 2400, ToastKind.Error => 3000, _ => 1200 };
            DispatcherTimer.RunOnce(() => Items.Remove(item), TimeSpan.FromMilliseconds(duration + 600));
        });
    }
}
