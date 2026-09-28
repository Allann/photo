using System.Text;
using Photo.Library.Media;

namespace Photo.Library.Tests;

public sealed class XmpReaderTests
{
    [Fact]
    public void Read_returns_scalar_xmp_values_as_an_immutable_dictionary()
    {
        const string xmp = "ignored<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description xmlns:dc=\"http://purl.org/dc/elements/1.1/\" dc:creator=\"Allan\"><dc:title>Sunrise</dc:title></rdf:Description></rdf:RDF></x:xmpmeta>";
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xmp));

        var result = XmpReader.Read(stream);

        Assert.Contains("Sunrise", result.Properties.Values);
        Assert.Contains("Allan", result.Properties.Values);
    }
}
