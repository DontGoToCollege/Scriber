namespace Scriber;

/// <summary>The words a comment or suggestion is about: where they are in the row now, whether a suggestion still fits, putting
/// it in, and how a thread is named in exports. Plain logic.</summary>
static class Anchors
{
    /// <summary>Where the words are in the row's text now (the place nearest to where they were), or -1.</summary>
    public static int Find(string text, string words, int at)
    {
        if (words.Length == 0) return -1;
        int best = -1;
        for (int k = text.IndexOf(words, StringComparison.Ordinal); k >= 0; k = text.IndexOf(words, k + 1, StringComparison.Ordinal))
            if (best < 0 || Math.Abs(k - at) < Math.Abs(best - at)) best = k;
        return best;
    }

    public enum Fit { Clean, Changed, Gone }

    /// <summary>Whether a suggestion can still go in as it was made. Changed: the row was edited since, so it's asked
    /// about first. Gone: the row, or the words, aren't there.</summary>
    public static Fit Check(Comment c, string? row, out int at)
    {
        at = 0;
        if (row == null) return Fit.Gone;
        if (c.Quote != null && (at = Find(row, c.Quote, c.QuoteAt ?? 0)) < 0) return Fit.Gone;
        return row == c.Before ? Fit.Clean : Fit.Changed;
    }

    /// <summary>Puts <paramref name="now"/> where <paramref name="old"/> is in the runs. What both share keeps its look.</summary>
    public static List<TextRun> Replace(List<TextRun> runs, int at, string old, string now)
    {
        int head = 0, tail = 0, min = Math.Min(old.Length, now.Length);
        while (head < min && old[head] == now[head]) head++;
        while (tail < min - head && old[^(tail + 1)] == now[^(tail + 1)]) tail++;
        var (before, rest) = TextRun.Split(runs, at + head);
        var (gone, after) = TextRun.Split(rest, old.Length - head - tail);
        var look = gone.FirstOrDefault() ?? before.LastOrDefault() ?? after.FirstOrDefault() ?? new TextRun();
        var added = look.With(now[head..^tail]);
        // added at a link's edge, not inside it: the link doesn't grow
        if (gone.Count == 0 && before.LastOrDefault()?.Link != after.FirstOrDefault()?.Link) added.Link = null;
        return TextRun.Merge([.. before, added, .. after]);
    }

    /// <summary>A message as it is printed and exported: a thread's first one with the words it is about.</summary>
    public static string Described(Message m)
    {
        if (m is not Comment c) return m.Text;
        if (c.Replacement == null) return c.Quote == null ? c.Text : $"On “{c.Quote}”: {c.Text}";
        var state = c.Accepted switch { true => "accepted", false => "rejected", _ => "not decided" };
        return $"Suggested change ({state}): “{c.Quote ?? c.Before}” → “{c.Replacement}”" + (c.Text.Length > 0 ? "\n" + c.Text : "");
    }
}
