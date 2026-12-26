using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace SteambirdsLauncher.EnemyAi;

// Undo and Redo of the Enemy AI tab: one history for each open file (an AI or a behavior), kept while the launcher runs.
//
// A step is the whole file as JSON text, so one step brings back anything: a field, a state, a transition, a renamed state, a deleted one.
// The tab calls Track when a file is shown (what it holds then is the starting point), Edited after each change of it, and Undo and Redo
// from the Edit menu and Ctrl+Z / Ctrl+Y. Changes that come one right after the other (a slider, a number dragged, a command that
// changes several fields) are one step. A change made to the file behind the editor's back (the first save writes who made it) is
// not a step: the file goes on from there with the history it had, and a file that was read from the disk again starts a new one.
internal sealed class AiHistory
{
    // Edits closer than this to the one before are the same step.
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(700);
    private const int MaxSteps = 100;
    private const long MaxBytes = 48_000_000;

    private sealed class Steps
    {
        public readonly List<string> Undo = new List<string>();
        public readonly List<string> Redo = new List<string>();
        // What the file held after the last step (or when it was first shown).
        public string Baseline = "";
        // What the file on the disk holds (null = not known): going back to it makes the file clean again.
        public string? Clean;
        public DateTime LastEdit = DateTime.MinValue;
        // The last step is still open: an edit within the window joins it.
        public bool Open;
        // When the newest step of each list was made: with several files in play (an AI and its behavior files) the newest one goes first.
        public DateTime UndoStamp = DateTime.MinValue;
        public DateTime RedoStamp = DateTime.MinValue;

        public long Bytes => Undo.Sum(s => (long)s.Length) + Redo.Sum(s => (long)s.Length);
    }

    private readonly ConditionalWeakTable<AiDoc, Steps> table = new ConditionalWeakTable<AiDoc, Steps>();

    private static string Snapshot(AiDoc doc) => doc.Root.ToJsonString();

    private Steps? Find(AiDoc doc) => table.TryGetValue(doc, out Steps? steps) ? steps : null;

    // The file is shown: it gets a history if it has none, and one that has a history goes on from what the file holds now. When the file
    // is not what the history expects (it was changed behind the editor, or read from the disk again) the old steps are dropped.
    public void Track(AiDoc doc)
    {
        if (doc.LoadError != null) return;
        string now = Snapshot(doc);
        Steps? steps = Find(doc);
        if (steps == null)
        {
            steps = new Steps { Baseline = now, Clean = !doc.Dirty && !doc.IsNew ? now : null };
            table.Add(doc, steps);
            return;
        }
        if (steps.Baseline == now)
        {
            // Nothing changed since: a file that is clean is what the disk holds (the starting point of a change that comes next).
            if (!doc.Dirty && !doc.IsNew && steps.Clean == null) steps.Clean = now;
            return;
        }
        steps.Undo.Clear();
        steps.Redo.Clear();
        steps.Baseline = now;
        steps.Open = false;
        if (!doc.Dirty && !doc.IsNew) steps.Clean = now;
    }

    // A history that starts with this earlier state: the file was made from edits of another one (a generic AI that was changed becomes a
    // new AI), and Undo goes back to what that one held.
    public void Seed(AiDoc doc, string before)
    {
        Steps steps = Find(doc) ?? new Steps();
        if (Find(doc) == null) table.Add(doc, steps);
        steps.Undo.Clear();
        steps.Redo.Clear();
        steps.Undo.Add(before);
        steps.UndoStamp = DateTime.UtcNow;
        steps.Baseline = Snapshot(doc);
        steps.Clean = null;
        steps.Open = false;
    }

    public string StateOf(AiDoc doc) => Snapshot(doc);

    // The file was just changed by an editor. Call it before the file is marked changed: a file that was clean until now is what the disk holds.
    public void Edited(AiDoc doc)
    {
        Steps? steps = Find(doc);
        if (steps == null)
        {
            // An edit of a file nobody showed (it should not happen): the history starts here, the edit itself cannot be undone.
            Track(doc);
            return;
        }
        string after = Snapshot(doc);
        if (after == steps.Baseline) return;
        if (!doc.Dirty && !doc.IsNew && steps.Clean == null) steps.Clean = steps.Baseline;

        DateTime now = DateTime.UtcNow;
        if (!(steps.Open && now - steps.LastEdit <= Window))
        {
            steps.Undo.Add(steps.Baseline);
            steps.UndoStamp = now;
            steps.Redo.Clear();
            Trim(steps);
        }
        steps.Baseline = after;
        steps.LastEdit = now;
        steps.Open = true;
    }

    // The file was saved (or is the same as the disk): going back to this state makes it clean.
    public void Saved(AiDoc doc)
    {
        Steps? steps = Find(doc);
        if (steps == null) return;
        string now = Snapshot(doc);
        steps.Clean = now;
        // The save may have normalized the file (its name): that is not a step.
        steps.Baseline = now;
        steps.Open = false;
    }

    public bool CanUndo(AiDoc doc) => Find(doc) is { } steps && steps.Undo.Count > 0;

    public bool CanRedo(AiDoc doc) => Find(doc) is { } steps && steps.Redo.Count > 0;

    public DateTime UndoStamp(AiDoc doc) => Find(doc)?.UndoStamp ?? DateTime.MinValue;

    public DateTime RedoStamp(AiDoc doc) => Find(doc)?.RedoStamp ?? DateTime.MinValue;

    // Puts the file back one step (undo) or forward one step (redo). False = there was no step. The tab shows the file again afterwards.
    public bool Step(AiDoc doc, bool undo)
    {
        Steps? steps = Find(doc);
        if (steps == null) return false;
        List<string> from = undo ? steps.Undo : steps.Redo;
        List<string> to = undo ? steps.Redo : steps.Undo;
        if (from.Count == 0) return false;

        string current = Snapshot(doc);
        string target = from[^1];
        from.RemoveAt(from.Count - 1);
        // The state the file is in now goes to the other list (the file may hold edits of a step that is still open).
        to.Add(current);
        DateTime now = DateTime.UtcNow;
        if (undo) steps.RedoStamp = now;
        else steps.UndoStamp = now;
        Replace(doc.Root, target);
        steps.Baseline = target;
        steps.Open = false;
        doc.Dirty = doc.IsNew || steps.Clean == null || target != steps.Clean;
        return true;
    }

    private void Trim(Steps steps)
    {
        while (steps.Undo.Count > MaxSteps) steps.Undo.RemoveAt(0);
        while (steps.Undo.Count > 1 && steps.Bytes > MaxBytes) steps.Undo.RemoveAt(0);
    }

    // The file keeps its object (the editors and the store hold it) and takes the content of the text.
    private static void Replace(JsonObject root, string state)
    {
        var parsed = (JsonObject)JsonNode.Parse(state)!;
        root.Clear();
        foreach (KeyValuePair<string, JsonNode?> pair in parsed.ToList())
        {
            parsed.Remove(pair.Key);
            root[pair.Key] = pair.Value;
        }
    }
}
