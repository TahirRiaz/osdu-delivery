using System.Text.Json.Nodes;
using SqlFlow.Delivery.Templates;

namespace SqlFlow.Delivery.Rendering;

/// <summary>
/// What a node's <c>$alsoSet</c> gives one property of the item in hand (osdu/docs/reference/flow/mapping-lookups-redirect-entry.md,
/// Changing what belongs with the value), before the item writes it: the value, converted to the property's type, and the
/// entry it was read from.
/// </summary>
/// <param name="Target">The property set.</param>
/// <param name="Value">The value the entry followed gives it.</param>
/// <param name="By">The variable the redirected node fills.</param>
/// <param name="Type">The cached type the entry's record is of.</param>
/// <param name="Record">The id of the record whose list holds the entry.</param>
/// <param name="Field">The field of the entry the value was read at.</param>
internal sealed record RedirectedValue(TemplatePath Target, JsonNode Value, string By, string Type, string Record, string Field);

/// <summary>
/// One property of a repeated item a redirect changed: the value its own node gave, and the one the entry followed gave in
/// its place. The document carries the new value alone, so this is what says the redirect decided it, and what pairs a
/// curve's name in its source file with the name the record gives it.
/// </summary>
/// <param name="Target">The variable changed (<c>osdu.data.Curves[].CurveID</c>).</param>
/// <param name="Item">The child row the item is written from, counting from 0 in the order the source read the child dataset.</param>
/// <param name="From">What the property's own node gave; null when it gave nothing.</param>
/// <param name="To">What the record carries.</param>
/// <param name="By">The variable the redirected node fills (<c>osdu.data.Curves[].LogCurveTypeID</c>).</param>
/// <param name="Type">The cached type the entry's record is of.</param>
/// <param name="Record">The id of the record whose list holds the entry.</param>
/// <param name="Field">The field of the entry the value was read at (<c>RedirectCurveID</c>).</param>
public sealed record RedirectChange(string Target, int Item, JsonNode? From, JsonNode To, string By, string Type, string Record, string Field);
