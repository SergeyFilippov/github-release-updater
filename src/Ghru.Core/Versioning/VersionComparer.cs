using System.Text.RegularExpressions;

namespace Ghru.Core.Versioning;

public enum VersionRelation
{
    /// <summary>Left version is older than right.</summary>
    Older,

    /// <summary>Left version equals right.</summary>
    Equal,

    /// <summary>Left version is newer than right.</summary>
    Newer,

    /// <summary>
    /// Versions differ and neither SemVer nor natural comparison could establish an order;
    /// callers should not report "up to date" in this case.
    /// </summary>
    Unknown,
}

/// <summary>
/// Compares two version strings using, in order: strict SemVer 2.0, a natural
/// numeric-segment comparison for non-SemVer tags (e.g. "2026.01.5"), and otherwise
/// reports <see cref="VersionRelation.Unknown"/> so callers fall back to release
/// publish dates rather than silently claiming "up to date".
/// </summary>
public static class VersionComparer
{
    private static readonly Regex NumericSegment = new(@"\d+", RegexOptions.Compiled);

    /// <summary>
    /// Strips an optional prefix (e.g. "v") from a raw tag/version string.
    /// Only strips when the remainder starts with a digit, so tags like "release-1.0" aren't mangled.
    /// </summary>
    public static string StripPrefix(string value, string? prefix)
    {
        if (string.IsNullOrEmpty(prefix) || !value.StartsWith(prefix, StringComparison.Ordinal))
        {
            return value;
        }

        var remainder = value[prefix.Length..];
        return remainder.Length > 0 && char.IsAsciiDigit(remainder[0]) ? remainder : value;
    }

    public static VersionRelation Compare(string left, string right)
    {
        if (string.Equals(left, right, StringComparison.Ordinal))
        {
            return VersionRelation.Equal;
        }

        if (SemanticVersion.TryParse(left, out var leftSemVer) &&
            SemanticVersion.TryParse(right, out var rightSemVer))
        {
            var result = SemanticVersion.Compare(leftSemVer!, rightSemVer!);
            return ToRelation(result);
        }

        if (TryCompareNaturalNumeric(left, right, out var naturalResult))
        {
            return ToRelation(naturalResult);
        }

        return VersionRelation.Unknown;
    }

    /// <summary>
    /// Natural comparison for version-like strings that aren't strict SemVer, by splitting
    /// into alternating numeric/non-numeric segments and comparing numerics numerically.
    /// Only applies when both strings have the same segment "shape"; otherwise unknown.
    /// </summary>
    private static bool TryCompareNaturalNumeric(string left, string right, out int result)
    {
        result = 0;

        var leftSegments = SplitSegments(left);
        var rightSegments = SplitSegments(right);

        if (leftSegments.Count == 0 || rightSegments.Count == 0)
        {
            return false;
        }

        var length = Math.Max(leftSegments.Count, rightSegments.Count);
        for (var i = 0; i < length; i++)
        {
            (string Text, bool IsNumeric)? leftSeg = i < leftSegments.Count ? leftSegments[i] : null;
            (string Text, bool IsNumeric)? rightSeg = i < rightSegments.Count ? rightSegments[i] : null;

            if (leftSeg is null)
            {
                result = -1;
                return true;
            }

            if (rightSeg is null)
            {
                result = 1;
                return true;
            }

            var leftIsNumeric = leftSeg.Value.IsNumeric;
            var rightIsNumeric = rightSeg.Value.IsNumeric;

            if (leftIsNumeric != rightIsNumeric)
            {
                // Same-shape assumption violated (e.g. "1.2.3" vs "1.2.3-rc"); can't compare safely.
                return false;
            }

            int comparison;
            if (leftIsNumeric)
            {
                comparison = CompareNumericText(leftSeg.Value.Text, rightSeg.Value.Text);
            }
            else
            {
                comparison = string.CompareOrdinal(leftSeg.Value.Text, rightSeg.Value.Text);
            }

            if (comparison != 0)
            {
                result = comparison;
                return true;
            }
        }

        result = 0;
        return true;
    }

    private static List<(string Text, bool IsNumeric)> SplitSegments(string value)
    {
        var segments = new List<(string Text, bool IsNumeric)>();
        var index = 0;

        while (index < value.Length)
        {
            var match = NumericSegment.Match(value, index);
            if (!match.Success)
            {
                if (index < value.Length)
                {
                    segments.Add((value[index..], false));
                }

                break;
            }

            if (match.Index > index)
            {
                segments.Add((value[index..match.Index], false));
            }

            segments.Add((match.Value, true));
            index = match.Index + match.Length;
        }

        return segments;
    }

    private static int CompareNumericText(string a, string b)
    {
        var trimmedA = a.TrimStart('0');
        var trimmedB = b.TrimStart('0');
        if (trimmedA.Length != trimmedB.Length)
        {
            return trimmedA.Length.CompareTo(trimmedB.Length);
        }

        return string.CompareOrdinal(trimmedA, trimmedB);
    }

    private static VersionRelation ToRelation(int comparisonResult) => comparisonResult switch
    {
        < 0 => VersionRelation.Older,
        0 => VersionRelation.Equal,
        > 0 => VersionRelation.Newer,
    };
}
