using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipboardWin
{
    internal static class AppIcons
    {
        private static readonly Dictionary<string, ImageSource> appCache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, ImageSource> thumbCache =
            new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

        // Decoding a full-size clipboard PNG can take tens of milliseconds. Doing
        // that on the UI thread while the strip is being wheeled is what makes
        // scrolling stutter, so thumbs are decoded in the background and the
        // card fills itself in when the bitmap is ready.
        private const int ThumbCacheLimit = 160;
        private static readonly object thumbSync = new object();
        private static readonly Dictionary<string, List<Action<ImageSource>>> thumbWaiters =
            new Dictionary<string, List<Action<ImageSource>>>(StringComparer.OrdinalIgnoreCase);
        private static readonly Queue<KeyValuePair<string, ImageSource>> thumbOrder =
            new Queue<KeyValuePair<string, ImageSource>>();

        public static ImageSource GetAppIcon(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return null;
            ImageSource cached;
            if (appCache.TryGetValue(exePath, out cached)) return cached;
            ImageSource result = null;
            try
            {
                if (File.Exists(exePath))
                {
                    using (Icon icon = Icon.ExtractAssociatedIcon(exePath))
                    {
                        if (icon != null)
                        {
                            using (Bitmap bmp = icon.ToBitmap())
                            using (MemoryStream ms = new MemoryStream())
                            {
                                bmp.Save(ms, ImageFormat.Png);
                                ms.Position = 0;
                                BitmapImage bi = new BitmapImage();
                                bi.BeginInit();
                                bi.CacheOption = BitmapCacheOption.OnLoad;
                                bi.StreamSource = ms;
                                bi.EndInit();
                                bi.Freeze();
                                result = bi;
                            }
                        }
                    }
                }
            }
            catch
            {
                result = null;
            }
            appCache[exePath] = result;
            return result;
        }

        public static ImageSource GetThumb(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;

            lock (thumbSync)
            {
                ImageSource cached;
                if (thumbCache.TryGetValue(path, out cached)) return cached;
            }

            ImageSource result = DecodeThumb(path);

            lock (thumbSync)
            {
                ImageSource existing;
                if (thumbCache.TryGetValue(path, out existing)) return existing;
                if (result != null || !File.Exists(path)) StoreThumbLocked(path, result);
            }
            return result;
        }

        /// <summary>
        /// Returns a cached thumb immediately, otherwise decodes it in the
        /// background and calls back on the UI thread. Repeated requests for the
        /// same path share one decode.
        /// </summary>
        public static void GetThumbAsync(string path, Action<ImageSource> callback)
        {
            if (callback == null) return;
            if (string.IsNullOrEmpty(path))
            {
                callback(null);
                return;
            }

            ImageSource cached;
            bool known;
            lock (thumbSync)
            {
                known = thumbCache.TryGetValue(path, out cached);
                if (!known)
                {
                    List<Action<ImageSource>> waiting;
                    if (thumbWaiters.TryGetValue(path, out waiting))
                    {
                        waiting.Add(callback);
                        return;
                    }
                    waiting = new List<Action<ImageSource>>();
                    waiting.Add(callback);
                    thumbWaiters[path] = waiting;
                }
            }

            if (known)
            {
                callback(cached);
                return;
            }

            ThreadPool.QueueUserWorkItem(delegate { DecodeThumbWorker(path); });
        }

        /// <summary>Decode a thumb in the background so a later scroll is instant.</summary>
        public static void PrewarmThumb(string path)
        {
            if (string.IsNullOrEmpty(path)) return;

            lock (thumbSync)
            {
                if (thumbCache.ContainsKey(path)) return;
                if (thumbWaiters.ContainsKey(path)) return;
                thumbWaiters[path] = new List<Action<ImageSource>>();
            }

            ThreadPool.QueueUserWorkItem(delegate { DecodeThumbWorker(path); });
        }

        private static void DecodeThumbWorker(string path)
        {
            ImageSource result = DecodeThumb(path);
            List<Action<ImageSource>> callbacks = null;

            lock (thumbSync)
            {
                ImageSource existing;
                if (thumbCache.TryGetValue(path, out existing))
                {
                    result = existing;
                }
                else if (result != null || !File.Exists(path))
                {
                    StoreThumbLocked(path, result);
                }

                if (thumbWaiters.TryGetValue(path, out callbacks)) thumbWaiters.Remove(path);
            }

            if (callbacks == null) return;
            if (callbacks.Count == 0) return;

            try
            {
                Application application = Application.Current;
                if (application == null) return;
                application.Dispatcher.BeginInvoke(new Action(delegate
                {
                    foreach (Action<ImageSource> callback in callbacks)
                    {
                        try
                        {
                            callback(result);
                        }
                        catch
                        {
                        }
                    }
                }));
            }
            catch
            {
                // The app is shutting down; the bitmap is already cached.
            }
        }

        private static ImageSource DecodeThumb(string path)
        {
            ImageSource result = null;
            try
            {
                if (File.Exists(path))
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        BitmapImage bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.DecodePixelWidth = 520;
                        bi.StreamSource = fs;
                        bi.EndInit();
                        bi.Freeze();
                        result = bi;
                    }
                }
            }
            catch (Exception ex)
            {
                Logger.Debug("Icons", "DecodeThumb failed: " + path, ex);
                result = null;
            }
            return result;
        }

        private static void StoreThumbLocked(string path, ImageSource value)
        {
            thumbCache[path] = value;
            thumbOrder.Enqueue(new KeyValuePair<string, ImageSource>(path, value));
            while (thumbOrder.Count > ThumbCacheLimit)
            {
                KeyValuePair<string, ImageSource> old = thumbOrder.Dequeue();
                ImageSource current;
                if (thumbCache.TryGetValue(old.Key, out current) && ReferenceEquals(current, old.Value))
                {
                    thumbCache.Remove(old.Key);
                }
            }
        }

        public static BitmapSource LoadFull(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    BitmapImage bi = new BitmapImage();
                    bi.BeginInit();
                    bi.CacheOption = BitmapCacheOption.OnLoad;
                    bi.StreamSource = fs;
                    bi.EndInit();
                    bi.Freeze();
                    return bi;
                }
            }
            catch (Exception ex)
            {
                Logger.Debug("Icons", "LoadFull failed: " + path, ex);
                return null;
            }
        }

        public static void DropThumb(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            lock (thumbSync)
            {
                thumbCache.Remove(path);
            }
        }

        public static string ResolveAppName(string exePath)
        {
            string name = null;
            try
            {
                if (!string.IsNullOrEmpty(exePath))
                {
                    FileVersionInfo vi = FileVersionInfo.GetVersionInfo(exePath);
                    name = vi.FileDescription;
                    if (string.IsNullOrWhiteSpace(name)) name = vi.ProductName;
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        try { name = Path.GetFileNameWithoutExtension(exePath); }
                        catch { }
                    }
                }
            }
            catch
            {
                name = null;
            }
            if (string.IsNullOrWhiteSpace(name)) name = "未知应用";
            return Theme.ShortName(name);
        }
    }
}
