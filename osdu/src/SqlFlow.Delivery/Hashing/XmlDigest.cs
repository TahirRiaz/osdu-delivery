using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace SqlFlow.Delivery.Hashing;

/// <summary>
/// The SHA-256 of what an XML document says, not of how its text is laid out (osdu/docs/reference/concepts/content-verification.md):
/// each element by its namespace and local name, its attributes by namespace and local name in ordinal order with their
/// values, and its text as the parser reads it (line ends normalized), with the declaration, comments, processing
/// instructions, namespace declarations and the whitespace between elements left out. A store that keeps an Energistics
/// object's meaning but writes it back with other line ends, indentation, attribute order or namespace prefixes (the
/// Reservoir DDMS wraps an object it returns in <c>&lt;DataObjects&gt;</c> and normalizes its line ends) gives the same
/// digest; one that changes a value, drops an element or renames one does not. A value that is itself a qualified name
/// (<c>xsi:type="resqml2:obj_Grid2dRepresentation"</c>) is compared as written.
/// </summary>
public static class XmlDigest
{
    private const byte Element = 1;
    private const byte Attribute = 2;
    private const byte Text = 3;
    private const byte End = 4;

    private static readonly XmlReaderSettings Settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
        MaxCharactersFromEntities = 0,
        CloseInput = false,
    };

    /// <summary>The digest of <paramref name="xml"/>, a whole document.</summary>
    public static string Of(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        using var text = new StringReader(xml);
        using var reader = XmlReader.Create(text, Settings);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Walk(reader, hash);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    /// The digest of the one element a wrapper named <paramref name="wrapper"/> holds, as a store returns an object inside an
    /// envelope; null when the document is not that wrapper around exactly one element.
    /// </summary>
    public static string? OfWrapped(string xml, string wrapper)
    {
        ArgumentNullException.ThrowIfNull(xml);
        ArgumentException.ThrowIfNullOrWhiteSpace(wrapper);
        using var text = new StringReader(xml);
        using var reader = XmlReader.Create(text, Settings);
        if (!reader.ReadToFollowing(wrapper) || reader.IsEmptyElement)
        {
            return null;
        }

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var elements = 0;
        var depth = reader.Depth;
        while (reader.Read() && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                if (++elements > 1)
                {
                    return null;
                }

                using var element = reader.ReadSubtree();
                Walk(element, hash);
            }
        }

        return elements == 1 ? Convert.ToHexStringLower(hash.GetHashAndReset()) : null;
    }

    private static void Walk(XmlReader reader, IncrementalHash hash)
    {
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    Write(hash, Element, reader.NamespaceURI, reader.LocalName);
                    var attributes = new List<(string Namespace, string Name, string Value)>();
                    if (reader.MoveToFirstAttribute())
                    {
                        do
                        {
                            if (!string.Equals(reader.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
                            {
                                attributes.Add((reader.NamespaceURI, reader.LocalName, reader.Value));
                            }
                        }
                        while (reader.MoveToNextAttribute());

                        reader.MoveToElement();
                    }

                    foreach (var (ns, name, value) in attributes.OrderBy(a => a.Namespace, StringComparer.Ordinal).ThenBy(a => a.Name, StringComparer.Ordinal))
                    {
                        Write(hash, Attribute, ns, name, value);
                    }

                    if (reader.IsEmptyElement)
                    {
                        Write(hash, End);
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                    Write(hash, Text, reader.Value);
                    break;
                case XmlNodeType.EndElement:
                    Write(hash, End);
                    break;
            }
        }
    }

    private static void Write(IncrementalHash hash, byte tag, params string[] parts)
    {
        Span<byte> head = stackalloc byte[5];
        head[0] = tag;
        BinaryPrimitives.WriteInt32LittleEndian(head[1..], parts.Length);
        hash.AppendData(head);
        Span<byte> length = stackalloc byte[4];
        foreach (var part in parts)
        {
            var bytes = Encoding.UTF8.GetBytes(part);
            BinaryPrimitives.WriteInt32LittleEndian(length, bytes.Length);
            hash.AppendData(length);
            hash.AppendData(bytes);
        }
    }
}
