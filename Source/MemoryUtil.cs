using System.Collections.Generic;
using System.Linq;
using RimTalk.Data;
using RimWorld;
using Verse;

namespace RimTalkBabyNaming;

/// <summary>
/// Touches RimTalk memories only through RimTalk's own public members, without Harmony patches on RimTalk,
/// so that other RimTalk addons that patch the memory system keep working.
/// </summary>
public static class MemoryUtil
{
    private static Hediff_Persona GetExisting(Pawn pawn) => pawn?.health?.hediffSet?.GetFirstHediff<Hediff_Persona>();

    public static void RecordNaming(Pawn baby, string meaning)
    {
        string name = baby.LabelShort;
        string note = meaning.NullOrEmpty()
            ? "RimTalkBabyNaming.Memory.Named".Translate(name).ToString()
            : "RimTalkBabyNaming.Memory.NamedWithMeaning".Translate(name, meaning).ToString();

        var parents = new HashSet<Pawn>();
        var mother = baby.GetMother();
        var father = baby.GetFather();
        if (mother != null) parents.Add(mother);
        if (father != null) parents.Add(father);
        foreach (var parent in parents)
        {
            if (parent.Dead || !parent.RaceProps.Humanlike) continue;
            Hediff_Persona.GetOrAddNew(parent)?.RecordMilestone(baby.thingIDNumber, name, NamingService.MemoryEventKey, 80f, note);
        }
    }

    /// <summary>Memories recorded at birth point at the placeholder name. Point them at the real name.</summary>
    public static void RenameInMemories(Pawn baby, string oldShort)
    {
        string newShort = baby.LabelShort;
        if (oldShort.NullOrEmpty() || oldShort == newShort) return;
        // The placeholder's short name is the family name, often the same as a parent's name. Then the note text
        // cannot tell the baby from that person, so only the target name is updated.
        bool ambiguous = PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive
            .Any(p => p != baby && p.LabelShort == oldShort);
        foreach (var pawn in PawnsFinder.AllMapsCaravansAndTravellingTransporters_Alive)
        {
            var hediff = GetExisting(pawn);
            if (hediff == null) continue;
            foreach (var m in hediff.Memories)
            {
                if (m == null || m.TargetPawnId != baby.thingIDNumber) continue;
                if (m.TargetPawnName == oldShort) m.TargetPawnName = newShort;
                if (!ambiguous && !m.Note.NullOrEmpty() && m.Note.Contains(oldShort)) m.Note = m.Note.Replace(oldShort, newShort);
            }
        }
    }
}
