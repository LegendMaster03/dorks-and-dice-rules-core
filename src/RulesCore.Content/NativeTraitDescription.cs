using System.Globalization;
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
    /// Supported tokens are {field.path}, literal object keys such as
    /// {skillBonuses["skill.listen"]}, and literal array indices such as
    /// {components[0].percent} in the effective trait payload.
    /// Exact, case-sensitive property lookup; no expressions, evaluation,
    /// recursive substitutions or implied values. Unbound previews remain
    /// unresolved instead of displaying a fabricated mechanical value.
    /// </summary>
    public static Result Render(string template, JsonElement effectiveTrait)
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
            if (!TryParsePath(path, out var segments))
                return new(null, [], false);

            if (TryResolve(segments, effectiveTrait, out var value))
                output.Append(value);
            else if (!missing.Contains(path, StringComparer.Ordinal))
                missing.Add(path);

            i = end;
        }
        return new(missing.Count == 0 ? output.ToString() : null,
            missing.AsReadOnly(), true);
    }

    private readonly record struct PathSegment(string? Property, int? Index = null);

    private static bool PlainKeyChar(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is '_' or '-';

    private static bool TryParsePath(string path, out IReadOnlyList<PathSegment> segments)
    {
        var parts = new List<PathSegment>();
        segments = parts;
        var i = 0;
        if (!ReadPlainKey()) return false;
        while (i < path.Length)
        {
            if (path[i] == '.')
            {
                i++;
                if (!ReadPlainKey()) return false;
                continue;
            }
            if (path[i++] != '[' || i == path.Length) return false;
            if (path[i] == '"')
            {
                // Literal keys may include dots (native IDs); no escaping,
                // expression evaluation, or computed property selection.
                var start = ++i;
                while (i < path.Length && (PlainKeyChar(path[i]) || path[i] == '.')) i++;
                if (i == start || i + 1 >= path.Length ||
                    path[i] != '"' || path[i + 1] != ']') return false;
                parts.Add(new(path[start..i]));
                i += 2;
            }
            else
            {
                var start = i;
                while (i < path.Length && char.IsAsciiDigit(path[i])) i++;
                if (i == start || i == path.Length || path[i] != ']' ||
                    !int.TryParse(path.AsSpan(start, i - start), NumberStyles.None,
                        CultureInfo.InvariantCulture, out var index))
                    return false;
                parts.Add(new(null, index));
                i++;
            }
        }
        return true;

        bool ReadPlainKey()
        {
            var start = i;
            while (i < path.Length && PlainKeyChar(path[i])) i++;
            if (i == start) return false;
            parts.Add(new(path[start..i]));
            return true;
        }
    }

    private static bool TryResolve(IReadOnlyList<PathSegment> path, JsonElement effectiveTrait,
        out string? text)
    {
        text = null;
        var value = effectiveTrait;
        foreach (var part in path)
        {
            if (part.Index is int index)
            {
                if (value.ValueKind != JsonValueKind.Array || index >= value.GetArrayLength())
                    return false;
                value = value[index];
            }
            else
            {
                if (value.ValueKind != JsonValueKind.Object || part.Property is null ||
                    !value.TryGetProperty(part.Property, out var child))
                    return false;
                value = child;
            }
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
