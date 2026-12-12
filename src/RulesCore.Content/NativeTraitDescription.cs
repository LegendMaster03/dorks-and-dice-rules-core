using System.Text;
using System.Text.Json;

namespace RulesCore.Content;

/// <summary>
/// Presentation only: substitute scalar fields from an already populated,
/// owner-qualified trait occurrence. The caller supplies effective mechanics,
/// not a separately calculated or inferred set of mechanical values.
/// </summary>
public static class NativeTraitDescription
{
    public sealed record Result(string? Text, IReadOnlyList<string> UnresolvedPaths,
        bool ValidTemplate)
    {
        public bool IsResolved => ValidTemplate && UnresolvedPaths.Count == 0;
    }

    /// <summary>
    /// Supported tokens are {mechanics.field.path} and {parameters.key.path}.
    /// Exact, case-sensitive property lookup; no expressions, evaluation,
    /// recursive substitutions or implied values. Unbound previews remain
    /// unresolved instead of displaying a fabricated mechanical value.
    /// </summary>
    public static Result Render(string template, JsonElement mechanics,
        IReadOnlyDictionary<string, JsonElement>? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        var output = new StringBuilder();
        var missing = new List<string>();
        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] == '}')
                return new(null, [], false);
            if (template[i] != '{')
            {
                output.Append(template[i]);
                continue;
            }

            var end = template.IndexOf('}', i + 1);
            if (end < 0)
                return new(null, [], false);
            var path = template[(i + 1)..end];
            var segments = path.Split('.');
            if (segments.Length < 2 ||
                segments[0] is not ("mechanics" or "parameters") ||
                segments.Skip(1).Any(segment => !ValidSegment(segment)))
                return new(null, [], false);

            if (TryResolve(segments, mechanics, parameters, out var value))
                output.Append(value);
            else if (!missing.Contains(path, StringComparer.Ordinal))
                missing.Add(path);

            i = end;
        }
        return new(missing.Count == 0 ? output.ToString() : null,
            missing.AsReadOnly(), true);
    }

    private static bool ValidSegment(string segment) =>
        segment.Length > 0 && segment.All(c =>
            char.IsAsciiLetterOrDigit(c) || c is '_' or '-');

    private static bool TryResolve(string[] path, JsonElement mechanics,
        IReadOnlyDictionary<string, JsonElement>? parameters, out string? text)
    {
        text = null;
        var value = mechanics;
        var start = 1;
        if (path[0] == "parameters")
        {
            if (parameters is null || !parameters.TryGetValue(path[1], out value))
                return false;
            start = 2;
        }
        for (var i = start; i < path.Length; i++)
        {
            if (value.ValueKind != JsonValueKind.Object ||
                !value.TryGetProperty(path[i], out var child))
                return false;
            value = child;
        }
        text = value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False =>
                value.GetRawText(),
            _ => null
        };
        return text is not null;
    }
}
