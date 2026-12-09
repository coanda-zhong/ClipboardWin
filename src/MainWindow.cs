using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ClipboardWin
{
    internal enum ViewFilter
    {
        All,
        Text,
        Image,
        Files,
        Pinned
    }

    internal class MainWindow : Window
    {
        private const double DefaultHeightRatio = 0.377;

        private struct ViewEntry
        {
            public HistoryItem Item;
            public bool IsRecentPin;
        }

        private readonly HistoryStore store;
        private readonly ClipboardService clip;

        private readonly List<ViewEntry> view = new List<ViewEntry>();
        private readonly Dictionary<ViewFilter, Border> pills = new Dictionary<ViewFilter, Border>();
        private readonly Dictionary<ViewFilter, TextBlock> pillTexts = new Dictionary<ViewFilter, TextBlock>();
        private readonly Dictionary<int, MenuItem> maxItemsMenus = new Dictionary<int, MenuItem>();
        private readonly Dictionary<CopyOrderMode, MenuItem> copyModeMenus = new Dictionary<CopyOrderMode, MenuItem>();

        private VirtualizingStrip itemsPanel;
        private ScrollViewer scroll;
        private Border emptyState;
        private TextBlock emptyTitle;
        private TextBlock emptyHint;
        private TextBlock statusText;
        private TextBox search;
        private TextBlock placeholder;
        private TextBlock viewGlyph;
        private Border shell;

        private ViewFilter filter = ViewFilter.All;
        private string query = "";
        private int selected;
        private bool listMode;
        private bool exiting;
        private bool menuOpen;
        private bool dialogOpen;
        private string hotkeyText = "";

        private ContextMenu mainMenu;
        private MenuItem pinMenu;
        private MenuItem autoPasteMenu;
        private MenuItem autoStartMenu;
        private MenuItem fullScreenWidthMenu;
        private MenuItem debugLogMenu;
        private MenuItem copyMenu;
        private MenuItem pasteMenu;
        private MenuItem deleteMenu;

        private IntPtr hwnd;
        private IntPtr targetWindow;
        private HwndSource hwndSource;
        private bool hotkeysDone;
        private DispatcherTimer outsideWatch;
        private DispatcherTimer foregroundRetry;
        private int foregroundAttempts;

        private Border grip;
        private Canvas resizeOverlay;
        private System.Windows.Shapes.Line guideLine;
        private Border guideBadge;
        private TextBlock guideText;
        private DispatcherTimer guideTimer;
        private bool resizing;
        private double resizeStartScreenY;
        private double resizeStartHeight;
        private double dpiScale = 1.0;

        private HistoryItem pendingCopy;
        private bool pendingCopyPaste;
        private int pendingCopyTries;
        private DispatcherTimer copyTimer;

        private string clickItemId = "";
        private DateTime clickAt = DateTime.MinValue;
        private double workLeft;
        private double workTop;
        private double workWidth;
        private double workHeight;
        private double defaultPanelHeight;
        private double currentCardWidth = 240;
        private double currentCardHeight = 286;

        private int renderedRevision = -1;
        private ViewFilter renderedFilter = ViewFilter.All;
        private string renderedQuery = "";
        private bool renderedListMode;

        private int closedExternalRevision = -1;
        private double closedOffsetH;
        private double closedOffsetV;
        private int closedSelected;
        private bool closedOnce;
        private bool closedHadQuery;
        private DateTime openedAt;

        public Action<string> HotkeyRegistered;
        public Action<string> Notify;

        public MainWindow(HistoryStore store, ClipboardService clip)
        {
            this.store = store;
            this.clip = clip;

            BuildWindow();
            BuildMenu();

            store.Changed += delegate
            {
                if (!IsVisible) return;

                // A clipboard change that lands while the panel is open (usually
                // the copy made just before the hotkey) must not rebuild the card
                // strip: the cards under the pointer would be replaced between
                // the two clicks of a double-click, which made copy look dead.
                if (store.CaptureInProgress)
                {
                    UpdateStatus();
                    return;
                }

                RefreshView();
            };
            clip.Captured += delegate
            {
                if (IsVisible) UpdateStatus();
            };
        }

        public string HotkeyText
        {
            get { return hotkeyText; }
        }

        private void BuildWindow()
        {
            Title = "剪贴板";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            FontFamily = Theme.UiFont;
            Width = 1440;
            Height = 392;

            shell = new Border();
            shell.Margin = new Thickness(0);
            shell.CornerRadius = new CornerRadius(16, 16, 0, 0);
            shell.Background = Brushes.White;
            shell.BorderBrush = Theme.B("E1E1E8");
            shell.BorderThickness = new Thickness(1, 1, 1, 0);
            Content = shell;

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            shell.Child = root;

            root.Children.Add(BuildHeader());
            root.Children.Add(BuildBody());
            root.Children.Add(BuildFooter());
            BuildResizeGrip(root);

            PreviewKeyDown += OnPreviewKeyDown;
            Deactivated += delegate
            {
                // Show()/Activate()/foreground retries can produce a spurious
                // Deactivated right after opening. Ignoring it for a moment
                // prevents the panel from flashing open and immediately hiding.
                if ((DateTime.UtcNow - openedAt).TotalMilliseconds < 400) return;
                if (!resizing && !menuOpen && !dialogOpen && IsVisible) HidePanel();
            };
            Closing += delegate(object s, System.ComponentModel.CancelEventArgs e)
            {
                if (!exiting)
                {
                    e.Cancel = true;
                    HidePanel();
                }
            };
        }

        private UIElement BuildHeader()
        {
            Border header = new Border();
            header.Background = Brushes.White;
            header.CornerRadius = new CornerRadius(16, 16, 0, 0);
            header.BorderBrush = Theme.B("F0F0F3");
            header.BorderThickness = new Thickness(0, 0, 0, 1);
            Grid.SetRow(header, 0);

            Grid grid = new Grid();
            grid.Margin = new Thickness(18, 0, 12, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            StackPanel center = new StackPanel();
            center.Orientation = Orientation.Horizontal;
            center.HorizontalAlignment = HorizontalAlignment.Center;
            center.VerticalAlignment = VerticalAlignment.Center;
            center.Children.Add(BuildSearch());

            StackPanel pillBar = new StackPanel();
            pillBar.Orientation = Orientation.Horizontal;
            pillBar.VerticalAlignment = VerticalAlignment.Center;
            pillBar.Margin = new Thickness(12, 0, 0, 0);
            pillBar.Children.Add(MakePill(ViewFilter.All, "全部"));
            pillBar.Children.Add(MakePill(ViewFilter.Text, "文本"));
            pillBar.Children.Add(MakePill(ViewFilter.Image, "图片"));
            pillBar.Children.Add(MakePill(ViewFilter.Files, "文件"));
            pillBar.Children.Add(MakePill(ViewFilter.Pinned, "收藏"));
            center.Children.Add(pillBar);

            Grid.SetColumn(center, 1);
            grid.Children.Add(center);

            StackPanel tools = new StackPanel();
            tools.Orientation = Orientation.Horizontal;
            tools.VerticalAlignment = VerticalAlignment.Center;
            tools.HorizontalAlignment = HorizontalAlignment.Right;

            Border viewButton = Ui.IconButton(Theme.GlyphCards, "切换列表视图", ToggleViewMode, 34);
            viewGlyph = (TextBlock)viewButton.Child;
            tools.Children.Add(viewButton);
            tools.Children.Add(Ui.IconButton(Theme.GlyphMenu, "更多操作", OpenMainMenu, 34));
            tools.Children.Add(Ui.IconButton(Theme.GlyphSettings, "设置", OpenMainMenu, 34));

            Grid.SetColumn(tools, 2);
            grid.Children.Add(tools);

            header.Child = grid;
            return header;
        }

        private UIElement BuildSearch()
        {
            Border box = new Border();
            box.Width = 300;
            box.Height = 34;
            box.CornerRadius = new CornerRadius(17);
            box.Background = Theme.B("F1F1F5");

            Grid grid = new Grid();
            grid.Margin = new Thickness(13, 0, 12, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());

            TextBlock icon = Ui.Glyph(Theme.GlyphSearch, 14, Theme.B("8E8E97"));
            icon.Margin = new Thickness(0, 0, 8, 0);
            grid.Children.Add(icon);

            search = new TextBox();
            search.BorderThickness = new Thickness(0);
            search.Background = Brushes.Transparent;
            search.FontSize = 12.5;
            search.Foreground = Theme.B("222226");
            search.CaretBrush = Theme.B("3A3A40");
            search.VerticalContentAlignment = VerticalAlignment.Center;
            search.SelectionBrush = Theme.BA("F3A93C", 0.35);
            Grid.SetColumn(search, 1);
            search.TextChanged += delegate
            {
                string q = search.Text.Trim();
                if (q == query) return;
                query = q;
                placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                selected = 0;
                if (IsVisible) RefreshView(true);
            };
            grid.Children.Add(search);

            placeholder = Ui.Text("搜索", 12.5, Theme.B("9C9CA4"));
            placeholder.IsHitTestVisible = false;
            Grid.SetColumn(placeholder, 1);
            grid.Children.Add(placeholder);

            box.Child = grid;
            return box;
        }

        private Border MakePill(ViewFilter kind, string label)
        {
            TextBlock text = Ui.Text(label, 12, Brushes.White, FontWeights.SemiBold);
            text.HorizontalAlignment = HorizontalAlignment.Center;
            text.TextTrimming = TextTrimming.None;

            Border pill = new Border();
            pill.Height = 30;
            pill.CornerRadius = new CornerRadius(15);
            pill.Padding = new Thickness(14, 0, 14, 0);
            pill.Margin = new Thickness(4, 0, 0, 0);
            pill.Background = new SolidColorBrush(PillColor(kind));
            pill.Child = text;
            pill.Cursor = Cursors.Hand;
            pill.VerticalAlignment = VerticalAlignment.Center;

            pill.MouseLeftButtonUp += delegate
            {
                filter = kind;
                selected = 0;
                UpdatePills();
                RefreshView(true);
                search.Focus();
            };

            pills[kind] = pill;
            pillTexts[kind] = text;
            return pill;
        }

        private UIElement BuildBody()
        {
            Grid host = new Grid();
            host.Background = Theme.BodyBg;
            Grid.SetRow(host, 1);

            scroll = new ScrollViewer();
            scroll.HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            scroll.PreviewMouseWheel += OnWheel;
            scroll.ScrollChanged += delegate { SyncViewport(); };
            scroll.SizeChanged += delegate { SyncViewport(); };
            host.Children.Add(scroll);

            itemsPanel = new VirtualizingStrip();
            itemsPanel.Margin = new Thickness(16, 14, 16, 8);
            scroll.Content = itemsPanel;

            emptyState = BuildEmptyState();
            emptyState.Visibility = Visibility.Collapsed;
            host.Children.Add(emptyState);

            return host;
        }

        private Border BuildEmptyState()
        {
            StackPanel stack = new StackPanel();
            stack.HorizontalAlignment = HorizontalAlignment.Center;
            stack.VerticalAlignment = VerticalAlignment.Center;

            TextBlock icon = Ui.Glyph(Theme.GlyphClipboard, 34, Theme.B("C9C9D3"));
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(icon);

            emptyTitle = Ui.Text("暂无剪贴记录", 13, Theme.B("77777F"));
            emptyTitle.HorizontalAlignment = HorizontalAlignment.Center;
            emptyTitle.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(emptyTitle);

            emptyHint = Ui.Text("复制文字、图片或文件后会自动出现在这里", 11.5, Theme.B("A6A6AE"));
            emptyHint.HorizontalAlignment = HorizontalAlignment.Center;
            emptyHint.Margin = new Thickness(0, 4, 0, 0);
            stack.Children.Add(emptyHint);

            Border border = new Border();
            border.Background = Brushes.Transparent;
            border.Child = stack;
            border.VerticalAlignment = VerticalAlignment.Stretch;
            return border;
        }

        private UIElement BuildFooter()
        {
            Border footer = new Border();
            footer.Background = Brushes.White;
            footer.CornerRadius = new CornerRadius(0);
            footer.BorderBrush = Theme.B("EFEFF2");
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            Grid.SetRow(footer, 2);

            Grid grid = new Grid();
            grid.Margin = new Thickness(18, 0, 18, 0);
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;
            System.Windows.Shapes.Ellipse dot = new System.Windows.Shapes.Ellipse();
            dot.Width = 7;
            dot.Height = 7;
            dot.Fill = Theme.B("57C271");
            dot.Margin = new Thickness(0, 0, 8, 0);
            left.Children.Add(dot);
            statusText = Ui.Text("本地离线", 11.5, Theme.B("8A8A92"));
            left.Children.Add(statusText);
            grid.Children.Add(left);

            TextBlock hints = Ui.Text("回车复制 · 方向键切换 · Ctrl+D 收藏 · Esc 关闭", 11.5, Theme.B("9A9AA3"));
            hints.HorizontalAlignment = HorizontalAlignment.Right;
            hints.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(hints, 1);
            grid.Children.Add(hints);

            footer.Child = grid;
            return footer;
        }

        private void BuildResizeGrip(Grid root)
        {
            grip = new Border();
            grip.Height = 6;
            grip.Background = Brushes.Transparent;
            grip.HorizontalAlignment = HorizontalAlignment.Stretch;
            grip.VerticalAlignment = VerticalAlignment.Top;
            grip.Cursor = Cursors.SizeNS;
            grip.ToolTip = "拖动调节面板高度，双击恢复默认高度";
            Grid.SetRow(grip, 0);
            Panel.SetZIndex(grip, 100);

            Border pill = new Border();
            pill.Width = 38;
            pill.Height = 3;
            pill.CornerRadius = new CornerRadius(1.5);
            pill.Background = Theme.B("D9D9E0");
            pill.HorizontalAlignment = HorizontalAlignment.Center;
            pill.VerticalAlignment = VerticalAlignment.Top;
            pill.Margin = new Thickness(0, 2, 0, 0);
            pill.IsHitTestVisible = false;
            grip.Child = pill;

            grip.MouseEnter += delegate { pill.Background = Theme.B("C3C3CE"); };
            grip.MouseLeave += delegate { pill.Background = Theme.B("D9D9E0"); };
            grip.MouseLeftButtonDown += OnGripDown;
            grip.MouseMove += OnGripMove;
            grip.MouseLeftButtonUp += OnGripUp;
            grip.LostMouseCapture += delegate
            {
                if (resizing)
                {
                    resizing = false;
                    if (resizeOverlay != null) resizeOverlay.Visibility = Visibility.Collapsed;
                    SavePanelHeight(Height);
                }
            };
            root.Children.Add(grip);

            resizeOverlay = new Canvas();
            resizeOverlay.IsHitTestVisible = false;
            resizeOverlay.Visibility = Visibility.Collapsed;
            Grid.SetRowSpan(resizeOverlay, 3);
            Panel.SetZIndex(resizeOverlay, 90);
            root.Children.Add(resizeOverlay);

            guideLine = new System.Windows.Shapes.Line();
            guideLine.Stroke = Theme.B("EF6C8C");
            guideLine.StrokeThickness = 1.2;
            guideLine.StrokeDashArray = new DoubleCollection { 5, 3 };
            guideLine.Opacity = 0.9;
            guideLine.Visibility = Visibility.Collapsed;
            Canvas.SetLeft(guideLine, 0);
            Canvas.SetTop(guideLine, 0);
            resizeOverlay.Children.Add(guideLine);

            guideBadge = new Border();
            guideBadge.Background = Brushes.White;
            guideBadge.BorderBrush = Theme.B("F1AFC1");
            guideBadge.BorderThickness = new Thickness(1);
            guideBadge.CornerRadius = new CornerRadius(10);
            guideBadge.Padding = new Thickness(9, 3, 9, 3);
            guideText = Ui.Text("", 10.5, Theme.B("D9577A"));
            guideBadge.Child = guideText;
            resizeOverlay.Children.Add(guideBadge);

            guideTimer = new DispatcherTimer();
            guideTimer.Interval = TimeSpan.FromMilliseconds(1100);
            guideTimer.Tick += delegate
            {
                guideTimer.Stop();
                if (!resizing) resizeOverlay.Visibility = Visibility.Collapsed;
            };
        }

        private void OnGripDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ResetPanelHeight(true);
                e.Handled = true;
                return;
            }

            resizing = true;
            guideTimer.Stop();
            resizeStartScreenY = System.Windows.Forms.Cursor.Position.Y / dpiScale;
            resizeStartHeight = Height;
            grip.CaptureMouse();
            ShowGuide();
            e.Handled = true;
        }

        private void OnGripMove(object sender, MouseEventArgs e)
        {
            if (!resizing) return;
            double y = System.Windows.Forms.Cursor.Position.Y / dpiScale;
            ApplyPanelHeight(resizeStartHeight + resizeStartScreenY - y);
            UpdateGuide();
        }

        private void OnGripUp(object sender, MouseButtonEventArgs e)
        {
            if (!resizing) return;
            resizing = false;
            grip.ReleaseMouseCapture();
            resizeOverlay.Visibility = Visibility.Collapsed;
            SavePanelHeight(Height);
            e.Handled = true;
        }

        public void ResetPanelHeight()
        {
            ResetPanelHeight(true);
        }

        private void ResetPanelHeight(bool flash)
        {
            resizing = false;
            if (grip != null && grip.IsMouseCaptured) grip.ReleaseMouseCapture();

            double target = defaultPanelHeight;
            if (target <= 0) target = ClampHeight(DefaultHeightRatio * workHeight);
            ApplyPanelHeight(target);

            if (store != null)
            {
                store.PanelRatio = 0;
                store.SaveSoon();
            }

            if (flash && resizeOverlay != null)
            {
                ShowGuide();
                guideTimer.Stop();
                guideTimer.Start();
            }
            else if (resizeOverlay != null)
            {
                resizeOverlay.Visibility = Visibility.Collapsed;
            }
        }

        private void ShowGuide()
        {
            if (resizeOverlay == null) return;
            resizeOverlay.Visibility = Visibility.Visible;
            UpdateGuide();
        }

        private void UpdateGuide()
        {
            if (resizeOverlay == null || guideLine == null) return;

            double def = defaultPanelHeight;
            double current = Height;
            double y = current - def;
            bool lineVisible = y >= 16 && y <= current - 14;

            guideLine.Visibility = lineVisible ? Visibility.Visible : Visibility.Collapsed;
            if (lineVisible)
            {
                guideLine.X1 = 12;
                guideLine.X2 = Math.Max(12, Width - 12);
                guideLine.Y1 = y;
                guideLine.Y2 = y;
            }

            string text;
            if (Math.Abs(current - def) < 1.5)
            {
                text = "默认高度 " + ((int)Math.Round(def)) + "px（当前）";
            }
            else if (current < def)
            {
                text = "默认高度 " + ((int)Math.Round(def)) + "px · 向上拖动";
            }
            else
            {
                text = "默认高度 " + ((int)Math.Round(def)) + "px · 当前 " + ((int)Math.Round(current)) + "px";
            }
            guideText.Text = text;

            guideBadge.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = guideBadge.DesiredSize;
            double bx = Math.Max(12, (Width - size.Width) / 2);
            double by = lineVisible ? y + 6 : 10;
            if (by + size.Height > current - 6) by = Math.Max(10, y - size.Height - 6);
            Canvas.SetLeft(guideBadge, bx);
            Canvas.SetTop(guideBadge, by);
        }

        private void ApplyPanelHeight(double h)
        {
            double target = ClampHeight(h);
            Height = target;
            Top = workTop + workHeight - target;
            ApplyCardSize();
        }

        private void ApplyCardSize()
        {
            double cardH = Math.Max(150, Height - 98);
            double cardW = Math.Max(190, Math.Round(cardH * (240.0 / 286.0)));
            if (cardW > 430) cardW = 430;
            currentCardHeight = cardH;
            currentCardWidth = cardW;

            if (itemsPanel != null)
            {
                if (listMode) itemsPanel.SetMetrics(false, 0, 54, 6);
                else itemsPanel.SetMetrics(true, cardW, cardH, 10);
            }
        }

        private void SavePanelHeight(double h)
        {
            if (store == null || workHeight <= 0) return;
            double ratio = h / workHeight;
            if (Math.Abs(h - defaultPanelHeight) < 2) ratio = 0;
            store.PanelRatio = ratio;
            store.SaveSoon();
        }

        private double ClampHeight(double h)
        {
            if (workHeight <= 0) return 392;

            double max = Math.Min(workHeight - 40, 680);
            if (max < 300) max = Math.Max(240, workHeight - 20);
            double min = Math.Min(300, max);
            if (h < min) h = min;
            if (h > max) h = max;
            return Math.Round(h);
        }

        private Color PillColor(ViewFilter f)
        {
            switch (f)
            {
                case ViewFilter.Text: return Theme.C("86C98D");
                case ViewFilter.Image: return Theme.C("F0B45C");
                case ViewFilter.Files: return Theme.C("7FB8E8");
                case ViewFilter.Pinned: return Theme.C("B58BE8");
                default: return Theme.C("EF6C8C");
            }
        }

        private void UpdatePills()
        {
            foreach (KeyValuePair<ViewFilter, Border> pair in pills)
            {
                Color c = PillColor(pair.Key);
                bool active = pair.Key == filter;
                Border pill = pair.Value;
                pill.Background = new SolidColorBrush(active ? c : Theme.Mix(c, Colors.White, 0.28));
                if (active)
                {
                    DropShadowEffect e = new DropShadowEffect();
                    e.BlurRadius = 12;
                    e.ShadowDepth = 2;
                    e.Opacity = 0.35;
                    e.Color = c;
                    pill.Effect = e;
                    pill.Opacity = 1.0;
                }
                else
                {
                    pill.Effect = null;
                    pill.Opacity = 0.92;
                }
            }
        }

        private void ToggleViewMode()
        {
            listMode = !listMode;
            viewGlyph.Text = listMode ? Theme.GlyphCards : Theme.GlyphList;
            selected = 0;
            RefreshView(true);
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if (listMode)
            {
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta * 0.8);
            }
            else
            {
                scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta * 0.8);
            }
            e.Handled = true;
        }

        private void RefreshView()
        {
            RefreshView(false);
        }

        private void RefreshView(bool resetPosition)
        {
            bool needBuild = renderedRevision != store.Revision
                || renderedFilter != filter
                || !string.Equals(renderedQuery, query, StringComparison.Ordinal)
                || renderedListMode != listMode;

            double keepH = scroll.HorizontalOffset;
            double keepV = scroll.VerticalOffset;

            if (needBuild)
            {
                PopulateView();

                if (view.Count == 0) selected = 0;
                else if (selected >= view.Count) selected = view.Count - 1;
                else if (selected < 0) selected = 0;

                itemsPanel.Margin = listMode
                    ? new Thickness(12, 10, 12, 10)
                    : new Thickness(16, 14, 16, 8);
                ApplyCardSize();
                itemsPanel.SetItems(view.Count, delegate(int i)
                {
                    ViewEntry entry = view[i];
                    if (listMode) return new ClipRow(entry.Item, i, entry.IsRecentPin, RowActivate, RowCopy, RowContext);
                    return new ClipCard(entry.Item, i, entry.IsRecentPin, CardActivate, CardCopy, CardContext);
                });

                renderedRevision = store.Revision;
                renderedFilter = filter;
                renderedQuery = query;
                renderedListMode = listMode;

                if (!resetPosition)
                {
                    scroll.ScrollToHorizontalOffset(keepH);
                    scroll.ScrollToVerticalOffset(keepV);
                }
            }

            if (resetPosition)
            {
                scroll.ScrollToHorizontalOffset(0);
                scroll.ScrollToVerticalOffset(0);
            }

            bool empty = view.Count == 0;
            emptyState.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
            if (empty)
            {
                emptyTitle.Text = store.Items.Count == 0 ? "暂无剪贴记录" : "没有找到匹配的内容";
                emptyHint.Text = store.Items.Count == 0
                    ? "复制文字、图片或文件后会自动出现在这里"
                    : "试试其它关键词或分类";
            }

            ApplySelection();
            SyncViewport();
            UpdateStatus();
        }

        private void SyncViewport()
        {
            if (itemsPanel == null || scroll == null) return;
            if (listMode) itemsPanel.UpdateViewport(scroll.VerticalOffset, scroll.ViewportHeight);
            else itemsPanel.UpdateViewport(scroll.HorizontalOffset, scroll.ViewportWidth);
        }

        private void ApplySelection()
        {
            if (itemsPanel != null) itemsPanel.SetSelectedIndex(selected);
        }

        private void PopulateView()
        {
            view.Clear();

            bool showRecentShortcuts = store.CopyMode == CopyOrderMode.KeepAndPinTopCopy
                && query.Length == 0
                && store.RecentCopied.Count > 0;

            if (!showRecentShortcuts)
            {
                foreach (HistoryItem item in store.Items)
                {
                    if (Matches(item)) view.Add(new ViewEntry { Item = item, IsRecentPin = false });
                }
                return;
            }

            Dictionary<string, HistoryItem> byId = new Dictionary<string, HistoryItem>(StringComparer.Ordinal);
            foreach (HistoryItem item in store.Items) byId[item.Id] = item;

            DateTime newestRecentTime = store.RecentCopied[0].CopiedAt;
            int tailStart = 0;
            while (tailStart < store.Items.Count && store.Items[tailStart].Time > newestRecentTime)
            {
                tailStart++;
            }

            HashSet<string> prefixIds = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < tailStart; i++)
            {
                HistoryItem item = store.Items[i];
                prefixIds.Add(item.Id);
                if (Matches(item)) view.Add(new ViewEntry { Item = item, IsRecentPin = false });
            }

            List<HistoryItem> tail = new List<HistoryItem>();
            for (int i = tailStart; i < store.Items.Count; i++)
            {
                HistoryItem item = store.Items[i];
                if (Matches(item)) tail.Add(item);
            }

            List<HistoryItem> shortcuts = new List<HistoryItem>();
            foreach (RecentCopyEntry recent in store.RecentCopied)
            {
                if (prefixIds.Contains(recent.Id)) continue;
                HistoryItem item;
                if (!byId.TryGetValue(recent.Id, out item)) continue;
                if (!Matches(item)) continue;
                shortcuts.Add(item);
            }

            // Avoid rendering two identical cards immediately next to each other.
            if (shortcuts.Count > 0 && tail.Count > 0
                && string.Equals(shortcuts[shortcuts.Count - 1].Id, tail[0].Id, StringComparison.Ordinal))
            {
                shortcuts.RemoveAt(shortcuts.Count - 1);
            }

            foreach (HistoryItem item in shortcuts)
            {
                view.Add(new ViewEntry { Item = item, IsRecentPin = true });
            }
            foreach (HistoryItem item in tail)
            {
                view.Add(new ViewEntry { Item = item, IsRecentPin = false });
            }
        }

        private void ResetScroll()
        {
            scroll.ScrollToHorizontalOffset(0);
            scroll.ScrollToVerticalOffset(0);
            SyncViewport();
        }

        private bool Matches(HistoryItem item)
        {
            if (filter == ViewFilter.Pinned && !item.Pinned) return false;
            if (filter == ViewFilter.Text && item.Kind != ClipKind.Text && item.Kind != ClipKind.Rich) return false;
            if (filter == ViewFilter.Image && item.Kind != ClipKind.Image) return false;
            if (filter == ViewFilter.Files && item.Kind != ClipKind.Files) return false;
            if (query.Length == 0) return true;

            string hay = (item.Text ?? "") + "\n" + (item.SourceName ?? "") + "\n" + Theme.KindName(item.Kind);
            if (item.Files != null)
            {
                foreach (string f in item.Files) hay += "\n" + f;
            }
            return hay.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void UpdateSelection()
        {
            ApplySelection();
            ScrollSelectionIntoView();
        }

        private void ScrollSelectionIntoView()
        {
            if (view.Count == 0 || itemsPanel == null) return;

            int index = selected;
            if (index < 0) index = 0;
            if (index >= view.Count) index = view.Count - 1;

            double stride = itemsPanel.Stride;
            double start = index * stride;
            double viewport = listMode ? scroll.ViewportHeight : scroll.ViewportWidth;
            if (viewport <= 0) return;

            double offset = listMode ? scroll.VerticalOffset : scroll.HorizontalOffset;
            if (start < offset) offset = start;
            else if (start + stride > offset + viewport) offset = start + stride - viewport;
            else return;

            if (offset < 0) offset = 0;
            if (listMode) scroll.ScrollToVerticalOffset(offset);
            else scroll.ScrollToHorizontalOffset(offset);
        }

        private void UpdateStatus()
        {
            if (statusText == null) return;
            statusText.Text = "本地离线 · " + store.Items.Count + " 条 · " + Theme.FormatSize(store.TotalSize);
        }

        private void MoveSelection(int delta)
        {
            if (view.Count == 0) return;
            int next = selected + delta;
            if (next < 0) next = 0;
            if (next > view.Count - 1) next = view.Count - 1;
            selected = next;
            UpdateSelection();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            bool alt = (Keyboard.Modifiers & ModifierKeys.Alt) != 0;

            switch (e.Key)
            {
                case Key.Escape:
                    if (search.Text.Length > 0) search.Clear();
                    else HidePanel();
                    e.Handled = true;
                    return;

                case Key.Left:
                case Key.Up:
                    if (e.Key != Key.Up && search.Text.Length > 0) return;
                    MoveSelection(-1);
                    e.Handled = true;
                    return;

                case Key.Right:
                case Key.Down:
                    if (e.Key != Key.Down && search.Text.Length > 0) return;
                    MoveSelection(1);
                    e.Handled = true;
                    return;

                case Key.PageUp:
                    MoveSelection(-5);
                    e.Handled = true;
                    return;

                case Key.PageDown:
                    MoveSelection(5);
                    e.Handled = true;
                    return;

                case Key.Home:
                    if (search.Text.Length > 0) return;
                    selected = 0;
                    UpdateSelection();
                    e.Handled = true;
                    return;

                case Key.End:
                    if (search.Text.Length > 0) return;
                    selected = Math.Max(0, view.Count - 1);
                    UpdateSelection();
                    e.Handled = true;
                    return;

                case Key.Enter:
                    CopySelected(ctrl || shift || store.AutoPaste);
                    e.Handled = true;
                    return;

                case Key.Delete:
                    if (search.Text.Length > 0 && !ctrl) return;
                    DeleteSelected();
                    e.Handled = true;
                    return;

                case Key.D:
                    if (ctrl)
                    {
                        TogglePinSelected();
                        e.Handled = true;
                    }
                    return;

                case Key.F:
                    if (ctrl)
                    {
                        search.Focus();
                        search.SelectAll();
                        e.Handled = true;
                    }
                    return;
            }

            if (alt)
            {
                int digit = DigitOf(e.Key);
                if (digit > 0)
                {
                    if (digit <= view.Count)
                    {
                        selected = digit - 1;
                        UpdateSelection();
                        CopySelected(store.AutoPaste);
                    }
                    e.Handled = true;
                }
            }
        }

        private static int DigitOf(Key key)
        {
            if (key >= Key.D1 && key <= Key.D9) return key - Key.D0;
            if (key >= Key.NumPad1 && key <= Key.NumPad9) return key - Key.NumPad0;
            return 0;
        }

        private void CardActivate(ClipCard card, bool isRightClick)
        {
            selected = card.Index;
            UpdateSelection();
            search.Focus();
            if (!isRightClick) TrackCardClick(card.Item);
            else ResetClickTracking();
        }

        private void CardCopy(ClipCard card)
        {
            CopyItem(card.Item, store.AutoPaste);
        }

        private void CardContext(ClipCard card)
        {
            ShowItemMenu(card, card.Item);
        }

        private void RowActivate(ClipRow row, bool isRightClick)
        {
            selected = row.Index;
            UpdateSelection();
            search.Focus();
            if (!isRightClick) TrackCardClick(row.Item);
            else ResetClickTracking();
        }

        private void RowCopy(ClipRow row)
        {
            CopyItem(row.Item, store.AutoPaste);
        }

        private void RowContext(ClipRow row)
        {
            ShowItemMenu(row, row.Item);
        }

        /// <summary>
        /// Double-click detection that lives in the window instead of in a card.
        /// The virtualized strip may replace a card between the two clicks (for
        /// example when a fresh clipboard item arrives), and a per-card timer
        /// would then start from zero and swallow the copy. Tracking the item id
        /// here survives that rebuild.
        /// </summary>
        private void TrackCardClick(HistoryItem item)
        {
            if (item == null) return;

            DateTime now = DateTime.UtcNow;
            bool second = string.Equals(item.Id, clickItemId, StringComparison.Ordinal)
                && (now - clickAt).TotalMilliseconds <= Native.GetDoubleClickTime();

            clickItemId = second ? "" : item.Id;
            clickAt = second ? DateTime.MinValue : now;

            if (second) CopyItem(item, store.AutoPaste);
        }

        private void ResetClickTracking()
        {
            clickItemId = "";
            clickAt = DateTime.MinValue;
        }

        private void CopySelected(bool paste)
        {
            if (selected < 0 || selected >= view.Count) return;
            CopyItem(view[selected].Item, paste);
        }

        private void CopyItem(HistoryItem item, bool paste)
        {
            if (item == null) return;
            if (copyTimer != null) copyTimer.Stop();

            pendingCopy = item;
            pendingCopyPaste = paste;
            pendingCopyTries = 0;

            // Close first so the click always gets an instant reaction, even when
            // another program is holding the clipboard open for a moment. The
            // copy itself then retries in the background.
            HidePanel();
            RunCopyAttempt();
        }

        private void RunCopyAttempt()
        {
            if (pendingCopy == null) return;

            if (pendingCopyTries == 0 && !clip.PrepareCopy(pendingCopy))
            {
                HistoryItem failed = pendingCopy;
                string detail = clip.LastCopyError;
                FinishCopy(null, false);
                Logger.Debug("Copy", "PrepareCopy failed (" + failed.Kind + "): " + detail);
                if (Notify != null)
                {
                    Notify(string.IsNullOrEmpty(detail)
                        ? "复制失败：无法读取这条记录"
                        : "复制失败：" + detail);
                }
                return;
            }

            if (clip.TrySetClipboard())
            {
                bool paste = pendingCopyPaste;
                FinishCopy(pendingCopy, paste);
                return;
            }

            pendingCopyTries++;
            if (pendingCopyTries > 60)
            {
                string detail = clip.LastCopyError;
                FinishCopy(null, false);
                Logger.Debug("Copy", "TrySetClipboard failed after 60 retries: " + detail);
                if (Notify != null)
                {
                    Notify(string.IsNullOrEmpty(detail)
                        ? "复制失败：剪贴板正被其它程序占用，请稍后重试"
                        : "复制失败：" + detail);
                }
                return;
            }

            if (copyTimer == null)
            {
                copyTimer = new DispatcherTimer();
                copyTimer.Interval = TimeSpan.FromMilliseconds(50);
                copyTimer.Tick += delegate
                {
                    copyTimer.Stop();
                    RunCopyAttempt();
                };
            }
            copyTimer.Stop();
            copyTimer.Start();
        }

        private void FinishCopy(HistoryItem done, bool paste)
        {
            if (copyTimer != null) copyTimer.Stop();
            pendingCopy = null;
            pendingCopyPaste = false;
            clip.EndCopy();

            if (done != null)
            {
                bool addedRecentSlot;
                store.RecordInternalCopy(done.Id, out addedRecentSlot);
                if (addedRecentSlot && closedOnce && !closedHadQuery)
                {
                    double savedOffset = listMode ? closedOffsetV : closedOffsetH;
                    double stride = itemsPanel != null ? itemsPanel.Stride : 0;
                    if (savedOffset >= 1.0 && stride > 0)
                    {
                        if (listMode) closedOffsetV += stride;
                        else closedOffsetH += stride;
                        closedSelected += 1;
                    }
                }
                Logger.Debug("Copy", "Copied " + done.Kind + " (mode=" + store.CopyMode + ", addedSlot=" + addedRecentSlot + ")");
                if (paste) SchedulePaste();
            }
        }

        private void SchedulePaste()
        {
            IntPtr target = targetWindow;
            if (target == IntPtr.Zero || !Native.IsWindow(target)) return;

            DispatcherTimer activate = new DispatcherTimer();
            activate.Interval = TimeSpan.FromMilliseconds(80);
            activate.Tick += delegate
            {
                activate.Stop();
                Native.SetForegroundWindow(target);
                DispatcherTimer send = new DispatcherTimer();
                send.Interval = TimeSpan.FromMilliseconds(70);
                send.Tick += delegate
                {
                    send.Stop();
                    Native.SendCtrlV();
                };
                send.Start();
            };
            activate.Start();
        }

        private void DeleteSelected()
        {
            if (selected < 0 || selected >= view.Count) return;
            store.Remove(view[selected].Item.Id);
        }

        private void TogglePinSelected()
        {
            if (selected < 0 || selected >= view.Count) return;
            store.TogglePin(view[selected].Item.Id);
        }

        private void BuildMenu()
        {
            mainMenu = new ContextMenu();
            StyleMenu(mainMenu);

            copyMenu = MakeMenuItem("复制", "Enter", delegate { CopySelected(store.AutoPaste); });
            mainMenu.Items.Add(copyMenu);
            pasteMenu = MakeMenuItem("复制并粘贴", "Shift+Enter", delegate { CopySelected(true); });
            mainMenu.Items.Add(pasteMenu);
            pinMenu = MakeMenuItem("收藏", "Ctrl+D", delegate { TogglePinSelected(); });
            mainMenu.Items.Add(pinMenu);
            deleteMenu = MakeMenuItem("删除", "Delete", delegate { DeleteSelected(); });
            mainMenu.Items.Add(deleteMenu);
            mainMenu.Items.Add(new Separator());

            mainMenu.Items.Add(MakeMenuItem("清空全部记录", "", delegate { ConfirmClearAll(); }));
            mainMenu.Items.Add(MakeMenuItem("删除未收藏项", "", delegate { ConfirmClearUnpinned(); }));
            mainMenu.Items.Add(new Separator());

            autoPasteMenu = new MenuItem();
            autoPasteMenu.Header = "回车后自动粘贴";
            autoPasteMenu.IsCheckable = true;
            autoPasteMenu.Click += delegate
            {
                store.AutoPaste = autoPasteMenu.IsChecked;
                store.SaveSoon();
            };
            mainMenu.Items.Add(autoPasteMenu);

            autoStartMenu = new MenuItem();
            autoStartMenu.Header = "开机自动启动";
            autoStartMenu.IsCheckable = true;
            autoStartMenu.Click += delegate
            {
                SetAutoStart(autoStartMenu.IsChecked);
                autoStartMenu.IsChecked = IsAutoStartEnabled();
            };
            mainMenu.Items.Add(autoStartMenu);

            MenuItem copyModeMenu = new MenuItem();
            copyModeMenu.Header = "点击历史复制后";
            AddCopyModeItem(copyModeMenu, CopyOrderMode.KeepPosition, "保留原位（不改顺序）");
            AddCopyModeItem(copyModeMenu, CopyOrderMode.MoveToTop, "移到最前（不重录）");
            AddCopyModeItem(copyModeMenu, CopyOrderMode.KeepAndPinTopCopy, "原位保留 + 顶部快捷显示");
            mainMenu.Items.Add(copyModeMenu);

            fullScreenWidthMenu = new MenuItem();
            fullScreenWidthMenu.Header = "全屏宽显示（覆盖侧边栏）";
            fullScreenWidthMenu.IsCheckable = true;
            fullScreenWidthMenu.Click += delegate
            {
                store.FullScreenWidth = fullScreenWidthMenu.IsChecked;
                store.SaveSoon();
                PositionWindow();
                UpdateLayout();
                SyncViewport();
                if (IsVisible) Native.BringTopmost(hwnd);
            };
            mainMenu.Items.Add(fullScreenWidthMenu);

            debugLogMenu = new MenuItem();
            debugLogMenu.Header = "开启诊断日志";
            debugLogMenu.IsCheckable = true;
            debugLogMenu.Click += delegate
            {
                store.DebugLog = debugLogMenu.IsChecked;
                Logger.DebugEnabled = store.DebugLog;
                store.SaveSoon();
                if (store.DebugLog)
                {
                    Logger.Debug("App", "Diagnostic logging enabled by user");
                }
            };
            mainMenu.Items.Add(debugLogMenu);

            MenuItem maxMenu = new MenuItem();
            maxMenu.Header = "最多记录数";
            foreach (int value in new int[] { 100, 200, 500, 1000 })
            {
                MenuItem mi = new MenuItem();
                mi.Header = value + " 条";
                mi.IsCheckable = true;
                mi.Tag = value;
                mi.Click += delegate(object s, RoutedEventArgs e)
                {
                    MenuItem clicked = (MenuItem)s;
                    store.MaxItems = (int)clicked.Tag;
                    store.SaveSoon();
                    UpdateMenuState();
                    RefreshView();
                };
                maxItemsMenus[value] = mi;
                maxMenu.Items.Add(mi);
            }
            mainMenu.Items.Add(maxMenu);

            mainMenu.Items.Add(MakeMenuItem("恢复默认面板高度", "拖动顶部调节", delegate { ResetPanelHeight(); }));

            mainMenu.Items.Add(MakeMenuItem("打开数据文件夹", "", delegate { OpenDataFolder(); }));
            mainMenu.Items.Add(MakeMenuItem("关于剪贴板", "", delegate { ShowAbout(); }));
            mainMenu.Items.Add(new Separator());
            mainMenu.Items.Add(MakeMenuItem("退出", "", delegate { RequestExit(); }));

            mainMenu.Opened += delegate { UpdateMenuState(); };
            mainMenu.Closed += delegate
            {
                menuOpen = false;
                DeferHideIfInactive();
            };
        }

        private void AddCopyModeItem(MenuItem parent, CopyOrderMode mode, string label)
        {
            MenuItem mi = new MenuItem();
            mi.Header = label;
            mi.IsCheckable = true;
            mi.Tag = mode;
            mi.Click += delegate
            {
                store.CopyMode = mode;
                store.SaveSoon();
                UpdateMenuState();
                renderedRevision = -1;
                RefreshView();
            };
            copyModeMenus[mode] = mi;
            parent.Items.Add(mi);
        }

        private void DeferHideIfInactive()
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate
            {
                if (!IsActive && IsVisible && !menuOpen && !dialogOpen && !resizing)
                {
                    HidePanel();
                }
            }));
        }

        private MenuItem MakeMenuItem(string header, string gesture, Action action)
        {
            MenuItem item = new MenuItem();
            item.Header = header;
            if (!string.IsNullOrEmpty(gesture)) item.InputGestureText = gesture;
            item.Click += delegate
            {
                if (action != null) action();
            };
            return item;
        }

        private void StyleMenu(ContextMenu menu)
        {
            menu.FontFamily = Theme.UiFont;
            menu.FontSize = 12.5;
            menu.Background = Brushes.White;
            menu.BorderBrush = Theme.B("E4E4EA");
            menu.HasDropShadow = true;
            menu.Padding = new Thickness(3);
        }

        private void OpenMainMenu()
        {
            menuOpen = true;
            UpdateMenuState();
            mainMenu.PlacementTarget = (UIElement)Content;
            mainMenu.Placement = PlacementMode.MousePoint;
            mainMenu.IsOpen = true;
        }

        private void UpdateMenuState()
        {
            bool has = selected >= 0 && selected < view.Count;
            copyMenu.IsEnabled = has;
            pasteMenu.IsEnabled = has;
            pinMenu.IsEnabled = has;
            deleteMenu.IsEnabled = has;
            pinMenu.Header = has && view[selected].Item.Pinned ? "取消收藏" : "收藏";
            autoPasteMenu.IsChecked = store.AutoPaste;
            autoStartMenu.IsChecked = IsAutoStartEnabled();
            fullScreenWidthMenu.IsChecked = store.FullScreenWidth;
            debugLogMenu.IsChecked = store.DebugLog;
            foreach (KeyValuePair<CopyOrderMode, MenuItem> pair in copyModeMenus)
            {
                pair.Value.IsChecked = pair.Key == store.CopyMode;
            }
            foreach (KeyValuePair<int, MenuItem> pair in maxItemsMenus)
            {
                pair.Value.IsChecked = pair.Key == store.MaxItems;
            }
        }

        private void ShowItemMenu(FrameworkElement anchor, HistoryItem item)
        {
            ContextMenu menu = new ContextMenu();
            StyleMenu(menu);
            menu.Items.Add(MakeMenuItem("复制", "Enter", delegate { CopyItem(item, store.AutoPaste); }));
            menu.Items.Add(MakeMenuItem("复制并粘贴", "Shift+Enter", delegate { CopyItem(item, true); }));
            menu.Items.Add(new Separator());
            menu.Items.Add(MakeMenuItem("移到最前", "", delegate { store.MoveItemToTop(item.Id); }));
            menu.Items.Add(MakeMenuItem(item.Pinned ? "取消收藏" : "收藏", "Ctrl+D", delegate { store.TogglePin(item.Id); }));
            menu.Items.Add(MakeMenuItem("删除", "Delete", delegate { store.Remove(item.Id); }));
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.MousePoint;
            menuOpen = true;
            menu.Closed += delegate
            {
                menuOpen = false;
                DeferHideIfInactive();
            };
            menu.IsOpen = true;
        }

        private void ConfirmClearAll()
        {
            if (store.Items.Count == 0) return;
            MessageBoxResult r;
            dialogOpen = true;
            try
            {
                r = MessageBox.Show(this, "确定清空全部剪贴记录吗？", "剪贴板", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            }
            finally
            {
                dialogOpen = false;
            }
            if (r == MessageBoxResult.OK) store.ClearAll();
        }

        private void ConfirmClearUnpinned()
        {
            MessageBoxResult r;
            dialogOpen = true;
            try
            {
                r = MessageBox.Show(this, "删除所有未收藏的记录？", "剪贴板", MessageBoxButton.OKCancel, MessageBoxImage.Question);
            }
            finally
            {
                dialogOpen = false;
            }
            if (r == MessageBoxResult.OK) store.ClearUnpinned();
        }

        private void OpenDataFolder()
        {
            try
            {
                Process.Start("explorer.exe", "\"" + store.DataDir + "\"");
            }
            catch
            {
            }
        }

        private void ShowAbout()
        {
            dialogOpen = true;
            try
            {
                MessageBox.Show(this,
                    "剪贴板 1.0\n\n本地离线运行的剪贴板历史工具。\n不联网、不上传任何内容。\n\n数据目录：\n" + store.DataDir,
                    "关于剪贴板", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            finally
            {
                dialogOpen = false;
            }
        }

        public void RequestExit()
        {
            exiting = true;
            try
            {
                store.SaveNow();
            }
            catch
            {
            }
            try
            {
                if (hwnd != IntPtr.Zero)
                {
                    Native.RemoveClipboardFormatListener(hwnd);
                    Native.UnregisterHotKey(hwnd, 9001);
                    Native.UnregisterHotKey(hwnd, 9002);
                    Native.UnregisterHotKey(hwnd, 9003);
                }
            }
            catch
            {
            }
            Application.Current.Shutdown();
        }

        public void ShowPanel()
        {
            if (exiting) return;
            if (IsVisible)
            {
                HidePanel();
                return;
            }

            targetWindow = Native.GetForegroundWindow();
            if (!hotkeysDone) EnsureSourceReady();
            PositionWindow();
            UpdatePills();
            ResetClickTracking();

            // Include a copy that was made just before the hotkey. Otherwise the
            // panel shows the old list and rebuilds 130 ms later, often between
            // the two clicks of a double-click.
            clip.FlushPendingCapture(targetWindow);

            bool hasNew = !closedOnce
                || closedHadQuery
                || store.ExternalCaptureRevision != closedExternalRevision;

            // Rebuild only when the data/filter changed; otherwise the existing
            // cards are reused and the panel opens without any layout work.
            RefreshView(hasNew);

            // Run a layout pass before positioning so the scroll viewport and the
            // strip extent are known. Otherwise the restored offset is applied
            // only after the first paint, which could shift the cards right
            // between the two clicks of a double-click.
            UpdateLayout();
            SyncViewport();

            if (hasNew)
            {
                selected = 0;
                ApplySelection();
                ResetScroll();
            }
            else
            {
                RestoreClosedPosition();
            }
            SyncViewport();

            // No fade/slide: paint the finished panel in one go. Laying out
            // while still hidden also avoids the two visible repaints caused by
            // resizing the virtualized strip right after Show().
            Opacity = 1;
            Topmost = true;
            UpdateLayout();
            openedAt = DateTime.UtcNow;
            Show();
            Activate();
            Native.BringTopmost(hwnd);
            Native.ForceForeground(hwnd);
            search.Focus();
            search.SelectAll();
            StartOutsideWatch();
            StartForegroundRetry();
        }

        private void StartOutsideWatch()
        {
            if (outsideWatch == null)
            {
                outsideWatch = new DispatcherTimer();
                outsideWatch.Interval = TimeSpan.FromMilliseconds(70);
                outsideWatch.Tick += OnOutsideWatchTick;
            }
            outsideWatch.Stop();
            outsideWatch.Start();
        }

        private void StopOutsideWatch()
        {
            if (outsideWatch != null) outsideWatch.Stop();
        }

        private void OnOutsideWatchTick(object sender, EventArgs e)
        {
            if (!IsVisible)
            {
                StopOutsideWatch();
                return;
            }
            if (menuOpen || dialogOpen) return;
            if (resizing) return;
            if (hwnd == IntPtr.Zero) return;

            bool down = (Native.GetAsyncKeyState(0x01) & 0x8000) != 0
                     || (Native.GetAsyncKeyState(0x02) & 0x8000) != 0;
            if (!down) return;

            Native.POINT point;
            if (!Native.GetCursorPos(out point)) return;
            Native.RECT rect;
            if (!Native.GetWindowRect(hwnd, out rect)) return;
            if (point.X < rect.Left || point.X > rect.Right || point.Y < rect.Top || point.Y > rect.Bottom)
            {
                HidePanel();
            }
        }

        private void StartForegroundRetry()
        {
            if (foregroundRetry == null)
            {
                foregroundRetry = new DispatcherTimer();
                foregroundRetry.Interval = TimeSpan.FromMilliseconds(120);
                foregroundRetry.Tick += delegate
                {
                    foregroundAttempts++;
                    if (!IsVisible || menuOpen || dialogOpen || foregroundAttempts > 4)
                    {
                        foregroundRetry.Stop();
                        return;
                    }
                    if (Native.GetForegroundWindow() == hwnd)
                    {
                        foregroundRetry.Stop();
                        if (!IsActive) Activate();
                        search.Focus();
                        return;
                    }
                    Native.ForceForeground(hwnd);
                    search.Focus();
                };
            }
            foregroundAttempts = 0;
            foregroundRetry.Stop();
            foregroundRetry.Start();
        }

        private void EnsureSourceReady()
        {
            if (hwnd == IntPtr.Zero)
            {
                IntPtr handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero)
                {
                    WindowInteropHelper helper = new WindowInteropHelper(this);
                    handle = helper.EnsureHandle();
                }
                OnHandleReady(handle);
            }
        }

        public void InitializeBackground()
        {
            EnsureSourceReady();
            BeginPrewarm();
        }

        /// <summary>
        /// Decode the icons and thumbnails that the first screenful needs while
        /// the window is hidden, so the first hotkey press paints immediately.
        /// Runs at idle priority and a few items at a time, never blocking input.
        /// </summary>
        private void BeginPrewarm()
        {
            int index = 0;
            int limit = Math.Min(store.Items.Count, 40);
            Action warm = null;
            warm = delegate
            {
                int end = Math.Min(limit, index + 2);
                while (index < end && index < store.Items.Count)
                {
                    HistoryItem item = store.Items[index++];
                    try
                    {
                        if (item.Kind == ClipKind.Image) AppIcons.PrewarmThumb(item.ImagePath);
                        AppIcons.GetAppIcon(item.SourcePath);
                    }
                    catch
                    {
                    }
                }
                if (index < limit && index < store.Items.Count)
                {
                    Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, warm);
                }
            };
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, warm);
        }

        public void HidePanel()
        {
            if (!IsVisible) return;
            StopOutsideWatch();
            if (foregroundRetry != null) foregroundRetry.Stop();
            ResetClickTracking();

            // Remember where the user was. On the next open the panel returns to
            // this spot unless new external clipboard content arrived in the meantime.
            closedExternalRevision = store.ExternalCaptureRevision;
            closedOffsetH = scroll.HorizontalOffset;
            closedOffsetV = scroll.VerticalOffset;
            closedSelected = selected;
            closedHadQuery = query.Length > 0;
            closedOnce = true;

            Hide();

            if (search.Text.Length > 0) search.Text = "";
        }

        private void RestoreClosedPosition()
        {
            if (view.Count == 0)
            {
                selected = 0;
                ResetScroll();
                return;
            }

            int index = closedSelected;
            if (index < 0) index = 0;
            if (index >= view.Count) index = view.Count - 1;
            selected = index;

            ApplySelection();
            scroll.ScrollToHorizontalOffset(closedOffsetH);
            scroll.ScrollToVerticalOffset(closedOffsetV);
            SyncViewport();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            IntPtr handle = new WindowInteropHelper(this).Handle;
            OnHandleReady(handle);
        }

        private void OnHandleReady(IntPtr handle)
        {
            if (handle == IntPtr.Zero || hwnd == handle) return;
            hwnd = handle;
            hwndSource = HwndSource.FromHwnd(handle);
            if (hwndSource != null) hwndSource.AddHook(WndProc);
            Native.AddClipboardFormatListener(hwnd);
            RegisterHotkeys();

            try
            {
                int preference = 2;
                Native.DwmSetWindowAttribute(hwnd, 33, ref preference, sizeof(int));
            }
            catch
            {
            }
        }

        private void RegisterHotkeys()
        {
            if (hotkeysDone) return;
            hotkeysDone = true;
            List<string> ok = new List<string>();
            if (Native.RegisterHotkey(hwnd, 9001, Native.MOD_WIN, 0x56)) ok.Add("Win+V");
            if (Native.RegisterHotkey(hwnd, 9002, Native.MOD_CONTROL | Native.MOD_SHIFT, 0x56)) ok.Add("Ctrl+Shift+V");
            if (ok.Count == 0 && Native.RegisterHotkey(hwnd, 9003, Native.MOD_CONTROL | Native.MOD_ALT, 0x56)) ok.Add("Ctrl+Alt+V");

            StringBuilder sb = new StringBuilder();
            foreach (string s in ok)
            {
                if (sb.Length > 0) sb.Append(" / ");
                sb.Append(s);
            }
            hotkeyText = sb.ToString();
            if (HotkeyRegistered != null) HotkeyRegistered(hotkeyText);
        }

        private IntPtr WndProc(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Native.WM_CLIPBOARDUPDATE)
            {
                clip.ScheduleCapture(Native.GetForegroundWindow());
            }
            else if (msg == Native.WM_HOTKEY)
            {
                ShowPanel();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void PositionWindow()
        {
            dpiScale = 1.0;
            PresentationSource source = PresentationSource.FromVisual(this) ?? hwndSource;
            if (source != null && source.CompositionTarget != null)
            {
                dpiScale = source.CompositionTarget.TransformToDevice.M11;
                if (dpiScale <= 0) dpiScale = 1.0;
            }

            double left, top, width, height;
            Rect wa = SystemParameters.WorkArea;
            left = wa.Left;
            top = wa.Top;
            width = wa.Width;
            height = wa.Height;

            try
            {
                System.Windows.Forms.Screen screen = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);
                if (store != null && store.FullScreenWidth)
                {
                    left = screen.Bounds.Left / dpiScale;
                    width = screen.Bounds.Width / dpiScale;
                }
                else
                {
                    left = screen.WorkingArea.Left / dpiScale;
                    width = screen.WorkingArea.Width / dpiScale;
                }
                top = screen.WorkingArea.Top / dpiScale;
                height = (screen.WorkingArea.Bottom - screen.WorkingArea.Top) / dpiScale;
            }
            catch
            {
            }

            workLeft = left;
            workTop = top;
            workWidth = width;
            workHeight = height;

            defaultPanelHeight = ClampHeight(DefaultHeightRatio * height);

            double target = defaultPanelHeight;
            if (store != null && store.PanelRatio > 0.05 && store.PanelRatio < 0.95)
            {
                target = ClampHeight(store.PanelRatio * height);
            }

            Width = width;
            Height = target;
            Left = left;
            Top = top + height - target;
            ApplyCardSize();
        }

        public static bool IsAutoStartEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    if (key == null) return false;
                    object value = key.GetValue("ClipboardWin");
                    return value != null && value.ToString().IndexOf(ExePath(), StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetAutoStart(bool enabled)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (key == null) return;
                    if (enabled) key.SetValue("ClipboardWin", "\"" + ExePath() + "\" --silent");
                    else key.DeleteValue("ClipboardWin", false);
                }
            }
            catch
            {
            }
        }

        private static string ExePath()
        {
            try
            {
                return Process.GetCurrentProcess().MainModule.FileName;
            }
            catch
            {
                return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ClipboardWin.exe");
            }
        }
    }
}
