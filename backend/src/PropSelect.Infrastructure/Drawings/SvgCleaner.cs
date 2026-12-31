using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace PropSelect.Infrastructure.Drawings;

/// <summary>
/// Writes a new SVG that holds only known-safe elements, attributes and styles. Everything else is left out:
/// scripts, event handlers, links, animations, embedded pages and anything loaded from another address.
/// </summary>
internal static partial class SvgCleaner
{
    private const string Svg = "http://www.w3.org/2000/svg", XLink = "http://www.w3.org/1999/xlink";
    private const int MaxDepth = 100;
    private const long MaxElements = 60_000, MaxDrawnElements = 300_000;

    private static readonly HashSet<string> Elements =
    [
        "svg", "g", "defs", "symbol", "use", "path", "rect", "circle", "ellipse", "line", "polyline", "polygon", "text", "tspan",
        "linearGradient", "radialGradient", "stop", "clipPath", "mask", "pattern", "marker", "image", "style",
    ];

    private static readonly HashSet<string> Geometry =
    [
        "id", "class", "x", "y", "width", "height", "cx", "cy", "r", "rx", "ry", "x1", "y1", "x2", "y2", "fx", "fy", "dx", "dy", "d", "points",
        "viewBox", "preserveAspectRatio", "gradientUnits", "gradientTransform", "offset", "spreadMethod", "patternUnits", "patternContentUnits",
        "patternTransform", "clipPathUnits", "maskUnits", "maskContentUnits", "markerWidth", "markerHeight", "markerUnits", "refX", "refY", "orient",
        "rotate", "textLength", "lengthAdjust",
    ];

    /// <summary>Allowed both as attributes and in styles.</summary>
    private static readonly HashSet<string> Styles =
    [
        "transform", "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-linecap", "stroke-linejoin", "stroke-miterlimit",
        "stroke-dasharray", "stroke-dashoffset", "opacity", "color", "display", "visibility", "overflow", "stop-color", "stop-opacity", "clip-path", "clip-rule",
        "mask", "marker", "marker-start", "marker-mid", "marker-end", "font-family", "font-size", "font-weight", "font-style", "font-variant", "font-stretch",
        "text-anchor", "text-decoration", "letter-spacing", "word-spacing", "dominant-baseline", "alignment-baseline", "baseline-shift", "writing-mode",
        "direction", "paint-order", "vector-effect", "mix-blend-mode", "isolation", "shape-rendering", "text-rendering", "image-rendering",
    ];

    private static readonly HashSet<string> Functions =
        ["url", "rgb", "rgba", "hsl", "hsla", "matrix", "translate", "translatex", "translatey", "scale", "scalex", "scaley", "rotate", "skewx", "skewy"];

    public static (byte[] Content, double Width, double Height, bool LeftOut) Clean(byte[] file)
    {
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(file), new()
            {
                DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, IgnoreComments = true, IgnoreProcessingInstructions = true, IgnoreWhitespace = true,
            });
            using var output = new MemoryStream();
            (double Width, double Height) size;
            var leftOut = false;
            using (var writer = XmlWriter.Create(output, new() { Encoding = new UTF8Encoding(false), OmitXmlDeclaration = true }))
                size = Copy(reader, writer, ref leftOut);
            return (output.ToArray(), size.Width, size.Height, leftOut);
        }
        catch (XmlException)
        {
            throw PlanDrawings.Refused("svgUnreadable");
        }
    }

    private static (double, double) Copy(XmlReader reader, XmlWriter writer, ref bool leftOut)
    {
        if (reader.MoveToContent() != XmlNodeType.Element) throw new XmlException();
        if (reader.LocalName != "svg" || reader.NamespaceURI != Svg) throw PlanDrawings.Refused("notImage");
        var (box, width, height) = ReadSize(reader);
        writer.WriteStartElement("svg", Svg);
        writer.WriteAttributeString("viewBox", box);
        // Stretch to the frame exactly, so shape positions line up with the drawing.
        writer.WriteAttributeString("preserveAspectRatio", "none");
        CopyAttributes(reader, writer, isRoot: true, ref leftOut);

        var weight = new DrawnWeight();
        if (!reader.IsEmptyElement)
        {
            var root = reader.Depth;
            reader.Read();
            while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == root))
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element when reader.NamespaceURI != Svg || !Elements.Contains(reader.LocalName) || (reader.LocalName == "image" && !IsEmbeddedPicture(Href(reader))):
                        // Titles, descriptions and editor data change nothing on screen.
                        leftOut |= reader.NamespaceURI == Svg && reader.LocalName is not ("title" or "desc" or "metadata");
                        reader.Skip();
                        continue;
                    case XmlNodeType.Element when reader.LocalName == "style":
                        var css = reader.ReadElementContentAsString();
                        writer.WriteElementString("style", Svg, CleanSheet(css, ref leftOut));
                        continue;
                    case XmlNodeType.Element:
                        if (reader.Depth > MaxDepth) throw PlanDrawings.Refused("svgTooComplex");
                        var empty = reader.IsEmptyElement;
                        weight.Open(reader.GetAttribute("id"), reader.LocalName == "use" ? Href(reader) : null);
                        writer.WriteStartElement(reader.LocalName, Svg);
                        CopyAttributes(reader, writer, isRoot: false, ref leftOut);
                        if (empty)
                        {
                            writer.WriteEndElement();
                            weight.Close();
                        }
                        break;
                    case XmlNodeType.EndElement:
                        writer.WriteEndElement();
                        weight.Close();
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                        writer.WriteString(reader.Value);
                        break;
                }
                if (!reader.Read()) throw new XmlException();
            }
        }
        while (reader.Read()) { } // Reads to the end, so a cut-off file is noticed.
        writer.WriteEndElement();
        if (weight.Total() > MaxDrawnElements) throw PlanDrawings.Refused("svgTooComplex");
        return (width, height);
    }

    private static string? Href(XmlReader reader) => (reader.GetAttribute("href") ?? reader.GetAttribute("href", XLink))?.Trim();

    private static bool IsEmbeddedPicture(string? href) => href is not null && EmbeddedPicture().IsMatch(href);

    private static void CopyAttributes(XmlReader reader, XmlWriter writer, bool isRoot, ref bool leftOut)
    {
        var element = reader.LocalName;
        var href = Href(reader);
        if (href is not null)
        {
            if (element == "image" || LocalReference().IsMatch(href)) writer.WriteAttributeString("href", href);
            else leftOut = true;
        }
        while (reader.MoveToNextAttribute())
        {
            if (reader.NamespaceURI.Length > 0 || reader.LocalName == "href") continue;
            var (name, value) = (reader.LocalName, reader.Value);
            if (isRoot && name is ("viewBox" or "preserveAspectRatio" or "width" or "height" or "x" or "y")) continue;
            if (name == "style")
            {
                if (CleanDeclarations(value, ref leftOut) is { Length: > 0 } style) writer.WriteAttributeString("style", style);
            }
            else if (Geometry.Contains(name) || (Styles.Contains(name) && IsSafeValue(value))) writer.WriteAttributeString(name, value);
            // Attributes with no visible effect are common in exported files and are not worth a warning.
            else if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase) || Styles.Contains(name) || name == "filter") leftOut = true;
        }
        reader.MoveToElement();
    }

    private static string CleanSheet(string css, ref bool leftOut)
    {
        css = CssComment().Replace(css, "");
        var result = new StringBuilder();
        var end = 0;
        foreach (Match rule in CssRule().Matches(css))
        {
            if (css[end..rule.Index].Trim().Length > 0) leftOut = true;
            end = rule.Index + rule.Length;
            var selector = rule.Groups[1].Value.Trim();
            if (!CssSelector().IsMatch(selector)) leftOut = true;
            else if (CleanDeclarations(rule.Groups[2].Value, ref leftOut) is { Length: > 0 } body) result.Append(selector).Append('{').Append(body).Append('}');
        }
        if (css[end..].Trim().Length > 0) leftOut = true;
        return result.ToString();
    }

    private static string CleanDeclarations(string css, ref bool leftOut)
    {
        var kept = new List<string>();
        foreach (var part in CssComment().Replace(css, "").Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = part.IndexOf(':');
            var name = colon < 0 ? "" : part[..colon].Trim().ToLowerInvariant();
            var value = part[(colon + 1)..].Trim();
            if (Styles.Contains(name) && IsSafeValue(value)) kept.Add($"{name}:{value}");
            else if (!name.StartsWith('-') && name is not ("enable-background" or "line-height" or "font" or "white-space")) leftOut = true;
        }
        return string.Join(';', kept);
    }

    /// <summary>Allows only listed functions, and url() only for a part of the same drawing.</summary>
    private static bool IsSafeValue(string value) =>
        value.IndexOfAny(['\\', '<', '{', '}', '@']) < 0 && !value.Contains("/*", StringComparison.Ordinal)
        && CssFunction().Matches(value).All(m => Functions.Contains(m.Groups[1].Value.ToLowerInvariant()))
        && UrlStart().Count(value) == LocalUrl().Count(value);

    private static (string Box, double Width, double Height) ReadSize(XmlReader reader)
    {
        var box = (reader.GetAttribute("viewBox") ?? "").Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var numbers = box.Select(x => double.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : double.NaN).ToArray();
        if (numbers.Length != 4 || numbers.Any(double.IsNaN)) numbers = [0, 0, Pixels(reader.GetAttribute("width")), Pixels(reader.GetAttribute("height"))];
        if (!(numbers[2] is > 0 and < 1e7 && numbers[3] is > 0 and < 1e7)) throw PlanDrawings.Refused("svgNoSize");
        return (string.Join(' ', numbers.Select(n => n.ToString(CultureInfo.InvariantCulture))), numbers[2], numbers[3]);
    }

    private static double Pixels(string? length)
    {
        var match = Length().Match(length ?? "");
        if (!match.Success) return 0;
        var unit = match.Groups[2].Value switch { "pt" => 4 / 3d, "pc" => 16, "mm" => 96 / 25.4, "cm" => 96 / 2.54, "in" => 96, _ => 1 };
        return double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * unit;
    }

    /// <summary>
    /// Counts what a browser really draws. Copies of copies can turn a few lines into billions of elements.
    /// </summary>
    private sealed class DrawnWeight
    {
        private sealed class Part { public long Elements; public readonly List<string> Copies = []; public long? Drawn; public bool Counting; }

        private readonly Part _all = new();
        private readonly Dictionary<string, Part> _parts = [];
        private readonly Stack<Part?> _open = [];

        public void Open(string? id, string? copyOf)
        {
            Part? part = null;
            if (id is not null) _parts.TryAdd(id, part = new());
            _open.Push(part);
            foreach (var p in _open.OfType<Part>().Append(_all))
            {
                p.Elements++;
                if (copyOf?.StartsWith('#') == true) p.Copies.Add(copyOf[1..]);
            }
            if (_all.Elements > MaxElements) throw PlanDrawings.Refused("svgTooComplex");
        }

        public void Close() => _open.Pop();

        public long Total() => Count(_all);

        private long Count(Part part)
        {
            if (part.Drawn is { } known) return known;
            if (part.Counting) return 0; // Browsers skip a part that contains itself.
            part.Counting = true;
            var total = part.Elements;
            foreach (var id in part.Copies)
                if (total <= MaxDrawnElements && _parts.TryGetValue(id, out var copied)) total += Count(copied);
            part.Counting = false;
            part.Drawn = total;
            return total;
        }
    }

    [GeneratedRegex(@"^data:image/(png|jpeg|jpg|webp);base64,[A-Za-z0-9+/=\s]+$")] private static partial Regex EmbeddedPicture();
    [GeneratedRegex(@"^#[^\s""'<>()\\]+$")] private static partial Regex LocalReference();
    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)] private static partial Regex CssComment();
    [GeneratedRegex(@"([^{}]+)\{([^{}]*)\}")] private static partial Regex CssRule();
    [GeneratedRegex(@"^[\w\s.#,>*:-]+$")] private static partial Regex CssSelector();
    [GeneratedRegex(@"([\w-]*)\s*\(")] private static partial Regex CssFunction();
    [GeneratedRegex(@"url\s*\(", RegexOptions.IgnoreCase)] private static partial Regex UrlStart();
    [GeneratedRegex(@"url\(\s*(['""]?)#[^\s'""()\\]+\1\s*\)", RegexOptions.IgnoreCase)] private static partial Regex LocalUrl();
    [GeneratedRegex(@"^\s*(\d+(?:\.\d+)?|\.\d+)\s*(px|pt|pc|mm|cm|in)?\s*$")] private static partial Regex Length();
}
