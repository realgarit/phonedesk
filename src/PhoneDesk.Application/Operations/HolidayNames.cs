using System.Text;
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
    /// <paramref name="oldScheduleName"/> to <paramref name="newScheduleName"/>.
    /// Every place where the name holds the old schedule name as whole words gets the new one; a
    /// place that is part of the new schedule name already stays ("Feiertage" inside
    /// "Feiertage 2027"). When the name does not hold the old schedule name, the numbers that
    /// differ between the two schedule names (the years) are replaced, all in one pass.
    /// The result of a run is never changed by a second run: a name that holds the new schedule name,
    /// or no number that only the old schedule name has, is left as it is.
    /// </summary>
    public static string Follow(string? current, string? oldScheduleName, string? newScheduleName)
    {
        var name = current?.Trim() ?? string.Empty;
        var from = oldScheduleName?.Trim() ?? string.Empty;
        var to = newScheduleName?.Trim() ?? string.Empty;
        if (name.Length == 0 || from.Length == 0 || to.Length == 0 || string.Equals(from, to, StringComparison.Ordinal))
        {
            return name;
        }

        var replaced = ReplaceScheduleName(name, from, to);
        if (replaced is not null)
        {
            return replaced;
        }

        // "Feiertage 2027 - 25.12.2026" is what a first run made of "Feiertage 2026 - 25.12.2026":
        // a name that holds the new schedule name as whole words is left, or a second run would change its date.
        return Places(name, to, wholeWords: true).Count > 0 ? name : ReplaceNumbers(name, from, to);
    }

    /// <summary>Null when the name does not hold the old schedule name as whole words.</summary>
    private static string? ReplaceScheduleName(string name, string from, string to)
    {
        var places = Places(name, from, wholeWords: true);
        if (places.Count == 0)
        {
            return null;
        }

        // Where the name holds the new schedule name already. A change of case only has no such
        // place: there the old and the new name are the same text for the search.
        var done = string.Equals(from, to, StringComparison.OrdinalIgnoreCase)
            ? new List<int>()
            : Places(name, to, wholeWords: false);
        var result = new StringBuilder();
        var position = 0;
        foreach (var place in places)
        {
            if (done.Any(start => start <= place && place + from.Length <= start + to.Length))
            {
                continue;
            }

            result.Append(name, position, place - position).Append(to);
            position = place + from.Length;
        }

        return result.Append(name, position, name.Length - position).ToString();
    }

    /// <summary>"Feiertage 2026" to "Feiertage 2027": the words are the same but for a number.</summary>
    private static string ReplaceNumbers(string name, string from, string to)
    {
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

        // "X 2026-2027" to "X 2027-2028": 2027 is an old number and a new one. Only a number that
        // no new name has proves that the name still is the old one. Without it the name is left,
        // or a second run would turn "2027/2028" into "2028/2028".
        var onlyOld = numbers.Keys
            .Where(number => !numbers.Values.Contains(number, StringComparer.OrdinalIgnoreCase))
            .ToList();
        var words = Words(name);
        if (!onlyOld.Any(number => words.Contains(number, StringComparer.OrdinalIgnoreCase)))
        {
            return name;
        }

        // Whole words only, in one pass: "2026" is replaced, the "2026" inside "12026" is not, and
        // a number that was just written is not replaced again.
        var pattern = @"(?<![\p{L}\p{N}])(?:" + string.Join("|", numbers.Keys.Select(Regex.Escape)) + @")(?![\p{L}\p{N}])";
        return Regex.Replace(
            name,
            pattern,
            // The search ignores case by other rules than the dictionary: what it does not find stays.
            match => numbers.TryGetValue(match.Value, out var number) ? number : match.Value,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
            Timeout);
    }

    /// <summary>Where <paramref name="text"/> holds <paramref name="part"/>, case ignored, without overlaps.</summary>
    private static List<int> Places(string text, string part, bool wholeWords)
    {
        var places = new List<int>();
        var start = 0;
        while (start <= text.Length - part.Length)
        {
            var index = text.IndexOf(part, start, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                break;
            }

            var end = index + part.Length;
            if (wholeWords && ((index > 0 && char.IsLetterOrDigit(text[index - 1])) || (end < text.Length && char.IsLetterOrDigit(text[end]))))
            {
                start = index + 1;
                continue;
            }

            places.Add(index);
            start = end;
        }

        return places;
    }

    private static List<string> Words(string text)
        => Regex.Matches(text, @"[\p{L}\p{N}]+", RegexOptions.CultureInvariant, Timeout).Select(match => match.Value).ToList();
}
