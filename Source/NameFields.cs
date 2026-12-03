using System.Collections.Generic;
using System.Linq;

namespace RimTalkAINaming;

public enum NameFieldKind
{
    First,
    Nick,
    Last,
    Title
}

/// <summary>
/// One field of the vanilla naming dialog as the consult window shows it: its value, whether the naming dialog
/// lets the player edit it, and whether the player locked it (locked fields are kept and given to the AI as fixed).
/// </summary>
public class NameField
{
    public NameFieldKind Kind;
    /// <summary>NameContext.nameIndex in the vanilla dialog: 0 First, 1 Nick, 2 Last, -1 Title.</summary>
    public int NameIndex;
    public string Value = "";
    public bool Editable;
    public bool Locked;
    public int MaxLength;

    /// <summary>The AI makes this one up.</summary>
    public bool Generate => Editable && !Locked;

    public string JsonKey => Kind switch
    {
        NameFieldKind.First => "first",
        NameFieldKind.Nick => "nick",
        NameFieldKind.Last => "last",
        _ => "title"
    };

    /// <summary>Name fields get a Latin spelling first (then transliterated); the title is a word in the language.</summary>
    public bool IsName => Kind != NameFieldKind.Title;

    public static NameFieldKind? KindFor(int nameIndex) => nameIndex switch
    {
        0 => NameFieldKind.First,
        1 => NameFieldKind.Nick,
        2 => NameFieldKind.Last,
        -1 => NameFieldKind.Title,
        _ => null
    };

    public NameField Clone() => (NameField)MemberwiseClone();
}

public static class NameFieldsUtil
{
    /// <summary>Default locks. Baby: first and nick open, family name locked. Others: only the nickname open.</summary>
    public static void ApplyDefaultLocks(List<NameField> fields, bool baby)
    {
        foreach (var f in fields)
        {
            if (!f.Editable) { f.Locked = true; continue; }
            f.Locked = baby
                ? !(f.Kind == NameFieldKind.First || f.Kind == NameFieldKind.Nick)
                : f.Kind != NameFieldKind.Nick;
        }
        // A single-name pawn may only have the first-name slot: then that one is the open field.
        if (!fields.Any(f => f.Generate))
        {
            var only = fields.FirstOrDefault(f => f.Editable && f.Kind != NameFieldKind.Last && f.Kind != NameFieldKind.Title);
            if (only != null) only.Locked = false;
        }
    }
}