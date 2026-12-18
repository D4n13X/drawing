using Lumina.Text.ReadOnly;
using Una.Drawing.Font;

namespace Una.Drawing;

public partial class Node
{
    // The layout code only reads this size and never assigns it to mutable bounds.
    private static readonly Size EmptyTextSize = new();

    private readonly record struct TextMeasurementKey(
        ReadOnlySeString Value,
        uint Font,
        int FontSize,
        float Width,
        bool WordWrap,
        bool TextOverflow,
        float LineHeight,
        float? MaxWidth
    );

    private TextMeasurementKey _textMeasurementKey;
    private bool _mustRecomputeNodeValue = true;

    internal MeasuredText? NodeValueMeasurement { get; private set; }

    internal void ClearTextCache()
    {
        _textMeasurementKey     = default;
        _mustRecomputeNodeValue = true;
    }

    /// <summary>
    /// <para>
    /// Computes the <see cref="NodeBounds.ContentSize"/> of this node based on
    /// the text content of the node and returns a <see cref="Size"/> object
    /// containing the width and height of the content.
    /// </para>
    /// <para>
    /// If the node value is empty, the returned size is zero.
    /// </para>
    /// <para>
    /// This function returns cached values if any style properties that affect
    /// the text content have not changed since the last computation.
    /// </para>
    /// </summary>
    internal Size ComputeContentSizeFromText()
    {
        if (!_mustRecomputeNodeValue && _nodeValue.IsEmpty) {
            return EmptyTextSize;
        }

        float width = MathF.Max(0, ComputedStyle.Size.Width);
        if (width > 0) width -= ComputedStyle.Padding.HorizontalSize;
        if (width == 0 && ComputedStyle.AutoSize.Horizontal == AutoSize.Grow) {
            width = MathF.Max(0, Bounds.ContentSize.Width);
        }

        var key = new TextMeasurementKey(
            _nodeValue,
            ComputedStyle.Font,
            ComputedStyle.FontSize,
            width,
            ComputedStyle.WordWrap,
            ComputedStyle.TextOverflow,
            ComputedStyle.LineHeight,
            ComputedStyle.MaxWidth
        );

        if (!_mustRecomputeNodeValue && key.Equals(_textMeasurementKey)) {
            return NodeValueMeasurement?.Size ?? EmptyTextSize;
        }

        var font = FontRegistry.Fonts[key.Font];
        NodeValueMeasurement = font.MeasureText(
            key.Value,
            key.FontSize,
            key.Width,
            key.WordWrap,
            key.TextOverflow,
            key.LineHeight,
            key.MaxWidth
        );
        _textMeasurementKey = key;
        _mustRecomputeNodeValue = false;
        return NodeValueMeasurement.Value.Size;
    }
}
