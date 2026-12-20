using SqlFlow.Core;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.SearchTerms;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Templates;
using SqlFlow.Delivery.Validation;
using Xunit;
using static SqlFlow.Delivery.Tests.RepeatedArrayFindByTests;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// <c>$redirect</c>: a record a cache node or a lookup finds names, in fields of its own the cache captures (an OSDU record's
/// extension properties, a lookup table's columns), the record to use in its place, by whatever fields tell the type's
/// records apart: one (<c>Code = RedirectTo</c>) or several (<c>NameAlias.AliasName = RedirectAliasName and
/// NameAlias.AliasNameTypeID = RedirectAliasNameType</c>, the alias set's code met by the reference the alias holds). The
/// node reads the record redirected to, every step is recorded,
/// and a redirect that leads nowhere a render can use holds the record.
/// </summary>
public sealed class CacheRedirectTests
{
    private const string Composite = "Composite_STAT_COMP_Interpreted";
    private const string Lfp = "LFP_STAT_LFP_Interpreted";

    /// <summary><paramref name="item"/> with <paramref name="fields"/> captured beside what it holds.</summary>
    private static ReferenceItem With(ReferenceItem item, params (string Name, string Value)[] fields)
    {
        var all = new Dictionary<string, ReferenceValue>(item.Fields, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in fields)
        {
            all[name] = ReferenceValue.Of(value);
        }

        return new ReferenceItem(item.Id, all);
    }

    /// <summary>
    /// The curve types, with Equinor-GR_OLD, whose aliases the business no longer wants used, naming Equinor-GR in its place
    /// by code and by the composite alias it holds.
    /// </summary>
    private static ReferenceType Redirecting(params ReferenceItem[] extra) => CurveTypes(
    [
        With(CurveType("Equinor-GR_OLD", ("GRO", Composite)), ("RedirectTo", "Equinor-GR"), ("RedirectAliasName", "GR"), ("RedirectAliasNameType", Composite)),
        .. extra,
    ]);

    private static MappingRenderer Renderer(string data, ReferenceType types)
        => new(TestSchema.Mapping(data), TestSchema.Build(), new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types)), TestSchema.Context());

    private static RenderResult Render(string data, ReferenceType types, string mnemonic, string? set = null)
        => Renderer(data, types).Render(CompositeFindByTests.Record(set, mnemonic));

    private static string? Written(RenderResult result) => result.Document["data"]?["Symbol"]?.GetValue<string>();

    private static string Node(string redirect, string read = "Code", string findBy = "NameAlias.AliasName = mnemonic", string required = "false") => $"""
        Symbol:
          $cache: LogCurveType.{read}
          $findBy: {findBy}
          $redirect: {redirect}
          $required: {required}
        """;

    [Fact]
    public void A_record_naming_another_by_one_field_is_replaced_by_it_and_one_naming_none_is_read_as_found()
    {
        var redirect = Node("Code = RedirectTo");

        var replaced = Render(redirect, Redirecting(), "GRO");
        Assert.Empty(replaced.Holds);
        Assert.Equal("Equinor-GR", Written(replaced));
        Assert.Equal("dev:reference-data--LogCurveType:Equinor-GR:", Written(Render(Node("Code = RedirectTo", read: "id"), Redirecting(), "GRO")));
        Assert.Equal("Equinor-GR", Written(Render(Node("id = RedirectTo"), Redirecting(), "GRO")));

        // Every step is recorded: what found the record, what it named, and the record it led to.
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind) == ("dev:reference-data--LogCurveType:Equinor-GR_OLD", "NameAlias.AliasName", "GRO", CacheUsageKind.Match));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind) == ("dev:reference-data--LogCurveType:Equinor-GR_OLD", "RedirectTo", "Equinor-GR", CacheUsageKind.Value));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind) == ("dev:reference-data--LogCurveType:Equinor-GR", "Code", "Equinor-GR", CacheUsageKind.Match));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Kind) == ("dev:reference-data--LogCurveType:Equinor-GR", "Code", CacheUsageKind.Value));

        // A record naming none is the one read, and that it named none is recorded, so a version giving it a redirect reaches it.
        var kept = Render(redirect, Redirecting(), "GR_EDTC");
        Assert.Equal("Equinor-GR", Written(kept));
        Assert.Contains(kept.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind) == ("dev:reference-data--LogCurveType:Equinor-GR", "RedirectTo", string.Empty, CacheUsageKind.Value));
    }

    [Fact]
    public void A_record_naming_another_by_two_fields_of_one_alias_is_replaced_by_the_record_holding_them_in_one_alias()
    {
        // Equinor-IMAGE_GR holds GR as well, in another set: the pair names Equinor-GR alone.
        var replaced = Render(Node("NameAlias.AliasName = RedirectAliasName and NameAlias.AliasNameTypeID = RedirectAliasNameType"), Redirecting(), "GRO");

        Assert.Empty(replaced.Holds);
        Assert.Equal("Equinor-GR", Written(replaced));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value) == ("dev:reference-data--LogCurveType:Equinor-GR", "NameAlias.AliasName and NameAlias.AliasNameTypeID", $"[\"GR\",\"{Composite}\"]"));

        // The name alone names two records, so a redirect by it holds the record whatever $required says.
        var several = Render(Node("NameAlias.AliasName = RedirectAliasName"), Redirecting(), "GRO");
        var reason = Assert.Single(several.Holds);
        Assert.Equal(
            "osdu.data.Symbol: LogCurveType 'dev:reference-data--LogCurveType:Equinor-GR_OLD' redirects by 'NameAlias.AliasName = RedirectAliasName' to NameAlias.AliasName 'GR', "
            + "which matches 2 LogCurveType records exactly (dev:reference-data--LogCurveType:Equinor-GR, dev:reference-data--LogCurveType:Equinor-IMAGE_GR) in version refs-1 of the cache of partition 'dev'; the record redirected from names one",
            reason);
    }

    /// <summary>
    /// A lookup table whose rows a name and a type tell apart, keyed by an identity column, and whose rows the business no
    /// longer wants used name the row to use by its name and type in nameRedirect and typeRedirect.
    /// </summary>
    private static ReferenceType NamesAndTypes() => LookupCacheTests.Lookup("Curves", "row_id",
        ("1", Row("GR", "LWD", "GammaRay LWD")),
        ("2", Row("GR", "WL", "GammaRay WL")),
        ("3", Row("GR_OLD", "WL", "Old gamma", nameRedirect: "GR", typeRedirect: "WL")),
        ("4", Row("GR_HALF", "WL", "Half named", nameRedirect: "GR")));

    private static IReadOnlyDictionary<string, string?> Row(string name, string type, string symbol, string? nameRedirect = null, string? typeRedirect = null)
        => new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["name"] = name,
            ["type"] = type,
            ["symbol"] = symbol,
            ["nameRedirect"] = nameRedirect,
            ["typeRedirect"] = typeRedirect,
        };

    [Fact]
    public void A_row_naming_another_by_its_name_and_type_is_replaced_by_the_row_holding_both_and_every_node_reading_the_lookup_reads_it()
    {
        var renderer = new MappingRenderer(
            new DeliveryDocumentLoader().ParseMapping(TestSchema.MappingDocument("""
                Symbol: { $lookup: curve.symbol, $required: false }
                Description: { $lookup: curve.name, $required: false }
                """).Replace("parameters:", """
                lookups:
                  curve:
                    $cache: Curves
                    $findBy: name = mnemonic and type = well
                    $redirect: name = nameRedirect and type = typeRedirect
                parameters:
                """, StringComparison.Ordinal), "thing.yaml"),
            TestSchema.Build(), new ReferenceSnapshot("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(NamesAndTypes())), TestSchema.Context());

        // GR_OLD of type WL names GR of type WL: both nodes read that row, never GR of type LWD.
        var replaced = renderer.Render(CompositeFindByTests.Record("WL", "GR_OLD"));
        Assert.Empty(replaced.Holds);
        Assert.Equal(("GammaRay WL", "GR"), (Written(replaced), replaced.Document["data"]!["Description"]!.GetValue<string>()));
        Assert.Equal("GammaRay LWD", Written(renderer.Render(CompositeFindByTests.Record("LWD", "GR"))));

        // A row naming only one of the two names no row by this line: it is read as found, and its empty typeRedirect recorded.
        var half = renderer.Render(CompositeFindByTests.Record("WL", "GR_HALF"));
        Assert.Equal("Half named", Written(half));
        Assert.Contains(half.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind) == ("4", "typeRedirect", string.Empty, CacheUsageKind.Value));
    }

    [Fact]
    public void Redirects_are_followed_to_the_last_and_a_circle_holds_the_record()
    {
        var chain = Redirecting(With(CurveType("Equinor-GR_OLDER", ("GROO", Composite)), ("RedirectTo", "Equinor-GR_OLD")));
        Assert.Equal("Equinor-GR", Written(Render(Node("Code = RedirectTo"), chain, "GROO")));

        var circle = CurveTypes(
        [
            With(CurveType("Equinor-A", ("AA", Composite)), ("RedirectTo", "Equinor-B")),
            With(CurveType("Equinor-B", ("BB", Composite)), ("RedirectTo", "Equinor-A")),
        ]);
        var held = Render(Node("Code = RedirectTo"), circle, "AA");
        Assert.Null(Written(held));
        Assert.Equal(
            "osdu.data.Symbol: the LogCurveType redirects in version refs-1 of the cache of partition 'dev' lead in a circle ('dev:reference-data--LogCurveType:Equinor-A' to "
            + "'dev:reference-data--LogCurveType:Equinor-B' to 'dev:reference-data--LogCurveType:Equinor-A'), so no record of them is the one to use; one of them names no other",
            Assert.Single(held.Holds));
    }

    [Fact]
    public void A_redirect_to_a_record_the_version_does_not_hold_holds_the_record_whatever_required_says()
    {
        var types = CurveTypes([With(CurveType("Equinor-X", ("XX", Composite)), ("RedirectTo", "Equinor-GONE"), ("Several", "a"))]);

        var held = Render(Node("Code = RedirectTo"), types, "XX");

        Assert.Null(Written(held));
        Assert.Equal(
            "osdu.data.Symbol: LogCurveType 'dev:reference-data--LogCurveType:Equinor-X' redirects by 'Code = RedirectTo' to Code 'Equinor-GONE', and version refs-1 of the cache of partition 'dev' "
            + "holds no such LogCurveType record, so the record to use instead cannot be read",
            Assert.Single(held.Holds));

        // An id the version does not hold is noted as missing, so a version bringing the record in releases the held record.
        var byId = Render(Node("id = RedirectTo"), CurveTypes([With(CurveType("Equinor-Y", ("YY", Composite)), ("RedirectTo", "dev:reference-data--LogCurveType:Equinor-GONE:"))]), "YY");
        Assert.Single(byId.Holds);
        Assert.Contains(byId.CacheUsages, u => (u.ItemId, u.Kind) == ("dev:reference-data--LogCurveType:Equinor-GONE", CacheUsageKind.Missing));
    }

    [Fact]
    public void A_record_holding_several_values_at_a_redirect_field_holds_the_record()
    {
        var item = new ReferenceItem("dev:reference-data--LogCurveType:Equinor-Z", new Dictionary<string, ReferenceValue>(CurveType("Equinor-Z", ("ZZ", Composite)).Fields, StringComparer.OrdinalIgnoreCase)
        {
            ["RedirectTo"] = ReferenceValue.From(new System.Text.Json.Nodes.JsonArray("Equinor-GR", "Equinor-DT")),
        });

        var held = Render(Node("Code = RedirectTo"), CurveTypes([item]), "ZZ");

        Assert.StartsWith("osdu.data.Symbol: LogCurveType 'dev:reference-data--LogCurveType:Equinor-Z' holds 2 values at 'RedirectTo'", Assert.Single(held.Holds), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Symbol: { $from: name, $redirect: Code = RedirectTo }", "$redirect replaces the record a $cache node finds by another of its type")]
    [InlineData("Symbol: { $cache: LogCurveType.Code, $findAll: Code = name, $redirect: Code = RedirectTo }", "and $findAll reads every matching row")]
    [InlineData("Symbol: { $cache: LogCurveType.Code, $findBy: Code = name, $redirect: \"Code = 'Equinor-GR'\" }", "'Code = 'Equinor-GR'' compares with a fixed text; a record is redirected by what it holds itself")]
    [InlineData("Symbol: { $cache: LogCurveType.Code, $findBy: Code = name, $redirect: Code = $dataset.name }", "names '$dataset.name' as a field of the record found")]
    [InlineData("Symbol: { $cache: LogCurveType.Code, $findBy: Code = name, $redirect: Code = RedirectTo and }", "has nothing on one side of an and")]
    [InlineData("Symbol: { $cache: LogCurveType.Code, $findBy: Code = name, $redirect: Code = A and data.Code = B }", "compares Code twice")]
    [InlineData("Symbol: { $cache: LogCurveType.Code, $findBy: Code = name, $redirect: Code }", "must read <field of the record to use> = <field of the record found>")]
    [InlineData("Symbol: { $cache: LogCurveType.Code, $findBy: Code = name, $redirect: [] }", "$redirect is one line or a list of lines")]
    public void A_redirect_is_refused_where_it_cannot_apply_and_when_it_names_anything_but_fields(string data, string message)
        => Assert.Contains(message, Assert.Throws<FlowValidationException>(() => TestSchema.Mapping(data)).Message, StringComparison.Ordinal);

    [Fact]
    public void A_lookup_node_takes_no_redirect_of_its_own_and_the_builder_does_not_lay_one_out()
    {
        var document = TestSchema.MappingDocument("Symbol: { $lookup: curve.Code, $redirect: Code = RedirectTo }").Replace("parameters:", """
            lookups:
              curve:
                $cache: LogCurveType
                $findBy: NameAlias.AliasName = mnemonic
            parameters:
            """, StringComparison.Ordinal);
        Assert.Contains("write $redirect on the lookup under lookups", Assert.Throws<FlowValidationException>(() => new DeliveryDocumentLoader().ParseMapping(document, "thing.yaml")).Message, StringComparison.Ordinal);

        var redirecting = TestSchema.Mapping(Node("Code = RedirectTo"));
        Assert.Equal("Code = RedirectTo", Assert.Single(Assert.Single(redirecting.Entries, e => e.Target.Text == "osdu.data.Symbol").Redirect).ToString());
        Assert.Contains("redirects records it finds in the cache ($redirect), which the mapping builder does not lay out",
            Assert.Throws<FlowValidationException>(() => MappingBuilder.FromDefinition(redirecting)).Message, StringComparison.Ordinal);

        var symbol = Walk(MappingOutline.Of(redirecting).Record).Single(node => node.Path == "data.Symbol");
        var redirect = Assert.Single(Assert.Single(symbol.Flow!.Steps, s => s.Kind == "find").Lookups).Redirect!;
        Assert.Equal((null, "$redirect: Code = RedirectTo"), (redirect.List, redirect.Text));
        Assert.Empty(redirect.Entry);
        Assert.Equal(new MappingOutlineMatch("Code", "RedirectTo"), Assert.Single(redirect.To));
        Assert.StartsWith("A record found that names another is replaced by it", redirect.Detail, StringComparison.Ordinal);

        Assert.EndsWith(", redirected by Code = RedirectTo", symbol.Flow.Summary, StringComparison.Ordinal);

        // The cached type lists what names the record to use apart from what a lookup compares and what the value is read from.
        Assert.Equal(
            [("NameAlias.AliasName", true, false, 0), ("Code", true, false, 1), ("RedirectTo", false, true, 0)],
            MappingOutline.Of(redirecting).Sources.Single(source => source.Name == "LogCurveType").Fields.Select(field => (field.Name, field.Match, field.Redirects, field.Reads)));
    }

    private static IEnumerable<MappingOutlineNode> Walk(IEnumerable<MappingOutlineNode> nodes)
        => nodes.SelectMany(node => Walk(node.Children).Prepend(node));

    [Fact]
    public void The_preflight_refuses_a_field_the_type_does_not_cache_and_warns_of_redirects_that_lead_nowhere()
    {
        ReferenceSnapshot Cache(ReferenceType types) => new("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types));
        IReadOnlyList<ValidationIssue> Check(string redirect, ReferenceType types)
            => Preflight.Check(TestSchema.Mapping(Node(redirect)), TestSchema.Build(), Cache(types), TestSchema.Context(), sourceColumns: null);

        Assert.DoesNotContain(Check("Code = RedirectTo", Redirecting()), i => i.Message.Contains("redirect", StringComparison.OrdinalIgnoreCase));

        Assert.Contains(Check("Mnemonic = RedirectTo", Redirecting()), i => i.Severity == IssueSeverity.Error
            && i.Message.Contains("redirects by 'Mnemonic = RedirectTo' to the LogCurveType record whose Mnemonic holds what the record found holds at RedirectTo, and cache version 'refs-1' does not cache 'Mnemonic'", StringComparison.Ordinal));
        Assert.Contains(Check("Code = ReplacedBy", Redirecting()), i => i.Severity == IssueSeverity.Warning
            && i.Message.Contains("no LogCurveType record of cache version 'refs-1' holds 'ReplacedBy', so the line redirects no record", StringComparison.Ordinal));

        var broken = Check("Code = RedirectTo", Redirecting(With(CurveType("Equinor-X", ("XX", Composite)), ("RedirectTo", "Equinor-GONE"))));
        Assert.Contains(broken, i => i.Severity == IssueSeverity.Warning
            && i.Message.Contains("1 LogCurveType record(s) of cache version 'refs-1' of LogCurveType redirect to no record a render can use, and a row finding one is held; the first: LogCurveType 'dev:reference-data--LogCurveType:Equinor-X' redirects by 'Code = RedirectTo' to Code 'Equinor-GONE'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_search_term_does_not_follow_a_column_whose_record_may_be_redirected()
    {
        static SearchCacheType? CacheType(string name) => name == "LogCurveType"
            ? new SearchCacheType("LogCurveType", SearchCacheType.OsduOrigin, "osdu:wks:reference-data--LogCurveType:*",
                [new ReferenceFieldSpec("data.Code"), new ReferenceFieldSpec("data.NameAlias"), new ReferenceFieldSpec("data.ExtensionProperties.RedirectTo", "RedirectTo")])
            : null;
        SearchRoute Route(string data) => Assert.Single(
            Assert.Single(SearchTermCompiler.Compile([new SearchTermSource(TestSchema.Mapping(data), "OsduData.silver.Thing", new Dictionary<string, string>(StringComparer.Ordinal))], CacheType, []),
                t => t.Key.Column == "mnemonic").Routes,
            r => r.Kind == SearchRouteKind.Lookup);

        Assert.Equal("its LogCurveType record may be replaced by another its $redirect names, which the value does not stand for", Route(Node("Code = RedirectTo")).Problem);
        Assert.NotEqual(Route(Node("Code = RedirectTo")).Problem, Route("""
            Symbol:
              $cache: LogCurveType.Code
              $findBy: NameAlias.AliasName = mnemonic
              $required: false
            """).Problem);
    }
}
