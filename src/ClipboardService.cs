using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace ClipboardWin
{
    public class ClipboardService
    {
        public event EventHandler<ClipCapturedEventArgs> Captured;

        private readonly HistoryStore store;
        private DispatcherTimer timer;
        private int attempts;
        private IntPtr sourceWindow = IntPtr.Zero;
        private uint ignoreSequence;
        private uint lastSeenSequence;
        private bool settingClipboard;
        private List<KeyValuePair<uint, byte[]>> pendingFormats;
        private uint cfHtml;
        private uint cfRtf;
        private uint cfPng;

        /// <summary>Owner window handle used for Win32 OpenClipboard.</summary>
        public IntPtr OwnerWindow = IntPtr.Zero;

        /// <summary>Last clipboard error, shown to the user when copying fails.</summary>
        public string LastCopyError = "";

        public ClipboardService(HistoryStore store)
        {
            this.store = store;
        }

        public void ScheduleCapture(IntPtr foreground)
        {
            if (settingClipboard)
            {
                Logger.Debug("Clipboard", "Ignored WM_CLIPBOARDUPDATE while setting clipboard");
                return;
            }

            sourceWindow = foreground;
            attempts = 0;

            uint seq = Native.GetClipboardSequenceNumber();
            if (seq == ignoreSequence) return;
            EnsureTimer();
            timer.Stop();
            timer.Start();
        }

        /// <summary>
        /// Capture a clipboard change that arrived just before the panel opened.
        /// Without this the panel can paint the old order, then rebuild a moment
        /// later while the user is already clicking - which made double-click
        /// copy feel unresponsive.
        /// </summary>
        public void FlushPendingCapture(IntPtr foreground)
        {
            if (settingClipboard) return;

            sourceWindow = foreground;
            attempts = 0;

            uint seq = Native.GetClipboardSequenceNumber();
            if (seq == ignoreSequence || seq == lastSeenSequence)
            {
                if (timer != null) timer.Stop();
                return;
            }

            EnsureTimer();
            timer.Stop();
            OnTimerTick(null, EventArgs.Empty);
        }

        private void EnsureTimer()
        {
            if (timer != null) return;
            timer = new DispatcherTimer();
            timer.Interval = TimeSpan.FromMilliseconds(130);
            timer.Tick += OnTimerTick;
        }

        private void OnTimerTick(object sender, EventArgs e)
        {
            timer.Stop();
            if (settingClipboard) return;
            attempts++;

            HistoryItem item;
            bool busy;
            bool ok = TryRead(out item, out busy);
            if (busy && attempts < 10)
            {
                Logger.Debug("Clipboard", "Clipboard busy on capture attempt " + attempts);
                timer.Start();
                return;
            }
            if (busy)
            {
                string holder = Native.DescribeClipboardOwner();
                Logger.Error("Clipboard.Capture failed after " + attempts + " retries"
                    + (string.IsNullOrEmpty(holder) ? "" : " (held by " + holder + ")"));
                return;
            }
            if (!ok || item == null) return;

            uint seq = Native.GetClipboardSequenceNumber();
            if (seq == ignoreSequence || seq == lastSeenSequence) return;
            lastSeenSequence = seq;

            AttachSource(item, sourceWindow);

            // Let the window know this change came from the clipboard so it can
            // avoid rebuilding the visible card strip under the user's pointer.
            store.CaptureInProgress = true;
            try
            {
                store.Add(item);
            }
            finally
            {
                store.CaptureInProgress = false;
            }

            Logger.Debug("Clipboard", "Captured " + item.Kind + " (" + item.Size + " B) from " + item.SourceName);
            EventHandler<ClipCapturedEventArgs> handler = Captured;
            if (handler != null) handler(this, new ClipCapturedEventArgs(item));
        }

        private bool TryRead(out HistoryItem item, out bool busy)
        {
            item = null;
            busy = false;

            IDataObject data = null;
            try
            {
                data = Clipboard.GetDataObject();
            }
            catch (Exception ex)
            {
                Logger.Debug("Clipboard", "GetDataObject failed", ex);
                busy = true;
                return false;
            }
            if (data == null) return false;

            if (IsIgnoredByPrivacy(data))
            {
                Logger.Debug("Clipboard", "Skipped clipboard content due to privacy marker");
                return false;
            }

            string[] files = null;
            try
            {
                if (data.GetDataPresent(DataFormats.FileDrop))
                {
                    files = data.GetData(DataFormats.FileDrop) as string[];
                    if (files == null || files.Length == 0)
                    {
                        StringCollection sc = Clipboard.GetFileDropList();
                        if (sc != null && sc.Count > 0)
                        {
                            files = new string[sc.Count];
                            sc.CopyTo(files, 0);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Debug("Clipboard", "Read FileDrop failed", ex);
                busy = true;
                return false;
            }

            if (files != null && files.Length > 0)
            {
                if (IsScreenClipTempFile(files))
                {
                    // Windows Snipping Tool writes the bitmap first, then a second
                    // FileDrop pointing to TempState\ScreenClip\{GUID}.png ~170ms later.
                    if (HasRecentImageCapture())
                    {
                        Logger.Debug("Clipboard", "Skipped duplicate ScreenClip temp file: " + files[0]);
                        return false;
                    }

                    bool hasBitmap = false;
                    try { hasBitmap = data.GetDataPresent(DataFormats.Bitmap); }
                    catch { }

                    if (!hasBitmap)
                    {
                        BitmapSource loaded = AppIcons.LoadFull(files[0]);
                        if (loaded != null)
                        {
                            item = BuildImage(loaded);
                            return item != null;
                        }
                        return false;
                    }
                }
                else
                {
                    item = BuildFiles(files);
                    return true;
                }
            }

            string text = null;
            try
            {
                if (data.GetDataPresent(DataFormats.UnicodeText))
                {
                    text = data.GetData(DataFormats.UnicodeText) as string;
                }
                else if (data.GetDataPresent(DataFormats.Text))
                {
                    text = data.GetData(DataFormats.Text) as string;
                }
            }
            catch (COMException ex)
            {
                Logger.Debug("Clipboard", "Read Text COM failed", ex);
                busy = true;
                return false;
            }
            catch (ExternalException ex)
            {
                Logger.Debug("Clipboard", "Read Text external failed", ex);
                busy = true;
                return false;
            }
            catch (Exception ex)
            {
                Logger.Debug("Clipboard", "Read Text failed", ex);
            }

            bool hasText = !string.IsNullOrEmpty(text) && text.Trim().Length > 0;
            if (hasText)
            {
                string rtf = null;
                string html = null;
                try
                {
                    if (data.GetDataPresent(DataFormats.Rtf)) rtf = data.GetData(DataFormats.Rtf) as string;
                }
                catch (Exception ex)
                {
                    Logger.Debug("Clipboard", "Read RTF failed", ex);
                }
                try
                {
                    if (data.GetDataPresent(DataFormats.Html)) html = data.GetData(DataFormats.Html) as string;
                }
                catch (Exception ex)
                {
                    Logger.Debug("Clipboard", "Read HTML failed", ex);
                }

                if (!string.IsNullOrEmpty(rtf) || !string.IsNullOrEmpty(html))
                {
                    item = BuildRich(text, rtf, html);
                    return true;
                }
                item = BuildText(text);
                return true;
            }

            // Only decode a clipboard bitmap when there is no text, avoiding
            // forced delayed rendering on Excel/Word/browser text copies.
            BitmapSource image = null;
            try
            {
                if (data.GetDataPresent(DataFormats.Bitmap)) image = Clipboard.GetImage();
            }
            catch (COMException ex)
            {
                Logger.Debug("Clipboard", "Read Image COM failed", ex);
                busy = true;
                return false;
            }
            catch (ExternalException ex)
            {
                Logger.Debug("Clipboard", "Read Image external failed", ex);
                busy = true;
                return false;
            }
            catch (Exception ex)
            {
                Logger.Debug("Clipboard", "Read Image failed", ex);
                image = null;
            }

            if (image != null)
            {
                item = BuildImage(image);
                return item != null;
            }
            return false;
        }

        private static bool IsIgnoredByPrivacy(IDataObject data)
        {
            try
            {
                if (data.GetDataPresent("Clipboard Viewer Ignore")) return true;
                if (data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")) return true;
                if (data.GetDataPresent("CanIncludeInClipboardHistory"))
                {
                    object v = data.GetData("CanIncludeInClipboardHistory");
                    int flag;
                    if (TryReadDword(v, out flag) && flag == 0) return true;
                }
            }
            catch (Exception ex)
            {
                Logger.Debug("Clipboard", "Privacy check failed", ex);
            }
            return false;
        }

        private static bool TryReadDword(object value, out int result)
        {
            result = 1;
            if (value == null) return false;
            if (value is int)
            {
                result = (int)value;
                return true;
            }
            if (value is uint)
            {
                result = (int)(uint)value;
                return true;
            }
            byte[] bytes = value as byte[];
            if (bytes != null && bytes.Length >= 4)
            {
                result = BitConverter.ToInt32(bytes, 0);
                return true;
            }
            MemoryStream ms = value as MemoryStream;
            if (ms != null)
            {
                byte[] buf = ms.ToArray();
                if (buf.Length >= 4)
                {
                    result = BitConverter.ToInt32(buf, 0);
                    return true;
                }
            }
            return false;
        }

        private static bool IsScreenClipTempFile(string[] files)
        {
            if (files == null || files.Length != 1) return false;
            string path = files[0];
            if (string.IsNullOrEmpty(path)) return false;
            return path.IndexOf(@"\TempState\ScreenClip\", StringComparison.OrdinalIgnoreCase) >= 0
                && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        }

        private bool HasRecentImageCapture()
        {
            if (store == null || store.Items.Count == 0) return false;
            HistoryItem top = store.Items[0];
            if (top.Kind != ClipKind.Image) return false;
            double seconds = Math.Abs((DateTime.Now - top.Time).TotalSeconds);
            return seconds <= 6.0;
        }

        private HistoryItem BuildText(string text)
        {
            HistoryItem item = NewItem(ClipKind.Text);
            item.Text = text.TrimEnd('\0');
            item.CharCount = item.Text.Length;
            item.Size = Encoding.UTF8.GetByteCount(item.Text);
            item.Hash = HashString(item.Text);
            return item;
        }

        private HistoryItem BuildRich(string text, string rtf, string html)
        {
            HistoryItem item = NewItem(ClipKind.Rich);
            item.Text = text.TrimEnd('\0');
            item.Rtf = rtf;
            item.Html = html;
            item.CharCount = item.Text.Length;
            item.Size = Encoding.UTF8.GetByteCount(item.Text) + Encoding.UTF8.GetByteCount(rtf ?? "") + Encoding.UTF8.GetByteCount(html ?? "");
            item.Hash = HashString((rtf ?? "") + "|" + (html ?? "") + "|" + item.Text);
            return item;
        }

        private HistoryItem BuildFiles(string[] files)
        {
            HistoryItem item = NewItem(ClipKind.Files);
            item.Files = files;
            StringBuilder sb = new StringBuilder();
            long size = 0;
            foreach (string f in files)
            {
                sb.Append(f).Append('\n');
                try
                {
                    if (File.Exists(f)) size += new FileInfo(f).Length;
                }
                catch
                {
                }
            }
            item.Text = sb.ToString().TrimEnd();
            item.Size = size;
            item.Hash = HashString(item.Text);
            return item;
        }

        private HistoryItem BuildImage(BitmapSource source)
        {
            try
            {
                BitmapSource img = AppIcons.FixZeroAlpha(source);
                int max = 3000;
                if (img.PixelWidth > max || img.PixelHeight > max)
                {
                    double scale = (double)max / Math.Max(img.PixelWidth, img.PixelHeight);
                    TransformedBitmap resized = new TransformedBitmap(img, new ScaleTransform(scale, scale));
                    resized.Freeze();
                    img = resized;
                }

                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(img));

                byte[] bytes;
                using (MemoryStream ms = new MemoryStream())
                {
                    encoder.Save(ms);
                    bytes = ms.ToArray();
                }

                string path = store.NewImagePath();
                File.WriteAllBytes(path, bytes);

                HistoryItem item = NewItem(ClipKind.Image);
                item.ImagePath = path;
                item.Size = bytes.Length;
                item.Hash = HashBytes(bytes);
                item.Text = "图片 " + img.PixelWidth + " × " + img.PixelHeight;
                item.CharCount = 0;
                return item;
            }
            catch (Exception ex)
            {
                Logger.Error("Clipboard.BuildImage", ex);
                return null;
            }
        }

        private HistoryItem NewItem(ClipKind kind)
        {
            HistoryItem item = new HistoryItem();
            item.Id = Guid.NewGuid().ToString("N");
            item.Kind = kind;
            item.Time = DateTime.Now;
            item.SourceName = "未知应用";
            item.SourcePath = null;
            item.Files = new string[0];
            return item;
        }

        private void EnsureRegisteredFormats()
        {
            if (cfHtml == 0) cfHtml = Native.RegisterClipboardFormat("HTML Format");
            if (cfRtf == 0) cfRtf = Native.RegisterClipboardFormat("Rich Text Format");
            if (cfPng == 0) cfPng = Native.RegisterClipboardFormat("PNG");
        }

        /// <summary>
        /// Decodes the item once so repeated clipboard attempts do not have to
        /// re-read large images from disk.
        /// </summary>
        public bool PrepareCopy(HistoryItem item)
        {
            pendingFormats = null;
            LastCopyError = "";
            if (item == null)
            {
                LastCopyError = "记录为空";
                return false;
            }
            try
            {
                EnsureRegisteredFormats();
                List<KeyValuePair<uint, byte[]>> formats = new List<KeyValuePair<uint, byte[]>>();
                switch (item.Kind)
                {
                    case ClipKind.Image:
                        if (string.IsNullOrEmpty(item.ImagePath) || !File.Exists(item.ImagePath))
                        {
                            LastCopyError = "图片文件已丢失";
                            return false;
                        }
                        BitmapSource bmp = AppIcons.LoadFull(item.ImagePath);
                        if (bmp == null)
                        {
                            LastCopyError = "无法解码图片文件";
                            return false;
                        }
                        formats.Add(new KeyValuePair<uint, byte[]>(Native.CF_DIB, BuildDibBytes(bmp)));
                        if (cfPng != 0)
                        {
                            PngBitmapEncoder png = new PngBitmapEncoder();
                            png.Frames.Add(BitmapFrame.Create(bmp));
                            using (MemoryStream ms = new MemoryStream())
                            {
                                png.Save(ms);
                                formats.Add(new KeyValuePair<uint, byte[]>(cfPng, ms.ToArray()));
                            }
                        }
                        break;
                    case ClipKind.Files:
                        List<string> validFiles = new List<string>();
                        int existingCount = 0;
                        if (item.Files != null)
                        {
                            foreach (string f in item.Files)
                            {
                                if (string.IsNullOrWhiteSpace(f)) continue;
                                validFiles.Add(f);
                                try
                                {
                                    if (File.Exists(f) || Directory.Exists(f)) existingCount++;
                                }
                                catch
                                {
                                }
                            }
                        }
                        if (validFiles.Count == 0)
                        {
                            LastCopyError = "文件列表为空";
                            return false;
                        }
                        if (existingCount == 0)
                        {
                            LastCopyError = "原文件已被移动或删除";
                            return false;
                        }
                        formats.Add(new KeyValuePair<uint, byte[]>(Native.CF_HDROP, BuildDropFilesBytes(validFiles)));
                        break;
                    case ClipKind.Rich:
                        formats.Add(new KeyValuePair<uint, byte[]>(Native.CF_UNICODETEXT, Encoding.Unicode.GetBytes((item.Text ?? "") + "\0")));
                        if (!string.IsNullOrEmpty(item.Html) && cfHtml != 0)
                        {
                            formats.Add(new KeyValuePair<uint, byte[]>(cfHtml, Encoding.UTF8.GetBytes(item.Html + "\0")));
                        }
                        if (!string.IsNullOrEmpty(item.Rtf) && cfRtf != 0)
                        {
                            formats.Add(new KeyValuePair<uint, byte[]>(cfRtf, Encoding.UTF8.GetBytes(item.Rtf + "\0")));
                        }
                        break;
                    default:
                        formats.Add(new KeyValuePair<uint, byte[]>(Native.CF_UNICODETEXT, Encoding.Unicode.GetBytes((item.Text ?? "") + "\0")));
                        break;
                }
                pendingFormats = formats;
                return true;
            }
            catch (Exception ex)
            {
                LastCopyError = ex.Message;
                Logger.Debug("Clipboard", "PrepareCopy failed (" + item.Kind + ")", ex);
                return false;
            }
        }

        internal static byte[] BuildDropFilesBytes(List<string> files)
        {
            int charCount = 1; // trailing null terminator
            foreach (string f in files)
            {
                charCount += f.Length + 1;
            }
            byte[] buf = new byte[20 + charCount * 2];
            // DROPFILES: pFiles = 20, pt = (0,0), fNC = 0, fWide = 1
            WriteInt32(buf, 0, 20);
            WriteInt32(buf, 16, 1);

            int offset = 20;
            foreach (string f in files)
            {
                byte[] nameBytes = Encoding.Unicode.GetBytes(f);
                Buffer.BlockCopy(nameBytes, 0, buf, offset, nameBytes.Length);
                offset += nameBytes.Length + 2; // +2 leaves UTF-16 null terminator
            }
            return buf;
        }

        internal static byte[] BuildDibBytes(BitmapSource source)
        {
            bool forceOpaque = source.Format == PixelFormats.Bgr32;
            BitmapSource bmp = source;
            if (bmp.Format != PixelFormats.Bgra32 && bmp.Format != PixelFormats.Bgr32)
            {
                FormatConvertedBitmap converted = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                converted.Freeze();
                bmp = converted;
            }

            int w = bmp.PixelWidth;
            int h = bmp.PixelHeight;
            int stride = w * 4;
            byte[] pixels = new byte[stride * h];
            bmp.CopyPixels(pixels, stride, 0);
            if (forceOpaque)
            {
                for (int i = 3; i < pixels.Length; i += 4)
                {
                    pixels[i] = 255;
                }
            }

            int imageBytes = stride * h;
            byte[] dib = new byte[40 + imageBytes];
            WriteInt32(dib, 0, 40);          // biSize
            WriteInt32(dib, 4, w);           // biWidth
            WriteInt32(dib, 8, h);           // biHeight (positive = bottom-up)
            WriteUInt16(dib, 12, 1);         // biPlanes
            WriteUInt16(dib, 14, 32);        // biBitCount
            WriteInt32(dib, 16, 0);          // biCompression = BI_RGB
            WriteInt32(dib, 20, imageBytes); // biSizeImage

            for (int y = 0; y < h; y++)
            {
                Buffer.BlockCopy(pixels, (h - 1 - y) * stride, dib, 40 + y * stride, stride);
            }
            return dib;
        }

        private static void WriteInt32(byte[] buf, int offset, int value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
            buf[offset + 2] = (byte)((value >> 16) & 0xFF);
            buf[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static void WriteUInt16(byte[] buf, int offset, ushort value)
        {
            buf[offset] = (byte)(value & 0xFF);
            buf[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        /// <summary>
        /// One attempt at taking the clipboard. The caller retries on a timer,
        /// so a busy clipboard never blocks the UI for long.
        /// </summary>
        public bool TrySetClipboard()
        {
            if (pendingFormats == null)
            {
                LastCopyError = "没有可写入的内容";
                return false;
            }

            if (timer != null) timer.Stop();
            uint seqBefore = Native.GetClipboardSequenceNumber();
            settingClipboard = true;
            try
            {
                string err;
                bool ok = Native.WriteClipboardFormats(OwnerWindow, pendingFormats, out err);
                if (ok)
                {
                    uint seqNow = Native.GetClipboardSequenceNumber();
                    ignoreSequence = seqNow;
                    lastSeenSequence = seqNow;
                    LastCopyError = "";
                    return true;
                }
                LastCopyError = err;
                return false;
            }
            catch (Exception ex)
            {
                LastCopyError = ex.Message;
                Logger.Debug("Clipboard", "TrySetClipboard failed", ex);
                return false;
            }
            finally
            {
                uint seqAfter = Native.GetClipboardSequenceNumber();
                if (seqAfter != seqBefore)
                {
                    ignoreSequence = seqAfter;
                    lastSeenSequence = seqAfter;
                }
                settingClipboard = false;
            }
        }

        public void EndCopy()
        {
            pendingFormats = null;
        }

        public bool Copy(HistoryItem item)
        {
            if (!PrepareCopy(item)) return false;
            bool ok = TrySetClipboard();
            EndCopy();
            return ok;
        }

        private void AttachSource(HistoryItem item, IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            try
            {
                uint pid;
                Native.GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0) return;
                if (pid == (uint)Process.GetCurrentProcess().Id)
                {
                    item.SourceName = "剪贴板";
                    return;
                }

                using (Process p = Process.GetProcessById((int)pid))
                {
                    string path = null;
                    try { path = p.MainModule.FileName; }
                    catch { }

                    string name = null;
                    if (!string.IsNullOrEmpty(path)) name = AppIcons.ResolveAppName(path);
                    if (string.IsNullOrWhiteSpace(name)) name = p.ProcessName;

                    item.SourceName = name;
                    item.SourcePath = path;
                }
            }
            catch
            {
            }
        }

        private static string HashString(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
            return HashBytes(bytes);
        }

        private static string HashBytes(byte[] bytes)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }

    public class ClipCapturedEventArgs : EventArgs
    {
        public readonly HistoryItem Item;

        public ClipCapturedEventArgs(HistoryItem item)
        {
            Item = item;
        }
    }
}
