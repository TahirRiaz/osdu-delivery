using System.Globalization;
using System.Text;
using System.Xml;
using SqlFlow.Delivery.Hashing;

namespace SqlFlow.Delivery.Engine.Protocols.Etp;

/// <summary>
/// What an etp delivery records of the content it sent, and how a content check reads the store's copy the same way
/// (osdu/docs/reference/concepts/content-verification.md): the object's XML as an <see cref="XmlDigest"/>, and its arrays
/// as one <see cref="TableDigest"/> with a column for each array, named by the URI it is held under, its path and its
/// dimensions, so an array reshaped is told apart from one whose values changed.
/// </summary>
internal static class EtpContent
{
    /// <summary>The target state value holding the digest of the object's XML.</summary>
    public const string XmlDigestValue = "etp.digest";

    /// <summary>The target state value holding the digest of the object's arrays.</summary>
    public const string ArraysDigestValue = "etp.arrays";

    private const char Separator = '|';

    /// <summary>The digest of the object XML in <paramref name="xml"/> (UTF-8, a byte order mark allowed), or null when it is not XML a digest reads.</summary>
    public static string? XmlDigestOf(ReadOnlyMemory<byte> xml)
    {
        var text = Encoding.UTF8.GetString(xml.Span).TrimStart('﻿');
        try
        {
            return XmlDigest.Of(text);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The digest column of the array at <paramref name="path"/> under <paramref name="uri"/>, shaped <paramref name="dimensions"/>.</summary>
    public static string Column(string uri, string path, IEnumerable<long> dimensions)
        => string.Join(Separator, uri, path, string.Join('x', dimensions.Select(d => d.ToString(CultureInfo.InvariantCulture))));

    /// <summary>The URI, path and dimensions a <see cref="Column"/> names, or null when it names none.</summary>
    public static (string Uri, string Path, long[] Dimensions)? Parse(string column)
    {
        ArgumentNullException.ThrowIfNull(column);
        var last = column.LastIndexOf(Separator);
        var first = last > 0 ? column.LastIndexOf(Separator, last - 1) : -1;
        if (first <= 0)
        {
            return null;
        }

        var dimensions = column[(last + 1)..].Split('x', StringSplitOptions.RemoveEmptyEntries);
        var parsed = new long[dimensions.Length];
        for (var i = 0; i < dimensions.Length; i++)
        {
            if (!long.TryParse(dimensions[i], NumberStyles.None, CultureInfo.InvariantCulture, out parsed[i]))
            {
                return null;
            }
        }

        return (column[..first], column[(first + 1)..last], parsed);
    }

    /// <summary>How a line names the array a column holds: its path and its shape, not the URI it is kept under.</summary>
    public static string Display(string column)
        => Parse(column) is { } array ? $"array {array.Path} ({string.Join(" x ", array.Dimensions)})" : column;

    /// <summary>Appends the values of <paramref name="values"/> to <paramref name="column"/> of <paramref name="builder"/>, in their order.</summary>
    public static void Append(TableDigestBuilder builder, string column, AnyArray values)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(values);
        switch (values.Kind)
        {
            case AnyArrayType.ArrayOfBoolean:
                builder.Append(column, values.Booleans.ToArray());
                break;
            case AnyArrayType.ArrayOfInt:
                builder.Append(column, values.Ints.ToArray());
                break;
            case AnyArrayType.ArrayOfLong:
                builder.Append(column, values.Longs.ToArray());
                break;
            case AnyArrayType.ArrayOfFloat:
                builder.Append(column, values.Floats.ToArray());
                break;
            case AnyArrayType.ArrayOfDouble:
                builder.Append(column, values.Doubles.ToArray());
                break;
            case AnyArrayType.ArrayOfString:
                builder.Append(column, values.Strings.ToArray());
                break;
            default:
                builder.Append(column, values.Bytes.ToArray());
                break;
        }
    }
}
