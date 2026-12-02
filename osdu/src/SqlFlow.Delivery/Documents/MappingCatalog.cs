using SqlFlow.Core;
using SqlFlow.Core.Runs;
using SqlFlow.Delivery.Model;
using SqlFlow.Delivery.Templates;

namespace SqlFlow.Delivery.Documents;

/// <summary>
/// Locates pinned mappings on disk. A mapping <c>WellLog@1.4.0</c> is the file <c>WellLog@1.4.0.yaml</c> (or
/// <c>WellLog/1.4.0.yaml</c>) under the mappings directory. The file must declare the same name and version it is
/// filed under, so a reference always resolves to exactly the artifact that was reviewed.
/// </summary>
public sealed class MappingCatalog
{
    private readonly string _directory;
    private readonly DeliveryDocumentLoader _loader;
    private readonly FolderTemplates _templates;
    private readonly MappingWorkingCopy? _workingCopy;

    /// <param name="directory">The mappings directory.</param>
    /// <param name="loader">Reads each mapping document.</param>
    /// <param name="templates">
    /// The template folders a mapping that names its template's kind alone is settled from: those on the mapping file's
    /// path, up to the repository's top when the caller knows it (lineage reads a checkout), and otherwise up to the folder
    /// holding <c>.git</c>.
    /// </param>
    /// <param name="workingCopy">
    /// The text an editor holds of one of the mappings, read in place of its file (<see cref="MappingWorkingCopy"/>); null
    /// reads every mapping from its file.
    /// </param>
    public MappingCatalog(string directory, DeliveryDocumentLoader loader, FolderTemplates? templates = null, MappingWorkingCopy? workingCopy = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(loader);
        _directory = directory;
        _loader = loader;
        _templates = templates ?? FolderTemplates.Default;
        _workingCopy = workingCopy;
    }

    public string Directory => _directory;

    /// <summary>The text read in place of one mapping's file, or null when every mapping is read from its file.</summary>
    public MappingWorkingCopy? WorkingCopy => _workingCopy;

    public MappingDefinition Load(string reference) => Load(reference, path => path);

    /// <summary>
    /// Loads the mapping <paramref name="reference"/> pins, naming every file and folder in its messages as
    /// <paramref name="shown"/> gives it (a path relative to the repository, say). The reference names a file under the
    /// directory and nothing else: a name or version carrying a path is refused before any file is looked at.
    /// </summary>
    public MappingDefinition Load(string reference, Func<string, string> shown)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);
        ArgumentNullException.ThrowIfNull(shown);
        var at = reference.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at == reference.Length - 1)
        {
            throw new FlowValidationException($"Mapping reference '{reference}' must be pinned as 'Name@version'.");
        }

        var name = reference[..at];
        var version = reference[(at + 1)..];
        if (NamesAPath(name) || NamesAPath(version))
        {
            throw new FlowValidationException(
                $"Mapping reference '{reference}' names a path; a mapping is named by its name and version alone, without '/', '\\' or '..'.");
        }

        var candidates = new[]
        {
            Path.Combine(_directory, $"{name}@{version}.yaml"),
            Path.Combine(_directory, $"{name}@{version}.yml"),
            Path.Combine(_directory, name, $"{version}.yaml"),
            Path.Combine(_directory, name, $"{version}.yml"),
        };

        var path = candidates.FirstOrDefault(File.Exists)
            ?? throw new FlowValidationException(
                $"Mapping '{reference}' was not found under '{shown(_directory)}'. Expected one of: {string.Join(", ", candidates.Select(Path.GetFileName))}.");

        if (_workingCopy is { } copy && copy.Reference.Equals(reference, StringComparison.Ordinal))
        {
            return LoadWorkingCopy(copy, path, shown(path), name);
        }

        var mapping = _loader.LoadMapping(path, shown(path), _templates);
        if (!mapping.Name.Equals(name, StringComparison.Ordinal) || !mapping.Version.Equals(version, StringComparison.Ordinal))
        {
            throw new FlowValidationException(
                $"{shown(path)}: declares '{mapping.Reference}' but is filed as '{reference}'. The file name and the document must agree.");
        }

        return mapping;
    }

    /// <summary>
    /// The working copy's text read as the file at <paramref name="path"/> would be: its templates settled from the folders on
    /// that file's path, every message naming the file as the editor's text. It may declare a version the file does not, since
    /// an editor that raised the version renders what it holds; it must declare the mapping's name, or it is another mapping.
    /// </summary>
    private MappingDefinition LoadWorkingCopy(MappingWorkingCopy copy, string path, string shownPath, string name)
    {
        var full = Path.GetFullPath(path);
        var source = $"{shownPath} (the editor's text)";
        var mapping = _loader.ParseMapping(copy.Yaml, source, _templates.ForKindsAlone(full), full);
        if (!mapping.Name.Equals(name, StringComparison.Ordinal))
        {
            throw new FlowValidationException(
                $"{source}: declares mapping '{mapping.Name}', and it stands in for '{copy.Reference}', the mapping the flow renders with; a working copy renders in place of the same mapping, so keep its name '{name}'.");
        }

        return mapping;
    }

    private static bool NamesAPath(string part)
        => part.Contains('/', StringComparison.Ordinal) || part.Contains('\\', StringComparison.Ordinal) || part.Contains("..", StringComparison.Ordinal)
            || Path.IsPathRooted(part);

    public IReadOnlyList<string> List()
    {
        if (!System.IO.Directory.Exists(_directory))
        {
            return [];
        }

        return System.IO.Directory.EnumerateFiles(_directory, "*.y*ml", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => n is not null && n.Contains('@', StringComparison.Ordinal))
            .Cast<string>()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>Resolves a flow's declared parameters against supplied values and substitutes tokens.</summary>
/// <summary>
/// The text an editor holds of a mapping, rendered in place of the file the estate synced
/// (osdu/docs/reference/guides/vscode.md): a preview from the working copy's page renders the staged rows with what is being
/// written, before it is pushed or synced. It stands in for the mapping <see cref="Reference"/> pins wherever a flow, or an
/// enrichment of it, reads that mapping; nothing it renders is written to the ledger or sent.
/// </summary>
/// <param name="Reference">The mapping it stands in for, <c>Name@version</c>, as the flow pins it.</param>
/// <param name="Yaml">The mapping document as the editor holds it.</param>
public sealed record MappingWorkingCopy(string Reference, string Yaml)
{
    /// <summary>The longest reference a working copy names.</summary>
    public const int MaxReferenceLength = 256;

    /// <summary>
    /// Why <paramref name="reference"/> and <paramref name="yaml"/> make no working copy (no reference, one that is not
    /// <c>Name@version</c>, no text, a text longer than <paramref name="maxLength"/>), or null when they make one.
    /// </summary>
    public static string? Problem(string? reference, string? yaml, int maxLength)
    {
        var trimmed = reference?.Trim() ?? string.Empty;
        var at = trimmed.IndexOf('@', StringComparison.Ordinal);
        if (trimmed.Length == 0 || trimmed.Length > MaxReferenceLength || at <= 0 || at == trimmed.Length - 1 || trimmed.Any(char.IsControl))
        {
            return "Name the mapping the working copy stands in for as Name@version, as the flow pins it.";
        }

        if (string.IsNullOrWhiteSpace(yaml))
        {
            return $"Send the text of the working copy of {trimmed}.";
        }

        return yaml.Length > maxLength
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The working copy of {trimmed} is {yaml.Length:N0} characters; a preview renders one of at most {maxLength:N0}.")
            : null;
    }
}

public static class FlowParameters
{
    /// <summary>The separator a location puts between the values of a parameter a run gives several (<see cref="WorkLocation"/>).</summary>
    public const char LocationListSeparator = '+';

    /// <summary>Which parameters of a delivery flow take several values, in the words a refusal names them by.</summary>
    public const string ScopeSeveralValuesRule = "a parameter source.record.scope binds";

    /// <summary>
    /// Returns the effective parameter values: supplied values, then defaults; throws when a required parameter is
    /// missing, an undeclared one is supplied, or a value is not one of a parameter's choices. A parameter
    /// <c>source.record.scope</c> binds may be given several values (a <see cref="RunValueList"/>), which select the rows
    /// holding any of them; they resolve to their set, in ordinal order and each once, so the same values named in another
    /// order are the same scope.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Resolve(FlowDefinition flow, IReadOnlyDictionary<string, string>? supplied)
    {
        ArgumentNullException.ThrowIfNull(flow);
        return Resolve(flow.Parameters, flow.SourcePath ?? flow.Name, supplied, flow.Source.Record.Scope.Values);
    }

    /// <summary>
    /// The same resolution over any declared parameter set (a retrieval flow's, say); <paramref name="where"/> names the
    /// document in errors. Only the parameters <paramref name="takingSeveral"/> names may be given several values; a list
    /// given to any other is refused, since a query or a location it fills takes one. The rule is SQLFlow's one rule for a
    /// run's values (<see cref="RunValueResolution"/>), which a run form and a schedule's preview explain them with.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Resolve(
        IReadOnlyDictionary<string, FlowParameter> parameters, string where, IReadOnlyDictionary<string, string>? supplied, IEnumerable<string>? takingSeveral = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var values = RunValueResolution.Resolve(RunInputs(parameters, takingSeveral), supplied, where);
        return values.ToDictionary(v => v.Key, v => RunValueList.IsList(v.Value) ? SetOf(v.Value) : v.Value, StringComparer.Ordinal);
    }

    /// <summary>
    /// What a run of a flow declaring <paramref name="parameters"/> may be given for them, as SQLFlow describes it to a run
    /// form (<see cref="FlowRunInputs"/>): each parameter in the document's order, those <paramref name="takingSeveral"/>
    /// names taking several values, and <paramref name="lookup"/> saying where a parameter's values are looked up, when they
    /// are. The kind adds its own run values and settings.
    /// </summary>
    public static FlowRunInputs RunInputs(
        IReadOnlyDictionary<string, FlowParameter> parameters, IEnumerable<string>? takingSeveral = null, Func<string, FlowParameter, string?>? lookup = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var several = takingSeveral?.ToHashSet(StringComparer.Ordinal) ?? [];
        return new FlowRunInputs
        {
            Parameters = parameters.Select(p => new DeclaredRunParameter
            {
                Name = p.Key,
                Required = p.Value.Required,
                Default = p.Value.Default,
                Description = p.Value.Description,
                TakesSeveral = several.Contains(p.Key),
                Choices = p.Value.Choices ?? [],
                Lookup = lookup?.Invoke(p.Key, p.Value),
            }).ToList(),
            SeveralValuesRule = several.Count > 0 ? ScopeSeveralValuesRule : null,
        };
    }

    /// <summary>
    /// What a mapping's parameters take from the values its flow gives under <c>render.parameters</c>, by the same rule a
    /// run's values follow: the value given, else the mapping's default, else none, a required one without either and a
    /// value the mapping does not declare each naming its problem. A mapping parameter takes any text, a list's included.
    /// </summary>
    public static IReadOnlyList<ResolvedRunValue> ExplainMapping(MappingDefinition mapping, IReadOnlyDictionary<string, string> supplied)
    {
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentNullException.ThrowIfNull(supplied);
        var inputs = new FlowRunInputs
        {
            Parameters = mapping.Parameters.Select(p => new DeclaredRunParameter
            {
                Name = p.Key,
                Required = p.Value.Required,
                Default = p.Value.Default,
                Description = p.Value.Description,
                TakesSeveral = true,
            }).ToList(),
        };
        return RunValueResolution.Explain(inputs, supplied);
    }

    /// <summary>
    /// The values a scope parameter is given as a set: each once, in ordinal order, so the scope a run reads (and the
    /// watermark it keeps) is the same whatever order the values were named in.
    /// </summary>
    private static string SetOf(string list)
        => RunValueList.Of(RunValueList.Items(list).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    /// <summary>
    /// Substitutes <c>{name}</c> tokens in a string from the resolved values. A token whose parameter the run gives several
    /// values is refused: the text it fills (a query, a location) takes one.
    /// </summary>
    public static string Substitute(string text, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(values);
        return System.Text.RegularExpressions.Regex.Replace(text, @"\{(?<name>[A-Za-z0-9_]+)\}", m =>
        {
            var name = m.Groups["name"].Value;
            if (!values.TryGetValue(name, out var v))
            {
                return m.Value;
            }

            return RunValueList.IsList(v)
                ? throw new FlowValidationException(
                    $"Parameter '{name}' is given {RunValueList.Items(v).Count} values, and '{{{name}}}' fills '{text}', which takes one; run one value at a time.")
                : v;
        });
    }

    /// <summary>
    /// The work root the intake writes batches under: <c>source.work</c> with its tokens substituted, resolved against the
    /// flow file. A parameter the run gives several values fills its token with them joined by <see cref="LocationListSeparator"/>
    /// (<c>COMPOSITE+WIRELINE</c>): the root only keeps one run's batches apart from another's, and a set of values names a
    /// folder of its own as one value does.
    /// </summary>
    public static string WorkLocation(FlowDefinition flow, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(values);
        var joined = values.ToDictionary(
            v => v.Key,
            v => RunValueList.IsList(v.Value) ? string.Join(LocationListSeparator, RunValueList.Items(v.Value)) : v.Value,
            StringComparer.Ordinal);
        return ResolvePath(flow, flow.Source.Work, joined, "source.work");
    }

    /// <summary>
    /// The scope predicate's values: each column <c>source.record.scope</c> names, with the value of the parameter it binds.
    /// Throws when a bound parameter has no value, which a resolved parameter set never lacks.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ScopeValues(FlowDefinition flow, IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentNullException.ThrowIfNull(values);
        var scope = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (column, parameter) in flow.Source.Record.Scope)
        {
            scope[column] = values.TryGetValue(parameter, out var value)
                ? value
                : throw new FlowValidationException(
                    $"{flow.SourcePath ?? flow.Name}: source.record.scope binds column '{column}' to parameter '{parameter}', which has no value for this run.");
        }

        return scope;
    }

    /// <summary>
    /// A location a flow declares (a work root or a payload root), its tokens substituted and resolved: a
    /// storage URI as written, a rooted path as it is, a relative path against the flow file's folder. A parameter value that
    /// would climb out of the declared location (a separator or '..') is refused, because these locations bound what a run
    /// may read and write; so is a parameter the run gives several values, since the files a payload root names sit under one
    /// of them (<see cref="WorkLocation"/> joins them first).
    /// </summary>
    public static string ResolvePath(FlowDefinition flow, string declared, IReadOnlyDictionary<string, string> values, string what)
    {
        ArgumentNullException.ThrowIfNull(flow);
        ArgumentException.ThrowIfNullOrWhiteSpace(declared);
        ArgumentNullException.ThrowIfNull(values);
        var where = flow.SourcePath ?? flow.Name;
        foreach (var token in FlowMapper.Tokens(declared))
        {
            if (values.TryGetValue(token, out var several) && RunValueList.IsList(several))
            {
                throw new FlowValidationException(
                    $"{where}: parameter '{token}' is given {RunValueList.Items(several).Count} values, and {what} is a location that takes one: run one value at a time.");
            }

            if (values.TryGetValue(token, out var value)
                && (value.Contains('/', StringComparison.Ordinal) || value.Contains('\\', StringComparison.Ordinal) || value.Contains("..", StringComparison.Ordinal)))
            {
                throw new FlowValidationException(
                    $"{where}: parameter '{token}' is substituted into {what}, a location, so its value must not contain '/', '\\' or '..'.");
            }
        }

        var text = Substitute(declared, values).Trim();
        if (text.Contains("://", StringComparison.Ordinal))
        {
            return text.TrimEnd('/');
        }

        if (Path.IsPathRooted(text))
        {
            return Path.GetFullPath(text);
        }

        var baseDirectory = flow.SourcePath is { } path
            ? Path.GetDirectoryName(Path.GetFullPath(path)) ?? System.IO.Directory.GetCurrentDirectory()
            : System.IO.Directory.GetCurrentDirectory();
        return Path.GetFullPath(Path.Combine(baseDirectory, text));
    }
}
