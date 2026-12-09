using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace ClipboardWin
{
    /// <summary>
    /// Horizontal/vertical strip that only keeps the cards near the viewport alive.
    /// The scroll extent is computed from the item count, so a history of hundreds
    /// of entries costs the same as a dozen: opening and scrolling stay smooth.
    /// </summary>
    internal class VirtualizingStrip : Panel
    {
        private const int Buffer = 2;

        private readonly Dictionary<int, FrameworkElement> realized =
            new Dictionary<int, FrameworkElement>();

        private Func<int, FrameworkElement> factory;
        private int count;
        private bool horizontal = true;
        private double itemWidth = 240;
        private double itemHeight = 286;
        private double gap = 10;
        private double viewOffset;
        private double viewLength;
        private int selectedIndex = -1;

        public int Count
        {
            get { return count; }
        }

        public bool IsHorizontal
        {
            get { return horizontal; }
        }

        /// <summary>Slot size: item size plus the gap that follows it.</summary>
        public double Stride
        {
            get { return horizontal ? itemWidth + gap : itemHeight + gap; }
        }

        public void SetMetrics(bool horizontal, double itemWidth, double itemHeight, double gap)
        {
            bool changed = this.horizontal != horizontal
                || Math.Abs(this.itemWidth - itemWidth) > 0.01
                || Math.Abs(this.itemHeight - itemHeight) > 0.01
                || Math.Abs(this.gap - gap) > 0.01;

            this.horizontal = horizontal;
            this.itemWidth = Math.Max(1, itemWidth);
            this.itemHeight = Math.Max(1, itemHeight);
            this.gap = Math.Max(0, gap);

            if (!changed) return;

            foreach (KeyValuePair<int, FrameworkElement> pair in realized)
            {
                ApplyItemSize(pair.Value);
            }
            InvalidateMeasure();
            InvalidateArrange();
            Realize();
        }

        public void SetItems(int count, Func<int, FrameworkElement> factory)
        {
            this.count = Math.Max(0, count);
            this.factory = factory;
            this.selectedIndex = -1;
            this.viewOffset = 0;
            this.viewLength = 0;

            Children.Clear();
            realized.Clear();
            InvalidateMeasure();
            InvalidateArrange();
            Realize();
        }

        public void SetSelectedIndex(int index)
        {
            selectedIndex = index;
            foreach (KeyValuePair<int, FrameworkElement> pair in realized)
            {
                SetChildSelected(pair.Value, pair.Key == index);
            }
        }

        public void UpdateViewport(double offset, double length)
        {
            if (double.IsNaN(offset) || double.IsInfinity(offset) || offset < 0) offset = 0;
            if (double.IsNaN(length) || double.IsInfinity(length) || length < 0) length = 0;
            if (Math.Abs(offset - viewOffset) < 0.5 && Math.Abs(length - viewLength) < 0.5) return;

            viewOffset = offset;
            viewLength = length;
            Realize();
        }

        private void Realize()
        {
            if (factory == null || count <= 0)
            {
                if (Children.Count > 0)
                {
                    Children.Clear();
                    realized.Clear();
                }
                return;
            }

            double stride = Stride;
            double length = viewLength;
            if (length <= 0) length = horizontal ? 1600 : 800;

            int first = (int)Math.Floor(viewOffset / stride) - Buffer;
            int last = (int)Math.Ceiling((viewOffset + length) / stride) + Buffer;
            if (first < 0) first = 0;
            if (last >= count) last = count - 1;
            if (first > last)
            {
                first = 0;
                last = Math.Min(count - 1, Buffer * 2);
            }

            List<int> remove = null;
            foreach (int index in realized.Keys)
            {
                if (index < first || index > last)
                {
                    if (remove == null) remove = new List<int>();
                    remove.Add(index);
                }
            }
            if (remove != null)
            {
                foreach (int index in remove)
                {
                    FrameworkElement child = realized[index];
                    Children.Remove(child);
                    realized.Remove(index);
                }
            }

            for (int i = first; i <= last; i++)
            {
                if (realized.ContainsKey(i)) continue;

                FrameworkElement child = null;
                try
                {
                    child = factory(i);
                }
                catch
                {
                    child = null;
                }
                if (child == null) continue;

                ApplyItemSize(child);
                realized[i] = child;
                Children.Add(child);
                if (i == selectedIndex) SetChildSelected(child, true);
            }

            InvalidateMeasure();
            InvalidateArrange();
        }

        private void ApplyItemSize(FrameworkElement child)
        {
            if (horizontal)
            {
                child.Width = itemWidth;
                child.Height = itemHeight;
                child.HorizontalAlignment = HorizontalAlignment.Left;
            }
            else
            {
                child.Width = double.NaN;
                child.Height = itemHeight;
                child.HorizontalAlignment = HorizontalAlignment.Stretch;
            }
        }

        private static void SetChildSelected(FrameworkElement child, bool value)
        {
            ClipCard card = child as ClipCard;
            if (card != null)
            {
                card.SetSelected(value);
                return;
            }
            ClipRow row = child as ClipRow;
            if (row != null) row.SetSelected(value);
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            double width;
            double height;

            if (horizontal)
            {
                width = count * Stride;
                height = itemHeight;
                if (!double.IsInfinity(availableSize.Height) && availableSize.Height > height)
                {
                    height = availableSize.Height;
                }
            }
            else
            {
                width = double.IsInfinity(availableSize.Width)
                    ? Math.Max(itemWidth, 600)
                    : availableSize.Width;
                height = count * Stride;
            }

            Size slot = horizontal
                ? new Size(itemWidth, itemHeight)
                : new Size(double.IsInfinity(width) ? itemWidth : width, itemHeight);
            foreach (KeyValuePair<int, FrameworkElement> pair in realized)
            {
                pair.Value.Measure(slot);
            }

            return new Size(Math.Max(0, width), Math.Max(0, height));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            foreach (KeyValuePair<int, FrameworkElement> pair in realized)
            {
                Rect rect = horizontal
                    ? new Rect(pair.Key * Stride, 0, itemWidth + gap, itemHeight)
                    : new Rect(0, pair.Key * Stride, finalSize.Width, itemHeight + gap);
                pair.Value.Arrange(rect);
            }
            return finalSize;
        }
    }
}
