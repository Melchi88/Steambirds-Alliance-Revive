using System.Globalization;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

// What a form does with a change the user makes: the commit of each kind of editor into the JSON object (the undo point first, the hook after).
internal sealed partial class JsonForm
{

    private FieldSpec? heldSpec;
    private long heldAt;

    private void Apply(FieldSpec spec, Action change)
    {
        if (loading || Data == null) return;
        // A spin button held down or a slider being dragged changes the field many times in one gesture: only its first change
        // makes the undo point, so one undo takes the whole gesture back (and the map is not written out again on every step).
        long now = Environment.TickCount64;
        bool sameGesture = ReferenceEquals(spec, heldSpec) && now - heldAt < 700 && SettledRefresh.Editing;
        heldSpec = spec;
        heldAt = now;
        if (!sameGesture) beforeChange();
        change();
        afterChange(spec);
        RefreshNotes();
    }

    private void CommitBool(FieldSpec spec, CheckBox box)
    {
        if (loading || Data == null) return;
        JsonNode? old = Read(Data, spec.Key);
        bool current = old == null ? spec.DefaultBool : Json.AsBool(old, spec.DefaultBool);
        if (current == box.Checked && old != null) return;
        if (old == null && box.Checked == spec.DefaultBool) return;
        JsonObject data = Data;
        Apply(spec, () => Write(data, spec.Key, JsonValue.Create(box.Checked)!));
        // Shield lasts and Shield look follow this checkbox, so the whole form is read again. Any other checkbox only
        // turns dependent fields on or off.
        if (spec.Key == "shield") RefreshDependents();
        else if (rows.Any(r => r.Spec.EnabledWhen != null)) ApplyEnabled();
    }

    // Turns every field on, then greys out the ones that depend on another field. Does not reload values.
    private void ApplyEnabled()
    {
        SetEnabled(Data != null);
        ApplyDependencies();
    }

    private void CommitNumber(FieldSpec spec, NumberBox number)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        double value = (double)number.Value;
        JsonNode? old = Read(data, spec.Key);
        if (old != null && Math.Abs(Json.AsNumber(old) - value) < 1e-9) return;
        if (old == null && Math.Abs(spec.Default - value) < 1e-9) return;
        Apply(spec, () =>
        {
            if (spec.Kind == FieldKind.Int) Write(data, spec.Key, JsonValue.Create((int)Math.Round(value))!);
            else Write(data, spec.Key, JsonValue.Create(Json.Round(value))!);
        });
        // Amount 0 turns the rest of a summon line off. Other numbers do not gate fields, so they must not reload
        // the form (a reload fights the spin buttons).
        if (spec.Key == "summonCount") RefreshDependents();
    }

    // A checkbox or a number can turn other fields on or off (shield, summon count). Show that immediately.
    private void RefreshDependents()
    {
        if (rows.Any(r => r.Spec.EnabledWhen != null)) Refresh_();
    }

    private void CommitGuns(FieldSpec spec, List<int> on)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        List<int> old = Json.Ints(Read(data, spec.Key)).ToList();
        if (old.SequenceEqual(on)) return;
        Apply(spec, () =>
        {
            if (on.Count == 0) Remove(data, spec.Key);
            else Write(data, spec.Key, Json.IntArray(on));
        });
    }

    private void CommitText(FieldSpec spec, string text)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        string value = text.Trim();
        string old = spec.Reader != null ? spec.Reader(data) : Json.AsString(Read(data, spec.Key));
        if (old == value) return;
        Apply(spec, () =>
        {
            if (spec.Writer != null) spec.Writer(data, value);
            else if (value.Length == 0) Remove(data, spec.Key);
            else Write(data, spec.Key, JsonValue.Create(value)!);
            spec.OnChanged?.Invoke(data, old, value);
        });
        // The change may have written other fields (the display name follows the game unit) or switch others on or off: show them.
        if (spec.OnChanged != null || spec.Writer != null || rows.Any(r => r.Spec.EnabledWhen != null)) Refresh_();
    }

    // A ground asset has an id and a name: the picker works with names, the file keeps ids. An id the game does not know shows as "#id".
    private static string AssetNameOfId(int id)
    {
        string name = EditorAssets.Current.GroundName(id);
        return name.Length > 0 ? name : "#" + id.ToString(CultureInfo.InvariantCulture);
    }

    private static bool TryAssetId(string name, out int id)
    {
        id = 0;
        if (name.StartsWith('#')) return int.TryParse(name.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
        foreach (KeyValuePair<int, string> pair in EditorAssets.Current.GroundNames)
        {
            if (!pair.Value.Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            id = pair.Key;
            return true;
        }
        return false;
    }

    private void CommitAssetList(FieldSpec spec, AssetListBox box)
    {
        if (loading || Data == null) return;
        JsonObject data = Data;
        var ids = new List<int>();
        foreach (string name in box.Values)
        {
            if (TryAssetId(name, out int id)) ids.Add(id);
        }
        Apply(spec, () =>
        {
            if (spec.WriteAssets != null) spec.WriteAssets(data, box.Values);
            else if (ids.Count == 0) Remove(data, spec.Key);
            else Write(data, spec.Key, Json.IntArray(ids));
        });
    }

    private void CommitTextBox(FieldSpec spec, TextBox box)
    {
        if (loading || Data == null || spec.ReadOnly) return;
        JsonObject data = Data;
        string shown = box.Text;
        JsonNode? old = Read(data, spec.Key);
        if (TextOf(spec, old, data) == shown) return;

        switch (spec.Kind)
        {
            case FieldKind.OptionalNumber:
            {
                string trimmed = shown.Trim().Replace(',', '.');
                if (trimmed.Length == 0)
                {
                    Apply(spec, () => Remove(data, spec.Key));
                    break;
                }
                if (!double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double number) ||
                    (old != null && Math.Abs(Json.AsNumber(old) - number) < 1e-9))
                {
                    box.Text = TextOf(spec, old);
                    break;
                }
                bool whole = number == Math.Floor(number) && Math.Abs(number) < 1e9;
                Apply(spec, () => Write(data, spec.Key, whole ? JsonValue.Create((long)number)! : JsonValue.Create(Json.Round(number))!));
                break;
            }
            case FieldKind.IntList:
            {
                var values = new List<int>();
                foreach (string part in shown.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) values.Add(value);
                }
                Apply(spec, () =>
                {
                    if (values.Count == 0) Remove(data, spec.Key);
                    else Write(data, spec.Key, Json.IntArray(values));
                });
                break;
            }
            case FieldKind.StringList:
            {
                List<string> values = shown.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                Apply(spec, () =>
                {
                    if (values.Count == 0) Remove(data, spec.Key);
                    else Write(data, spec.Key, Json.StringArray(values));
                });
                break;
            }
            case FieldKind.LineList:
            {
                List<string> lines = shown.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim()).Where(s => s.Length > 0).ToList();
                Apply(spec, () =>
                {
                    if (lines.Count == 0) Remove(data, spec.Key);
                    else Write(data, spec.Key, Json.StringArray(lines));
                });
                break;
            }
            case FieldKind.Positions:
            {
                JsonArray? oldArray = old as JsonArray;
                var positions = new JsonArray();
                int index = 0;
                foreach (string line in shown.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] parts = line.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;
                    if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double u) ||
                        !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) continue;
                    double rot = spec.DefaultRotation?.Invoke(data) ?? MapCoords.FaceMinusV;
                    if (parts.Length >= 3 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double r)) rot = r;
                    else if (oldArray != null && index < oldArray.Count && oldArray[index] is JsonObject previous) rot = Json.Num(previous, "rot", rot);
                    if (spec.NoRotation) positions.Add(new JsonObject { ["u"] = Json.Round(u), ["v"] = Json.Round(v) });
                    else positions.Add(Json.NewPoint(u, v, rot));
                    index++;
                }
                Apply(spec, () => Write(data, spec.Key, positions));
                break;
            }
            default:
            {
                string value = shown.Trim();
                string before = TextOf(spec, old).Trim();
                Apply(spec, () =>
                {
                    if (value.Length == 0) Remove(data, spec.Key);
                    else Write(data, spec.Key, JsonValue.Create(shown.TrimEnd())!);
                    spec.OnChanged?.Invoke(data, before, value);
                });
                // A hook may have changed other fields of this object (a rename follows everywhere): show them.
                if (spec.OnChanged != null) Refresh_();
                break;
            }
        }
    }
}
