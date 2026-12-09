using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace ClipboardWin
{
    internal static class Program
    {
        private const string MutexName = "ClipboardWin_SingleInstance_9A62";
        private const string ShowEventName = "ClipboardWin_Show_9A62";

        [STAThread]
        private static void Main()
        {
            bool created;
            using (Mutex mutex = new Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    try
                    {
                        using (EventWaitHandle evt = EventWaitHandle.OpenExisting(ShowEventName))
                        {
                            evt.Set();
                        }
                    }
                    catch
                    {
                    }
                    return;
                }

                WinForms.Application.SetUnhandledExceptionMode(WinForms.UnhandledExceptionMode.CatchException);
                WinForms.Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
                {
                    Logger.Error("WinForms.ThreadException", e.Exception);
                };

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    Logger.Error("WPF.DispatcherUnhandledException", e.Exception);
                    e.Handled = true;
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e)
                {
                    Logger.Error("AppDomain.UnhandledException", e.ExceptionObject as Exception);
                };
                TaskScheduler.UnobservedTaskException += delegate(object s, UnobservedTaskExceptionEventArgs e)
                {
                    Logger.Error("TaskScheduler.UnobservedTaskException", e.Exception);
                    e.SetObserved();
                };

                HistoryStore store = new HistoryStore();
                store.Load();
                Logger.DebugEnabled = store.DebugLog;
                Logger.Debug("App", "Started. Items=" + store.Items.Count + ", CopyMode=" + store.CopyMode + ", FullScreenWidth=" + store.FullScreenWidth);
                ClipboardService clip = new ClipboardService(store);
                MainWindow window = new MainWindow(store, clip);
                TrayIcon tray = new TrayIcon(window.ShowPanel, window.RequestExit);
                window.HotkeyRegistered = tray.SetHotkey;
                window.Notify = tray.Notify;

                using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    Thread listener = new Thread(delegate()
                    {
                        while (true)
                        {
                            try
                            {
                                showEvent.WaitOne();
                            }
                            catch
                            {
                                return;
                            }
                            try
                            {
                                app.Dispatcher.BeginInvoke(new Action(delegate { window.ShowPanel(); }));
                            }
                            catch
                            {
                            }
                        }
                    });
                    listener.IsBackground = true;
                    listener.Start();

                    bool silent = false;
                    foreach (string arg in Environment.GetCommandLineArgs())
                    {
                        if (string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase)) silent = true;
                    }

                    app.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (silent)
                        {
                            window.InitializeBackground();
                            tray.NotifyHidden();
                        }
                        else
                        {
                            window.ShowPanel();
                        }
                    }));

                    app.Run();
                }

                Logger.Debug("App", "Shutting down");
                try
                {
                    store.SaveNow();
                }
                catch (Exception ex)
                {
                    Logger.Error("Shutdown.SaveNow", ex);
                }
                tray.Dispose();
                try { mutex.ReleaseMutex(); } catch { }
            }
        }
    }
}
