using System.Xml;
using System.Xml.Linq;

namespace SqlFlow.Delivery.Engine.Protocols;

/// <summary>
/// Reads XML that comes from outside the module, an Energistics object a source supplied or the answer of a store a
/// file goes to, as the module's other XML readers do (<see cref="Hashing.XmlDigest"/>): a document type declaration is
/// refused, so no entity it declares is ever expanded, and nothing is resolved from outside the document. A refusal is
/// the <see cref="XmlException"/> any malformed document raises, so a caller's handling of bad XML covers it.
/// </summary>
internal static class ProtocolXml
{
    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
    };

    /// <summary>The document <paramref name="text"/> holds.</summary>
    /// <exception cref="XmlException">The text is not well-formed XML, or it declares a document type.</exception>
    public static XDocument Parse(string text, LoadOptions options = LoadOptions.None)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var input = new StringReader(text);
        using var reader = XmlReader.Create(input, Settings);
        return XDocument.Load(reader, options);
    }
}
