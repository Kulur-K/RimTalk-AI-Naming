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
/// lets the player edit it, and whether it is left to the AI (other fields are kept and given to the AI as fixed parts).
/// </summary>
public class NameField
{
    public NameFieldKind Kind;
    /// <summary>NameContext.nameIndex in the vanilla dialog: 0 First, 1 Nick, 2 Last, -1 Title.</summary>
    public int NameIndex;
    public string Value = "";
    public bool Editable;
    /// <summary>Checked in the consult window: the AI thinks this one up. Otherwise the current value is kept.</summary>
    public bool AiDecides;
    public int MaxLength;

    /// <summary>The AI makes this one up.</summary>
    public bool Generate => Editable && AiDecides;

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
    /// <summary>Default "let the AI decide" boxes. Baby: first name and nickname. Others: only the nickname.</summary>
    public static void ApplyDefaults(List<NameField> fields, bool baby)
    {
        foreach (var f in fields)
        {
            if (!f.Editable) { f.AiDecides = false; continue; }
            f.AiDecides = baby
                ? f.Kind == NameFieldKind.First || f.Kind == NameFieldKind.Nick
                : f.Kind == NameFieldKind.Nick;
        }
        // A single-name pawn may only have the first-name slot: then that one is left to the AI.
        if (!fields.Any(f => f.Generate))
        {
            var only = fields.FirstOrDefault(f => f.Editable && f.Kind != NameFieldKind.Last && f.Kind != NameFieldKind.Title);
            if (only != null) only.AiDecides = true;
        }
    }
}