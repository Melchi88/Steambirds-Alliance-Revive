using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using SteambirdsLauncher.Core;
using SteambirdsLauncher.EnemyAi;
using SteambirdsLauncher.UI;

namespace SteambirdsLauncher.Editor;

internal enum FieldKind
{
    Header,
    Text,
    MultiText,
    Int,
    Number,

    // Number that may be missing from the file (empty box = field removed).
    OptionalNumber,
    Bool,
    Choice,
    EditableChoice,

    // A choice with an order, drawn as a slider with a stop per choice (FieldSpec.Choices, labels from ChoiceLabel).
    Steps,
    IntList,
    StringList,

    // One text per line, stored as a list of texts (the death sequence of a unit: "0.3 epicDeath1").
    LineList,
    Positions,

    // The gun mounts of a unit as a checklist (needs FieldSpec.Guns); stored as a list of indexes, empty = all of them.
    GunMounts,

    // A condition ("cleared:<room>+death:<type>") edited with drop-downs (needs FieldSpec.Condition).
    Condition,

    // A game unit or a summon, picked from the same folders as the Enemy AI unit list.
    UnitTree,

    // A visual effect of the client, picked from a window with a picture of each one (AssetPickerBox). Empty = the field is removed.
    Effect,

    // An asset of the game picked from a window with a big picture of each one, grouped (needs FieldSpec.Catalog): the ground assets.
    Asset,

    // A list of ground asset ids (the floor pieces of a map), picked by ticking pictures in the same window (needs FieldSpec.Catalog).
    AssetList,

    // A control the page makes (FieldSpec.Create), as wide as the form and with no caption. FieldSpec.Load puts the values in it.
    Custom
}

// One field of a property page: the key in the JSON object ("a.b" reaches the object "a" inside it), the label
// (English text; the form translates it), the kind of control and a few options.
internal sealed class FieldSpec
{
    public FieldSpec(string key, string label, FieldKind kind)
    {
        Key = key;
        Label = label;
        Kind = kind;
    }

    public string Key { get; }
    public string Label { get; }
    public FieldKind Kind { get; }

    // Tooltip (English text).
    public string Help { get; init; } = "";

    // A checkbox that shares its line with the other paired checkboxes next to it: two to a line, one when the form is narrow.
    public bool Paired { get; init; }

    // Custom: the control goes beside the label, in the column of the fields, instead of across the whole form.
    public bool Captioned { get; init; }

    // Header: the fields under it (up to the next header) open and close with it. Closed unless one of them has a value.
    public bool Folds { get; init; }

    // Help is already in the language of the launcher (built from translated parts, such as the list of movement modes), so the
    // form shows it as it is instead of looking it up again.
    public bool HelpTranslated { get; init; }

    // Values of a Choice or EditableChoice, asked every time the form is bound.
    public Func<IEnumerable<string>>? Choices { get; init; }

    // Choice: an empty first entry (the field is removed from the file when chosen).
    public bool AllowEmpty { get; init; } = true;

    // EditableChoice: the gray text of the empty box, what an empty field means ("none", "the unit's own formation"). English text; the
    // form translates it. Without one the box says "type or pick", so an empty box never looks like a broken one.
    public string Placeholder { get; init; } = "";

    public double Min { get; init; } = -100000;
    public double Max { get; init; } = 100000;
    public double Default { get; init; }
    public bool DefaultBool { get; init; }
    public bool ReadOnly { get; init; }

    // A MultiText box this many lines tall (0 = the usual three).
    public int Lines { get; init; }
    public double Increment { get; init; } = -1;

    // GunMounts: the guns of the unit the form is about (asked every time the form shows its values).
    public Func<IReadOnlyList<SteambirdsAi.AiGunStats>>? Guns { get; init; }
    // GunMounts: an empty list means no mount, not every mount.
    public bool EmptyMeansNone { get; init; }
    // GunMounts: a chip for each mount instead of a card (the lists that only pick a few of the mounts the main list shows).
    public bool Compact { get; init; }

    // Positions: write only "u" and "v" (routes have no rotation).
    public bool NoRotation { get; init; }

    // Positions: the rotation of a line that gives none, by the object being edited. Null = facing the entrance (-v).
    public Func<JsonObject, double>? DefaultRotation { get; init; }

    // Choice and EditableChoice: the picture of a choice (a unit, a floor piece), drawn next to its name in the list.
    public Func<string, AssetPicture?>? Picture { get; init; }

    // Side of that picture in pixels. 0 = the usual small icon. The color palette uses a large one.
    public int PictureSize { get; init; }

    // Width of the open list in pixels. 0 = the usual one (wider with a large picture). The lists with long labels ask for more.
    public int DropDownWidth { get; init; }

    // Stretch the picture to the full height of the row (a color strip). Other pictures keep their shape.
    public bool PictureStretch { get; init; }

    // UnitTree: true writes the game unit name (a map template). False writes a type id when the row is a type.
    public bool PickGameUnit { get; init; }

    // Choice: text shown for an id. The file still stores the id, not this text.
    public Func<string, string>? ChoiceLabel { get; init; }

    // ChoiceLabel: the stored value is an id as it is. Without this the value is read as an AI reference (a folder before "/" and a
    // ".json" are dropped), which would cut a summon place such as "point:formation/id".
    public bool PlainIds { get; init; }

    // Choice: a shorter text for the closed box when the label is a long line. The open list still shows the label.
    public Func<string, string>? ClosedLabel { get; init; }

    // Asset: what the picker lists (AssetCatalog.Ground).
    public AssetCatalog? Catalog { get; init; }

    // AssetList stored as something other than ground-asset ids (the wall sets store territory ids).
    public Func<JsonObject, IReadOnlyList<string>>? ReadAssets { get; init; }
    public Action<JsonObject, IReadOnlyList<string>>? WriteAssets { get; init; }

    // Effect: what the empty choice is called (English text; the form translates it). Empty field = "(none)".
    public string EmptyText { get; init; } = "";

    // Text and choice fields: called inside the change, after the new value is written (the data, the old and the new value).
    public Action<JsonObject, string, string>? OnChanged { get; init; }

    // Condition: the kinds of condition the field accepts.
    public ConditionSpec? Condition { get; init; }

    // A field that is not stored under its own key: how its value is read from the object and written back
    // (the key only names it). Written values go through OnChanged like any other.
    public Func<JsonObject, string>? Reader { get; init; }
    public Action<JsonObject, string>? Writer { get; init; }

    // Int, Number and OptionalNumber: a short gray text beside the box (a number the user needs to pick this one by, such as the unit's
    // own top speed). It is asked from the object the form shows, again on every change, and is already in the language of the launcher.
    // Empty text shows nothing; the note is hidden while the field is off.
    public Func<JsonObject, string>? Note { get; init; }

    // The field is greyed out while this is false (it depends on another field of the same object).
    public Func<JsonObject, bool>? EnabledWhen { get; init; }

    // The field is greyed out for good, because the server does not use it yet. Its tip says so.
    public bool Disabled { get; init; }

    // Custom: makes the control (once), and shows the values of the object in it (every time the form is bound or refreshed).
    public Func<Control>? Create { get; init; }
    public Action<Control, JsonObject?>? Load { get; init; }

    public static FieldSpec Header(string label) => new FieldSpec("", label, FieldKind.Header);

    // A header whose fields stay out of the way until they are wanted (FieldSpec.Folds).
    public static FieldSpec Fold(string label) => new FieldSpec("", label, FieldKind.Header) { Folds = true };
}
