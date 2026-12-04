using System.Text.RegularExpressions;

namespace PhoneDesk.Operations;

/// <summary>
/// The internal names of a holiday call flow and of its menu. A caller never hears them; they show
/// in PowerShell and in reports, and they usually carry the name of the schedule, and so its year.
/// When the call handling of one schedule is used for another, or a schedule gets another name,
/// these names follow, so that a 2027 holiday does not keep a menu named 2026.
/// </summary>
public static class HolidayNames
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The name <paramref name="current"/> gets when the schedule it belongs to changes from
    /// <paramref name="oldScheduleName"/> to <paramref name="newScheduleName"/>:
    /// the old schedule name inside it is replaced by the new one; when it does not hold the old
    /// schedule name, a number that differs between the two schedule names (the year) is replaced.
    /// A name that holds the new schedule name already, or none of both, is returned as it is, so
    /// a second run changes nothing.
    /// </summary>
    public static string Follow(string? current, string? oldScheduleName, string? newScheduleName)
    {
        var name = current?.Trim() ?? string.Empty;
        var from = oldScheduleName?.Trim() ?? string.Empty;
        var to = newScheduleName?.Trim() ?? string.Empty;
        if (name.Length == 0 || from.Length == 0 || to.Length == 0 ||
            string.Equals(from, to, StringComparison.OrdinalIgnoreCase) ||
            name.Contains(to, StringComparison.OrdinalIgnoreCase))
        {
            return name;
        }

        var index = name.IndexOf(from, StringComparison.OrdinalIgnoreCase);
        if (index >= 0)
        {
            return name[..index] + to + name[(index + from.Length)..];
        }

        // "Feiertage 2026" to "Feiertage 2027": the words are the same but for a number.
        var oldWords = Words(from);
        var newWords = Words(to);
        if (oldWords.Count != newWords.Count)
        {
            return name;
        }

        var numbers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var word = 0; word < oldWords.Count; word++)
        {
            if (!string.Equals(oldWords[word], newWords[word], StringComparison.OrdinalIgnoreCase) &&
                oldWords[word].Any(char.IsDigit) && newWords[word].Any(char.IsDigit))
            {
                numbers.TryAdd(oldWords[word], newWords[word]);
            }
        }

        if (numbers.Count == 0)
        {
            return name;
        }

        // Whole words only, in one pass: "2026" is replaced, the "2026" inside "12026" is not.
        var pattern = @"(?<![\p{L}\p{N}])(?:" + string.Join("|", numbers.Keys.Select(Regex.Escape)) + @")(?![\p{L}\p{N}])";
        return Regex.Replace(name, pattern, match => numbers[match.Value], RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);
    }

    private static List<string> Words(string text)
        => Regex.Matches(text, @"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, Timeout).Select(match => match.Value).ToList();
}
