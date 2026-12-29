using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Mvlc.Controls;

/// <summary>固定单元格尺寸的虚拟化换行面板（缩略图墙用）：只创建可见区域的项容器，大目录不卡顿。</summary>
public sealed class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
{
    public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register(
        nameof(ItemWidth), typeof(double), typeof(VirtualizingWrapPanel),
        new FrameworkPropertyMetadata(120.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
        nameof(ItemHeight), typeof(double), typeof(VirtualizingWrapPanel),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double ItemWidth
    {
        get => (double)GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    public double ItemHeight
    {
        get => (double)GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    private Size _extent;
    private Size _viewport;
    private double _verticalOffset;
    private int _columns = 1;

    protected override Size MeasureOverride(Size availableSize)
    {
        var itemsControl = ItemsControl.GetItemsOwner(this);
        int itemCount = itemsControl?.Items.Count ?? 0;
        double iw = Math.Max(1, ItemWidth);
        double ih = Math.Max(1, ItemHeight);
        double viewportWidth = double.IsInfinity(availableSize.Width) ? iw : Math.Max(iw, availableSize.Width);
        _columns = Math.Max(1, (int)Math.Floor(viewportWidth / iw));
        int rows = (int)Math.Ceiling(itemCount / (double)_columns);
        var extent = new Size(_columns * iw, rows * ih);
        var viewport = new Size(viewportWidth, double.IsInfinity(availableSize.Height) ? extent.Height : availableSize.Height);
        UpdateScrollInfo(extent, viewport);

        int firstIndex = 0;
        int lastIndex = -1;
        if (itemCount > 0 && viewport.Height > 0)
        {
            int firstRow = Math.Max(0, (int)Math.Floor(_verticalOffset / ih));
            int lastRow = Math.Min(rows - 1, (int)Math.Ceiling((_verticalOffset + viewport.Height) / ih) - 1);
            firstIndex = firstRow * _columns;
            lastIndex = Math.Min(itemCount - 1, (lastRow + 1) * _columns - 1);
        }

        var generator = ItemContainerGenerator;
        if (itemCount > 0 && lastIndex >= firstIndex)
        {
            var startPos = generator.GeneratorPositionFromIndex(firstIndex);
            int childIndex = startPos.Offset == 0 ? startPos.Index : startPos.Index + 1;
            using (generator.StartAt(startPos, GeneratorDirection.Forward, true))
            {
                for (int i = firstIndex; i <= lastIndex; i++, childIndex++)
                {
                    var child = generator.GenerateNext(out bool isNewlyRealized) as UIElement;
                    if (child == null) continue;
                    if (isNewlyRealized)
                    {
                        if (childIndex >= InternalChildren.Count) AddInternalChild(child);
                        else InsertInternalChild(childIndex, child);
                        generator.PrepareItemContainer(child);
                    }
                    child.Measure(new Size(iw, ih));
                }
            }
        }
        CleanUpItems(firstIndex, lastIndex);
        return new Size(Math.Min(extent.Width, viewportWidth), Math.Min(extent.Height, viewport.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double iw = Math.Max(1, ItemWidth);
        double ih = Math.Max(1, ItemHeight);
        var generator = ItemContainerGenerator;
        for (int i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            int itemIndex = IndexFromContainer(child);
            if (itemIndex < 0) continue;
            int row = itemIndex / _columns;
            int col = itemIndex % _columns;
            child.Arrange(new Rect(col * iw, row * ih - _verticalOffset, iw, ih));
        }
        return finalSize;
    }

    private int IndexFromContainer(UIElement child)
    {
        var owner = ItemsControl.GetItemsOwner(this);
        return owner?.ItemContainerGenerator.IndexFromContainer(child) ?? -1;
    }

    private void CleanUpItems(int firstIndex, int lastIndex)
    {
        var generator = ItemContainerGenerator;
        for (int i = InternalChildren.Count - 1; i >= 0; i--)
        {
            var child = InternalChildren[i];
            int itemIndex = IndexFromContainer(child);
            if (itemIndex >= firstIndex && itemIndex <= lastIndex) continue;
            var pos = generator.GeneratorPositionFromIndex(itemIndex);
            if (pos.Offset == 0) generator.Remove(pos, 1);
            RemoveInternalChildRange(i, 1);
        }
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Remove:
            case NotifyCollectionChangedAction.Replace:
            case NotifyCollectionChangedAction.Move:
                RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                break;
            case NotifyCollectionChangedAction.Reset:
                RemoveInternalChildRange(0, InternalChildren.Count);
                break;
        }
        InvalidateMeasure();
    }

    protected override void BringIndexIntoView(int index)
    {
        if (index < 0) return;
        int row = index / Math.Max(1, _columns);
        double top = row * Math.Max(1, ItemHeight);
        double bottom = top + Math.Max(1, ItemHeight);
        if (top < _verticalOffset) SetVerticalOffset(top);
        else if (bottom > _verticalOffset + _viewport.Height) SetVerticalOffset(bottom - _viewport.Height);
    }

    // ================= IScrollInfo =================

    public bool CanVerticallyScroll { get; set; } = true;
    public bool CanHorizontallyScroll { get; set; }
    public double ExtentWidth => _extent.Width;
    public double ExtentHeight => _extent.Height;
    public double ViewportWidth => _viewport.Width;
    public double ViewportHeight => _viewport.Height;
    public double HorizontalOffset => 0;
    public double VerticalOffset => _verticalOffset;
    public ScrollViewer? ScrollOwner { get; set; }

    private void UpdateScrollInfo(Size extent, Size viewport)
    {
        bool changed = false;
        if (extent != _extent) { _extent = extent; changed = true; }
        if (viewport != _viewport) { _viewport = viewport; changed = true; }
        double max = Math.Max(0, _extent.Height - _viewport.Height);
        double y = Math.Clamp(_verticalOffset, 0, max);
        if (Math.Abs(y - _verticalOffset) > 0.01) { _verticalOffset = y; changed = true; }
        if (changed) ScrollOwner?.InvalidateScrollInfo();
    }

    public void LineUp() => SetVerticalOffset(_verticalOffset - Math.Max(16, ItemHeight * 0.25));
    public void LineDown() => SetVerticalOffset(_verticalOffset + Math.Max(16, ItemHeight * 0.25));
    public void PageUp() => SetVerticalOffset(_verticalOffset - _viewport.Height);
    public void PageDown() => SetVerticalOffset(_verticalOffset + _viewport.Height);
    public void MouseWheelUp() => SetVerticalOffset(_verticalOffset - Math.Max(16, ItemHeight * 0.5));
    public void MouseWheelDown() => SetVerticalOffset(_verticalOffset + Math.Max(16, ItemHeight * 0.5));
    public void LineLeft() { }
    public void LineRight() { }
    public void PageLeft() { }
    public void PageRight() { }
    public void MouseWheelLeft() { }
    public void MouseWheelRight() { }
    public void SetHorizontalOffset(double offset) { }

    public void SetVerticalOffset(double offset)
    {
        double max = Math.Max(0, _extent.Height - _viewport.Height);
        offset = Math.Clamp(offset, 0, max);
        if (Math.Abs(offset - _verticalOffset) < 0.01) return;
        _verticalOffset = offset;
        ScrollOwner?.InvalidateScrollInfo();
        InvalidateMeasure();
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        DependencyObject? current = visual;
        while (current != null)
        {
            if (current is UIElement ui && InternalChildren.Contains(ui)) break;
            current = VisualTreeHelper.GetParent(current);
        }
        if (current is UIElement child)
        {
            int idx = IndexFromContainer(child);
            if (idx >= 0)
            {
                int row = idx / Math.Max(1, _columns);
                double top = row * Math.Max(1, ItemHeight);
                double bottom = top + Math.Max(1, ItemHeight);
                if (top < _verticalOffset) SetVerticalOffset(top);
                else if (bottom > _verticalOffset + _viewport.Height) SetVerticalOffset(bottom - _viewport.Height);
            }
        }
        return rectangle;
    }
}
