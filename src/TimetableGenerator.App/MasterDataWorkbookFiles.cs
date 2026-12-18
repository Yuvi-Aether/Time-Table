using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace TimetableGenerator.App;

internal static class MasterDataWorkbookFiles
{
    public static async Task DownloadAsync(Control view, string fileName, Func<byte[]> createTemplate, Action<string> report)
    {
        try
        {
            var owner = TopLevel.GetTopLevel(view) ?? throw new InvalidOperationException("No window is available.");
            var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Save Excel template",
                SuggestedFileName = fileName,
                DefaultExtension = "xlsx",
                FileTypeChoices = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (file == null) return;
            var bytes = createTemplate();
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await stream.WriteAsync(bytes);
            report("Template saved. Fill in the rows, then upload the workbook.");
        }
        catch (Exception exception)
        {
            report($"Could not save the template: {exception.GetBaseException().Message}");
        }
    }

    public static async Task UploadAsync(Control view, Action<Stream> import, Action<string> report)
    {
        try
        {
            var owner = TopLevel.GetTopLevel(view) ?? throw new InvalidOperationException("No window is available.");
            var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select completed Excel template",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Excel workbook") { Patterns = ["*.xlsx"] }]
            });
            if (files.Count == 0) return;
            await using var stream = await files[0].OpenReadAsync();
            import(stream);
        }
        catch (Exception exception)
        {
            report($"Could not import the workbook: {exception.GetBaseException().Message}");
        }
    }
}
