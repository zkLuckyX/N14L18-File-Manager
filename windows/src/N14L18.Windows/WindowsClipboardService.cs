using System.Collections.Specialized;
using System.IO;
using System.Windows;
using N14L18.Core.Interfaces;

namespace N14L18.Windows;

/// <summary>
/// Windows Explorer-compatible clipboard wrapper supporting FileDropList and Preferred DropEffect (Copy vs Move/Cut).
/// </summary>
public sealed class WindowsClipboardService : IClipboardService
{
    private const string PreferredDropEffectFormat = "Preferred DropEffect";
    private const int DropEffectCopy = 1;
    private const int DropEffectMove = 2;

    public void SetFileDropList(IReadOnlyList<string> paths, bool isCut)
    {
        try
        {
            var data = new DataObject();
            var collection = new StringCollection();
            foreach (string p in paths) collection.Add(p);
            data.SetFileDropList(collection);

            var effectBytes = BitConverter.GetBytes(isCut ? DropEffectMove : DropEffectCopy);
            data.SetData(PreferredDropEffectFormat, new MemoryStream(effectBytes));
            Clipboard.SetDataObject(data, copy: true);
        }
        catch
        {
            // Clipboard may be temporarily locked by another application.
        }
    }

    public (IReadOnlyList<string> Paths, bool IsCut) GetFileDropList()
    {
        try
        {
            if (!Clipboard.ContainsFileDropList())
                return (Array.Empty<string>(), false);

            var sc = Clipboard.GetFileDropList();
            var list = new List<string>(sc.Count);
            foreach (string? s in sc)
            {
                if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
            }

            bool isCut = false;
            var obj = Clipboard.GetDataObject();
            if (obj != null && obj.GetDataPresent(PreferredDropEffectFormat))
            {
                if (obj.GetData(PreferredDropEffectFormat) is MemoryStream ms && ms.Length >= 4)
                {
                    byte[] buf = new byte[4];
                    ms.Position = 0;
                    _ = ms.Read(buf, 0, 4);
                    int effect = BitConverter.ToInt32(buf, 0);
                    isCut = (effect & DropEffectMove) != 0 && (effect & DropEffectCopy) == 0;
                }
            }
            return (list, isCut);
        }
        catch
        {
            return (Array.Empty<string>(), false);
        }
    }

    public bool HasFileDropList()
    {
        try { return Clipboard.ContainsFileDropList(); }
        catch { return false; }
    }

    public void SetText(string text)
    {
        try { Clipboard.SetText(text); }
        catch { }
    }
}
