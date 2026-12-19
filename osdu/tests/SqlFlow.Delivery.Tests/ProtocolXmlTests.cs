using System.Xml;
using System.Xml.Linq;
using SqlFlow.Delivery.Engine.Protocols;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>The reader of XML from outside the module: what a store answers and the objects a source supplies.</summary>
public sealed class ProtocolXmlTests
{
    [Fact]
    public void A_store_s_answer_reads_as_the_document_it_is()
    {
        var document = ProtocolXml.Parse(
            "<InitiateMultipartUploadResult xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\"><UploadId>u-1</UploadId></InitiateMultipartUploadResult>");

        Assert.Equal("u-1", document.Descendants().Single(e => e.Name.LocalName == "UploadId").Value);
    }

    [Fact]
    public void A_document_type_declaration_is_refused_so_no_entity_it_declares_is_expanded()
    {
        const string text = "<!DOCTYPE a [<!ENTITY x \"expanded\">]><a>&x;</a>";

        var refused = Assert.Throws<XmlException>(() => ProtocolXml.Parse(text));
        Assert.Contains("DTD", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Whitespace_is_kept_when_asked_for()
    {
        var document = ProtocolXml.Parse("<a> <b/> </a>", LoadOptions.PreserveWhitespace);

        Assert.Equal("<a> <b /> </a>", document.Root!.ToString(SaveOptions.DisableFormatting));
    }
}
