using System.Text.Json.Nodes;
using SqlFlow.Core;
using SqlFlow.Delivery.Documents;
using SqlFlow.Delivery.Ledger;
using SqlFlow.Delivery.Rendering;
using SqlFlow.Delivery.Snapshots;
using SqlFlow.Delivery.Validation;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// <c>$redirect</c> read from one entry of a list the record found holds: a curve type keeps, beside its aliases, the
/// aliases that must be read as another alias (<c>NameAliasRedirect</c>, cached whole), and the entry for the alias the
/// record was found by names the alias to use, whose record is read in its place. Entries for other aliases of the record
/// change nothing, the alias named is looked up among the entries of the record it leads to, a record found by the name
/// alone is read as found, and every step is recorded, so a version moving an entry reaches exactly the records built from it.
/// </summary>
public sealed class RedirectEntryTests
{
    internal const string Composite = "Composite_Interpreted";
    internal const string Image = "Image_GR_Interpreted";
    internal const string CasedHole = "Cased Hole_ILT_Interpreted";

    internal const string EntryLine = "NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID";
    internal const string ToLine = "NameAlias.AliasName = NameAliasRedirect.RedirectAliasName and NameAlias.AliasNameTypeID = NameAliasRedirect.RedirectAliasNameType";

    /// <summary>An alias set's reference, as an OSDU alias item holds it in <c>AliasNameTypeID</c>: its code escaped.</summary>
    internal static string AliasSet(string code) => $"dev:reference-data--AliasNameType:{Uri.EscapeDataString(code)}:";

    /// <summary>
    /// A curve type holding <paramref name="aliases"/> in <c>NameAlias</c>, each set as a reference, its families, and, when
    /// any, <paramref name="redirects"/> in <c>NameAliasRedirect</c>, each set as a code, as the master data writes them.
    /// </summary>
    internal static ReferenceItem Curve(string code, (string Name, string Set)[] aliases, params (string Name, string Set, string? ToName, string? ToSet)[] redirects)
    {
        var fields = new Dictionary<string, ReferenceValue>(StringComparer.OrdinalIgnoreCase)
        {
            ["Code"] = ReferenceValue.Of(code),
            ["LogCurveFamilyID"] = ReferenceValue.Of($"{code}-family"),
            ["LogCurveMainFamilyID"] = ReferenceValue.Of($"{code}-main-family"),
            ["NameAlias"] = ReferenceValue.From(new JsonArray(aliases.Select(a => (JsonNode?)new JsonObject
            {
                ["AliasName"] = a.Name,
                ["AliasNameTypeID"] = AliasSet(a.Set),
                ["DefinitionOrganisationID"] = "dev:master-data--Organisation:Acme:",
            }).ToArray())),
        };
        if (redirects.Length > 0)
        {
            fields["NameAliasRedirect"] = ReferenceValue.From(new JsonArray(redirects.Select(r => (JsonNode?)new JsonObject
            {
                ["AliasName"] = r.Name,
                ["AliasNameType"] = r.Set,
                ["RedirectAliasName"] = r.ToName,
                ["RedirectAliasNameType"] = r.ToSet,
            }).ToArray()));
        }

        return new ReferenceItem($"dev:reference-data--LogCurveType:{code}", fields);
    }

    /// <summary>
    /// The curve types: Acme-GR; Acme-IMAGE_GR, whose image aliases the business reads as other aliases, one entry each
    /// (GR1 to Acme-GR's GR, GRC to GR1 and so on, GR2 to GRX of its own record, A1 and A2 to each other, GRM to an alias no
    /// record holds, DUP twice); Acme-DT; and Acme-ILT_OLD, whose cased hole alias names Acme-ILT's.
    /// </summary>
    internal static ReferenceType Curves(params ReferenceItem[] extra) => new("LogCurveType", "reference-data--LogCurveType",
    [
        Curve("Acme-GR", [("GR", Composite), ("GR_EDTC", Composite)]),
        Curve(
            "Acme-IMAGE_GR",
            [("GR1", Image), ("GRC", Image), ("GR2", Image), ("GRX", Image), ("A1", Image), ("A2", Image), ("GRM", Image), ("DUP", Image)],
            ("GR1", Image, "GR", Composite),
            ("GRC", Image, "GR1", Image),
            ("GR2", Image, "GRX", Image),
            ("A1", Image, "A2", Image),
            ("A2", Image, "A1", Image),
            ("GRM", Image, "GONE", Composite),
            ("DUP", Image, "GR", Composite),
            ("DUP", Image, "GRX", Image)),
        Curve("Acme-DT", [("DT", Composite)]),
        Curve("Acme-ILT", [("ILT", CasedHole)]),
        Curve("Acme-ILT_OLD", [("ILT_OLD", CasedHole)], ("ILT_OLD", CasedHole, "ILT", Uri.EscapeDataString(CasedHole))),
        .. extra,
    ]);

    /// <summary>A cache node reading <paramref name="read"/> of the curve type a row's mnemonic finds, by its alias set where it names one, redirected by its entries.</summary>
    internal static string Node(string property = "Symbol", string read = "Code", string redirect = $"{{ $entry: {EntryLine}, $to: {ToLine} }}", string required = "false") => $"""
        {property}:
          $cache: LogCurveType.{read}
          $findBy:
            - NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = well
            - NameAlias.AliasName = mnemonic
          $redirect: {redirect}
          $required: {required}
        """;

    private static ReferenceSnapshot Cache(ReferenceType types) => new("refs-1", DateTimeOffset.UnixEpoch, TestSchema.References().Types.Append(types));

    private static RenderResult Render(string data, ReferenceType types, string mnemonic, string? set)
        => new MappingRenderer(TestSchema.Mapping(data), TestSchema.Build(), Cache(types), TestSchema.Context()).Render(CompositeFindByTests.Record(set, mnemonic));

    private static RenderResult Render(string mnemonic, string? set) => Render(Node(), Curves(), mnemonic, set);

    private static string? Written(RenderResult result) => result.Document["data"]?["Symbol"]?.GetValue<string>();

    private const string Path = "NameAliasRedirect[AliasName and AliasNameType] to RedirectAliasName and RedirectAliasNameType";

    private static string Id(string code) => $"dev:reference-data--LogCurveType:{code}";

    [Fact]
    public void An_alias_with_no_entry_is_read_as_found_and_that_it_had_none_is_recorded()
    {
        var kept = Render("GRX", Image);

        Assert.Empty(kept.Holds);
        Assert.Equal("Acme-IMAGE_GR", Written(kept));

        // The entries other aliases of the record hold change nothing; what they name for this alias, nothing, is recorded.
        var entry = Assert.Single(kept.CacheUsages, u => u.Kind == CacheUsageKind.Entry);
        Assert.Equal((Id("Acme-IMAGE_GR"), Path, $$"""{"for":["GRX","{{Image}}"],"names":[]}"""), (entry.ItemId, entry.Path, entry.Value));

        // A record holding no list at all is asked too.
        var plain = Render("DT", Composite);
        Assert.Equal("Acme-DT", Written(plain));
        Assert.Equal($$"""{"for":["DT","{{Composite}}"],"names":[]}""", Assert.Single(plain.CacheUsages, u => u.Kind == CacheUsageKind.Entry).Value);
    }

    [Fact]
    public void The_entry_for_the_alias_found_among_several_names_the_record_to_use_on_another_record()
    {
        var replaced = Render("GR1", Image);

        Assert.Empty(replaced.Holds);
        Assert.Equal("Acme-GR", Written(replaced));

        // Every step is recorded: the alias the record was found by, what its entries named for it, the record that alias
        // led to, and what that record's entries name for the alias it was reached under.
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind)
            == (Id("Acme-IMAGE_GR"), "NameAlias.AliasName and NameAlias.AliasNameTypeID", $"[\"GR1\",\"{Image}\"]", CacheUsageKind.Match));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind)
            == (Id("Acme-IMAGE_GR"), Path, $$"""{"for":["GR1","{{Image}}"],"names":[["GR","{{Composite}}"]]}""", CacheUsageKind.Entry));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind)
            == (Id("Acme-GR"), "NameAlias.AliasName and NameAlias.AliasNameTypeID", $"[\"GR\",\"{Composite}\"]", CacheUsageKind.Match));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Value, u.Kind)
            == (Id("Acme-GR"), Path, $$"""{"for":["GR","{{Composite}}"],"names":[]}""", CacheUsageKind.Entry));
        Assert.Contains(replaced.CacheUsages, u => (u.ItemId, u.Path, u.Kind) == (Id("Acme-GR"), "Code", CacheUsageKind.Value));
    }

    [Fact]
    public void An_entry_naming_another_alias_of_the_same_record_leads_there_and_chains_are_followed_to_the_last()
    {
        // GR2 names GRX, an alias of its own record, which no entry redirects: the record is the one found, reached under GRX.
        var same = Render("GR2", Image);
        Assert.Empty(same.Holds);
        Assert.Equal("Acme-IMAGE_GR", Written(same));
        Assert.Contains(same.CacheUsages, u => u.Kind == CacheUsageKind.Entry && u.Value == $$"""{"for":["GRX","{{Image}}"],"names":[]}""");

        // GRC names GR1 of its own record, whose entry names GR of Acme-GR.
        var chain = Render("GRC", Image);
        Assert.Empty(chain.Holds);
        Assert.Equal("Acme-GR", Written(chain));
        Assert.Equal(3, chain.CacheUsages.Count(u => u.Kind == CacheUsageKind.Entry));
    }

    [Fact]
    public void Two_aliases_of_one_record_found_in_one_render_are_each_recorded()
    {
        // Two curves of one log find Acme-IMAGE_GR by two of its aliases: what found it, and what its entries name, is kept for
        // each, so a version moving either reaches the record.
        var data = Node() + "\n" + Node("Description").Replace("= mnemonic", "= unit", StringComparison.Ordinal);
        var rendered = new MappingRenderer(TestSchema.Mapping(data), TestSchema.Build(), Cache(Curves()), TestSchema.Context())
            .Render(CompositeFindByTests.Record(Image, "GR1", "GRX"));

        Assert.Equal(("Acme-GR", "Acme-IMAGE_GR"), (Written(rendered), rendered.Document["data"]!["Description"]!.GetValue<string>()));
        var image = rendered.CacheUsages.Where(u => u.ItemId == Id("Acme-IMAGE_GR")).ToList();
        Assert.Equal(
            [$"[\"GR1\",\"{Image}\"]", $"[\"GRX\",\"{Image}\"]"],
            image.Where(u => u.Kind == CacheUsageKind.Match).Select(u => u.Value).Order(StringComparer.Ordinal));
        Assert.Equal(2, image.Count(u => u.Kind == CacheUsageKind.Entry));
    }

    [Fact]
    public void The_type_id_and_both_families_of_one_curve_end_at_the_same_record()
    {
        // The lines are written once, with YAML anchors, and repeated on the family nodes.
        var data = $"""
            Symbol:
              $cache: LogCurveType.Code
              $findBy: &byAlias
                - NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = well
                - NameAlias.AliasName = mnemonic
              $redirect: &aliasRedirect
                $entry: {EntryLine}
                $to: {ToLine}
              $required: false
            Description:
              $cache: LogCurveType.LogCurveFamilyID
              $findBy: *byAlias
              $redirect: *aliasRedirect
              $required: false
            Nested:
              Inner:
                $cache: LogCurveType.LogCurveMainFamilyID
                $findBy: *byAlias
                $redirect: *aliasRedirect
                $required: false
            """;
        var chain = Render(data, Curves(), "GRC", Image);

        Assert.Empty(chain.Holds);
        Assert.Equal(
            ("Acme-GR", "Acme-GR-family", "Acme-GR-main-family"),
            (Written(chain), chain.Document["data"]!["Description"]!.GetValue<string>(), chain.Document["data"]!["Nested"]!["Inner"]!.GetValue<string>()));
    }

    [Fact]
    public void A_record_found_by_the_name_alone_is_read_as_found_since_no_alias_set_chooses_an_entry()
    {
        // The row names no alias set: the second line finds the one curve type holding GR1, and no entry is chosen by half an alias.
        var alone = Render("GR1", null);
        Assert.Empty(alone.Holds);
        Assert.Equal("Acme-IMAGE_GR", Written(alone));
        Assert.DoesNotContain(alone.CacheUsages, u => u.Kind == CacheUsageKind.Entry);

        // So too where the row names a set no curve type holds GR1 in: the record was found by the name alone.
        Assert.Equal("Acme-IMAGE_GR", Written(Render("GR1", Composite)));
    }

    [Fact]
    public void An_alias_set_written_as_a_code_meets_the_reference_an_alias_holds_with_an_encoded_space()
    {
        // The row names the set by its code; the alias holds dev:reference-data--AliasNameType:Cased%20Hole_ILT_Interpreted:,
        // the entry the code with its space, and names the set to use escaped, as Cased%20Hole_ILT_Interpreted.
        var byCode = Render("ILT_OLD", CasedHole);
        Assert.Empty(byCode.Holds);
        Assert.Equal("Acme-ILT", Written(byCode));

        // A row holding the set's reference chooses the entry holding its code, and the same record is read.
        var byReference = Render("ILT_OLD", AliasSet(CasedHole));
        Assert.Empty(byReference.Holds);
        Assert.Equal("Acme-ILT", Written(byReference));

        // The entry is chosen ignoring case when no entry meets the alias as written.
        Assert.Equal("Acme-GR", Written(Render("gr1", Image.ToUpperInvariant())));
    }

    [Fact]
    public void Two_entries_for_one_alias_hold_the_record_whatever_required_says()
    {
        var held = Render("DUP", Image);

        Assert.Null(Written(held));
        var reason = Assert.Single(held.Holds);
        Assert.StartsWith(
            $"osdu.data.Symbol: LogCurveType '{Id("Acme-IMAGE_GR")}' holds 2 NameAliasRedirect entries for NameAlias.AliasName 'DUP' and NameAlias.AliasNameTypeID '{Image}', met exactly, "
            + $"in version refs-1 of the cache of partition 'dev' ({{\"AliasName\":\"DUP\",\"AliasNameType\":\"{Image}\",\"RedirectAliasName\":\"GR\",",
            reason,
            StringComparison.Ordinal);
        Assert.EndsWith("), and $redirect reads the alias to use from one; the record keeps one entry per alias", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void An_entry_naming_an_alias_no_record_holds_holds_the_record()
    {
        var held = Render("GRM", Image);

        Assert.Null(Written(held));
        Assert.Equal(
            $"osdu.data.Symbol: LogCurveType '{Id("Acme-IMAGE_GR")}' redirects by its NameAliasRedirect entry for NameAlias.AliasName 'GRM' and NameAlias.AliasNameTypeID '{Image}' "
            + $"to NameAlias.AliasName 'GONE' and NameAlias.AliasNameTypeID '{Composite}', and version refs-1 of the cache of partition 'dev' holds no LogCurveType record holding it, "
            + "so the record to use instead cannot be read",
            Assert.Single(held.Holds));
    }

    [Fact]
    public void Entries_leading_in_a_circle_hold_the_record()
    {
        var held = Render("A1", Image);

        Assert.Null(Written(held));
        Assert.Equal(
            $"osdu.data.Symbol: the NameAliasRedirect entries of LogCurveType in version refs-1 of the cache of partition 'dev' lead in a circle "
            + $"(NameAlias.AliasName 'A1' and NameAlias.AliasNameTypeID '{Image}' of '{Id("Acme-IMAGE_GR")}' to NameAlias.AliasName 'A2' and NameAlias.AliasNameTypeID '{Image}' of '{Id("Acme-IMAGE_GR")}' "
            + $"to NameAlias.AliasName 'A1' and NameAlias.AliasNameTypeID '{Image}' of '{Id("Acme-IMAGE_GR")}'), so no alias of them is the one to use; one of them names no other",
            Assert.Single(held.Holds));

        // A circle over two records holds too.
        var across = Curves(
            Curve("Acme-B", [("B", Composite)], ("B", Composite, "C", Composite)),
            Curve("Acme-C", [("C", Composite)], ("C", Composite, "B", Composite)));
        Assert.Contains("lead in a circle", Assert.Single(Render(Node(), across, "B", Composite).Holds), StringComparison.Ordinal);
    }

    [Fact]
    public void An_entry_naming_the_alias_to_use_at_only_some_fields_is_read_as_found_and_one_holding_several_values_holds_the_record()
    {
        var half = Curves(Curve("Acme-H", [("H", Composite)], ("H", Composite, "GR", null)));
        var read = Render(Node(), half, "H", Composite);
        Assert.Empty(read.Holds);
        Assert.Equal("Acme-H", Written(read));

        var several = new ReferenceType("LogCurveType", "reference-data--LogCurveType",
        [
            new ReferenceItem(Id("Acme-S"), new Dictionary<string, ReferenceValue>(Curve("Acme-S", [("S", Composite)]).Fields, StringComparer.OrdinalIgnoreCase)
            {
                ["NameAliasRedirect"] = ReferenceValue.From(new JsonArray(new JsonObject
                {
                    ["AliasName"] = "S",
                    ["AliasNameType"] = Composite,
                    ["RedirectAliasName"] = new JsonArray("GR", "DT"),
                    ["RedirectAliasNameType"] = Composite,
                })),
            }),
        ]);
        Assert.StartsWith(
            $"osdu.data.Symbol: its NameAliasRedirect entry for NameAlias.AliasName 'S' and NameAlias.AliasNameTypeID '{Composite}', held by LogCurveType '{Id("Acme-S")}' in version refs-1 of the cache of partition 'dev', holds 2 values at 'NameAliasRedirect.RedirectAliasName'",
            Assert.Single(Render(Node(), several, "S", Composite).Holds),
            StringComparison.Ordinal);
    }

    [Fact]
    public void Every_node_reading_a_lookup_reads_the_record_its_entries_lead_to()
    {
        var renderer = new MappingRenderer(
            new DeliveryDocumentLoader().ParseMapping(TestSchema.MappingDocument("""
                Symbol: { $lookup: curve.Code, $required: false }
                Description: { $lookup: curve.LogCurveFamilyID, $required: false }
                """).Replace("parameters:", $"""
                lookups:
                  curve:
                    $cache: LogCurveType
                    $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameTypeID = well
                    $redirect:
                      $entry: {EntryLine}
                      $to: {ToLine}
                parameters:
                """, StringComparison.Ordinal), "thing.yaml"),
            TestSchema.Build(), Cache(Curves()), TestSchema.Context());

        var replaced = renderer.Render(CompositeFindByTests.Record(Image, "GRC"));

        Assert.Empty(replaced.Holds);
        Assert.Equal(("Acme-GR", "Acme-GR-family"), (Written(replaced), replaced.Document["data"]!["Description"]!.GetValue<string>()));
    }

    [Fact]
    public void The_entry_form_is_read_into_the_model_and_said_in_the_outline()
    {
        var mapping = TestSchema.Mapping(Node());
        var redirect = Assert.Single(Assert.Single(mapping.Entries, e => e.Target.Text == "osdu.data.Symbol").Redirect);

        Assert.Equal(("NameAliasRedirect", EntryLine, ToLine), (redirect.Entry!.List, redirect.Entry.ToString(), string.Join(" and ", redirect.Comparisons)));
        Assert.Equal(("AliasName", "RedirectAliasNameType"), (redirect.Entry.Inside(redirect.Entry.Key[0].Field), redirect.Entry.Inside(redirect.Comparisons[1].From)));

        var symbol = Walk(MappingOutline.Of(mapping).Record).Single(node => node.Path == "data.Symbol");
        var said = Assert.Single(Assert.Single(symbol.Flow!.Steps, s => s.Kind == "find").Lookups).Redirect!;
        Assert.Equal(("NameAliasRedirect", $"$redirect: {{ $entry: {EntryLine}, $to: {ToLine} }}"), (said.List, said.Text));
        Assert.Equal([new MappingOutlineMatch("AliasName", "NameAlias.AliasName"), new MappingOutlineMatch("AliasNameType", "NameAlias.AliasNameTypeID", And: true)], said.Entry);
        Assert.Equal([new MappingOutlineMatch("NameAlias.AliasName", "RedirectAliasName"), new MappingOutlineMatch("NameAlias.AliasNameTypeID", "RedirectAliasNameType", And: true)], said.To);
        Assert.StartsWith("The entry of NameAliasRedirect for what the record was found by names the record to use in its place", said.Detail, StringComparison.Ordinal);

        // The node's line, which the canvas's search reads, says that the record found is redirected and by what.
        Assert.EndsWith(") or NameAlias.AliasName = dataset.mnemonic, redirected by its NameAliasRedirect entry", symbol.Flow.Summary, StringComparison.Ordinal);

        // The list is one field of the cached type, whatever of its entry the redirect reads.
        Assert.Equal(
            [("NameAlias.AliasName", true, false, 0), ("NameAlias.AliasNameTypeID", true, false, 0), ("NameAliasRedirect", false, true, 0), ("Code", false, false, 1)],
            MappingOutline.Of(mapping).Sources.Single(source => source.Name == "LogCurveType").Fields.Select(field => (field.Name, field.Match, field.Redirects, field.Reads)));

        // A findBy line writing its fields from data. names the same fields.
        var written = MappingOutline.Of(TestSchema.Mapping(Node().Replace("- NameAlias.AliasName = mnemonic and NameAlias.", "- data.NameAlias.AliasName = mnemonic and data.NameAlias.", StringComparison.Ordinal)));
        Assert.Contains(written.Sources.Single(source => source.Name == "LogCurveType").Fields, field => field is { Name: "data.NameAlias.AliasNameTypeID", Match: true });
        Assert.DoesNotContain(written.Sources.Single(source => source.Name == "LogCurveType").Fields, field => field.Name == "NameAlias.AliasNameTypeID");
    }

    private static IEnumerable<MappingOutlineNode> Walk(IEnumerable<MappingOutlineNode> nodes)
        => nodes.SelectMany(node => Walk(node.Children).Prepend(node));

    [Theory]
    [InlineData($"{{ $entry: {EntryLine} }}", "needs $to: $to names the record to use by what the entry holds")]
    [InlineData($"{{ $to: {ToLine} }}", "needs $entry: $entry says which entry of the list applies")]
    [InlineData($"{{ $entry: {EntryLine}, $to: {ToLine}, $from: x }}", "takes $entry and $to, not '$from'")]
    [InlineData($"{{ $entry: [ {EntryLine} ], $to: {ToLine} }}", "$redirect.$entry is one line, its comparisons joined by and")]
    [InlineData($"[ {{ $entry: {EntryLine}, $to: {ToLine} }} ]", "is written alone")]
    [InlineData("{ $entry: Redirects.AliasName = NameAlias.AliasName, $to: NameAlias.AliasName = Others.RedirectAliasName }", "these share no list")]
    [InlineData(
        "{ $entry: NameAliasRedirect.AliasName = mnemonic and NameAliasRedirect.AliasNameType = well, $to: " + ToLine + " }",
        "chooses the entry by 'mnemonic', which $to does not name the record to use by")]
    [InlineData(
        "{ $entry: NameAliasRedirect.AliasName = NameAlias.AliasName, $to: " + ToLine + " }",
        "names the record to use by 'NameAlias.AliasNameTypeID', which $entry does not choose the entry by")]
    [InlineData(
        "{ $entry: NameAliasRedirect.AliasName = NameAlias.AliasName and NameAliasRedirect.AliasNameType = $dataset.well, $to: " + ToLine + " }",
        "names '$dataset.well' as a field of the record found")]
    [InlineData(
        "{ $entry: NameAliasRedirect.AliasName = NameAliasRedirect.Other and NameAliasRedirect.AliasNameType = NameAlias.AliasNameTypeID, $to: " + ToLine + " }",
        "names 'NameAliasRedirect.Other' as a field of the record, and it lies in NameAliasRedirect")]
    public void An_entry_redirect_is_refused_when_it_cannot_say_which_entry_and_which_record(string redirect, string message)
        => Assert.Contains(message, Assert.Throws<FlowValidationException>(() => TestSchema.Mapping(Node(redirect: redirect))).Message, StringComparison.Ordinal);

    [Fact]
    public void An_entry_redirect_is_refused_on_a_node_no_findBy_line_of_which_compares_the_alias()
    {
        var data = $$"""
            Symbol:
              $cache: LogCurveType.Code
              $findBy: NameAlias.AliasName = mnemonic
              $redirect: { $entry: {{EntryLine}}, $to: {{ToLine}} }
            """;

        Assert.Contains(
            "chooses the entry by the values a $findBy line compared at NameAlias.AliasName and NameAlias.AliasNameTypeID to find the record, and no $findBy line compares all of them",
            Assert.Throws<FlowValidationException>(() => TestSchema.Mapping(data)).Message,
            StringComparison.Ordinal);
    }

    private static IReadOnlyList<ValidationIssue> Check(ReferenceType types, string? redirect = null)
        => Preflight.Check(TestSchema.Mapping(redirect is null ? Node() : Node(redirect: redirect)), TestSchema.Build(), Cache(types), TestSchema.Context(), sourceColumns: null)
            .Where(i => i.Message.Contains("redirect", StringComparison.OrdinalIgnoreCase) || i.Message.Contains("entr", StringComparison.OrdinalIgnoreCase))
            .ToList();

    [Fact]
    public void The_preflight_reads_every_entry_of_the_version_as_a_render_would()
    {
        var clean = new ReferenceType("LogCurveType", "reference-data--LogCurveType", Curves().Items.Where(item => !item.Id.EndsWith("IMAGE_GR", StringComparison.Ordinal)));
        Assert.Empty(Check(clean));

        // Acme-IMAGE_GR's entries for A1, A2 (a circle), GRM (an alias no record holds) and DUP (twice) lead nowhere.
        var issues = Check(Curves());
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Warning && i.Message.Contains(
            $"5 NameAliasRedirect entr(ies) of cache version 'refs-1' of LogCurveType redirect to no record a render can use, and a row finding the record by the alias is held; the first: the NameAliasRedirect entries of LogCurveType in cache version 'refs-1' lead in a circle",
            StringComparison.Ordinal));

        // An entry for an alias its record does not hold is read by no lookup; one holding half an alias, or naming half of one, says so too.
        var stray = Check(Curves(
            Curve("Acme-X", [("X", Composite)], ("Y", Composite, "GR", Composite)),
            Curve("Acme-P", [("P", Composite)], ("P", " ", "GR", Composite)),
            Curve("Acme-H", [("H", Composite)], ("H", Composite, "GR", null))));
        Assert.Contains(stray, i => i.Message.Contains(
            $"1 NameAliasRedirect entr(ies) of cache version 'refs-1' of LogCurveType are for an alias their own record does not hold at NameAlias.AliasName and NameAlias.AliasNameTypeID, so no lookup reads them; the first: LogCurveType '{Id("Acme-X")}' holds",
            StringComparison.Ordinal));
        Assert.Contains(stray, i => i.Message.Contains("1 NameAliasRedirect entr(ies) of cache version 'refs-1' of LogCurveType hold only part of the alias they are for", StringComparison.Ordinal)
            && i.Message.Contains("with nothing at AliasNameType", StringComparison.Ordinal));
        Assert.Contains(stray, i => i.Message.Contains(
            "1 NameAliasRedirect entr(ies) of cache version 'refs-1' of LogCurveType name the alias to use at only some of RedirectAliasName and RedirectAliasNameType, so they name none",
            StringComparison.Ordinal));
    }

    [Fact]
    public void The_preflight_names_a_mistyped_list_or_field_and_refuses_a_list_kept_apart()
    {
        Assert.Contains(Check(Curves(), $"{{ $entry: {EntryLine.Replace("NameAliasRedirect.", "NameAliasRedirects.", StringComparison.Ordinal)}, $to: {ToLine.Replace("NameAliasRedirect.", "NameAliasRedirects.", StringComparison.Ordinal)} }}"),
            i => i.Severity == IssueSeverity.Warning && i.Message.Contains("no LogCurveType record of cache version 'refs-1' holds 'NameAliasRedirects', so no record found is redirected", StringComparison.Ordinal));

        Assert.Contains(Check(Curves(), $"{{ $entry: {EntryLine.Replace(".AliasNameType =", ".AliasNameTyp =", StringComparison.Ordinal)}, $to: {ToLine} }}"),
            i => i.Severity == IssueSeverity.Warning && i.Message.Contains(
                "reads 'AliasNameTyp' of each NameAliasRedirect entry, and no entry of cache version 'refs-1' holds it, so no entry is chosen; check the name. The entries hold: AliasName, AliasNameType, RedirectAliasName, RedirectAliasNameType.",
                StringComparison.Ordinal));

        // A field of the record OSDU's alias items do not hold, written so on the findBy line too, could redirect to no record.
        var mistyped = $"""
            Symbol:
              $cache: LogCurveType.Code
              $findBy: NameAlias.AliasName = mnemonic and NameAlias.AliasNameType = well
              $redirect:
                $entry: {EntryLine.Replace("= NameAlias.AliasNameTypeID", "= NameAlias.AliasNameType", StringComparison.Ordinal)}
                $to: {ToLine.Replace("NameAlias.AliasNameTypeID =", "NameAlias.AliasNameType =", StringComparison.Ordinal)}
              $required: false
            """;
        Assert.Contains(
            Preflight.Check(TestSchema.Mapping(mistyped), TestSchema.Build(), Cache(Curves()), TestSchema.Context(), sourceColumns: null),
            i => i.Severity == IssueSeverity.Error && i.Message.Contains("and cache version 'refs-1' does not cache 'NameAlias.AliasNameType', so no record could be redirected to. Its records hold 'NameAlias.AliasNameTypeID'", StringComparison.Ordinal));

        var apart = new ReferenceType("LogCurveType", "reference-data--LogCurveType", Curves().Items.Select(item => item.Fields.TryGetValue("NameAliasRedirect", out var list)
            ? new ReferenceItem(item.Id, new Dictionary<string, ReferenceValue>(item.Fields.Where(f => f.Key != "NameAliasRedirect"), StringComparer.OrdinalIgnoreCase)
            {
                ["NameAliasRedirect.AliasName"] = list.Select("AliasName")!,
                ["NameAliasRedirect.RedirectAliasName"] = list.Select("RedirectAliasName")!,
            })
            : item));
        Assert.Contains(Check(apart), i => i.Severity == IssueSeverity.Error && i.Message.Contains(
            "reads entries of NameAliasRedirect, and cache version 'refs-1' keeps NameAliasRedirect.AliasName, NameAliasRedirect.RedirectAliasName as fields of their own, so which values one entry holds together is lost",
            StringComparison.Ordinal));
    }

    [Fact]
    public void A_question_asked_of_a_record_is_read_back_from_what_the_ledger_keeps_and_a_tag_says_it()
    {
        var types = Curves();
        var image = types.ById(Id("Acme-IMAGE_GR"))!;
        var question = new EntryQuestion("NameAliasRedirect", ["AliasName", "AliasNameType"], ["RedirectAliasName", "RedirectAliasNameType"], ["GR1", Image], IgnoreSeparators: false, CaseSensitive: false);
        var usage = question.Usage("LogCurveType", image.Id, question.Ask(types, image))!;

        var read = EntryQuestion.Parse(usage.Path, usage.Value)!;
        Assert.Equal(question.List, read.List);
        Assert.Equal(question.Key, read.Key);
        Assert.Equal(question.To, read.To);
        Assert.Equal(question.Values, read.Values);
        Assert.Equal(question.Asked, read.Asked);
        Assert.Equal(usage.Value, read.ValueText(read.Ask(types, image)));
        var exact = question with { CaseSensitive = true };
        Assert.True(EntryQuestion.Parse(usage.Path, exact.ValueText(exact.Ask(types, image)))!.CaseSensitive);
        Assert.Null(EntryQuestion.Parse("NameAlias.AliasName", usage.Value));
        Assert.Null(EntryQuestion.Parse(usage.Path, usage.Value[..20]));

        var tag = new UpdateTag
        {
            Scope = "dev",
            TypeName = "LogCurveType",
            ItemId = image.Id,
            Path = usage.Path,
            Change = "changed",
            OldValue = usage.Value,
            NewValue = $$"""{"for":["GR1","{{Image}}"],"names":[]}""",
            ToVersion = "refs-2",
            Mode = "auto",
        };
        Assert.Equal(
            $"LogCurveType '{image.Id}': what its NameAliasRedirect entries name for AliasName 'GR1' and AliasNameType '{Image}' changed from RedirectAliasName 'GR' and RedirectAliasNameType '{Composite}' to nothing",
            tag.Describe());
        Assert.Equal($"LogCurveType '{image.Id}': what its NameAliasRedirect entries name for an alias changed", tag.DescribeWithoutValues());
    }
}
