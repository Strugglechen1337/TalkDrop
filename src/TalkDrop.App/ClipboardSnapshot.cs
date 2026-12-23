using System.Runtime.InteropServices;
using TalkDrop.Core;
using IDataObject = System.Windows.Forms.IDataObject;

namespace TalkDrop.App;

/// <summary>
/// Copies what is on the clipboard (text, formatting, images, files) so it can be put back after
/// TalkDrop has used the clipboard. Everything TalkDrop writes is marked so that the Windows
/// clipboard history (Win+V), the cloud clipboard and clipboard managers skip it.
/// </summary>
internal static class ClipboardSnapshot
{
    internal const string ExcludeFormat = "ExcludeClipboardContentFromMonitorProcessing";
    internal const string HistoryFormat = "CanIncludeInClipboardHistory";
    internal const string CloudFormat = "CanUploadToCloudClipboard";

    // A fixed list: asking for every format would make Office render dozens of them.
    private static readonly string[] Formats =
    [
        DataFormats.UnicodeText,
        DataFormats.Rtf,
        DataFormats.Html,
        DataFormats.FileDrop,
        "Preferred DropEffect", // cut or copy for files
        "PNG",
        DataFormats.Dib,
    ];

    /// <summary>Returns null if the clipboard is empty, blocked or holds nothing that can be restored.</summary>
    public static DataObject? Capture()
    {
        try
        {
            return Clipboard.GetDataObject() is { } current ? Copy(current) : null;
        }
        catch (ExternalException ex)
        {
            Log.Warn($"Clipboard read failed: {ex.Message}");
            return null;
        }
    }

    internal static DataObject? Copy(IDataObject source)
    {
        var copy = new DataObject();
        var any = false;
        foreach (var format in Formats)
        {
            try
            {
                if (source.GetDataPresent(format, autoConvert: false) && source.GetData(format, autoConvert: false) is { } data)
                {
                    copy.SetData(format, autoConvert: format == DataFormats.UnicodeText, data);
                    any = true;
                }
            }
            catch (Exception ex) when (ex is ExternalException or NotSupportedException or OutOfMemoryException)
            {
                Log.Warn($"Clipboard format '{format}' skipped: {ex.Message}");
            }
        }

        return any ? MarkPrivate(copy) : null;
    }

    public static DataObject ForText(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, autoConvert: true, text);
        return MarkPrivate(data);
    }

    private static DataObject MarkPrivate(DataObject data)
    {
        // Presence is enough for the first format; the other two are DWORD 0 = "no".
        data.SetData(ExcludeFormat, autoConvert: false, new MemoryStream(new byte[4]));
        data.SetData(HistoryFormat, autoConvert: false, new MemoryStream(new byte[4]));
        data.SetData(CloudFormat, autoConvert: false, new MemoryStream(new byte[4]));
        return data;
    }

    public static async Task<bool> TrySetAsync(DataObject data)
    {
        for (var attempt = 0; attempt < 6; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(data, copy: true, retryTimes: 0, retryDelay: 0);
                return true;
            }
            catch (ExternalException)
            {
                await Task.Delay(50);
            }
        }

        return false;
    }
}
