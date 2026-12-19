using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace ClipboardWin
{
    public class HistoryStore
    {
        public const int MaxRecentCopied = 10;
        public static readonly TimeSpan RecentCopyTtl = TimeSpan.FromHours(2);

        public readonly List<HistoryItem> Items = new List<HistoryItem>();
        public readonly List<RecentCopyEntry> RecentCopied = new List<RecentCopyEntry>();

        public int MaxItems = 200;
        public bool AutoPaste = false;
        public double PanelRatio = 0;
        public CopyOrderMode CopyMode = CopyOrderMode.KeepAndPinTopCopy;
        public bool FullScreenWidth = true;
        public bool DebugLog = false;

        public string DataDir { get; private set; }
        public string ImageDir { get; private set; }

        /// <summary>Increments on every change; lets the panel skip rebuilding its view.</summary>
        public int Revision { get; private set; }

        /// <summary>
        /// Increments only when external clipboard content arrives.
        /// Internal history copies leave this unchanged so the panel keeps the user's scroll spot.
        /// </summary>
        public int ExternalCaptureRevision { get; private set; }

        /// <summary>
        /// True while a clipboard capture is being stored. The panel uses this to
        /// keep the visible cards stable instead of rebuilding them mid-click.
        /// </summary>
        public bool CaptureInProgress;

        public event EventHandler Changed;

        private readonly DispatcherTimer saveTimer;
        private readonly object saveSync = new object();
        private int saveVersion;

        public HistoryStore()
        {
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClipboardWin");
            ImageDir = Path.Combine(DataDir, "images");
            Directory.CreateDirectory(ImageDir);

            saveTimer = new DispatcherTimer();
            saveTimer.Interval = TimeSpan.FromSeconds(1.5);
            saveTimer.Tick += delegate
            {
                saveTimer.Stop();
                SaveAsync();
            };
        }

        public long TotalSize
        {
            get
            {
                long total = 0;
                foreach (HistoryItem item in Items) total += item.Size;
                return total;
            }
        }

        public void Load()
        {
            string file = Path.Combine(DataDir, "data.json");
            string backup = file + ".bak";

            StoreFile sf = TryDeserializeFile(file);
            if (sf == null && File.Exists(backup))
            {
                Logger.Error("data.json 加载失败或为空，尝试从 data.json.bak 恢复。");
                sf = TryDeserializeFile(backup);
            }
            if (sf == null) return;

            if (sf.MaxItems > 0) MaxItems = sf.MaxItems;
            AutoPaste = sf.AutoPaste;
            PanelRatio = sf.PanelRatio;
            if (sf.CopyOrderMode.HasValue && Enum.IsDefined(typeof(CopyOrderMode), sf.CopyOrderMode.Value))
            {
                CopyMode = (CopyOrderMode)sf.CopyOrderMode.Value;
            }
            if (sf.FullScreenWidth.HasValue)
            {
                FullScreenWidth = sf.FullScreenWidth.Value;
            }
            DebugLog = sf.DebugLog;

            if (sf.Items != null)
            {
                foreach (StoredItem s in sf.Items)
                {
                    if (s == null) continue;
                    HistoryItem item = s.ToItem();
                    if (item.Kind == ClipKind.Image && (string.IsNullOrEmpty(item.ImagePath) || !File.Exists(item.ImagePath)))
                    {
                        continue;
                    }
                    Items.Add(item);
                }
                Trim();
            }

            RecentCopied.Clear();
            if (sf.RecentCopied != null)
            {
                HashSet<string> validIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (HistoryItem item in Items) validIds.Add(item.Id);

                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (StoredRecentCopy sr in sf.RecentCopied)
                {
                    if (sr == null || string.IsNullOrEmpty(sr.Id)) continue;
                    if (!validIds.Contains(sr.Id) || !seen.Add(sr.Id)) continue;
                    DateTime t;
                    if (!DateTime.TryParse(sr.CopiedAt, null, System.Globalization.DateTimeStyles.RoundtripKind, out t))
                    {
                        t = DateTime.Now;
                    }
                    RecentCopied.Add(new RecentCopyEntry { Id = sr.Id, CopiedAt = t });
                    if (RecentCopied.Count >= MaxRecentCopied) break;
                }
                PruneRecent();
            }
        }

        private static StoreFile TryDeserializeFile(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return null;
                JavaScriptSerializer serializer = CreateSerializer();
                return serializer.Deserialize<StoreFile>(json);
            }
            catch (Exception ex)
            {
                Logger.Error("HistoryStore.Load(" + Path.GetFileName(path) + ")", ex);
                return null;
            }
        }

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = int.MaxValue;
            return serializer;
        }

        public void SaveNow()
        {
            saveTimer.Stop();
            StoreFile sf = CreateSnapshot();
            int version = Interlocked.Increment(ref saveVersion);
            WriteSnapshot(sf, version);
        }

        public void SaveSoon()
        {
            saveTimer.Stop();
            saveTimer.Start();
        }

        private void SaveAsync()
        {
            StoreFile sf = CreateSnapshot();
            int version = Interlocked.Increment(ref saveVersion);
            ThreadPool.QueueUserWorkItem(delegate
            {
                WriteSnapshot(sf, version);
            });
        }

        private StoreFile CreateSnapshot()
        {
            StoreFile sf = new StoreFile();
            sf.MaxItems = MaxItems;
            sf.AutoPaste = AutoPaste;
            sf.PanelRatio = PanelRatio;
            sf.CopyOrderMode = (int)CopyMode;
            sf.FullScreenWidth = FullScreenWidth;
            sf.DebugLog = DebugLog;
            sf.Items = new List<StoredItem>(Items.Count);
            foreach (HistoryItem item in Items) sf.Items.Add(StoredItem.From(item));

            sf.RecentCopied = new List<StoredRecentCopy>(RecentCopied.Count);
            foreach (RecentCopyEntry entry in RecentCopied)
            {
                sf.RecentCopied.Add(new StoredRecentCopy
                {
                    Id = entry.Id,
                    CopiedAt = entry.CopiedAt.ToString("o")
                });
            }
            return sf;
        }

        private void WriteSnapshot(StoreFile sf, int version)
        {
            lock (saveSync)
            {
                if (version < saveVersion) return;
                try
                {
                    JavaScriptSerializer serializer = CreateSerializer();
                    string json = serializer.Serialize(sf);
                    string file = Path.Combine(DataDir, "data.json");
                    string temp = file + ".tmp";
                    string backup = file + ".bak";

                    Directory.CreateDirectory(DataDir);
                    File.WriteAllText(temp, json, new UTF8Encoding(false));

                    if (File.Exists(file))
                    {
                        try
                        {
                            File.Replace(temp, file, backup, true);
                        }
                        catch (Exception replaceEx)
                        {
                            Logger.Debug("Store", "File.Replace fallback", replaceEx);
                            File.Copy(temp, file, true);
                            try { File.Delete(temp); } catch { }
                        }
                    }
                    else
                    {
                        File.Move(temp, file);
                    }
                }
                catch (Exception ex)
                {
                    Logger.Error("HistoryStore.Save", ex);
                }
            }
        }

        public void Add(HistoryItem item)
        {
            if (item == null) return;

            int existing = -1;
            if (!string.IsNullOrEmpty(item.Hash))
            {
                for (int i = 0; i < Items.Count; i++)
                {
                    if (Items[i].Hash == item.Hash && Items[i].Kind == item.Kind)
                    {
                        existing = i;
                        break;
                    }
                }
            }

            if (existing >= 0)
            {
                HistoryItem old = Items[existing];
                old.Time = item.Time;
                old.SourceName = item.SourceName;
                old.SourcePath = item.SourcePath;
                old.Pinned = old.Pinned || item.Pinned;
                Items.RemoveAt(existing);
                Items.Insert(0, old);
                RemoveRecentId(old.Id);
                if (!string.IsNullOrEmpty(item.ImagePath) && item.ImagePath != old.ImagePath)
                {
                    DeleteImage(item.ImagePath);
                }
            }
            else
            {
                Items.Insert(0, item);
                RemoveRecentId(item.Id);
            }

            ExternalCaptureRevision++;
            Trim();
            PruneRecent();
            SaveSoon();
            RaiseChanged();
        }

        /// <summary>
        /// Applies the user's configured CopyOrderMode when an item is copied from the panel.
        /// Does not increment ExternalCaptureRevision so reopening keeps the previous scroll spot.
        /// </summary>
        public bool RecordInternalCopy(string id, out bool addedRecentSlot)
        {
            addedRecentSlot = false;
            if (string.IsNullOrEmpty(id)) return false;

            int index = FindIndex(id);
            if (index < 0) return false;

            if (CopyMode == CopyOrderMode.KeepPosition)
            {
                return false;
            }

            if (CopyMode == CopyOrderMode.MoveToTop)
            {
                HistoryItem item = Items[index];
                item.Time = DateTime.Now;
                bool removedRecent = RemoveRecentId(id);
                if (index > 0)
                {
                    Items.RemoveAt(index);
                    Items.Insert(0, item);
                    SaveSoon();
                    RaiseChanged();
                    return true;
                }
                SaveSoon();
                if (removedRecent) RaiseChanged();
                return removedRecent;
            }

            // CopyOrderMode.KeepAndPinTopCopy:
            // Keep the original history position untouched and place a lightweight shortcut at the front.
            PruneRecent();
            if (index == 0 && (RecentCopied.Count == 0 || Items[0].Time >= RecentCopied[0].CopiedAt))
            {
                return false;
            }

            int recentIndex = FindRecentIndex(id);
            DateTime now = DateTime.Now;
            if (recentIndex == 0)
            {
                bool behindNewerExternal = Items.Count > 0 && Items[0].Time > RecentCopied[0].CopiedAt;
                RecentCopied[0].CopiedAt = now;
                SaveSoon();
                if (behindNewerExternal)
                {
                    RaiseChanged();
                    return true;
                }
                return false;
            }

            if (recentIndex > 0)
            {
                RecentCopied.RemoveAt(recentIndex);
                RecentCopied.Insert(0, new RecentCopyEntry { Id = id, CopiedAt = now });
                SaveSoon();
                RaiseChanged();
                return true;
            }

            RecentCopied.Insert(0, new RecentCopyEntry { Id = id, CopiedAt = now });
            if (RecentCopied.Count > MaxRecentCopied)
            {
                RecentCopied.RemoveAt(RecentCopied.Count - 1);
                addedRecentSlot = false;
            }
            else
            {
                addedRecentSlot = true;
            }

            SaveSoon();
            RaiseChanged();
            return true;
        }

        public bool MoveItemToTop(string id)
        {
            int index = FindIndex(id);
            if (index < 0) return false;

            HistoryItem item = Items[index];
            item.Time = DateTime.Now;
            bool removedRecent = RemoveRecentId(id);
            if (index > 0)
            {
                Items.RemoveAt(index);
                Items.Insert(0, item);
                SaveSoon();
                RaiseChanged();
                return true;
            }

            if (removedRecent)
            {
                SaveSoon();
                RaiseChanged();
                return true;
            }
            return false;
        }

        public void Remove(string id)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (Items[i].Id == id)
                {
                    DeleteImage(Items[i].ImagePath);
                    Items.RemoveAt(i);
                    RemoveRecentId(id);
                    SaveSoon();
                    RaiseChanged();
                    return;
                }
            }
        }

        public bool TogglePin(string id)
        {
            foreach (HistoryItem item in Items)
            {
                if (item.Id == id)
                {
                    item.Pinned = !item.Pinned;
                    SaveSoon();
                    RaiseChanged();
                    return item.Pinned;
                }
            }
            return false;
        }

        public bool SetNote(string id, string note)
        {
            if (string.IsNullOrEmpty(id)) return false;
            string cleaned = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
            foreach (HistoryItem item in Items)
            {
                if (string.Equals(item.Id, id, StringComparison.Ordinal))
                {
                    bool shouldPin = !string.IsNullOrEmpty(cleaned) && !item.Pinned;
                    if (string.Equals(item.Note, cleaned, StringComparison.Ordinal) && !shouldPin)
                    {
                        return false;
                    }
                    item.Note = cleaned;
                    if (!string.IsNullOrEmpty(cleaned))
                    {
                        item.Pinned = true;
                    }
                    SaveSoon();
                    RaiseChanged();
                    return true;
                }
            }
            return false;
        }

        public void ClearAll()
        {
            foreach (HistoryItem item in Items) DeleteImage(item.ImagePath);
            Items.Clear();
            RecentCopied.Clear();
            SaveSoon();
            RaiseChanged();
        }

        public void ClearUnpinned()
        {
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                if (!Items[i].Pinned)
                {
                    DeleteImage(Items[i].ImagePath);
                    Items.RemoveAt(i);
                }
            }
            PruneRecent();
            SaveSoon();
            RaiseChanged();
        }

        private int FindIndex(string id)
        {
            for (int i = 0; i < Items.Count; i++)
            {
                if (string.Equals(Items[i].Id, id, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private int FindRecentIndex(string id)
        {
            for (int i = 0; i < RecentCopied.Count; i++)
            {
                if (string.Equals(RecentCopied[i].Id, id, StringComparison.Ordinal)) return i;
            }
            return -1;
        }

        private bool RemoveRecentId(string id)
        {
            int idx = FindRecentIndex(id);
            if (idx < 0) return false;
            RecentCopied.RemoveAt(idx);
            return true;
        }

        private void PruneRecent()
        {
            if (RecentCopied.Count == 0) return;
            DateTime cutoff = DateTime.Now - RecentCopyTtl;
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (HistoryItem item in Items) ids.Add(item.Id);
            for (int i = RecentCopied.Count - 1; i >= 0; i--)
            {
                if (!ids.Contains(RecentCopied[i].Id) || RecentCopied[i].CopiedAt < cutoff)
                {
                    RecentCopied.RemoveAt(i);
                }
            }
        }

        private void Trim()
        {
            while (Items.Count > MaxItems)
            {
                int index = -1;
                for (int i = Items.Count - 1; i >= 0; i--)
                {
                    if (!Items[i].Pinned)
                    {
                        index = i;
                        break;
                    }
                }
                if (index < 0) break;
                DeleteImage(Items[index].ImagePath);
                Items.RemoveAt(index);
            }
        }

        public void DeleteImage(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            AppIcons.DropThumb(path);
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                Logger.Debug("Store", "DeleteImage failed: " + path, ex);
            }
        }

        public string NewImagePath()
        {
            return Path.Combine(ImageDir, Guid.NewGuid().ToString("N") + ".png");
        }

        private void RaiseChanged()
        {
            Revision++;
            EventHandler handler = Changed;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }
}
