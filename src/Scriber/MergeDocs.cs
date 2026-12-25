namespace Scriber;

/// <summary>Merging a returned review copy into an outline, and telling when it may be the wrong file. Plain logic.</summary>
public static partial class DocFile
{
    public readonly record struct MergeResult(int Comments, int Replies, int Updates)
    {
        public bool Any => Comments + Replies + Updates > 0;
    }

    /// <summary>Adds a returned review copy's new comments and replies to <paramref name="into"/>. Matched by id; an
    /// edited message keeps the newer version (or the one whose history holds the other's text); resolved follows
    /// the newer thread. Row text in the copy is ignored: reviewers comment, the author writes. Threads deleted here
    /// stay deleted, and a new thread on a row that was joined into another goes to that row.</summary>
    public static MergeResult Merge(Doc into, Doc from)
    {
        int comments = 0, replies = 0, updates = 0;
        foreach (var theirs in from.Comments)
        {
            var mine = into.Comments.FirstOrDefault(c => c.Id == theirs.Id);
            // accepted in the copy isn't in this outline's text: it waits to be accepted here
            if (theirs.Accepted == true && mine?.Accepted != true) (theirs.Accepted, theirs.Resolved) = (null, mine?.Resolved ?? false);
            if (mine == null)
            {
                if (into.Deleted?.Contains(theirs.Id) == true) continue;
                theirs.BlockId = Joined(into, theirs.BlockId);
                into.Comments.Add(theirs);
                comments++;
                continue;
            }
            bool theirsNewer = theirs.ModifiedAt > mine.ModifiedAt;
            if (TakeNewer(mine, theirs)) updates++;
            foreach (var r in theirs.Replies)
            {
                var mr = mine.Replies.FirstOrDefault(x => x.Id == r.Id);
                if (mr == null)
                {
                    mine.Replies.Add(r);
                    replies++;
                }
                else if (TakeNewer(mr, r)) updates++;
            }
            mine.Replies = mine.Replies.OrderBy(r => r.CreatedAt).ToList();
            if (theirsNewer)
            {
                if (mine.Resolved != theirs.Resolved) updates++;
                mine.Resolved = theirs.Resolved;
                mine.Accepted ??= theirs.Accepted;
                mine.ModifiedAt = theirs.ModifiedAt;
            }
        }
        return new(comments, replies, updates);
    }

    static bool TakeNewer(Message mine, Message theirs)
    {
        var history = mine.History.Concat(theirs.History)
            .GroupBy(h => (h.ModifiedAt, h.Text)).Select(g => g.First()).OrderBy(h => h.ModifiedAt).ToList();
        bool differ = mine.Text != theirs.Text;
        bool take = differ && (theirs.History.Any(h => h.Text == mine.Text) ? true
            : mine.History.Any(h => h.Text == theirs.Text) ? false
            : theirs.ModifiedAt > mine.ModifiedAt);
        if (take)
        {
            if (!history.Any(h => h.Text == mine.Text))
                history.Add(new HistoryEntry { Author = mine.Author, Text = mine.Text, ModifiedAt = mine.ModifiedAt });
            mine.Author = theirs.Author;
            mine.Text = theirs.Text;
            if (theirs.ModifiedAt > mine.ModifiedAt) mine.ModifiedAt = theirs.ModifiedAt;
        }
        mine.History = history.OrderBy(h => h.ModifiedAt).ToList();
        return take;
    }

    /// <summary>The row a thread belongs on: the one its row was joined into, if that row is gone.</summary>
    static string Joined(Doc d, string id)
    {
        var rows = d.Blocks.Select(b => b.Id).ToHashSet();
        var at = id;
        var seen = new HashSet<string>();
        while (!rows.Contains(at) && seen.Add(at) && d.Joined?.GetValueOrDefault(at) is { } next) at = next;
        return rows.Contains(at) ? at : id;
    }

    /// <summary>Why <paramref name="from"/> may not be a review copy of <paramref name="into"/> as it is now, or null.</summary>
    public static string? MergeWarning(Doc into, Doc from)
    {
        var here = into.Blocks.ToDictionary(b => b.Id);
        if (from.Blocks.Count(b => here.ContainsKey(b.Id)) * 2 < from.Blocks.Count)
            return "This looks like a different outline: most of its rows aren't in this one.";
        var theirs = from.Blocks.Select(b => b.Id).ToHashSet();
        int differ = from.Blocks.Count(b => here.TryGetValue(b.Id, out var mine) ? mine.Text != b.Text : b.Text.Length > 0) +
                     into.Blocks.Count(b => !theirs.Contains(b.Id) && b.Text.Length > 0);
        return differ == 0 ? null : $"The row text in that copy differs from this outline ({differ} row{(differ == 1 ? "" : "s")}).";
    }
}
