using System.Text.RegularExpressions;

namespace Ghru.Core.Versioning;

/// <summary>
/// A parsed SemVer 2.0 version: major.minor.patch[-prerelease][+build].
/// Build metadata is retained for display but ignored by comparison, per spec.
/// </summary>
public sealed record SemanticVersion(
    int Major,
    int Minor,
    int Patch,
    IReadOnlyList<string> PrereleaseIdentifiers,
    string? BuildMetadata,
    string Raw)
{
    public bool IsPrerelease => PrereleaseIdentifiers.Count > 0;

    private static readonly Regex Pattern = new(
        @"^(?<major>0|[1-9]\d*)\.(?<minor>0|[1-9]\d*)\.(?<patch>0|[1-9]\d*)" +
        @"(?:-(?<prerelease>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?" +
        @"(?:\+(?<build>[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*))?$",
        RegexOptions.Compiled);

    /// <summary>
    /// Attempts to parse a strict SemVer 2.0 string. The caller is responsible for stripping
    /// any configured prefix (e.g. "v") before calling this.
    /// </summary>
    public static bool TryParse(string value, out SemanticVersion? version)
    {
        version = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var match = Pattern.Match(value.Trim());
        if (!match.Success)
        {
            return false;
        }

        var prerelease = match.Groups["prerelease"].Success
            ? match.Groups["prerelease"].Value.Split('.')
            : [];

        version = new SemanticVersion(
            int.Parse(match.Groups["major"].Value),
            int.Parse(match.Groups["minor"].Value),
            int.Parse(match.Groups["patch"].Value),
            prerelease,
            match.Groups["build"].Success ? match.Groups["build"].Value : null,
            value.Trim());

        return true;
    }

    /// <summary>
    /// SemVer 2.0 precedence: compare major.minor.patch numerically, then prerelease.
    /// A version without prerelease has higher precedence than one with, given equal
    /// major.minor.patch. Build metadata is ignored.
    /// </summary>
    public static int Compare(SemanticVersion a, SemanticVersion b)
    {
        var coreComparison = a.Major.CompareTo(b.Major);
        if (coreComparison != 0)
        {
            return coreComparison;
        }

        coreComparison = a.Minor.CompareTo(b.Minor);
        if (coreComparison != 0)
        {
            return coreComparison;
        }

        coreComparison = a.Patch.CompareTo(b.Patch);
        if (coreComparison != 0)
        {
            return coreComparison;
        }

        if (!a.IsPrerelease && !b.IsPrerelease)
        {
            return 0;
        }

        if (!a.IsPrerelease && b.IsPrerelease)
        {
            return 1;
        }

        if (a.IsPrerelease && !b.IsPrerelease)
        {
            return -1;
        }

        return ComparePrereleaseIdentifiers(a.PrereleaseIdentifiers, b.PrereleaseIdentifiers);
    }

    private static int ComparePrereleaseIdentifiers(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        var length = Math.Min(a.Count, b.Count);
        for (var i = 0; i < length; i++)
        {
            var comparison = CompareIdentifier(a[i], b[i]);
            if (comparison != 0)
            {
                return comparison;
            }
        }

        // Fewer identifiers with all preceding ones equal has lower precedence.
        return a.Count.CompareTo(b.Count);
    }

    private static int CompareIdentifier(string a, string b)
    {
        var aIsNumeric = IsNumericIdentifier(a);
        var bIsNumeric = IsNumericIdentifier(b);

        if (aIsNumeric && bIsNumeric)
        {
            // Numeric identifiers can exceed int range in theory; compare as BigInteger-safe strings.
            return CompareNumericStrings(a, b);
        }

        if (aIsNumeric && !bIsNumeric)
        {
            // Numeric identifiers always have lower precedence than alphanumeric ones.
            return -1;
        }

        if (!aIsNumeric && bIsNumeric)
        {
            return 1;
        }

        return string.CompareOrdinal(a, b);
    }

    private static bool IsNumericIdentifier(string value) => value.Length > 0 && value.All(char.IsAsciiDigit);

    private static int CompareNumericStrings(string a, string b)
    {
        var trimmedA = a.TrimStart('0');
        var trimmedB = b.TrimStart('0');
        if (trimmedA.Length != trimmedB.Length)
        {
            return trimmedA.Length.CompareTo(trimmedB.Length);
        }

        return string.CompareOrdinal(trimmedA, trimmedB);
    }
}
