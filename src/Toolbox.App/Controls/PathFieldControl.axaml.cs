using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Toolbox.App.ViewModels.Fields;

namespace Toolbox.App.Controls;

public partial class PathFieldControl : UserControl
{
    public PathFieldControl()
    {
        InitializeComponent();
        DropZone.AddHandler(DragDrop.DragEnterEvent, OnDragEnter);
        DropZone.AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        DropZone.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.DataTransfer.Contains(DataFormat.File))
        {
            e.DragEffects = DragDropEffects.Copy;
            DropZone.Classes.Add("dragover");
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => DropZone.Classes.Remove("dragover");

    private void OnDrop(object? sender, DragEventArgs e)
    {
        DropZone.Classes.Remove("dragover");
        if (DataContext is not PathFieldViewModel vm) return;
        var files = e.DataTransfer.TryGetFiles();
        if (files is null) return;
        var paths = files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>();
        vm.AddRange(paths);
    }

    private async void OnBrowseClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PathFieldViewModel vm) return;
        var sp = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (sp is null) return;

        if (vm.IsFolder)
        {
            var folders = await sp.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = vm.Def.Label ?? "选择文件夹",
                AllowMultiple = vm.Multiple,
            });
            vm.AddRange(folders.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>());
        }
        else
        {
            var filters = new List<FilePickerFileType>();
            if (vm.Accept.Count > 0)
            {
                filters.Add(new FilePickerFileType("支持的文件")
                {
                    Patterns = vm.Accept.Select(ext => ext.StartsWith('.') ? "*" + ext : ext).ToList()
                });
            }
            filters.Add(FilePickerFileTypes.All);

            var files = await sp.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = vm.Def.Label ?? "选择文件",
                AllowMultiple = vm.Multiple,
                FileTypeFilter = filters,
            });
            vm.AddRange(files.Select(f => f.TryGetLocalPath()).Where(p => !string.IsNullOrEmpty(p)).Cast<string>());
        }
    }
}
