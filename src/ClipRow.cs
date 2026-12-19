using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace ClipboardWin
{
    internal class ClipRow : Border
    {
        public HistoryItem Item { get; private set; }
        public int Index { get; private set; }
        public bool IsRecentPin { get; private set; }

        private readonly Color accent;
        private readonly Action<ClipRow, bool> activate;
        private bool selected;

        public ClipRow(HistoryItem item, int index, bool isRecentPin, DateTime displayTime, Action<ClipRow, bool> activate, Action<ClipRow> copy, Action<ClipRow> editNote, Action<ClipRow> context)
        {
            Item = item;
            Index = index;
            IsRecentPin = isRecentPin;
            this.activate = activate;
            accent = Theme.KindColor(item.Kind);

            Height = 54;
            CornerRadius = new CornerRadius(10);
            Background = Brushes.White;
            BorderBrush = Theme.B("ECECF0");
            BorderThickness = new Thickness(1);
            Margin = new Thickness(2, 3, 2, 3);
            Cursor = Cursors.Hand;
            Padding = new Thickness(12, 0, 8, 0);
            SnapsToDevicePixels = true;

            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Child = grid;

            Border badge = new Border();
            badge.Width = 28;
            badge.Height = 28;
            badge.CornerRadius = new CornerRadius(8);
            badge.Background = new SolidColorBrush(Theme.KindSoft(item.Kind));
            badge.Margin = new Thickness(0, 0, 10, 0);
            TextBlock num = Ui.Text(index < 9 ? (index + 1).ToString() : "·", 11.5, new SolidColorBrush(Theme.KindDeep(item.Kind)), FontWeights.SemiBold);
            num.HorizontalAlignment = HorizontalAlignment.Center;
            badge.Child = num;
            grid.Children.Add(badge);

            StackPanel mid = new StackPanel();
            mid.VerticalAlignment = VerticalAlignment.Center;
            TextBlock title = Ui.Text(PreviewText(), 12.3, Theme.B("2A2A2F"), FontWeights.Normal);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.TextWrapping = TextWrapping.NoWrap;
            if (!string.IsNullOrWhiteSpace(item.Note)) title.ToolTip = item.Note;
            mid.Children.Add(title);
            string subtitleText = Theme.KindName(item.Kind);
            if (IsRecentPin) subtitleText += " · 刚用";
            if (item.Pinned) subtitleText += " · 已收藏";
            TextBlock subtitle = Ui.Text(subtitleText, 10, Theme.TextMuted);
            subtitle.Margin = new Thickness(0, 2, 0, 0);
            mid.Children.Add(subtitle);
            Grid.SetColumn(mid, 1);
            grid.Children.Add(mid);

            StackPanel appBox = new StackPanel();
            appBox.Orientation = Orientation.Horizontal;
            appBox.HorizontalAlignment = HorizontalAlignment.Right;
            appBox.Margin = new Thickness(8, 0, 8, 0);
            ImageSource appIcon = AppIcons.GetAppIcon(item.SourcePath);
            if (appIcon != null)
            {
                Image icon = new Image();
                icon.Source = appIcon;
                icon.Width = 14;
                icon.Height = 14;
                icon.Margin = new Thickness(0, 0, 5, 0);
                RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
                appBox.Children.Add(icon);
            }
            TextBlock app = Ui.Text(item.SourceName, 11, Theme.TextSecondary);
            app.TextTrimming = TextTrimming.CharacterEllipsis;
            appBox.Children.Add(app);
            Grid.SetColumn(appBox, 2);
            grid.Children.Add(appBox);

            TextBlock time = Ui.Text(Theme.Ago(displayTime), 10.5, Theme.TextMuted);
            time.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(time, 3);
            grid.Children.Add(time);

            TextBlock size = Ui.Text(FooterText(), 10.5, Theme.TextMuted);
            size.HorizontalAlignment = HorizontalAlignment.Right;
            size.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(size, 4);
            grid.Children.Add(size);

            bool hasNote = !string.IsNullOrWhiteSpace(item.Note);
            Border editBtn = Ui.IconButton(Theme.GlyphEdit, hasNote ? "编辑备注 (F2)" : "添加备注 (F2)", delegate
            {
                if (editNote != null) editNote(this);
            }, 24);
            editBtn.Margin = new Thickness(0, 0, 2, 0);
            if (hasNote)
            {
                TextBlock ebIcon = (TextBlock)editBtn.Child;
                ebIcon.Foreground = Theme.B("8B5FD3");
                editBtn.MouseLeave += delegate { ebIcon.Foreground = Theme.B("8B5FD3"); };
            }
            Grid.SetColumn(editBtn, 5);
            grid.Children.Add(editBtn);

            Border copyBtn = Ui.IconButton(Theme.GlyphCopy, "复制", delegate
            {
                if (copy != null) copy(this);
            }, 26);
            Grid.SetColumn(copyBtn, 6);
            grid.Children.Add(copyBtn);

            MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e)
            {
                // Selection and double-click handling live in MainWindow so the
                // click survives the row being replaced by a view refresh.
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
            MouseEnter += delegate
            {
                if (!selected) Background = Theme.B("FBFBFD");
            };
            MouseLeave += delegate
            {
                if (!selected) Background = Brushes.White;
            };
        }

        private string PreviewText()
        {
            string prefix = string.IsNullOrWhiteSpace(Item.Note) ? "" : "【" + Item.Note + "】 ";
            switch (Item.Kind)
            {
                case ClipKind.Files:
                    {
                        string[] files = Item.Files ?? new string[0];
                        if (files.Length == 0) return prefix + "文件";
                        System.Text.StringBuilder sb = new System.Text.StringBuilder();
                        for (int i = 0; i < files.Length && i < 3; i++)
                        {
                            if (i > 0) sb.Append("  ");
                            try { sb.Append(System.IO.Path.GetFileName(files[i])); }
                            catch { sb.Append(files[i]); }
                        }
                        if (files.Length > 3) sb.Append("  …");
                        return prefix + sb.ToString();
                    }
                case ClipKind.Image:
                    return prefix + "图片  " + Theme.Preview(Item.Text, 120);
                default:
                    return prefix + Theme.Preview(Item.Text, 300);
            }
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
                    return Item.CharCount + " 字符";
            }
        }

        public void SetSelected(bool value)
        {
            selected = value;
            if (value)
            {
                BorderBrush = new SolidColorBrush(accent);
                BorderThickness = new Thickness(1.5);
                Background = new SolidColorBrush(Theme.Mix(Colors.White, accent, 0.06));
            }
            else
            {
                BorderBrush = Theme.B("ECECF0");
                BorderThickness = new Thickness(1);
                Background = Brushes.White;
            }
        }
    }
}
