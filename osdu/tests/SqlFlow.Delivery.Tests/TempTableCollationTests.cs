using System.Text.RegularExpressions;
using Xunit;

namespace SqlFlow.Delivery.Tests;

/// <summary>
/// Every temporary table the module's SQL creates names the collation of each of its text columns
/// (osdu/docs/reference/concepts/database.md, The database's collation). A temporary table's column that names none takes
/// <c>tempdb</c>'s collation, and on a catalog whose collation differs (an Azure SQL database created with one of its own,
/// a server whose databases were created under another default) every comparison of it with a catalog column fails to
/// compile. The suites' database takes the server's collation, which is <c>tempdb</c>'s, so only this reading of the
/// sources finds such a column before a deployment does; <see cref="CatalogCollationTests"/> runs the ledger on a catalog
/// of another collation.
/// </summary>
public sealed partial class TempTableCollationTests
{
    [Fact]
    public void Every_text_column_of_a_temporary_table_the_module_creates_names_its_collation()
    {
        var unnamed = new List<string>();
        var tables = 0;
        foreach (var file in Sources())
        {
            var text = File.ReadAllText(file);
            foreach (Match create in CreateTemporaryTable().Matches(text))
            {
                tables++;
                foreach (var column in Columns(Body(text, create.Index + create.Length - 1)))
                {
                    if (TextType().IsMatch(column) && !Collate().IsMatch(column))
                    {
                        unnamed.Add($"{Relative(file)}:{Line(text, create.Index)} {create.Groups["table"].Value}: {Flat(column)}");
                    }
                }
            }

            // A column a builder appends in code (", [" + name + "] nvarchar(max) NULL") is a text column all the same.
            foreach (Match appended in AppendedTextColumn().Matches(text))
            {
                if (!Collate().IsMatch(appended.Value))
                {
                    unnamed.Add($"{Relative(file)}:{Line(text, appended.Index)} a column appended in code: {Flat(appended.Value)}");
                }
            }
        }

        // The ledger stages through dozens of them (50 when this test was written); a handful means the reading lost them.
        Assert.True(tables >= 20, $"The reading found {tables} temporary tables in osdu/src, far fewer than the ledger creates: the pattern no longer finds them.");
        Assert.True(
            unnamed.Count == 0,
            $"{unnamed.Count} text columns of temporary tables name no collation, so they take tempdb's and cannot be compared with a column of a "
            + "catalog of another collation. Name the collation of the column each one meets: COLLATE DATABASE_DEFAULT for one the catalog "
            + "keeps in its default, COLLATE Latin1_General_100_BIN2 for an OSDU id or a text a dimension compares exactly.\n"
            + string.Join('\n', unnamed));
    }

    [Theory]
    [InlineData("CREATE TABLE #T ([K] int NOT NULL, [Name] nvarchar(200) NOT NULL);", 1)]
    [InlineData("CREATE TABLE #T ([K] int NOT NULL, [Name] nvarchar(200) COLLATE DATABASE_DEFAULT NOT NULL);", 0)]
    [InlineData("CREATE TABLE #T ([Id] nvarchar(500) COLLATE Latin1_General_100_BIN2 NULL, [Note] nvarchar(max) NULL, [Code] char(2) NULL);", 2)]
    [InlineData("CREATE TABLE #T ([Original] nvarchar({{DeliveryDimensionValue.MaxKeyLength}}) NOT NULL, [Bytes] AS CAST(DATALENGTH([Original]) AS smallint) PERSISTED, PRIMARY KEY ([Original]));", 1)]
    [InlineData("CREATE TABLE #T ([K] int NOT NULL, [When] datetime2 NULL, [Hash] binary(32) NULL);", 0)]
    [InlineData("CREATE TABLE #T ([Original] nvarchar({DeliveryDimensionValue.MaxKeyLength}) COLLATE {Exact} NOT NULL);", 0)]
    public void The_reading_finds_a_text_column_that_names_no_collation(string sql, int unnamed)
    {
        var create = CreateTemporaryTable().Match(sql);
        Assert.True(create.Success);
        var found = Columns(Body(sql, create.Index + create.Length - 1)).Count(c => TextType().IsMatch(c) && !Collate().IsMatch(c));
        Assert.Equal(unnamed, found);
    }

    [Theory]
    [InlineData("""create.Append(", [").Append(name).Append("] nvarchar(max) NULL");""", 1)]
    [InlineData("""create.Append(", [M] nvarchar(max) NULL");""", 1)]
    [InlineData("""create.Append(", [").Append(name).Append("] nvarchar(max) COLLATE DATABASE_DEFAULT NULL");""", 0)]
    [InlineData("""create.Append(", [").Append(name).Append("] bigint NULL");""", 0)]
    public void The_reading_finds_a_text_column_a_builder_appends_that_names_no_collation(string code, int unnamed)
        => Assert.Equal(unnamed, AppendedTextColumn().Matches(code).Count(m => !Collate().IsMatch(m.Value)));

    /// <summary>The C# sources of the module, whose SQL is written as text in them.</summary>
    private static IEnumerable<string> Sources()
        => Directory.EnumerateFiles(RepositoryRoot.Combine("osdu", "src"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(p => p is "bin" or "obj"))
            .Order(StringComparer.Ordinal);

    /// <summary>The text between the parenthesis at <paramref name="open"/> and the one that closes it.</summary>
    private static string Body(string text, int open)
    {
        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '(')
            {
                depth++;
            }
            else if (text[i] == ')' && --depth == 0)
            {
                return text[(open + 1)..i];
            }
        }

        return text[(open + 1)..];
    }

    /// <summary>A table's definitions, split at the commas outside parentheses.</summary>
    private static IEnumerable<string> Columns(string body)
    {
        var depth = 0;
        var start = 0;
        for (var i = 0; i < body.Length; i++)
        {
            switch (body[i])
            {
                case '(':
                    depth++;
                    break;
                case ')':
                    depth--;
                    break;
                case ',' when depth == 0:
                    yield return body[start..i];
                    start = i + 1;
                    break;
            }
        }

        yield return body[start..];
    }

    private static int Line(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    private static string Flat(string column) => Whitespace().Replace(column, " ").Trim();

    private static string Relative(string file) => Path.GetRelativePath(RepositoryRoot.Path, file).Replace('\\', '/');

    [GeneratedRegex(@"CREATE\s+TABLE\s+(?<table>#\w+)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CreateTemporaryTable();

    /// <summary>A column definition of a text type: its name, then char, nchar, varchar, nvarchar or sysname.</summary>
    [GeneratedRegex(@"^\s*\[[^\]]+\]\s+(n?(var)?char\b|sysname\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TextType();

    /// <summary>A collation named as it is, or by a constant interpolated into the text (<c>COLLATE {Exact}</c>).</summary>
    [GeneratedRegex(@"\bCOLLATE\s+(\w+|\{+[\w.]+\}+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Collate();

    /// <summary>
    /// A string a builder appends that gives a column a text type: one that goes on a name written before it
    /// (<c>"] nvarchar(max) NULL"</c>), or one that names the column too (<c>", [M] nvarchar(max) NULL"</c>).
    /// </summary>
    [GeneratedRegex(@"""(,\s*\[[^\]""\r\n]+)?\]\s*n?(var)?char\s*\([^""\r\n]*""", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AppendedTextColumn();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
