using System;
using System.Collections.Generic;

namespace ClipboardWin
{
    public enum ClipKind
    {
        Text = 0,
        Rich = 1,
        Image = 2,
        Files = 3
    }

    public enum CopyOrderMode
    {
        KeepPosition = 0,
        MoveToTop = 1,
        KeepAndPinTopCopy = 2
    }

    public class RecentCopyEntry
    {
        public string Id { get; set; }
        public DateTime CopiedAt { get; set; }
    }

    public class StoredRecentCopy
    {
        public string Id { get; set; }
        public string CopiedAt { get; set; }
    }

    public class HistoryItem
    {
        public string Id { get; set; }
        public ClipKind Kind { get; set; }
        public string Text { get; set; }
        public string Rtf { get; set; }
        public string Html { get; set; }
        public string ImagePath { get; set; }
        public string[] Files { get; set; }
        public string SourceName { get; set; }
        public string SourcePath { get; set; }
        public DateTime Time { get; set; }
        public bool Pinned { get; set; }
        public long Size { get; set; }
        public int CharCount { get; set; }
        public string Hash { get; set; }
        public string Note { get; set; }
    }

    public class StoreFile
    {
        public List<StoredItem> Items { get; set; }
        public int MaxItems { get; set; }
        public bool AutoPaste { get; set; }
        public double PanelRatio { get; set; }
        public int? CopyOrderMode { get; set; }
        public bool? FullScreenWidth { get; set; }
        public bool DebugLog { get; set; }
        public List<StoredRecentCopy> RecentCopied { get; set; }
    }

    public class StoredItem
    {
        public string Id { get; set; }
        public int Kind { get; set; }
        public string Text { get; set; }
        public string Rtf { get; set; }
        public string Html { get; set; }
        public string ImagePath { get; set; }
        public string[] Files { get; set; }
        public string SourceName { get; set; }
        public string SourcePath { get; set; }
        public string Time { get; set; }
        public bool Pinned { get; set; }
        public long Size { get; set; }
        public int CharCount { get; set; }
        public string Hash { get; set; }
        public string Note { get; set; }

        public static StoredItem From(HistoryItem item)
        {
            StoredItem s = new StoredItem();
            s.Id = item.Id;
            s.Kind = (int)item.Kind;
            s.Text = item.Text;
            s.Rtf = item.Rtf;
            s.Html = item.Html;
            s.ImagePath = item.ImagePath;
            s.Files = item.Files;
            s.SourceName = item.SourceName;
            s.SourcePath = item.SourcePath;
            s.Time = item.Time.ToString("o");
            s.Pinned = item.Pinned;
            s.Size = item.Size;
            s.CharCount = item.CharCount;
            s.Hash = item.Hash;
            s.Note = item.Note;
            return s;
        }

        public HistoryItem ToItem()
        {
            HistoryItem item = new HistoryItem();
            item.Id = string.IsNullOrEmpty(Id) ? Guid.NewGuid().ToString("N") : Id;
            item.Kind = (ClipKind)Kind;
            item.Text = Text;
            item.Rtf = Rtf;
            item.Html = Html;
            item.ImagePath = ImagePath;
            item.Files = Files;
            item.SourceName = SourceName;
            item.SourcePath = SourcePath;
            DateTime t;
            if (!DateTime.TryParse(Time, null, System.Globalization.DateTimeStyles.RoundtripKind, out t))
            {
                t = DateTime.Now;
            }
            item.Time = t;
            item.Pinned = Pinned;
            item.Size = Size;
            item.CharCount = CharCount;
            item.Hash = Hash;
            item.Note = Note;
            return item;
        }
    }
}
