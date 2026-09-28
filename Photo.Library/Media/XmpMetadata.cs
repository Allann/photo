using System.Collections.ObjectModel;
using System.Xml.Linq;

namespace Photo.Library.Media;

/// <summary>A stable, immutable view of the scalar values in an XMP packet.</summary>
public sealed record XmpMetadata
{
    public XmpMetadata(IReadOnlyDictionary<string, string> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        Properties = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(properties, StringComparer.Ordinal));
    }

    public IReadOnlyDictionary<string, string> Properties { get; }
    public bool TryGetValue(string expandedName, out string? value) => Properties.TryGetValue(expandedName, out value);
}

/// <summary>Reads XMP without exposing its mutable XML object graph to callers.</summary>
public static class XmpReader
{
    public static XmpMetadata Read(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var reader = new StreamReader(source, leaveOpen: true);
        var documentText = reader.ReadToEnd();
        var start = documentText.IndexOf("<x:xmpmeta", StringComparison.OrdinalIgnoreCase);
        var end = documentText.IndexOf("</x:xmpmeta>", StringComparison.OrdinalIgnoreCase);
        if (start < 0 || end < start)
            return new XmpMetadata(new Dictionary<string, string>());

        var packet = documentText[start..(end + "</x:xmpmeta>".Length)];
        var document = XDocument.Parse(packet, LoadOptions.None);
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var element in document.Descendants().Where(element => !element.HasElements && !string.IsNullOrWhiteSpace(element.Value)))
            properties[element.Name.ToString()] = element.Value.Trim();
        foreach (var attribute in document.Descendants().Attributes().Where(attribute => !attribute.IsNamespaceDeclaration))
            properties[attribute.Name.ToString()] = attribute.Value;
        return new XmpMetadata(properties);
    }
}
