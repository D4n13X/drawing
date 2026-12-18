namespace Una.Drawing;

internal static partial class Layout
{
    /// <summary>
    /// Computes the sizes of the given node and its children.
    /// </summary>
    private static void ComputeSizes(Node node)
    {
        ComputeFixedAndFitSizes(node);
        if (!ComputeGrowingSizes(node)) {
            return; // No need to stabilize.
        }

        // Second pass to stabilize for text wrapping & overflow.
        ComputeFixedAndFitSizes(node);
        ComputeGrowingSizes(node);
    }

    private static void ComputeFixedAndFitSizes(Node node)
    {
        bool isHorizontal = node.ComputedStyle.Flow == Flow.Horizontal;

        // Use clearer names reflecting the final calculated dimension
        float childrenCalculatedWidth;
        float childrenCalculatedHeight;

        // Use temporary accumulators based on flow direction
        float mainAxisAccumulatedSize = 0;
        float crossAxisMaxSize        = 0;

        bool isAutoWidth  = node.ComputedStyle.Size.Width <= 0;
        bool isAutoHeight = node.ComputedStyle.Size.Height <= 0;

        float visibleChildCount = 0; // Needed for correct gap calculation

        foreach (Node child in node.ChildSnapshot) {
            if (child.IsDisposed || !child.ComputedStyle.IsVisible) continue;

            ComputeFixedAndFitSizes(child);

            if (child.ComputedStyle.Anchor == Anchor.AnchorPoint.None) continue;
            visibleChildCount++;

            float childOuterWidth  = child.OuterWidth;
            float childOuterHeight = child.OuterHeight;

            if (isHorizontal) {
                mainAxisAccumulatedSize += childOuterWidth;                              // Sum widths
                crossAxisMaxSize        =  MathF.Max(crossAxisMaxSize, childOuterHeight); // Max height
            } else {
                mainAxisAccumulatedSize += childOuterHeight;                            // Sum heights
                crossAxisMaxSize        =  MathF.Max(crossAxisMaxSize, childOuterWidth); // Max width
            }
        }

        mainAxisAccumulatedSize += (node.ComputedStyle.Gap > 0 && visibleChildCount > 1)
            ? (visibleChildCount - 1) * node.ComputedStyle.Gap
            : 0;

        if (isHorizontal) {
            childrenCalculatedWidth  = mainAxisAccumulatedSize; // Sum of Widths + Gaps from children.
            childrenCalculatedHeight = crossAxisMaxSize;        // Max Height from children.
        } else {
            childrenCalculatedWidth  = crossAxisMaxSize;        // Max Width from children.
            childrenCalculatedHeight = mainAxisAccumulatedSize; // Sum of Heights + Gaps from children.
        }

        Size textSize = node.ComputeContentSizeFromText();

        float outerW = node.ComputedStyle.Padding.HorizontalSize + node.ComputedStyle.Margin.HorizontalSize;
        float outerH = node.ComputedStyle.Padding.VerticalSize + node.ComputedStyle.Margin.VerticalSize;

        var finalContentWidth = isAutoWidth
            ? MathF.Max(childrenCalculatedWidth, textSize.Width + 2)
            : node.ComputedStyle.Size.Width - outerW;

        var finalContentHeight = isAutoHeight
            ? MathF.Max(childrenCalculatedHeight, textSize.Height)
            : node.ComputedStyle.Size.Height - outerH;

        if (node.ComputedStyle.MaxWidth is > 0) {
            finalContentWidth = MathF.Min(finalContentWidth, node.ComputedStyle.MaxWidth.Value);
        }

        UpdateSizes(node, MathF.Max(0, finalContentWidth), MathF.Max(0, finalContentHeight));
    }

    private static bool ComputeGrowingSizes(Node node)
    {
        Flow axis          = node.ComputedStyle.Flow;
        Flow crossAxis     = axis == Flow.Horizontal ? Flow.Vertical : Flow.Horizontal;
        bool mustStabilize = false;

        foreach (List<Node> children in node.AnchorToChildNodes.Values) {
            GrowChildrenAlongAxis(node, axis, children);
            GrowChildrenAlongCrossAxis(node, crossAxis, children);
        }

        foreach (Node child in node.ChildSnapshot) {
            if (ComputeGrowingSizes(child)) {
                mustStabilize = true;
            }
        }

        // Recompute text size only when the effective measurement width has changed.
        if (node.ComputedStyle.WordWrap || !node.ComputedStyle.TextOverflow) {
            Size newTextSize = node.ComputeContentSizeFromText();

            if ((node.ComputedStyle.AutoSize.Horizontal == AutoSize.Fit && node.ComputedStyle.Size.Width == 0 &&
                 Math.Abs(newTextSize.Width - node.Bounds.ContentSize.Width) > 0.9f) ||
                (node.ComputedStyle.AutoSize.Vertical == AutoSize.Fit && node.ComputedStyle.Size.Height == 0 &&
                 Math.Abs(newTextSize.Height - node.Bounds.ContentSize.Height) > 0.9f)
            ) {
                return true;
            }
        }

        return mustStabilize;
    }

    private static void GrowChildrenAlongAxis(Node node, Flow axis, List<Node> children)
    {
        bool horizontal         = axis == Flow.Horizontal;
        float parentContentSize = horizontal ? node.Bounds.ContentSize.Width : node.Bounds.ContentSize.Height;
        float gap               = node.ComputedStyle.Gap;
        int growCount           = 0;
        int visibleChildCount   = 0;
        double fixedSize        = 0;
        foreach (Node child in children) {
            if (child.IsDisposed || !child.ComputedStyle.IsVisible) continue;
            if (!child.ComputedStyle.Anchor.IsNone) visibleChildCount++;
            var auto = child.ComputedStyle.AutoSize;
            if ((horizontal ? auto.Horizontal : auto.Vertical) == AutoSize.Grow) growCount++;
            else fixedSize += horizontal ? child.OuterWidth : child.OuterHeight;
        }
        if (growCount == 0) return;
        float nonGrowableSize = (float)fixedSize;
        float totalGapSize    = children.Count > 1 ? gap * (visibleChildCount - 1) : 0;

        // Total space the growable items should collectively occupy.
        float availableSizeForGrowableGroup = parentContentSize - nonGrowableSize - totalGapSize;
        availableSizeForGrowableGroup = MathF.Max(0, availableSizeForGrowableGroup);

        // Distribute available size.
        float baseTargetOuterSize = availableSizeForGrowableGroup / growCount;
        float remainderSize       = availableSizeForGrowableGroup % growCount;

        foreach (Node child in children) {
            if (child.IsDisposed || !child.ComputedStyle.IsVisible) continue;
            var auto = child.ComputedStyle.AutoSize;
            if ((horizontal ? auto.Horizontal : auto.Vertical) != AutoSize.Grow) continue;

            bool detached = child.ComputedStyle.Anchor.IsNone;
            float target = detached ? availableSizeForGrowableGroup : baseTargetOuterSize + (remainderSize > 0 ? 1 : 0);
            var padding = child.ComputedStyle.Padding;
            var margin = child.ComputedStyle.Margin;
            float edges = horizontal ? padding.HorizontalSize + margin.HorizontalSize
                                     : padding.VerticalSize + margin.VerticalSize;
            float content = MathF.Max(0, target - edges);
            UpdateSizes(child, horizontal ? content : child.Bounds.ContentSize.Width,
                               horizontal ? child.Bounds.ContentSize.Height : content);
            if (!detached && remainderSize > 0) remainderSize--;
        }
    }

    // Keep previously published Size objects intact for consumers comparing prior bounds.
    private static void UpdateSizes(Node node, float contentWidth, float contentHeight)
    {
        var bounds = node.Bounds;
        if (bounds.ContentSize.Width != contentWidth || bounds.ContentSize.Height != contentHeight) {
            bounds.ContentSize = new(contentWidth, contentHeight);
        }

        float paddingWidth  = contentWidth + node.ComputedStyle.Padding.HorizontalSize;
        float paddingHeight = contentHeight + node.ComputedStyle.Padding.VerticalSize;
        if (bounds.PaddingSize.Width != paddingWidth || bounds.PaddingSize.Height != paddingHeight) {
            bounds.PaddingSize = new(paddingWidth, paddingHeight);
        }

        float marginWidth  = paddingWidth + node.ComputedStyle.Margin.HorizontalSize;
        float marginHeight = paddingHeight + node.ComputedStyle.Margin.VerticalSize;
        if (bounds.MarginSize.Width != marginWidth || bounds.MarginSize.Height != marginHeight) {
            bounds.MarginSize = new(marginWidth, marginHeight);
        }
    }

    private static void GrowChildrenAlongCrossAxis(Node node, Flow axisToStretch, List<Node> children)
    {
        float parentContentSize = (axisToStretch == Flow.Horizontal)
            ? node.Bounds.ContentSize.Width
            : node.Bounds.ContentSize.Height;

        Func<Node, bool>           shouldStretchChild;
        Func<ComputedStyle, float> getPaddingSize;
        Func<ComputedStyle, float> getMarginSize;

        if (axisToStretch == Flow.Horizontal) {
            shouldStretchChild = n =>
                n.ComputedStyle.AutoSize.Horizontal is AutoSize.Grow && n.ComputedStyle.Size.Width <= 0;
            getPaddingSize = cs => cs.Padding.HorizontalSize;
            getMarginSize  = cs => cs.Margin.HorizontalSize;
        } else {
            shouldStretchChild = n =>
                n.ComputedStyle.AutoSize.Vertical is AutoSize.Grow && n.ComputedStyle.Size.Height <= 0;
            getPaddingSize = cs => cs.Padding.VerticalSize;
            getMarginSize  = cs => cs.Margin.VerticalSize;
        }

        foreach (Node child in children) {
            if (child.IsDisposed || !child.ComputedStyle.IsVisible) continue;
            if (!shouldStretchChild(child)) continue;

            float childPaddingSize = getPaddingSize(child.ComputedStyle);
            float childMarginSize  = getMarginSize(child.ComputedStyle);
            float newContentSize   = parentContentSize - (childPaddingSize + childMarginSize);

            newContentSize = MathF.Max(0, newContentSize);

            // Get current content size on the axis to potentially update.
            float currentContentSize = (axisToStretch == Flow.Horizontal)
                ? child.Bounds.ContentSize.Width
                : child.Bounds.ContentSize.Height;

            // Abort if the content size is already the same.
            if (Math.Abs(newContentSize - currentContentSize) < 0.1f) continue;

            UpdateSizes(child,
                axisToStretch == Flow.Horizontal ? newContentSize : child.Bounds.ContentSize.Width,
                axisToStretch == Flow.Vertical ? newContentSize : child.Bounds.ContentSize.Height);
        }
    }
}
