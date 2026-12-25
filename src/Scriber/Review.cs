using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using static Scriber.MainWindow;

namespace Scriber;

/// <summary>The review panel: comments on rows, replies, resolve, edit with history, filters and sorting.</summary>
sealed partial class ReviewPanel(MainWindow w)
{
    internal bool _review;
    string _filter = "open";
    string? _scope, _addMode;                // one row's comments / adding comments to one row
    readonly List<string> _session = new(); // comments added since "Add comments" opened
    // rows and threads are open until closed by hand
    readonly HashSet<string> _closedRows = new(), _openBoxes = new();
    internal readonly HashSet<string> _closedThreads = new();
    internal readonly Dictionary<string, string> _drafts = new(); // unsent text, kept when the panel hides or redraws
    string? _focusAfterRender;
    bool _settingComposer, _naming; // naming: the name box is shown though a name is set
    double _width;                  // the panel's width, as dragged on this PC

    public void Wire()
    {
        w.NameBox.Text = w._settings.ReviewerName;
        w.NameBox.TextChanged += (_, _) =>
        {
            w._settings.ReviewerName = w.NameBox.Text.Trim();
            w.NameBox.ClearValue(Control.BorderBrushProperty);
        };
        w.NameBox.LostKeyboardFocus += (_, e) => NameFocusLost(e.NewFocus);
        w.NameBox.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter) return;
            NameDone();
            if (w._active != null) w.FocusRow(w._active, Caret.Keep, true); // the box just went: back to the outline
        };
        w.NameChange.Click += (_, _) =>
        {
            _naming = true;
            ShowName();
            w.NameBox.UpdateLayout();
            if (w._smoke) return;
            w.NameBox.Focus();
            w.NameBox.SelectAll();
        };
        _width = w._settings.ReviewWidth;
        w.ReviewSplitter.DragCompleted += (_, _) =>
        {
            _width = w.ReviewColumn.Width.Value;
            w._settings.ReviewWidth = _width;
            w._settings.Save();
        };
        w.Workspace.SizeChanged += (_, _) => Size();
        w.FilterOpen.Click += (_, _) => SetFilter("open");
        w.FilterResolved.Click += (_, _) => SetFilter("resolved");
        w.FilterAll.Click += (_, _) => SetFilter("all");
        w.SortKey.ItemsSource = new[] { "Row number", "Modified date", "Created date" };
        w.SortKey.SelectionChanged += (_, _) =>
        {
            if (w._syncing) return;
            w._doc.Sort.Key = w.SortKey.SelectedIndex switch { 1 => "modified", 2 => "created", _ => "row" };
            w._doc.Sort.Dir = w._doc.Sort.Key == "row" ? "asc" : "desc";
            w.Touch();
            RenderReview();
        };
        w.SortDir.Click += (_, _) =>
        {
            w._doc.Sort.Dir = w._doc.Sort.Dir == "asc" ? "desc" : "asc";
            w.Touch();
            RenderReview();
        };
        w.NewComment.TextChanged += (_, _) =>
        {
            if (!_settingComposer && _addMode != null) _drafts["new:" + _addMode] = w.NewComment.Text;
        };
        w.PostButton.Click += (_, _) => PostComment();
        w.SuggestToggle.Click += (_, _) => ToggleSuggest();
        w.SuggestBox.TextChanged += (_, _) =>
        {
            if (!_settingComposer && _addMode != null && _suggest.ContainsKey(_addMode)) _drafts["suggest:" + _addMode] = w.SuggestBox.Text;
        };
        w.QuoteDrop.Click += (_, _) =>
        {
            _quote = null;
            ShowQuote();
        };
        new WordMarks(w).Wire();
        w.PrevComment.Click += (_, _) => StepComment(-1);
        w.NextComment.Click += (_, _) => StepComment(1);
    }

    /// <summary>The name is asked once; after that it's a line with a Change button.</summary>
    void ShowName()
    {
        var name = w._settings.ReviewerName;
        bool ask = _naming || name.Length == 0;
        w.NameEdit.Visibility = ask ? Visibility.Visible : Visibility.Collapsed;
        w.NameLine.Visibility = ask ? Visibility.Collapsed : Visibility.Visible;
        w.NameText.Text = "Commenting as " + name;
    }

    /// <summary>No new focus means the window lost it (Alt+Tab): the name is still being typed, so the box stays.</summary>
    internal void NameFocusLost(System.Windows.IInputElement? to)
    {
        if (to != null)
        {
            NameDone();
            return;
        }
        _naming = true;
        w._settings.Save();
    }

    void NameDone()
    {
        _naming = false;
        w._settings.Save();
        ShowName();
    }

    /// <summary>The dragged width, but never so wide that the outline has no room.</summary>
    void Size()
    {
        double room = w.Workspace.ActualWidth > 0 ? w.Workspace.ActualWidth - 370 : double.PositiveInfinity;
        double width = double.IsFinite(_width) ? Math.Clamp(_width, 280, Math.Max(280, room)) : 380;
        w.ReviewColumn.MinWidth = _review ? 280 : 0;
        w.ReviewColumn.MaxWidth = _review ? Math.Max(280, room) : double.PositiveInfinity;
        w.ReviewColumn.Width = new GridLength(_review ? width : 0);
    }

    /// <summary>Opens the panel on every row's comments (after a merge).</summary>
    public void ShowAll()
    {
        _review = true;
        _addMode = _scope = null;
        RenderReview();
    }

    void SetFilter(string f)
    {
        _filter = f;
        RenderReview();
    }

    public void ResetReviewState()
    {
        _scope = _addMode = null;
        _session.Clear();
        _closedRows.Clear();
        _closedThreads.Clear();
        _naming = false;
        _openBoxes.Clear();
        _drafts.Clear();
        _quote = null;
        _suggest.Clear();
        _joins.Clear();
    }

    /// <summary>Whether something typed here was never posted. A suggestion box still holding the old text doesn't
    /// count, nor does a reply to a thread that was deleted.</summary>
    internal bool Unposted
    {
        get
        {
            var there = w._doc.Comments.SelectMany(c => c.Replies.Prepend<Message>(c)).Select(m => m.Id).ToHashSet();
            return _drafts.Any(d => d.Key.Split(':', 2) switch
            {
                ["suggest", var row] => !_suggest.TryGetValue(row, out var s) || d.Value != (s.Quote?.Words ?? s.Before),
                ["reply" or "edit", var id] => there.Contains(id) && !string.IsNullOrWhiteSpace(d.Value),
                _ => !string.IsNullOrWhiteSpace(d.Value),
            });
        }
    }

    /// <summary>For a tab to keep while another is on screen: returns what puts the half-written things back.</summary>
    internal Action Unsent()
    {
        var (drafts, suggest, joins) = (_drafts.ToList(), _suggest.ToList(), _joins.ToList());
        var (session, add, quote) = (_session.ToList(), _addMode, _quote);
        return () =>
        {
            foreach (var (key, text) in drafts) _drafts[key] = text;
            foreach (var (row, s) in suggest) _suggest[row] = s;
            foreach (var (row, j) in joins) _joins[row] = j;
            _session.AddRange(session);
            (_addMode, _quote) = (add, quote);
        };
    }

    public void ToggleReview()
    {
        bool hadFocus = w.ReviewPane.IsKeyboardFocusWithin;
        _review = !_review;
        if (!_review)
        {
            _scope = null;
            // keep "Add comments" (and its draft) for next time only if something was typed
            if (_addMode != null && !_suggest.ContainsKey(_addMode) && string.IsNullOrWhiteSpace(_drafts.GetValueOrDefault("new:" + _addMode)))
            {
                _addMode = null;
                _session.Clear();
            }
        }
        RenderReview();
        if (!_review && hadFocus && w._active != null) w.FocusRow(w._active, Caret.Keep, true);
    }

    // what each join moved away from the row that went, so undo can give it back and redo move it again
    sealed record Join(string To, bool Scope, bool Add, string? Draft, bool Alone, bool Out = true)
    {
        public (string Before, (string Words, int At)? Quote)? Suggest { get; init; } // as it was, if it moved
    }
    readonly Dictionary<string, Join> _joins = new();

    /// <summary>A row was joined into another: what was open or half-typed for it follows.</summary>
    public void RowJoined(string from, string to)
    {
        var draft = _drafts.GetValueOrDefault("new:" + from);
        _joins[from] = new(to, _scope == from, _addMode == from, string.IsNullOrEmpty(draft) ? null : draft,
            string.IsNullOrEmpty(_drafts.GetValueOrDefault("new:" + to)));
        bool composing = _addMode == from;
        if (_scope == from) _scope = to;
        if (_addMode == from) _addMode = to;
        if (!_closedRows.Contains(from)) _closedRows.Remove(to);
        if (_drafts.Remove("new:" + from, out var moved))
            _drafts["new:" + to] = _drafts.GetValueOrDefault("new:" + to) is { Length: > 0 } there ? there + "\n" + moved : moved;
        MoveSuggestion(from, to, composing);
    }

    /// <summary>A suggestion being typed moves with its row's words, and is from then on about those words only, so
    /// accepting it can't write over the rest of the joined row. One that has no place there (the other row has its
    /// own, or its row was empty) leaves what was typed in the comment box.</summary>
    void MoveSuggestion(string from, string to, bool composing)
    {
        if (!_suggest.Remove(from, out var s)) return;
        var words = s.Quote?.Words ?? s.Before;
        var typed = _drafts.Remove("suggest:" + from, out var t) ? t : words;
        if (words.Length == 0 || (_suggest.ContainsKey(to) && !composing))
        {
            Aside(to, typed, words);
            return;
        }
        if (_suggest.TryGetValue(to, out var other)) // the composer comes with this one: the other's makes way
            Aside(to, _drafts.GetValueOrDefault("suggest:" + to, ""), other.Quote?.Words ?? other.Before);
        var text = w._doc.Blocks[w.Index(to)].Text;
        var quote = (words, (s.Quote?.At ?? 0) + Math.Max(0, text.Length - s.Before.Length));
        _suggest[to] = (text.EndsWith(s.Before, StringComparison.Ordinal) ? text : s.Before, quote);
        _drafts["suggest:" + to] = typed;
        if (composing) _quote = quote;
        _joins[from] = _joins[from] with { Suggest = s };
    }

    void Aside(string row, string typed, string old)
    {
        if (typed == old || string.IsNullOrWhiteSpace(typed)) return; // nothing of the user's in it
        _drafts["new:" + row] = _drafts.GetValueOrDefault("new:" + row) is { Length: > 0 } there ? there + "\n" + typed : typed;
    }

    /// <summary>After undo or redo: a joined row that came back takes its things with it, and one that went again gives
    /// them up again.</summary>
    public void Restored(Doc before, Doc now)
    {
        foreach (var (from, j) in _joins.ToList())
        {
            bool was = before.Blocks.Any(b => b.Id == from), has = now.Blocks.Any(b => b.Id == from);
            if (!was && has && j.Out) GiveBack(from, j);
            else if (was && !has && !j.Out && now.Blocks.Any(b => b.Id == j.To)) RowJoined(from, j.To);
        }
    }

    void GiveBack(string from, Join j)
    {
        _joins[from] = j with { Out = false };
        if (j.Scope && _scope == j.To) _scope = from;
        if (j.Add && _addMode == j.To) _addMode = from;
        if (j.Suggest is { } was && _suggest.Remove(j.To))
        {
            _suggest[from] = was;
            if (_drafts.Remove("suggest:" + j.To, out var proposed)) _drafts["suggest:" + from] = proposed;
            if (_addMode == from) _quote = was.Quote;
        }
        if (j.Draft == null || !_drafts.TryGetValue("new:" + j.To, out var typed)) return;
        if (typed.EndsWith("\n" + j.Draft)) // behind the other row's own draft
        {
            _drafts["new:" + j.To] = typed[..^(j.Draft.Length + 1)];
            _drafts["new:" + from] = j.Draft;
        }
        else if (j.Alone) // all of it is this row's, typed on since or not
        {
            _drafts.Remove("new:" + j.To);
            _drafts["new:" + from] = typed;
        }
    }

    public void OpenAdd(string id)
    {
        _review = true;
        if (_addMode != id)
        {
            _session.Clear();
            _quote = null;
        }
        TakeSelection(id);
        DropUntouched(id);
        _addMode = id;
        _scope = null;
        RenderReview();
        if (!w._smoke)
            w.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                w.NewComment.Focus();
                w.NewComment.CaretIndex = w.NewComment.Text.Length;
            });
    }

    public void OpenScope(string id, string filter)
    {
        _review = true;
        _scope = id;
        _addMode = null;
        _filter = filter;
        _closedRows.Remove(id);
        RenderReview();
    }

    string RowPreview(string blockId) => OutlineTree.Preview(w._doc.Blocks, blockId);

    public void RenderReview()
    {
        w.ReviewPane.Visibility = _review ? Visibility.Visible : Visibility.Collapsed;
        w.ReviewSplitter.Visibility = w.ReviewPane.Visibility;
        Size();
        w.ReviewToggle.SetResourceReference(Control.BackgroundProperty, _review ? "AccentSoft" : "Surface");
        w.ReviewToggle.SetResourceReference(Control.BorderBrushProperty, _review ? "AccentBorder" : "Border");
        if (!_review) return;

        if (w.NameBox.Text.Trim() != w._settings.ReviewerName) w.NameBox.Text = w._settings.ReviewerName;
        if (!w.NameBox.IsKeyboardFocused) ShowName();
        w.OpenCount.Text = $"{w._doc.Comments.Count(c => !c.Resolved)} open";
        foreach (var (b, f) in new[] { (w.FilterOpen, "open"), (w.FilterResolved, "resolved"), (w.FilterAll, "all") })
        {
            b.SetResourceReference(Control.BackgroundProperty, _filter == f ? "Accent" : "Surface");
            if (_filter == f) b.Foreground = Br("#FFFFFF");
            else b.SetResourceReference(Control.ForegroundProperty, "Text");
        }
        w.ScopePanel.Children.Clear();
        w.CommentsList.Children.Clear();
        _cards.Clear();

        if (_addMode != null)
        {
            w.ReviewTitle.Text = "Add comments";
            w.ScopePanel.Children.Add(ScopeLine(RowPreview(_addMode), SmallButton("Done", () =>
            {
                _addMode = null;
                _session.Clear();
                _review = false;
                RenderReview();
                if (w._active != null) w.FocusRow(w._active, Caret.Keep, true);
            }), buttonFirst: false));
            w.SortBar.Visibility = Visibility.Collapsed;
            w.Composer.Visibility = Visibility.Visible;
            ShowQuote();
            ShowSuggest();
            SetComposer(_drafts.GetValueOrDefault("new:" + _addMode, ""));
            var mine = w._doc.Comments.Where(c => _session.Contains(c.Id)).ToList();
            RenderGroups(mine, true);
            if (mine.Count == 0) w.CommentsList.Children.Add(Muted("Only comments added in this session appear here."));
            return;
        }

        w.Composer.Visibility = Visibility.Collapsed;
        w.SortBar.Visibility = Visibility.Visible;
        w.ReviewTitle.Text = _scope != null ? "Row reviews" : "Review";
        if (_scope != null)
            w.ScopePanel.Children.Add(ScopeLine(RowPreview(_scope), SmallButton("All rows", () =>
            {
                _scope = null;
                RenderReview();
            }), buttonFirst: true));
        w._syncing = true;
        w.SortKey.SelectedIndex = w._doc.Sort.Key switch { "modified" => 1, "created" => 2, _ => 0 };
        w._syncing = false;
        w.SortDir.Content = w._doc.Sort.Dir == "asc" ? "↑" : "↓";
        var list = Filtered();
        RenderGroups(list, false);
        if (list.Count == 0) w.CommentsList.Children.Add(Muted("No matching review threads."));
    }

    void SetComposer(string text)
    {
        _settingComposer = true;
        if (w.NewComment.Text != text) w.NewComment.Text = text;
        _settingComposer = false;
    }

    List<Comment> Filtered()
    {
        var list = w._doc.Comments.Where(c => (_scope == null || c.BlockId == _scope) &&
                                            (_filter == "all" || (_filter == "open" ? !c.Resolved : c.Resolved)));
        Func<Comment, IComparable> key = w._doc.Sort.Key switch
        {
            "created" => c => c.CreatedAt,
            "modified" => c => c.ModifiedAt,
            _ => c => OutlineTree.IndexOf(w._doc.Blocks, c.BlockId) + 1,
        };
        return (w._doc.Sort.Dir == "asc" ? list.OrderBy(key) : list.OrderByDescending(key)).ToList();
    }

    void RenderGroups(List<Comment> list, bool sessionOnly)
    {
        var groups = list.GroupBy(c => c.BlockId).ToList();
        if (w._doc.Sort.Key == "row")
            groups = (w._doc.Sort.Dir == "asc" ? groups.OrderBy(g => OutlineTree.IndexOf(w._doc.Blocks, g.Key)) : groups.OrderByDescending(g => OutlineTree.IndexOf(w._doc.Blocks, g.Key))).ToList();
        foreach (var g in groups) w.CommentsList.Children.Add(Group(g.Key, g.ToList(), sessionOnly));
    }

    UIElement Group(string blockId, List<Comment> items, bool sessionOnly)
    {
        bool open = !_closedRows.Contains(blockId);
        var head = HeaderButton(open, RowPreview(blockId), $"{items.Count} thread{S(items.Count)}", () =>
        {
            if (!_closedRows.Remove(blockId)) _closedRows.Add(blockId);
            RenderReview();
        });
        var panel = new StackPanel();
        panel.Children.Add(head);
        if (open)
        {
            var body = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
            foreach (var c in items) body.Children.Add(Thread(c, sessionOnly));
            panel.Children.Add(body);
        }
        return new Border
        {
            BorderBrush = Theme.Of("Border"), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10),
            Margin = new Thickness(0, 0, 0, 8), Child = panel,
        };
    }

    UIElement Thread(Comment c, bool sessionOnly)
    {
        bool open = !_closedThreads.Contains(c.Id);
        var all = new List<Message> { c };
        all.AddRange(c.Replies);
        int edits = all.Sum(m => m.History.Count);
        int people = all.Select(m => m.Author).Where(a => a.Length > 0).Distinct().Count();
        var head = HeaderButton(open, c.Replacement != null && c.Text.Length == 0 ? "Suggested change" : c.Text.Replace('\n', ' '), $"💬 {all.Count}   ✎ {edits}   👤 {people}", () =>
        {
            if (!_closedThreads.Remove(c.Id)) _closedThreads.Add(c.Id);
            Jump(c);
            RenderReview();
        });
        var panel = new StackPanel();
        panel.Children.Add(head);
        if (open)
        {
            var body = new StackPanel { Margin = new Thickness(8, 0, 8, 8) };
            if (c.Replacement != null) body.Children.Add(SuggestionNote(c));
            else if (c.Quote != null) body.Children.Add(QuoteNote(c));
            body.Children.Add(MessageNode(c, c, false, sessionOnly));
            foreach (var r in c.Replies) body.Children.Add(MessageNode(r, c, true, sessionOnly));
            if (!sessionOnly)
            {
                var replyKey = "reply:" + c.Id;
                if (_openBoxes.Contains(replyKey)) body.Children.Add(EditorBox(replyKey, "", "Respond", text => SendReply(c, text)));
                UIElement[] verdict = c.Replacement != null && c.Accepted == null ? Decisions(c)
                    : [SmallButton(c.Resolved ? "Reopen" : "Resolve", () => ToggleResolved(c))];
                body.Children.Add(ButtonRow([.. verdict, SmallButton("Respond", () => Respond(c)), SmallButton("Delete thread", () => DeleteThread(c))]));
            }
            panel.Children.Add(body);
        }
        var card = new Border
        {
            Background = Theme.Of(c.Resolved ? "ResolvedBg" : "Subtle"), BorderBrush = Theme.Of("Border"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 6, 0, 0), Child = panel, Tag = c,
        };
        JumpOnClick(card, c);
        _cards[c.Id] = card;
        if (c.Id == _current) card.BorderBrush = Theme.Of("Accent");
        return card;
    }

    UIElement MessageNode(Message m, Comment thread, bool isReply, bool sessionOnly)
    {
        var p = new StackPanel();
        var meta = new TextBlock { Margin = new Thickness(0, 0, 0, 3) };
        meta.Inlines.Add(new System.Windows.Documents.Run(m.Author.Length > 0 ? m.Author : "Unknown") { FontWeight = FontWeights.SemiBold });
        meta.Inlines.Add(new System.Windows.Documents.Run("   " + m.ModifiedAt.ToLocalTime().ToString("g")) { Foreground = Theme.Of("Muted"), FontSize = 11.5 });
        p.Children.Add(meta);
        var editKey = "edit:" + m.Id;
        if (!sessionOnly && _openBoxes.Contains(editKey)) p.Children.Add(EditorBox(editKey, m.Text, "Save edit", text => SaveEdit(m, thread, text)));
        else if (m.Text.Length > 0) p.Children.Add(new TextBlock { Text = m.Text, TextWrapping = TextWrapping.Wrap });
        var histKey = "hist:" + m.Id;
        if (_openBoxes.Contains(histKey))
            foreach (var h in Enumerable.Reverse(m.History))
            {
                var item = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Theme.Of("Icon"), FontSize = 12, Margin = new Thickness(8, 4, 0, 0) };
                item.Inlines.Add(new System.Windows.Documents.Run(h.Author) { FontWeight = FontWeights.SemiBold });
                item.Inlines.Add(new System.Windows.Documents.Run($"   {h.ModifiedAt.ToLocalTime():g}\n") { Foreground = Theme.Of("Muted") });
                item.Inlines.Add(new System.Windows.Documents.Run(h.Text));
                p.Children.Add(new Border { BorderBrush = Theme.Of("Border"), BorderThickness = new Thickness(2, 0, 0, 0), Child = item, Margin = new Thickness(0, 2, 0, 0) });
            }
        var actions = new List<UIElement>();
        if (!sessionOnly) actions.Add(SmallButton("Edit", () => StartEdit(m)));
        if (m.History.Count > 0)
            actions.Add(SmallButton($"History ({m.History.Count})", () =>
            {
                if (!_openBoxes.Remove(histKey)) _openBoxes.Add(histKey);
                RenderReview();
            }));
        if (actions.Count > 0) p.Children.Add(ButtonRow(actions.ToArray()));
        return new Border
        {
            Padding = new Thickness(8, 6, 4, 6), Margin = new Thickness(isReply ? 14 : 0, 2, 0, 0),
            BorderBrush = Theme.Of("Thumb"), BorderThickness = new Thickness(isReply ? 2 : 0, 0, 0, 0), Child = p,
        };
    }

    UIElement EditorBox(string key, string initial, string sendLabel, Action<string> send)
    {
        var tb = new TextBox
        {
            AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 60, MaxHeight = 200, VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Text = _drafts.TryGetValue(key, out var d) ? d : initial, Margin = new Thickness(0, 4, 0, 0),
        };
        tb.TextChanged += (_, _) => _drafts[key] = tb.Text;
        if (_focusAfterRender == key)
        {
            _focusAfterRender = null;
            if (!w._smoke)
                w.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    tb.Focus();
                    tb.CaretIndex = tb.Text.Length;
                });
        }
        var p = new StackPanel();
        p.Children.Add(tb);
        var row = ButtonRow(SmallButton("Cancel", () =>
        {
            _openBoxes.Remove(key);
            _drafts.Remove(key);
            RenderReview();
        }), SmallButton(sendLabel, () => send(tb.Text.Trim()), primary: true));
        ((FrameworkElement)row).HorizontalAlignment = HorizontalAlignment.Right;
        p.Children.Add(row);
        return p;
    }

    // ---------- actions ----------

    string? RequireName()
    {
        var n = w.NameBox.Text.Trim();
        w._settings.ReviewerName = n;
        if (n.Length > 0)
        {
            w.NameBox.ClearValue(Control.BorderBrushProperty);
            return n;
        }
        _naming = true;
        ShowName();
        w.NameBox.BorderBrush = Theme.Of("Danger");
        if (!w._smoke) w.NameBox.Focus();
        w.Toast("Type your name first");
        return null;
    }

    public void PostComment()
    {
        var author = RequireName();
        var text = w.NewComment.Text.Trim();
        if (author == null || _addMode == null) return;
        bool suggesting = _suggest.TryGetValue(_addMode, out var s);
        if (!suggesting && text.Length == 0) return;
        var proposed = suggesting ? w.SuggestBox.Text.Replace("\r\n", "\n").TrimEnd('\n') : null;
        if (suggesting && proposed == (s.Quote?.Words ?? s.Before))
        {
            w.Toast("The new text is the same as the old");
            return;
        }
        if (w.Index(_addMode) < 0)
        {
            w.Toast("That row was deleted, so the comment wasn't posted"); // the text stays in the box
            return;
        }
        w.Mark();
        var now = DateTimeOffset.UtcNow;
        var c = new Comment { BlockId = _addMode, Author = author, Text = text, CreatedAt = now, ModifiedAt = now };
        if (suggesting)
        {
            (c.Replacement, c.Before, c.Quote, c.QuoteAt) = (proposed, s.Before, s.Quote?.Words, s.Quote?.At);
            _suggest.Remove(_addMode);
            _drafts.Remove("suggest:" + _addMode);
        }
        else if (_quote is { } q)
        {
            var at = Anchors.Find(w._doc.Blocks[w.Index(_addMode)].Text, q.Words, q.At);
            (c.Quote, c.QuoteAt) = (q.Words, at < 0 ? q.At : at);
        }
        _quote = null;
        w._doc.Comments.Add(c);
        _session.Add(c.Id);
        _closedRows.Remove(_addMode);
        _drafts.Remove("new:" + _addMode);
        SetComposer("");
        w.Commit();
        w.RenderRows();
        RenderReview();
        if (!w._smoke) w.NewComment.Focus();
    }

    void Respond(Comment c)
    {
        if (RequireName() == null) return;
        _openBoxes.Add("reply:" + c.Id);
        _focusAfterRender = "reply:" + c.Id;
        RenderReview();
    }

    public void SendReply(Comment c, string text)
    {
        var author = RequireName();
        if (author == null || text.Length == 0) return;
        w.Mark();
        var now = DateTimeOffset.UtcNow;
        c.Replies.Add(new Message { Author = author, Text = text, CreatedAt = now, ModifiedAt = now });
        c.ModifiedAt = now;
        _closedThreads.Remove(c.Id);
        _openBoxes.Remove("reply:" + c.Id);
        _drafts.Remove("reply:" + c.Id);
        w.Commit();
        w.RenderRows();
        RenderReview();
    }

    void StartEdit(Message m)
    {
        if (RequireName() == null) return;
        _openBoxes.Add("edit:" + m.Id);
        _focusAfterRender = "edit:" + m.Id;
        RenderReview();
    }

    public void SaveEdit(Message m, Comment thread, string text)
    {
        var author = RequireName();
        if (author == null || text.Length == 0) return;
        _openBoxes.Remove("edit:" + m.Id);
        _drafts.Remove("edit:" + m.Id);
        if (text != m.Text)
        {
            w.Mark();
            m.History.Add(new HistoryEntry { Author = m.Author, Text = m.Text, ModifiedAt = m.ModifiedAt });
            m.Author = author;
            m.Text = text;
            m.ModifiedAt = DateTimeOffset.UtcNow;
            thread.ModifiedAt = m.ModifiedAt;
            _closedThreads.Remove(thread.Id);
            w.Commit();
        }
        RenderReview();
    }

    internal void ToggleResolved(Comment c)
    {
        w.Mark();
        c.Resolved = !c.Resolved;
        if (!c.Resolved && c.Accepted == false) c.Accepted = null; // a rejected suggestion can be taken up again
        c.ModifiedAt = DateTimeOffset.UtcNow;
        w.Commit();
        w.RenderRows();
        RenderReview();
    }

    internal void DeleteThread(Comment c)
    {
        w.Mark();
        w._doc.Forget([c]);
        w._doc.Comments.Remove(c);
        w.Commit();
        w.RenderRows();
        RenderReview();
    }

    // ---------- small builders ----------

    Button SmallButton(string text, Action click, bool primary = false)
    {
        var b = new Button { Content = text, Style = (Style)w.FindResource(primary ? "SmallPrimary" : "Small") };
        b.Click += (_, _) => click();
        return b;
    }

    static UIElement ButtonRow(params UIElement[] buttons)
    {
        var p = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        foreach (var b in buttons) p.Children.Add(b);
        return p;
    }

    static TextBlock Muted(string text) => new() { Text = text, Foreground = Theme.Of("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 8, 2, 0) };

    static UIElement ScopeLine(string text, Button button, bool buttonFirst)
    {
        var dock = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(button, buttonFirst ? Dock.Left : Dock.Right);
        button.Margin = buttonFirst ? new Thickness(0, 0, 8, 0) : new Thickness(8, 0, 0, 0);
        dock.Children.Add(button);
        dock.Children.Add(new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        return new Border { Background = Theme.Of("Subtle2"), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 6, 8, 6), Margin = new Thickness(0, 0, 0, 8), Child = dock };
    }

    Button HeaderButton(bool open, string text, string right, Action click)
    {
        var dock = new DockPanel();
        var r = new TextBlock { Text = right, Foreground = Theme.Of("Muted"), FontSize = 12, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(r, Dock.Right);
        dock.Children.Add(r);
        dock.Children.Add(new TextBlock { Text = (open ? "▾  " : "▸  ") + text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        var b = new Button
        {
            Template = (ControlTemplate)w.FindResource("Flat"), Background = System.Windows.Media.Brushes.Transparent, BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 8, 10, 8), HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = dock, Focusable = false,
            Cursor = System.Windows.Input.Cursors.Hand,
        };
        b.SetResourceReference(Control.ForegroundProperty, "Text");
        b.Click += (_, _) => click();
        return b;
    }
}
