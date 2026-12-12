using System.Text.RegularExpressions;
using PgManagement.Api.Domain.Entities;
using PgManagement.Api.Domain.Enums;

namespace PgManagement.Api.Services;

public static partial class PropertyLayoutHelper
{
    public static readonly string[] AllowedPgTypes = ["Boys", "Girls", "Co-living"];

    public static bool TryNormalizePgType(string? raw, out string normalized)
    {
        var value = (raw ?? string.Empty).Trim();
        if (string.Equals(value, "Boys", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Boys";
            return true;
        }
        if (string.Equals(value, "Girls", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Girls";
            return true;
        }
        if (string.Equals(value, "Co-living", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "CoLiving", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "Co Living", StringComparison.OrdinalIgnoreCase))
        {
            normalized = "Co-living";
            return true;
        }

        normalized = string.Empty;
        return false;
    }

    public static string GetDefaultFloorLabel(int level) => level switch
    {
        0 => "Ground",
        < 0 => $"Basement {-level}",
        _ => $"Floor {level}"
    };

    public static string GetSharingLabel(bool hasBeds, int bedCount)
    {
        if (!hasBeds || bedCount <= 0)
        {
            return "Common Area";
        }

        return bedCount switch
        {
            1 => "Single",
            2 => "Double",
            3 => "Triple",
            _ => $"{bedCount}-Sharing"
        };
    }

    public static string GetDefaultBedLabel(int zeroBasedIndex)
    {
        if (zeroBasedIndex >= 0 && zeroBasedIndex < 26)
        {
            return ((char)('A' + zeroBasedIndex)).ToString();
        }

        return $"Bed-{zeroBasedIndex + 1}";
    }

    public static List<Bed> OrderBeds(IEnumerable<Bed> beds) =>
        beds.OrderBy(b => b.BedLabel.Length)
            .ThenBy(b => b.BedLabel, StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static string ResolveFloorCopyUnitName(
        string sourceName,
        int sourceLevel,
        int targetLevel,
        ISet<string> usedNamesLower)
    {
        var trimmed = sourceName.Trim();
        var candidate = trimmed;

        if (sourceLevel > 0 && targetLevel > 0 && trimmed.StartsWith(sourceLevel.ToString(), StringComparison.Ordinal))
        {
            var rest = trimmed[sourceLevel.ToString().Length..];
            if (rest.Length >= 1 && rest.All(char.IsDigit))
            {
                candidate = $"{targetLevel}{rest}";
            }
        }

        if (usedNamesLower.Add(candidate.ToLowerInvariant()))
        {
            return candidate;
        }

        var baseCandidate = targetLevel == 0 ? $"{trimmed}-G" : $"{trimmed}-F{targetLevel}";
        if (baseCandidate.Length > 30) baseCandidate = baseCandidate[..30];
        if (usedNamesLower.Add(baseCandidate.ToLowerInvariant()))
        {
            return baseCandidate;
        }

        var idx = 2;
        while (true)
        {
            var suffix = $"-{idx++}";
            var prefixLen = Math.Min(trimmed.Length, 30 - suffix.Length);
            var next = $"{trimmed[..prefixLen]}{suffix}";
            if (usedNamesLower.Add(next.ToLowerInvariant()))
            {
                return next;
            }
        }
    }

    public static string ResolveDuplicateUnitName(string sourceName, ISet<string> usedNamesLower)
    {
        var trimmed = sourceName.Trim();
        var numericMatch = TrailingNumberRegex().Match(trimmed);
        if (numericMatch.Success && int.TryParse(numericMatch.Groups[2].Value, out var num))
        {
            var prefix = numericMatch.Groups[1].Value;
            var width = numericMatch.Groups[2].Value.Length;
            for (var offset = 1; offset <= 200; offset++)
            {
                var nextNum = (num + offset).ToString().PadLeft(width, '0');
                var candidate = $"{prefix}{nextNum}";
                if (candidate.Length <= 30 && usedNamesLower.Add(candidate.ToLowerInvariant()))
                {
                    return candidate;
                }
            }
        }

        var copyBase = trimmed.Length <= 25 ? $"{trimmed}-Copy" : trimmed[..25] + "-Copy";
        if (usedNamesLower.Add(copyBase.ToLowerInvariant()))
        {
            return copyBase;
        }

        var idx = 2;
        while (true)
        {
            var suffix = $"-{idx++}";
            var prefixLen = Math.Min(copyBase.Length, 30 - suffix.Length);
            var candidate = $"{copyBase[..prefixLen]}{suffix}";
            if (usedNamesLower.Add(candidate.ToLowerInvariant()))
            {
                return candidate;
            }
        }
    }

    [GeneratedRegex(@"^(.*?)(\d+)$")]
    private static partial Regex TrailingNumberRegex();
}
