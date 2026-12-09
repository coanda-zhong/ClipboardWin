using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipboardWin
{
    internal class ClipCard : Border
    {
        public HistoryItem Item { get; private set; }
        public int Index { get; private set; }
        public bool IsRecentPin { get; private set; }

        private readonly Action<ClipCard, bool> activate;
        private readonly Action<ClipCard> copy;
        private readonly Action<ClipCard> context;
        private readonly Color accent;
        private bool selected;

        public ClipCard(HistoryItem item, int index, bool isRecentPin, Action<ClipCard, bool> activate, Action<ClipCard> copy, Action<ClipCard> context)
        {
            Item = item;
            Index = index;
            IsRecentPin = isRecentPin;
            this.activate = activate;
            this.copy = copy;
            this.context = context;
            accent = Theme.KindColor(item.Kind);

            Width = 240;
            Height = 286;
            CornerRadius = new CornerRadius(14);
            Background = Brushes.White;
            BorderBrush = Theme.B("EBEBEF");
            BorderThickness = new Thickness(1.5);
            Margin = new Thickness(5, 0, 5, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(46) });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
            Child = root;

            root.Children.Add(BuildHeader());
            root.Children.Add(BuildBody());
            root.Children.Add(BuildFooter());

            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                // Selection and double-click handling live in MainWindow so the
                // click survives the card being replaced by a view refresh.
                if (activate != null) activate(this, false);
            };
            MouseRightButtonUp += delegate(object s, MouseButtonEventArgs e)
            {
                if (activate != null) activate(this, true);
                if (context != null)
                {
                    e.Handled = true;
                    context(this);
                }
            };
            MouseEnter += delegate { UpdateChrome(true); };
            MouseLeave += delegate { UpdateChrome(false); };
        }

        private UIElement BuildHeader()
        {
            Border header = new Border();
            header.Background = new SolidColorBrush(accent);
            header.CornerRadius = new CornerRadius(13, 13, 0, 0);
            header.Padding = new Thickness(12, 6, 10, 6);
            Grid.SetRow(header, 0);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel left = new StackPanel();
            left.VerticalAlignment = VerticalAlignment.Center;
            TextBlock kind = Ui.Text(Theme.KindName(Item.Kind), 11.5, Brushes.White, FontWeights.SemiBold);
            kind.TextTrimming = TextTrimming.None;
            if (IsRecentPin)
            {
                StackPanel kindRow = new StackPanel();
                kindRow.Orientation = Orientation.Horizontal;
                kindRow.VerticalAlignment = VerticalAlignment.Center;
                kindRow.Children.Add(kind);

                Border recentTag = new Border();
                recentTag.Background = Theme.BA("FFFFFF", 0.24);
                recentTag.CornerRadius = new CornerRadius(6);
                recentTag.Padding = new Thickness(5, 0.5, 5, 1);
                recentTag.Margin = new Thickness(5, 0, 0, 0);
                recentTag.VerticalAlignment = VerticalAlignment.Center;
                TextBlock tagText = Ui.Text("刚用", 9.5, Brushes.White, FontWeights.SemiBold);
                tagText.TextTrimming = TextTrimming.None;
                recentTag.Child = tagText;
                kindRow.Children.Add(recentTag);
                left.Children.Add(kindRow);
            }
            else
            {
                left.Children.Add(kind);
            }
            TextBlock time = Ui.Text(Theme.Ago(Item.Time), 10, Theme.BA("FFFFFF", 0.85));
            time.Margin = new Thickness(0, 3, 0, 0);
            left.Children.Add(time);
            grid.Children.Add(left);

            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Center;
            right.HorizontalAlignment = HorizontalAlignment.Right;

            TextBlock app = Ui.Text(Item.SourceName, 10.5, Theme.BA("FFFFFF", 0.95));
            app.MaxWidth = Math.Min(200, Math.Max(44, Width - 112));
            app.Margin = new Thickness(0, 0, 6, 0);
            app.TextTrimming = TextTrimming.CharacterEllipsis;
            right.Children.Add(app);

            ImageSource icon = AppIcons.GetAppIcon(Item.SourcePath);
            if (icon != null)
            {
                Image img = new Image();
                img.Source = icon;
                img.Width = 18;
                img.Height = 18;
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                right.Children.Add(img);
            }
            else
            {
                Border fallback = new Border();
                fallback.Width = 18;
                fallback.Height = 18;
                fallback.CornerRadius = new CornerRadius(5);
                fallback.Background = Theme.BA("FFFFFF", 0.25);
                string letter = string.IsNullOrEmpty(Item.SourceName) ? "?" : Item.SourceName.Substring(0, 1).ToUpperInvariant();
                TextBlock lt = Ui.Text(letter, 9.5, Brushes.White, FontWeights.Bold);
                lt.HorizontalAlignment = HorizontalAlignment.Center;
                fallback.Child = lt;
                right.Children.Add(fallback);
            }

            Grid.SetColumn(right, 1);
            grid.Children.Add(right);
            header.Child = grid;
            return header;
        }

        private UIElement BuildBody()
        {
            Border body = new Border();
            body.Background = Brushes.White;
            body.Padding = new Thickness(11, 9, 11, 7);
            body.ClipToBounds = true;
            Grid.SetRow(body, 1);
            body.Child = BuildPreview();
            return body;
        }

        private UIElement BuildPreview()
        {
            switch (Item.Kind)
            {
                case ClipKind.Image:
                    {
                        Border holder = new Border();
                        holder.Height = 112;
                        holder.CornerRadius = new CornerRadius(8);
                        holder.Background = Theme.B("FAFAFB");
                        holder.Padding = new Thickness(3);

                        Grid thumbHost = new Grid();
                        TextBlock pending = Ui.Text("图片", 11.5, Theme.TextMuted);
                        pending.HorizontalAlignment = HorizontalAlignment.Center;
                        pending.VerticalAlignment = VerticalAlignment.Center;
                        thumbHost.Children.Add(pending);

                        Image img = new Image();
                        img.Stretch = Stretch.Uniform;
                        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                        thumbHost.Children.Add(img);
                        holder.Child = thumbHost;

                        // Never decode a full-size PNG on the UI thread here: the
                        // virtualizing strip creates cards while the user scrolls.
                        AppIcons.GetThumbAsync(Item.ImagePath, delegate(ImageSource source)
                        {
                            if (source != null)
                            {
                                img.Source = source;
                                pending.Visibility = Visibility.Collapsed;
                            }
                            else
                            {
                                pending.Text = "图片不可用";
                            }
                        });
                        return holder;
                    }

                case ClipKind.Files:
                    {
                        StackPanel stack = new StackPanel();
                        string[] files = Item.Files ?? new string[0];
                        int shown = Math.Min(3, files.Length);
                        for (int i = 0; i < shown; i++)
                        {
                            stack.Children.Add(BuildFileRow(files[i], i == 0));
                        }
                        if (files.Length > shown)
                        {
                            TextBlock more = Ui.Text("+ " + (files.Length - shown) + " 个文件", 10.5, Theme.TextMuted);
                            more.Margin = new Thickness(18, 4, 0, 0);
                            stack.Children.Add(more);
                        }
                        if (files.Length == 0)
                        {
                            stack.Children.Add(Ui.Text("文件不可用", 11.5, Theme.TextMuted));
                        }
                        return stack;
                    }

                default:
                    {
                        Border holder = new Border();
                        holder.Height = 112;
                        holder.ClipToBounds = true;
                        TextBlock text = new TextBlock();
                        text.Text = Theme.Preview(Item.Text, 260);
                        text.FontFamily = Theme.UiFont;
                        text.FontSize = 12.2;
                        text.LineHeight = 18.5;
                        text.Foreground = Theme.B("3B3B41");
                        text.TextWrapping = TextWrapping.Wrap;
                        text.TextTrimming = TextTrimming.CharacterEllipsis;
                        holder.Child = text;
                        return holder;
                    }
            }
        }

        private UIElement BuildFileRow(string path, bool first)
        {
            string name = path;
            try
            {
                string n = Path.GetFileName(path);
                if (!string.IsNullOrEmpty(n)) name = n;
            }
            catch
            {
            }

            DockPanel row = new DockPanel();
            row.Margin = new Thickness(0, first ? 1 : 6, 0, 0);
            TextBlock icon = Ui.Glyph(Theme.GlyphDoc, 13, Theme.B("6FA9DE"));
            icon.Margin = new Thickness(0, 0, 7, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);

            TextBlock label = Ui.Text(name, 11.5, Theme.B("3B3B41"));
            label.MaxWidth = Math.Max(60, Math.Min(260, Width - 60));
            label.ToolTip = path;
            row.Children.Add(label);
            return row;
        }

        private UIElement BuildFooter()
        {
            Border footer = new Border();
            footer.BorderBrush = Theme.B("F0F0F3");
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            footer.Padding = new Thickness(10, 0, 8, 0);
            Grid.SetRow(footer, 2);

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Border badge = new Border();
            badge.Width = 24;
            badge.Height = 24;
            badge.CornerRadius = new CornerRadius(8);
            badge.Background = new SolidColorBrush(Theme.KindSoft(Item.Kind));
            TextBlock num = Ui.Text(Index < 9 ? (Index + 1).ToString() : "·", 11.5, new SolidColorBrush(Theme.KindDeep(Item.Kind)), FontWeights.SemiBold);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            badge.Child = num;
            grid.Children.Add(badge);

            if (Item.Pinned)
            {
                TextBlock pin = Ui.Glyph(Theme.GlyphPin, 11, Theme.B("D8A33C"));
                pin.Margin = new Thickness(7, 0, 0, 0);
                pin.ToolTip = "已收藏";
                Grid.SetColumn(pin, 1);
                grid.Children.Add(pin);
            }

            TextBlock size = Ui.Text(FooterText(), 10.5, Theme.TextMuted);
            size.HorizontalAlignment = HorizontalAlignment.Right;
            size.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(size, 3);
            grid.Children.Add(size);

            Border copyBtn = Ui.IconButton(Theme.GlyphCopy, "复制", delegate
            {
                if (copy != null) copy(this);
            }, 26);
            Grid.SetColumn(copyBtn, 4);
            grid.Children.Add(copyBtn);

            footer.Child = grid;
            return footer;
        }

        private string FooterText()
        {
            switch (Item.Kind)
            {
                case ClipKind.Image:
                    return Theme.FormatSize(Item.Size);
                case ClipKind.Files:
                    return (Item.Files == null ? 0 : Item.Files.Length) + " 个文件";
                default:
                    return Item.CharCount + " 个字符";
            }
        }

        public void SetSelected(bool value)
        {
            selected = value;
            UpdateChrome(false);
        }

        private void UpdateChrome(bool hover)
        {
            if (selected)
            {
                BorderBrush = new SolidColorBrush(accent);
                BorderThickness = new Thickness(2);
                Effect = Theme.CardShadow(true, accent);
            }
            else
            {
                BorderBrush = hover ? Theme.B("D5D5DE") : Theme.B("EBEBEF");
                BorderThickness = new Thickness(1.5);
                // No per-card DropShadowEffect: blurring a dozen cards while the
                // strip is being wheel-scrolled is the main source of jank.
                Effect = null;
            }
        }
    }
}
